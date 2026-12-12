#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreNativeJudgmentRuntime
{
    internal void ResolveBaguaJudgment(NativeOwners.CardAttackHandle attack, CharacterState defender)
    {
        if (attack.IgnoresArmor)
        {
            throw new InvalidOperationException("The attacking weapon ignores armor, so Bagua cannot respond.");
        }

        if (!_coreNativeEquipmentAndFactionQueriesOperations.HasBagua(defender))
        {
            throw new InvalidOperationException("Bagua judgment requires Bagua equipment.");
        }

        if (_coreNativeEquipmentInvocationsOperations.TryBeginBaguaEquipmentInvocation(attack, defender))
            return;
        if (BeginJudgment(attack, defender.Seat, JudgmentReasons.BaguaDefense, attack.ResolutionId, attack.EffectiveCardKind, JudgmentContinuationKind.Bagua) is { } succeeded)
            CompleteBaguaResponse(attack, succeeded);
    }

    internal void CompleteBaguaResponse(NativeOwners.CardAttackHandle attack, bool succeeded)
    {
        succeeded &= _characterHuangZuMobileShiOperations.ShiHzResponseColorAllowed(attack.TargetSeat, effectiveIsRed: null);
        if (_programPipelineHooksOperations._programPipelineHooks.TryReturnBaguaResponse(attack, succeeded))
            return;

        if (!succeeded)
        {
            _coreBaguaResponsesOperations.PublishFailedBaguaResponse(attack);
            return;
        }

        if (_coreNativeCardContinuationCursorsOperations.ActiveGroupCard is { Effect: GroupCardEffect.ResponseAttack } group && CoreNativeDamageHandlesRuntime.SameAttackOwner(group.CurrentAttack, attack))
        {
            var requiredCardKind = group.RequiredCardKind ?? throw new InvalidOperationException("A group response attack must declare a required card kind.");
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new GroupResponseEvent(group.ResolutionId, group.Card.Kind, requiredCardKind, attack.TargetSeat, UsedResponse: true, ResponseCardId: null, ResponseCardKind: CardKind.Dodge));
        }

        var continuation = _coreNativeCardContinuationCursorsOperations.ActiveGroupCard is { Effect: GroupCardEffect.ResponseAttack } responseGroup && CoreNativeDamageHandlesRuntime.SameAttackOwner(responseGroup.CurrentAttack, attack) ? ProgramCardContinuation.GroupResponse : ProgramCardContinuation.Dodge;
        if (_coreCardActionsOperations.TryBeginCardResponsePrograms(attack, _coreMatchParticipantsPlayersAccess._players[attack.TargetSeat], _coreMatchParticipantsPlayersAccess._players[attack.TargetSeat], requesterSeat: null, attack.SourceSeat, CardKind.Dodge, [], continuation))
        {
            return;
        }

        _coreNativeDodgeOperations.CompleteSuccessfulDodgeResponse(attack);
    }

    internal bool? BeginJudgment(NativeOwners.CardAttackHandle? attack, int targetSeat, string reason, long parentFrameId, CardKind? sourceCard, JudgmentContinuationKind continuation, Card? delayedCard = null, int? sourceSeat = null, string? programResultBind = null, SkillProgramCardSetVisibility? programResultVisibility = null, OriginalUseLightningAttachment? originalUseLightning = null, int? originalUseLightningExcludedCardId = null)
    {
        if (_coreJudgmentCursorRuntimeOperations.Value.ActiveJudgment is { } originalJudgment && !_coreFinalizedJudgmentDamageChildrenOperations.Value.CanBeginFinalizedDamageChildJudgment(originalJudgment, parentFrameId, targetSeat, reason, continuation, programResultBind, programResultVisibility))
        {
            throw new InvalidOperationException("The engine cannot resolve two judgments at once.");
        }

        var frameId = ++_coreResolutionIdentityBoundaryOperations._resolutionSequence;
        var frame = new JudgmentFrame(frameId, parentFrameId, targetSeat, reason, CardId: null, CardKind: null, Suit: null, Succeeded: null)
        {
            SourceSeat = sourceSeat ?? attack?.SourceSeat ?? targetSeat,
            Continuation = continuation,
            ParentAttackId = attack?.ResolutionId,
            DelayedCardId = delayedCard?.Id,
            OriginalUseLightning = originalUseLightning,
            OriginalUseLightningExcludedCardId = originalUseLightningExcludedCardId,
            ProgramResultBind = programResultBind,
            ProgramResultVisibility = programResultVisibility
        };
        _coreRuntimeOperations.PushRuntimeFrame(frame);
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new JudgmentRequestedEvent(frameId, parentFrameId, targetSeat, reason, sourceCard));
        if (originalUseLightning is { } attachment)
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new OriginalUseLightningJudgmentEvent(attachment.Id, frameId, targetSeat, _coreActualTurnProgressCurrentSeatTurnNumberAccess._turnNumber));
        var reserved = _nextJudgment.Consume();
        var curseCard = _coreSourceCursesOperations.TakeSourceCurseForJudgment(frame);
        if (curseCard is not null) reserved = null;
        if (curseCard is null && reserved is null && !_corePhysicalDrawFacadesOperations.EnsureDrawPile())
        {
            frame = frame with
            {
                Succeeded = false,
                Step = ResolutionFrameStep.Completed
            };
            ReplaceJudgmentFrame(frame);
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new JudgmentResolvedEvent(frameId, parentFrameId, targetSeat, reason, CardId: null, CardKind: null, Suit: null, Rank: null, Succeeded: false));
            _coreMatchLogOperations.AddLog("Judgment", $"{(_coreMatchParticipantsPlayersAccess._players[targetSeat].Name)} 的判定因牌堆耗尽而失败。", targetSeat, frame.SourceSeat);
            _coreRuntimeOperations.PopResolutionFrame(frameId, ResolutionFrameKind.Judgment);
            if (CoreActualTurnsRuntime.IsDelayedJudgmentContinuation(continuation) || continuation == JudgmentContinuationKind.ProgramSkill)
            {
                ResumeCompletedJudgment(new GameEngine.JudgmentCompletionReceipt(frame));
            }

            return false;
        }

        frame = GetJudgmentFrame(frame.Id);
        var judgmentCard = curseCard ?? reserved?.Card ?? _cardZonesOperations._cardZones.CardsAt(CardLocation.DrawPile)[^1];
        frame = frame with
        {
            CardId = judgmentCard.Id,
            CardKind = judgmentCard.Kind,
            Suit = judgmentCard.Suit,
            PendingHandReveal = reserved?.Source
        };
        ReplaceJudgmentFrame(frame);
        var origin = reserved is { } hand ? CardLocation.Hand(hand.Source.OwnerSeat)
            : curseCard is null ? CardLocation.DrawPile : CardLocation.Processing;
        _corePhysicalMovementFacadesOperations.MoveCard(judgmentCard, origin, CardLocation.Judgment(targetSeat),
            CardMoveReasons.JudgmentReveal, disclosure: reserved is null ? CardMovementDisclosure.Unspecified : CardMovementDisclosure.FaceUp);
        if (reserved is not null)
        {
            if (_movementWindows.Begin(frame.Id)) return null;
            ReplaceJudgmentFrame(frame = GetJudgmentFrame(frame.Id) with { PendingHandReveal = null });
        }
        return ContinueRevealedJudgment(frame, judgmentCard, resumed: false);
    }

    private static bool HasPendingHandReveal(JudgmentFrame frame) => frame.PendingHandReveal is not null;

    [NativeFrameRoute(typeof(JudgmentFrame), 924320, typeof(CoreNativeJudgmentRuntime), nameof(HasPendingHandReveal))]
    private void ResumeHandJudgment(JudgmentFrame frame)
    {
        if (_movementWindows.Begin(frame.Id)) return;
        frame = GetJudgmentFrame(frame.Id);
        var card = _coreNativeDamageHandlesOperations.Value.GetJudgmentCard(frame) ??
            throw new InvalidOperationException("The initial hand judgment lost its revealed card.");
        ReplaceJudgmentFrame(frame = frame with { PendingHandReveal = null });
        ContinueRevealedJudgment(frame, card, resumed: true);
    }

    private bool? ContinueRevealedJudgment(JudgmentFrame frame, Card judgmentCard, bool resumed)
    {
        var candidates = CollectJudgmentReplacementCandidates(judgmentCard, frame.TargetSeat, frame.Reason);
        var orderedCandidates = candidates.ToArray();
        frame = frame with
        {
            ReplacementCandidates = Array.AsReadOnly(orderedCandidates),
            ReplacementCandidateIndex = 0,
            Step = orderedCandidates.Length == 0 ? ResolutionFrameStep.ResolvingEffect : ResolutionFrameStep.AwaitingResponse
        };
        ReplaceJudgmentFrame(frame);
        var pending = frame;
        if (orderedCandidates.Length == 0)
        {
            var receipt = FinalizeJudgment(pending);
            if (receipt is { } completed && (resumed || CoreActualTurnsRuntime.IsDelayedJudgmentContinuation(frame.Continuation) ||
                frame.Continuation == JudgmentContinuationKind.ProgramSkill))
            {
                ResumeCompletedJudgment(completed);
            }

            return receipt?.Succeeded;
        }

        BeginJudgmentReplacementChoice(pending);
        return null;
    }

    internal IReadOnlyList<JudgmentTriggerCandidate> CollectJudgmentReplacementCandidates(Card judgmentCard, int targetSeat, string reason)
    {
        var candidates = new List<JudgmentTriggerCandidate>();
        foreach (var owner in _coreMatchParticipantsPlayersAccess._players.Where(player => player.IsAlive))
        {
            foreach (var binding in _coreSkillProgramsOperations.EnabledUniqueProgramTriggers(owner, SkillProgramTriggerWindow.JudgmentReplacing).OrderBy(item => item.SkillId, StringComparer.Ordinal).ThenBy(item => item.Trigger.Id, StringComparer.Ordinal))
            {
                var program = binding.Program;
                var trigger = binding.Trigger;
                if (!_coreJudgmentReplacementProgramsOperations.CanCollectProgramJudgmentReplacement(owner, trigger, targetSeat, reason))
                {
                    continue;
                }

                candidates.Add(new JudgmentTriggerCandidate(owner.Seat, $"program:{(program.Id)}:{(trigger.Id)}", Priority: 0, ProgramId: program.Id, ProgramTriggerId: trigger.Id, SkillInstanceId: binding.SkillInstanceId, GameplayHash: program.GameplayHash));
            }
        }

        var orderingSeat = (_coreActualTurnProgressCurrentSeatTurnNumberAccess._currentSeat);
        return JudgmentTriggerOrdering.Order(candidates, orderingSeat, _coreMatchDefinitionPlayerCountAccess._playerCount, _coreTableOrderOperations.CurrentTableOrder());
    }

    internal void BeginJudgmentReplacementChoice(JudgmentFrame pending)
    {
        pending = GetJudgmentFrame(pending.Id);
        if (_coreJudgmentCursorRuntimeOperations.Value.ActiveJudgment?.Id != pending.Id || _coreNativeDamageHandlesOperations.Value.GetJudgmentCard(pending)is not { } judgmentCard)
        {
            throw new InvalidOperationException("The replacement judgment is not the current resolution.");
        }

        var frame = GetJudgmentFrame(pending.Id);
        if (frame.ReplacementCandidateIndex >= frame.ReplacementCandidates.Count)
        {
            if (FinalizeJudgment(pending) is { } completed)
            {
                ResumeCompletedJudgment(completed);
            }

            return;
        }

        var candidate = CurrentJudgmentCandidate(pending) ?? throw new InvalidOperationException("The judgment replacement candidate cursor is invalid.");
        _coreJudgmentReplacementProgramsOperations.BeginProgramJudgmentReplacementChoice(pending, candidate);
    }

    internal bool IsProtectedJudgmentSourceEquipment(CharacterState owner, Card card, int judgmentSubjectSeat, string judgmentReason) => owner.Seat == judgmentSubjectSeat && string.Equals(judgmentReason, JudgmentReasons.BaguaDefense, StringComparison.Ordinal) && card.Kind == CardKind.BaguaFormation && _cardZonesOperations._cardZones.GetLocation(card.Id) == CardLocation.Equipment(owner.Seat);
    internal void AdvanceJudgmentCandidate(JudgmentFrame pending)
    {
        if (_coreJudgmentCursorRuntimeOperations.Value.ActiveJudgment?.Id != pending.Id)
        {
            throw new InvalidOperationException("The replacement judgment is not the current resolution.");
        }

        var frame = GetJudgmentFrame(pending.Id);
        var nextIndex = checked(frame.ReplacementCandidateIndex + 1);
        if (nextIndex > frame.ReplacementCandidates.Count)
            throw new InvalidOperationException("The judgment replacement cursor advanced past its candidates.");
        ReplaceJudgmentFrame(frame with { ReplacementCandidateIndex = nextIndex, DelegatedReplacement = null, Step = nextIndex == frame.ReplacementCandidates.Count ? ResolutionFrameStep.ResolvingEffect : ResolutionFrameStep.AwaitingResponse });
        if (nextIndex == frame.ReplacementCandidates.Count)
        {
            pending = GetJudgmentFrame(pending.Id);
            if (FinalizeJudgment(pending) is { } completed)
            {
                ResumeCompletedJudgment(completed);
            }

            return;
        }

        BeginJudgmentReplacementChoice(pending);
    }

    internal GameEngine.JudgmentCompletionReceipt? FinalizeJudgment(JudgmentFrame pending)
    {
        pending = GetJudgmentFrame(pending.Id);
        if (_coreNativeDamageHandlesOperations.Value.GetJudgmentCard(pending)is not { } judgmentCard)
        {
            throw new InvalidOperationException("A judgment cannot resolve without a card.");
        }

        var frame = GetJudgmentFrame(pending.Id);
        var subject = _coreMatchParticipantsPlayersAccess._players[pending.TargetSeat];
        var judgmentSuit = _characterZhangQiYingOlOperations.EffectiveZhenyiJudgmentSuit(pending, _coreNativeCardAppearanceOperations.EffectiveSuit(subject, judgmentCard));
        if (_coreZhenyiJudgmentWindowsOperations.TryBeginZhenyiBeforeResultWindow(pending, judgmentCard, judgmentSuit))
            return null;
        var judgmentRank = _characterZhangQiYingOlOperations.EffectiveZhenyiJudgmentRank(pending, judgmentCard.Rank);
        _coreDiscardedProvenanceOperations.Value.CaptureProvenanceJudgmentOrigin(pending, judgmentCard, judgmentSuit);
        _coreSlashSuitDiscardOperations.Value.CaptureProgramSlashSuitJudgment(pending, judgmentSuit);
        _coreDamageJudgmentSuitPaymentsOperations.CaptureDamageJudgmentSuitResult(pending, judgmentCard, judgmentSuit);
        _coreExactRepeatedJudgmentOperations.Value.CaptureProgramRepeatedJudgmentClaimOutcome(pending, judgmentCard, judgmentSuit);
        var succeeded = _characterGuoJiaMouOperations.IsMouGjLightningJudgment(pending) || _coreSourceHuojieOperations.Value.IsSourceHuojieLightningJudgment(pending) ? judgmentSuit == Suit.Spade && judgmentRank is >= 2 and <= 9 : pending.Continuation switch
        {
            JudgmentContinuationKind.Lightning => judgmentSuit == Suit.Spade && judgmentRank is >= 2 and <= 9,
            JudgmentContinuationKind.Indulgence => judgmentSuit == Suit.Heart,
            JudgmentContinuationKind.SupplyShortage => judgmentSuit == Suit.Club,
            JudgmentContinuationKind.ProgramSkill when _resolutionStackOperations._resolutionStack.Count >= 2 &&
                _resolutionStackOperations._resolutionStack[^2] is ProgramSkillFrame { RepeatedJudgment: { } repeat } owner &&
                owner.Id == pending.ParentFrameId &&
                ProgramJudgmentRuntime.ForcedRepeatSkill(owner, _contentRegistryOperations._contentRegistry) != null
                => repeat.SuccessSuits.Contains(judgmentSuit),
            _ => CoreNativeCardClassificationsRuntime.IsRedSuit(judgmentSuit)};
        succeeded = _corePassiveRulePoliciesOperations.ApplyDelayedJudgmentOutcomePolicies(pending, succeeded);
        var effectiveKind = _coreNativeCardAppearanceOperations.ChangedJudgmentResultKind(subject, judgmentCard);
        ReplaceJudgmentFrame(frame with { CardId = judgmentCard.Id, CardKind = judgmentCard.Kind, Suit = judgmentSuit,
            EffectiveCardKind = effectiveKind, FinalRank = judgmentRank, Succeeded = succeeded, Step = ResolutionFrameStep.Completed });
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new JudgmentResolvedEvent(pending.Id, frame.ParentFrameId,
            pending.TargetSeat, pending.Reason, judgmentCard.Id, judgmentCard.Kind, judgmentSuit, judgmentRank, succeeded)
            { EffectiveCardKind = effectiveKind });
        var abilityName = pending.Continuation switch
        {
            JudgmentContinuationKind.Bagua or JudgmentContinuationKind.FactionDefenseBagua => "八卦阵",
            JudgmentContinuationKind.Indulgence => "乐不思蜀",
            JudgmentContinuationKind.SupplyShortage => "兵粮寸断",
            JudgmentContinuationKind.Lightning => "闪电",
            JudgmentContinuationKind.ProgramSkill when _resolutionStackOperations._resolutionStack.OfType<ProgramSkillFrame>().SingleOrDefault(owner => owner.Id == pending.ParentFrameId)is { SlashSuitDiscard: { Stage: ProgramSlashSuitDiscardStage.Judging } draft } namedOwner && draft.JudgmentFrameId == pending.Id && draft.CardUseFrameId == pending.ParentAttackId && _contentRegistryOperations._contentRegistry.Skills.TryGetValue(namedOwner.SkillId, out var definition) => definition.Name,
            _ => pending.Reason
        };
        var judgmentResult = pending.Continuation == JudgmentContinuationKind.Lightning ? succeeded ? "命中" : "未命中" : succeeded ? "成功" : "失败";
        var name = effectiveKind is { } kind ? CardCatalog.Get(kind).DisplayName : judgmentCard.DisplayName;
        _coreMatchLogOperations.AddLog("Judgment", pending.ZhenyiOverride is null ? $"{subject.Name} 发动【{abilityName}】判定：最终为【{name}】（{judgmentCard.Suit} {judgmentCard.RankText}），判定{judgmentResult}。" : $"{subject.Name} 发动【{abilityName}】判定：最终为【{name}】（{judgmentSuit} {judgmentRank}），判定{judgmentResult}。", pending.TargetSeat, pending.SourceSeat);
        pending = GetJudgmentFrame(pending.Id);
        if (_coreJudgmentProgramsOperations.Value.TryBeginProgramJudgmentWindow(pending))
        {
            return null;
        }

        return CompleteFinalizedJudgment(pending);
    }

    internal GameEngine.JudgmentCompletionReceipt CompleteFinalizedJudgment(JudgmentFrame pending)
    {
        pending = GetJudgmentFrame(pending.Id);
        _ = pending.FinalizedContext();
        if (pending.Continuation == JudgmentContinuationKind.ProgramSkill)
        {
            var cardId = FinishProgramSkillJudgment(pending);
            return new(pending, cardId);
        }

        FinishResolvedJudgment(pending);
        return new(pending);
    }

    internal void FinishResolvedJudgment(JudgmentFrame pending)
    {
        var judgmentCard = _coreNativeDamageHandlesOperations.Value.GetJudgmentCard(pending) ?? throw new InvalidOperationException("A resolved judgment must retain its card until disposition.");
        if (_cardZonesOperations._cardZones.GetLocation(judgmentCard.Id) == CardLocation.Judgment(pending.TargetSeat))
        {
            _corePhysicalMovementFacadesOperations.MoveCard(judgmentCard, CardLocation.Judgment(pending.TargetSeat), CardLocation.DiscardPile, CardMoveReasons.JudgmentFinish);
        }

        SetJudgmentFrameStep(pending.Id, ResolutionFrameStep.Completed);
        if (pending.Continuation != JudgmentContinuationKind.Lightning || GetJudgmentFrame(pending.Id).Succeeded != true)
            _coreRuntimeOperations.PopResolutionFrame(pending.Id, ResolutionFrameKind.Judgment);
    }

    private int? FinishProgramSkillJudgment(JudgmentFrame pending)
    {
        var judgmentCard = _coreNativeDamageHandlesOperations.Value.GetJudgmentCard(pending) ??
            throw new InvalidOperationException("A finalized program judgment lost its original card.");
        SetJudgmentFrameStep(pending.Id, ResolutionFrameStep.Completed);
        _coreRuntimeOperations.PopResolutionFrame(pending.Id, ResolutionFrameKind.Judgment);
        var location = _cardZonesOperations._cardZones.GetLocation(judgmentCard.Id);
        if (location != CardLocation.Judgment(pending.TargetSeat) || _coreProgramLifecycleOperations.GetActiveProgramFrame(pending.ParentFrameId).RepeatedJudgment is not null)
            return null;
        _corePhysicalMovementFacadesOperations.MoveCard(judgmentCard, location, CardLocation.Processing, new CardMoveReason("skill-program.judgment.result"));
        return _cardZonesOperations._cardZones.GetLocation(judgmentCard.Id) == CardLocation.Processing ? judgmentCard.Id : null;
    }

    internal void CompleteDelayedJudgment(JudgmentFrame pending, bool succeeded)
    {
        var delayedCard = _coreNativeDamageHandlesOperations.Value.GetDelayedJudgmentCard(pending) ?? throw new InvalidOperationException("A delayed judgment has no delayed card.");
        var target = _coreMatchParticipantsPlayersAccess._players[pending.TargetSeat];
        var delayedLocation = _cardZonesOperations._cardZones.GetLocation(delayedCard.Id);
        if (delayedLocation != CardLocation.Judgment(target.Seat))
        {
            throw new InvalidOperationException("The resolved delayed card is not in its target's judgment zone.");
        }

        var effectiveCardKind = _coreActualTurnsOperations.GetJudgmentEffectiveCardKind(delayedCard);
        var delayedEffectSucceeded = !succeeded;
        var delayedEffects = delayedEffectSucceeded ? CoreActualTurnsRuntime.GetDelayedTurnEffects(effectiveCardKind) : GameEngine.DelayedTurnEffects.None;
        _coreDelayedTurnEffectsPendingTurnDelayedEffectsAccess._pendingTurnDelayedEffects |= delayedEffects;
        _corePhysicalMovementFacadesOperations.MoveCard(delayedCard, CardLocation.Judgment(target.Seat), CardLocation.DiscardPile, CardMoveReasons.DelayedCardFinish);
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new DelayedCardResolvedEvent(pending.Id, delayedCard.Id, effectiveCardKind, target.Seat, _coreNativeDamageHandlesOperations.Value.GetJudgmentCard(pending)?.Id, succeeded, SkippedPlayPhase: delayedEffects.HasFlag(GameEngine.DelayedTurnEffects.SkipPlayPhase)) { SkippedDrawPhase = delayedEffects.HasFlag(GameEngine.DelayedTurnEffects.SkipDrawPhase) });
        var phaseDescription = delayedEffects.HasFlag(GameEngine.DelayedTurnEffects.SkipDrawPhase) && delayedEffects.HasFlag(GameEngine.DelayedTurnEffects.SkipPlayPhase) ? "跳过摸牌和出牌阶段" : delayedEffects.HasFlag(GameEngine.DelayedTurnEffects.SkipDrawPhase) ? "跳过摸牌阶段" : delayedEffects.HasFlag(GameEngine.DelayedTurnEffects.SkipPlayPhase) ? "跳过出牌阶段" : "正常进入后续阶段";
        _coreMatchLogOperations.AddLog("DelayedCardResolved", $"{(target.Name)} 的【{(CardCatalog.Get(effectiveCardKind).DisplayName)}】判定为{(CoreNativeCardClassificationsRuntime.GetSuitDisplayName(_coreNativeDamageHandlesOperations.Value.GetJudgmentCard(pending)?.Suit))}，{(phaseDescription)}。", target.Seat);
        _coreActualTurnsOperations.BeginDelayedJudgmentOrTurnStart(target);
    }

    internal void CompleteLightningWithoutHit(long resolutionId, Card lightning, CharacterState target, int? judgmentCardId)
    {
        var nextTargetSeat = Enumerable.Range(1, _coreMatchDefinitionPlayerCountAccess._playerCount - 1).Select(offset => _coreTableOrderOperations.TableStepSeat(target.Seat, offset)).FirstOrDefault(seat => _coreMatchParticipantsPlayersAccess._players[seat].IsAlive && !_coreMatchParticipantsPlayersAccess._players[seat].JudgmentAreaAbolished && !_coreProgramCardPoliciesOperations.HasCardPolicy(_coreMatchParticipantsPlayersAccess._players[seat], SkillProgramCardPolicyKind.ProhibitDelayedTrickTarget) && // A transfer carries the held delayed card's actual color,
 // evaluated for its current holder, never the judgment card.
        !_coreDyingWindowSkillPoliciesOperations.IsBlackTrickTargetProhibited(_coreMatchParticipantsPlayersAccess._players[seat], CardKind.Lightning, CoreGameEnginePublicPileColorsRuntime.SuitColor(_coreNativeCardAppearanceOperations.EffectiveSuit(target, lightning))) && !_coreActualTurnsOperations.HasJudgmentEffectiveCard(_coreMatchParticipantsPlayersAccess._players[seat], CardKind.Lightning), target.Seat);
        if (nextTargetSeat != target.Seat)
        {
            _corePhysicalMovementFacadesOperations.MoveCard(lightning, CardLocation.Judgment(target.Seat), CardLocation.Judgment(nextTargetSeat), CardMoveReasons.DelayedCardTransfer);
        }

        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new LightningResolvedEvent(resolutionId, lightning.Id, target.Seat, judgmentCardId, Hit: false, NextTargetSeat: nextTargetSeat, DamageAmount: 0));
        _coreMatchLogOperations.AddLog("LightningResolved", nextTargetSeat == target.Seat ? $"{(target.Name)} 的【闪电】未生效，因没有其他合法目标而留在其判定区。" : $"{(target.Name)} 的【闪电】未生效，移至 {(_coreMatchParticipantsPlayersAccess._players[nextTargetSeat].Name)} 的判定区。", target.Seat, nextTargetSeat);
        _coreActualTurnsOperations.BeginDelayedJudgmentOrTurnStart(target, excludedCardId: nextTargetSeat == target.Seat ? lightning.Id : null);
    }

    internal void CompleteLightningJudgment(JudgmentFrame pending, bool hit)
    {
        if (pending.OriginalUseLightning is not null)
        {
            _coreOriginalUseLightningOperations.CompleteOriginalUseLightningJudgment(pending, hit);
            return;
        }

        var lightning = _coreNativeDamageHandlesOperations.Value.GetDelayedJudgmentCard(pending) ?? throw new InvalidOperationException("A Lightning judgment has no delayed card.");
        var target = _coreMatchParticipantsPlayersAccess._players[pending.TargetSeat];
        var lightningLocation = _cardZonesOperations._cardZones.GetLocation(lightning.Id);
        if (lightningLocation != CardLocation.Judgment(target.Seat))
        {
            throw new InvalidOperationException("The resolved Lightning is not in its target's judgment zone.");
        }

        if (!hit)
        {
            CompleteLightningWithoutHit(pending.Id, lightning, target, _coreNativeDamageHandlesOperations.Value.GetJudgmentCard(pending)?.Id);
            return;
        }

        const int lightningDamage = 3;
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new LightningResolvedEvent(pending.Id, lightning.Id, target.Seat, _coreNativeDamageHandlesOperations.Value.GetJudgmentCard(pending)?.Id, Hit: true, NextTargetSeat: null, DamageAmount: lightningDamage));
        _coreMatchLogOperations.AddLog("LightningResolved", $"{(target.Name)} 的【闪电】命中，受到 {(lightningDamage)} 点雷电伤害。", target.Seat);
        var attack = _kernelCoreMainOperations.CreateCardAttackHandle(pending.Id, target.Seat, target.Seat, lightning, damageAmount: lightningDamage, playedCardKind: CardKind.Lightning, isDelayedJudgmentDamage: true, delayedJudgmentSeat: target.Seat);
        _coreActiveNativeAttackQueriesOperations.ActiveCardAttack = attack;
        if (!_coreNativeDamageApplicationOperations.ApplyAttackDamage(attack))
        {
            _coreNativeAttackCompletionOperations.CompleteAttack(attack);
        }
    }

    internal void ResumeAfterLightningDamage(int delayedSeat, int? excludedCardId = null)
    {
        var current = _coreMatchParticipantsPlayersAccess._players[delayedSeat];
        if (!current.IsAlive)
        {
            _coreActualTurnsOperations.EndTurn();
            return;
        }

        _coreActualTurnsOperations.BeginDelayedJudgmentOrTurnStart(current, excludedCardId);
    }

    internal void ResumeCompletedJudgment(GameEngine.JudgmentCompletionReceipt receipt)
    {
        var pending = receipt.Frame;
        var succeeded = receipt.Succeeded;
        if (pending.Continuation == JudgmentContinuationKind.ProgramSkill)
        {
            if (_characterGuoJiaMobileGodOperations.TryReturnShenGuoJiaJudgment(pending))
                return;
            if (_characterZhongHuiAnniversaryGodOperations.TryReturnLishiJudgment(pending))
                return;
            if (_characterZhangFeiAnniversaryGodOperations.TryReturnShenZfJudgment(pending))
                return;
            if (_coreWushuangCombatProgramsOperations.Value.TryReturnWushuangLightningJudgment(pending))
                return;
            if (_characterMaYuanYiOlOperations.Value.TryReturnBinghuoJudgment(pending))
                return;
            if (_characterGuoJiaMouOperations.ReturnMouGjJudgment(pending))
                return;
            if (_coreSourceHuojieOperations.Value.ReturnSourceHuojieJudgment(pending))
                return;
            if (_characterZhouQunOlOperations.Value.TryReturnNingwuJudgment(pending))
                return;
            if (_characterQianZhaoOlOperations.TryReturnWeifuJudgment(pending))
                return;
            var parent = _coreProgramLifecycleOperations.GetActiveProgramFrame(pending.ParentFrameId);
            if (_characterZhangJiOlOperations.Value.TryReturnZhangJiJudgment(parent, receipt))
                return;
            if (_coreDamageJudgmentSuitPaymentsOperations.TryReturnDamageJudgmentSuitPayment(parent, pending))
                return;
            if (_coreSlashSuitDiscardOperations.Value.TryReturnProgramSlashSuitJudgment(parent, pending))
                return;
            if (parent.RepeatedJudgment is not null)
            {
                _coreProgramRepeatedJudgmentOperations.ResumeProgramRepeatedJudgment(parent, pending);
                return;
            }

            if (_coreProgramJudgmentOutcomesOperations.TryReturnProgramJudgmentOutcome(parent, receipt))
                return;
            var bind = pending.ProgramResultBind ?? throw new InvalidOperationException("A program judgment lost its result binding.");
            var visibility = pending.ProgramResultVisibility ?? throw new InvalidOperationException("A program judgment lost its result visibility.");
            if (receipt.ProcessingCardId is { } retained)
            {
                if (_cardZonesOperations._cardZones.GetLocation(retained) != CardLocation.Processing)
                    throw new InvalidOperationException("A program judgment lost its retained Processing card.");
                _coreProgramLifecycleOperations.SetProgramCardSet(parent.Id, bind, [retained], visibility,
                    [CardLocation.Processing], pending.Suit);
            }
            else if (pending.CardId is { } observed)
                _coreProgramLifecycleOperations.SetProgramCardSet(parent.Id, bind, [observed], visibility,
                    [_cardZonesOperations._cardZones.GetLocation(observed)], pending.Suit, observedJudgmentId: pending.Id);
            else
                _coreProgramLifecycleOperations.SetProgramCardSet(parent.Id, bind, [], visibility, [], observedJudgmentId: pending.Id);
            _coreRuntimeOperations.AdvanceRuntimeProgram(parent.Id);
            return;
        }

        if (pending.Continuation == JudgmentContinuationKind.Bagua)
        {
            var attack = _coreNativeDamageHandlesOperations.Value.GetJudgmentAttack(pending) ?? throw new InvalidOperationException("A Bagua judgment has no attack continuation.");
            CompleteBaguaResponse(attack, succeeded);
            return;
        }

        if (pending.Continuation == JudgmentContinuationKind.FactionDefenseBagua)
        {
            var attack = _coreNativeDamageHandlesOperations.Value.GetJudgmentAttack(pending) ?? throw new InvalidOperationException("A FactionDefense Bagua judgment has no attack continuation.");
            _coreNativeDodgeOperations.CompleteFactionDefenseBaguaResponse(attack, succeeded);
            return;
        }

        if (pending.Continuation == JudgmentContinuationKind.Lightning)
        {
            CompleteLightningJudgment(pending, succeeded);
            return;
        }

        if (CoreActualTurnsRuntime.IsDelayedJudgmentContinuation(pending.Continuation))
        {
            CompleteDelayedJudgment(pending, succeeded);
            return;
        }
    }

    internal JudgmentFrame GetJudgmentFrame(long frameId)
    {
        var frame = _resolutionStackOperations._resolutionStack.LastOrDefault(candidate => candidate.Id == frameId) as JudgmentFrame;
        return frame ?? throw new InvalidOperationException($"Resolution frame {(frameId)} is not a Judgment frame.");
    }

    internal JudgmentTriggerCandidate? CurrentJudgmentCandidate(JudgmentFrame pending)
    {
        var frame = GetJudgmentFrame(pending.Id);
        return frame.ReplacementCandidateIndex < frame.ReplacementCandidates.Count ? frame.ReplacementCandidates[frame.ReplacementCandidateIndex] : null;
    }

    internal void SetJudgmentFrameStep(long frameId, ResolutionFrameStep step)
    {
        var frame = GetJudgmentFrame(frameId);
        _coreRuntimeOperations.ReplaceRuntimeFrame(_resolutionStackOperations._resolutionStack[_resolutionStackOperations._resolutionStack.FindLastIndex(candidate => candidate.Id == frameId)].Id, frame with { Step = step });
    }

    internal void ReplaceJudgmentFrame(JudgmentFrame frame)
    {
        var index = _resolutionStackOperations._resolutionStack.FindLastIndex(candidate => candidate.Id == frame.Id);
        if (index < 0 || _resolutionStackOperations._resolutionStack[index] is not JudgmentFrame)
        {
            throw new InvalidOperationException($"Resolution frame {(frame.Id)} is not a Judgment frame.");
        }

        _coreRuntimeOperations.ReplaceRuntimeFrame(_resolutionStackOperations._resolutionStack[index].Id, frame);
    }
}
