#nullable enable

using System.Globalization;

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreGameEnginePrepDiscardPaymentsRuntime
{
    internal const string PrepDiscardTargetReason = "skill-program.preparation-discard.target.ResolvePrepDiscardOrEnding";
    internal const string PrepDiscardOwnerReason = "skill-program.preparation-discard.owner.ResolvePrepDiscardOrEnding";
    internal const string PrepDiscardDrawReason = "program.preparation-discard.ending-draw";
    internal long PrepDiscardSequence => _coreCardMovementJournalCardMovementsAccess._cardMovements.Count == 0 ? 0 : _coreCardMovementJournalCardMovementsAccess._cardMovements[^1].Sequence;

    internal CardConversionSource PrepDiscardSource(ProgramSkillFrame f) => new(f.SkillId, CoreGameEngineProgramLifecycleRuntime.GetProgramBindingId(f), f.OwnerSeat, f.SkillInstanceId);
    internal bool IsImmediatePrepDiscard(ProgramSkillFrame f) => _coreProgramLifecycleOperations.GetProgramTrigger(f).Effects is [{ Op: SkillProgramEffectOp.ResolvePrepDiscardOrImmediateDraw }];
    internal bool RequiresEquipmentFreeDiscard(ProgramSkillFrame f) =>
        _coreProgramLifecycleOperations.GetProgramTrigger(f).Effects is [{ DiscardRewardRequiresNoEquipment: true }];

    internal bool HasPrepDiscardReward(ProgramSkillFrame f, PrepDiscardPayment paid) =>
        !RequiresEquipmentFreeDiscard(f) || paid.ActualCount > 0 && paid.NonEquipmentCount == paid.ActualCount;

    internal int PrepDiscardOwnerCost(ProgramSkillFrame f, PrepDiscardPayment paid) =>
        RequiresEquipmentFreeDiscard(f) ? 1 : paid.NonEquipmentCount;

    internal bool IsPrepDiscardPaymentMovement(ProgramSkillFrame frame, CardMovementRecord movement,
        CardLocation originalSource, CardMoveReason reason)
    {
        if (movement.To == CardLocation.DiscardPile)
            return movement.From == originalSource && movement.Reason == reason;
        return RequiresEquipmentFreeDiscard(frame) &&
            (NativeLogicalDiscardRuntime.IsDirectOwnedDiscardCompletion(movement, originalSource, reason) ||
                movement.From == originalSource && movement.Reason == reason &&
                    _coreEphemeralCardMaterialsOperations.IsEphemeralCardDestroyedMaterial(movement) ||
                _coreProgramAtomicCardMovesOperations.IsRedirectedPaidDiscardMovement(movement, originalSource, reason));
    }

    internal bool PrepDiscardCanContinue(ProgramSkillFrame f) => _coreMatchOutcomeStatusWinnerAccess._winner == Winner.None && _coreMatchParticipantsPlayersAccess._players[f.OwnerSeat].IsAlive && (_coreProgramLifecycleOperations.CanInvokeProgramSkill(f) || IsImmediatePrepDiscard(f) && f.PrepDiscard?.TargetPayment is { } paid && _corePrepDiscardReceiptsOperations.Value.ValidPrepDiscardPayment(f, paid, false));
    internal IReadOnlyList<PromptChoice> PrepDiscardCards(ProgramSkillFrame f, int payer, IReadOnlyList<int>? selected = null) => _coreProgramCardPaymentsOperations.BuildOwnedCardPaymentChoices(f.Id, f.OwnerSeat, payer, [CardZoneKind.Hand, CardZoneKind.Equipment], OwnedCardMoveIntent.Discard, canSelect: (_, c) => !c.IsGeneralWeapon && !(selected ?? []).Contains(c.Id));
    internal bool MatchesActualPrepDiscard(ProgramSkillFrame f)
    {
        if (f.WindowContext is not { } context || f.OwnerSeat != _coreActualTurnProgressCurrentSeatTurnNumberAccess._currentSeat ||
            context.OwnerSeat != f.OwnerSeat || context.SourceSeat != f.OwnerSeat ||
            _coreProgramLifecycleOperations.GetProgramTrigger(f).Effects is not [{ Op: SkillProgramEffectOp.ResolvePrepDiscardOrEnding or SkillProgramEffectOp.ResolvePrepDiscardOrImmediateDraw } effect] ||
            !ResolvePrepDiscardOrImmediateDrawDescriptor.SupportsWindow(effect, context.Window))
            return false;
        if (context.Window == SkillProgramTriggerWindow.TurnEnding)
            return MatchesActualEndingDiscard(f, context);
        return _resolutionStackOperations._resolutionStack.OfType<ProgramLifecycleTriggerWindowFrame>().SingleOrDefault(w => w.Id == context.ParentFrameId)
            is { Window: SkillProgramTriggerWindow.TurnStartBeforeNormalFlow, Continuation: ProgramLifecycleContinuation.NormalTurnStart } window &&
            window.OwnerSeat == f.OwnerSeat && window.CandidateIndex >= 0 && window.CandidateIndex < window.Candidates.Count &&
            CoreGameEngineDamageTargetMountObserverRuntime.MountObserverCandidateMatches(f, window.Candidates[window.CandidateIndex]);
    }

    private bool MatchesActualEndingDiscard(ProgramSkillFrame frame, ProgramSkillWindowContext context)
    {
        var index = _resolutionStackOperations._resolutionStack.FindIndex(item => item.Id == frame.Id);
        return index > 0 && _resolutionStackOperations._resolutionStack[index - 1] is TurnEndingBoundaryFrame ending &&
            ending.Id == context.ParentFrameId && ending.OwnerSeat == frame.OwnerSeat && context.TargetSeat == ending.OwnerSeat &&
            ending.TurnNumber == _coreActualTurnProgressCurrentSeatTurnNumberAccess._turnNumber &&
            ending.ItemIndex >= 0 && ending.ItemIndex < ending.Items.Count &&
            ending.Items[ending.ItemIndex] is { Kind: TurnEndingBoundaryItemKind.Program, Candidate: { } candidate } &&
            CoreGameEngineDamageTargetMountObserverRuntime.MountObserverCandidateMatches(frame, candidate);
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeGainQualification, 720)]
    internal bool CanRunPrepDiscard(ProgramTriggerCandidate c, SkillProgramTrigger trigger, ProgramSkillWindowContext context) => !trigger.Effects.Any(e => e.Op is SkillProgramEffectOp.ResolvePrepDiscardOrEnding or SkillProgramEffectOp.ResolvePrepDiscardOrImmediateDraw) || c.OwnerSeat == _coreActualTurnProgressCurrentSeatTurnNumberAccess._currentSeat && ResolvePrepDiscardOrImmediateDrawDescriptor.SupportsWindow(trigger.Effects[0], context.Window) && _coreMatchParticipantsPlayersAccess._players[c.OwnerSeat].IsAlive && _coreMatchParticipantsPlayersAccess._players.Any(p => p.IsAlive && (trigger.Effects[0].Op != SkillProgramEffectOp.ResolvePrepDiscardOrImmediateDraw || p.HasHpValue) && new[] { CardZoneKind.Hand, CardZoneKind.Equipment }.Any(z => _cardZonesOperations._cardZones.CardsAt(new(z, p.Seat)).Any(card => !card.IsGeneralWeapon && !_coreForeignEquipmentDiscardPoliciesOperations.IsForeignEquipmentDiscardPrevented(c.OwnerSeat, card, new(z, p.Seat), OwnedCardMoveIntent.Discard) && !(z == CardZoneKind.Equipment && p.Seat == c.OwnerSeat && _coreEquipmentSkillsOperations.IsActiveProgramSourceEquipmentCard(p.Seat, c.SkillId, c.SkillInstanceId, card)))));
    internal SkillProgramStepOutcome ResolvePrepDiscardOrEnding(ProgramSkillFrame supplied, string endingBinding)
    {
        var f = _coreProgramLifecycleOperations.GetActiveProgramFrame(supplied.Id);
        if (!MatchesActualPrepDiscard(f) || f.InstructionIndex != 1)
            throw new InvalidOperationException("Phase discard requires its exact original phase candidate.");
        if (f.PrepDiscard is null)
            _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { PrepDiscard = new(0, PrepDiscardSource(f), f.GameplayHash, _coreActualTurnProgressCurrentSeatTurnNumberAccess._turnNumber, _coreActualTurnProgressCurrentSeatTurnNumberAccess._currentSeat, f.WindowContext!.ParentFrameId, PrepDiscardStage.ChoosingTarget, null, 0, 0, 0, 0, [], []), ReexecuteParticipantInstruction = true });
        else
            _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { ReexecuteParticipantInstruction = true });
        if (!_corePrepDiscardReceiptsOperations.Value.ValidPrepDiscard(f))
            throw new InvalidOperationException("Preparation discard lost its original turn, target or paid ledger.");
        var d = f.PrepDiscard!;
        if (d.Stage is PrepDiscardStage.ImmediateDrawAttempt or PrepDiscardStage.ImmediateDrawChildren)
            return _corePrepDiscardImmediateDrawOperations.Value.ContinuePrepDiscardImmediateDraw(f);
        if (d.Stage is PrepDiscardStage.TargetChildren or PrepDiscardStage.OwnerChildren)
        {
            if (f.PendingMovementContinuation is not null)
                throw new InvalidOperationException("Preparation discard returned before its paid children.");
            if (d.Stage == PrepDiscardStage.OwnerChildren)
                return FinishPrepDiscard(f, true);
            if (!HasPrepDiscardReward(f, d.TargetPayment!))
                return FinishPrepDiscard(f, true);
            _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { PrepDiscard = d with { Stage = PrepDiscardStage.ChoosingBenefit } });
        }

        if (!PrepDiscardCanContinue(f) || f.PrepDiscard!.TargetSeat is { } t && !_coreMatchParticipantsPlayersAccess._players[t].IsAlive)
            return FinishPrepDiscard(f, false);
        return PublishPrepDiscard(f);
    }

    internal SkillProgramStepOutcome FinishPrepDiscard(ProgramSkillFrame f, bool completed)
    {
        _coreRuntimeOperations.ReplaceRuntimeTop(f with { PrepDiscard = f.PrepDiscard!with { Stage = PrepDiscardStage.Complete }, ReexecuteParticipantInstruction = false });
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new PrepDiscardFinishedEvent(f.Id, completed));
        return SkillProgramStepOutcome.Continue;
    }

    internal Dictionary<string, string> PrepDiscardParameters(ProgramSkillFrame f, string step) => new()
    {
        ["program-action"] = "prep-discard-ending",
        ["frame-id"] = f.Id.ToString(CultureInfo.InvariantCulture),
        ["prep-discard-step"] = step
    };
    internal IReadOnlyList<PromptChoice> PrepDiscardChoices(ProgramSkillFrame f)
    {
        var d = f.PrepDiscard!;
        if (d.Stage == PrepDiscardStage.ChoosingTarget)
            return Array.AsReadOnly(_coreMatchParticipantsPlayersAccess._players.Where(p => p.IsAlive && (!IsImmediatePrepDiscard(f) || p.HasHpValue) && PrepDiscardCards(f, p.Seat).Count > 0).Select(p => new PromptChoice(new($"prep-discard.{(f.Id)}.target-{(p.Seat)}"), $"弃置 {(p.Name)} 的牌", [], [p.Seat], PrepDiscardParameters(f, "target"))).ToArray());
        if (d.Stage == PrepDiscardStage.ChoosingBenefit)
        {
            var choices = new List<PromptChoice>();
            var n = d.TargetPayment!.NonEquipmentCount;
            var ownerCost = PrepDiscardOwnerCost(f, d.TargetPayment);
            if (PrepDiscardCards(f, f.OwnerSeat).Count >= ownerCost)
                choices.Add(new(new($"prep-discard.{(f.Id)}.pay"), $"本人弃置 {ownerCost} 张牌", [], [], PrepDiscardParameters(f, "pay")));
            var immediate = IsImmediatePrepDiscard(f);
            choices.Add(new(new($"prep-discard.{(f.Id)}.{((immediate ? "draw" : "ending"))}"), immediate ? $"原目标立即摸 {(n)} 张牌" : $"本回合结束阶段原目标摸 {(n)} 张牌", [], [], PrepDiscardParameters(f, immediate ? "draw" : "ending")));
            return Array.AsReadOnly(choices.ToArray());
        }

        if (d.Stage is not (PrepDiscardStage.SelectingTargetCards or PrepDiscardStage.SelectingOwnerCards))
            return[];
        var payer = d.Stage == PrepDiscardStage.SelectingOwnerCards ? f.OwnerSeat : d.TargetSeat!.Value;
        if (d.SelectedCardIds.Count == d.RequiredCount)
            return[new(new($"prep-discard.{(f.Id)}.finish-selection"), "确认实际弃置", [], [], PrepDiscardParameters(f, "finish"))];
        return Array.AsReadOnly(PrepDiscardCards(f, payer, d.SelectedCardIds).Select(raw =>
        {
            var parameters = new Dictionary<string, string>(raw.Parameters);
            foreach (var pair in PrepDiscardParameters(f, "card"))
                parameters[pair.Key] = pair.Value;
            return raw with
            {
                Parameters = parameters
            };
        }).ToArray());
    }

    internal SkillProgramStepOutcome PublishPrepDiscard(ProgramSkillFrame f)
    {
        var choices = PrepDiscardChoices(f);
        if (choices.Count == 0)
            return FinishPrepDiscard(f, false);
        var skill = _contentRegistryOperations._contentRegistry.GetSkill(f.SkillId);
        var d = f.PrepDiscard!;
        _corePendingDecisionPolicyPipelineOperations._pendingDecision = new(DecisionKind.ProgramTrigger, f.OwnerSeat, "请选择镇军的真实目标、弃牌或后续代价。", choices.SelectMany(c => c.Cards).Distinct().ToArray(), choices.SelectMany(c => c.Targets).Distinct().ToArray(), f.OwnerSeat)
        {
            PromptId = _coreNativePromptBoundaryOperations.CreatePromptId(),
            IsPrivate = true,
            TargetSeat = d.TargetSeat ?? f.OwnerSeat,
            SkillPrompt = new(f.SkillId, skill.Name, skill.Name + " · 实际弃牌", skill.Description),
            Choices = choices
        };
        _coreMatchOutcomeStatusWinnerAccess._status = _coreMatchParticipantsPlayersAccess._players[f.OwnerSeat].IsHuman ? EngineStatus.AwaitingHumanResponse : EngineStatus.Running;
        return SkillProgramStepOutcome.AwaitChoice;
    }

    internal void ResolvePrepDiscardChoice(ProgramSkillFrame f, PromptChoice choice)
    {
        if (!_corePrepDiscardReceiptsOperations.Value.ValidPrepDiscard(f) || choice.Parameters.GetValueOrDefault("frame-id") != f.Id.ToString(CultureInfo.InvariantCulture))
            throw new InvalidOperationException("The preparation discard choice lost its owning frame.");
        var d = f.PrepDiscard!;
        var step = choice.Parameters.GetValueOrDefault("prep-discard-step");
        if (!PrepDiscardCanContinue(f) || d.TargetSeat is { } gone && !_coreMatchParticipantsPlayersAccess._players[gone].IsAlive)
        {
            _coreNativePromptBoundaryOperations.ClearPendingDecision();
            FinishPrepDiscard(f, false);
            _coreRuntimeOperations.AdvanceRuntimeProgram(f.Id);
            return;
        }

        if (step == "target" && d.Stage == PrepDiscardStage.ChoosingTarget)
        {
            if (choice.Targets is not [var target] || !_coreMatchParticipantsPlayersAccess._players[target].IsAlive || IsImmediatePrepDiscard(f) && !_coreMatchParticipantsPlayersAccess._players[target].HasHpValue || PrepDiscardCards(f, target).Count == 0)
                throw new InvalidOperationException("The original discard target is unavailable.");
            var hand = _corePhysicalOwnedCardQueriesOperations.GetHand(_coreMatchParticipantsPlayersAccess._players[target]).Count;
            var hp = _coreMatchParticipantsPlayersAccess._players[target].Hp;
            var requested = Math.Max(1, hand - hp);
            var required = Math.Min(requested, PrepDiscardCards(f, target).Count);
            _coreNativePromptBoundaryOperations.ClearPendingDecision();
            _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { PrepDiscard = d with { TargetSeat = target, FrozenHandCount = hand, FrozenHp = hp, RequestedCount = requested, RequiredCount = required, Stage = PrepDiscardStage.SelectingTargetCards } });
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new PrepDiscardTargetFrozenEvent(f.Id, d.Source, d.GameplayHash, d.ActualTurnNumber, d.ActualTurnOwnerSeat, d.PrepWindowId, target, hand, hp, requested, required));
            PublishPrepDiscard(f);
            return;
        }

        if (d.Stage == PrepDiscardStage.ChoosingBenefit && (step == "pay" || step == (IsImmediatePrepDiscard(f) ? "draw" : "ending")))
        {
            var n = d.TargetPayment!.NonEquipmentCount;
            var ownerCost = PrepDiscardOwnerCost(f, d.TargetPayment);
            if (!HasPrepDiscardReward(f, d.TargetPayment) || step == "pay" && PrepDiscardCards(f, f.OwnerSeat).Count < ownerCost)
                throw new InvalidOperationException("The owner cannot pay the frozen true cost.");
            _coreNativePromptBoundaryOperations.ClearPendingDecision();
            _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { PrepDiscard = d with { Deferred = step == "draw" ? null : step == "ending" } });
            if (IsImmediatePrepDiscard(f))
                _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new PrepDiscardImmediateBenefitChosenEvent(f.Id, step == "draw", d.TargetSeat!.Value, step == "pay" ? ownerCost : n));
            else
                _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new PrepDiscardBenefitChosenEvent(f.Id, step == "ending", d.TargetSeat!.Value, n));
            if (step == "draw")
            {
                if (n == 0)
                {
                    FinishPrepDiscard(f, true);
                    _coreRuntimeOperations.AdvanceRuntimeProgram(f.Id);
                    return;
                }

                _corePrepDiscardImmediateDrawOperations.Value.IssuePrepDiscardImmediateDraw(f);
                return;
            }

            if (step == "ending")
            {
                _corePrepDiscardEndingPromisesOperations.IssuePrepDiscardEnding(f, _coreProgramLifecycleOperations.GetProgramTrigger(f).Effects[0].StateId!);
                FinishPrepDiscard(f, true);
                _coreRuntimeOperations.AdvanceRuntimeProgram(f.Id);
                return;
            }

            if (ownerCost == 0)
            {
                FinishPrepDiscard(f, true);
                _coreRuntimeOperations.AdvanceRuntimeProgram(f.Id);
                return;
            }

            _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { PrepDiscard = f.PrepDiscard!with { Stage = PrepDiscardStage.SelectingOwnerCards, RequiredCount = ownerCost, SelectedCardIds = [], SelectedFrom = [] } });
            PublishPrepDiscard(f);
            return;
        }

        if (d.Stage is not (PrepDiscardStage.SelectingTargetCards or PrepDiscardStage.SelectingOwnerCards))
            throw new InvalidOperationException("The preparation discard is not selecting actual cost cards.");
        var payer = d.Stage == PrepDiscardStage.SelectingOwnerCards ? f.OwnerSeat : d.TargetSeat!.Value;
        if (step == "card")
        {
            if (!Enum.TryParse<CardZoneKind>(choice.Parameters.GetValueOrDefault("source-zone"), out var zone) || zone is not (CardZoneKind.Hand or CardZoneKind.Equipment) || !int.TryParse(choice.Parameters.GetValueOrDefault("slot-index"), out var slot))
                throw new InvalidOperationException("Invalid opaque discard slot.");
            var cards = _cardZonesOperations._cardZones.CardsAt(new(zone, payer));
            if (slot < 0 || slot >= cards.Count || !PrepDiscardCards(f, payer, d.SelectedCardIds).Any(raw => raw.Id == choice.Id) || d.SelectedCardIds.Count >= d.RequiredCount)
                throw new InvalidOperationException("The selected actual discard entity is unavailable.");
            var id = cards[slot].Id;
            _coreNativePromptBoundaryOperations.ClearPendingDecision();
            _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { PrepDiscard = d with { SelectedCardIds = d.SelectedCardIds.Append(id).ToArray(), SelectedFrom = d.SelectedFrom.Append(new CardLocation(zone, payer)).ToArray() } });
            PublishPrepDiscard(f);
            return;
        }

        if (step != "finish" || d.SelectedCardIds.Count != d.RequiredCount || d.RequiredCount <= 0 || d.SelectedCardIds.Where((id, index) => _cardZonesOperations._cardZones.GetLocation(id) != d.SelectedFrom[index]).Any())
            throw new InvalidOperationException("The preparation discard has not selected its exact frozen real count.");
        _coreNativePromptBoundaryOperations.ClearPendingDecision();
        PayPrepDiscard(f, payer, d.Stage == PrepDiscardStage.SelectingOwnerCards);
    }

    internal void PayPrepDiscard(ProgramSkillFrame f, int payer, bool ownerCost)
    {
        var d = f.PrepDiscard!;
        var payment = new PrepDiscardPayment(payer, d.SelectedCardIds, d.SelectedFrom, PrepDiscardSequence, PrepDiscardSequence, 0, 0);
        _coreRuntimeOperations.ReplaceRuntimeTop(f with { PrepDiscard = d with { Stage = ownerCost ? PrepDiscardStage.OwnerChildren : PrepDiscardStage.TargetChildren, SelectedCardIds = [], SelectedFrom = [], TargetPayment = ownerCost ? d.TargetPayment : payment, OwnerPayment = ownerCost ? payment : d.OwnerPayment }, PendingMovementContinuation = new(payer, 0, null), ReexecuteParticipantInstruction = true });
        var reason = new CardMoveReason(ownerCost ? PrepDiscardOwnerReason : PrepDiscardTargetReason);
        _coreNativeLogicalDiscardsOperations.MoveProgramLogicalDiscard(f, payer, payment.CardIds, reason, (_, records) =>
        {
            var paidRecords = payment.CardIds.Select((id, index) => records.SingleOrDefault(move => move.CardId == id &&
                IsPrepDiscardPaymentMovement(f, move, payment.From[index], reason))).OfType<CardMovementRecord>().ToArray();
            var paid = payment with
            {
                SequenceAfter = PrepDiscardSequence,
                ActualCount = paidRecords.Length,
                NonEquipmentCount = paidRecords.Count(m => !_coreEquipmentContentOperations.EquipmentRules.IsEquipment(m.CardKind))
            };
            // Movement can queue SilverLion replacement onto this exact owner.
            // Merge into its fresh frame; never overwrite those queued fields.
            var current = _coreProgramLifecycleOperations.GetActiveProgramFrame(f.Id);
            _coreRuntimeOperations.ReplaceRuntimeTop(current with { PrepDiscard = current.PrepDiscard!with { TargetPayment = ownerCost ? current.PrepDiscard.TargetPayment : paid, OwnerPayment = ownerCost ? paid : current.PrepDiscard.OwnerPayment } });
        });
        // The atomic producer's callback precedes native equipment hooks. Freeze
        // the final interval only after SilverLion queues and WoodenOx cleanup;
        // merge the fresh owner instead of losing queued replacement recovery.
        var finished = _coreProgramLifecycleOperations.GetActiveProgramFrame(f.Id);
        var finalPayment = (ownerCost ? finished.PrepDiscard!.OwnerPayment! : finished.PrepDiscard!.TargetPayment!)with
        {
            SequenceAfter = PrepDiscardSequence
        };
        _coreRuntimeOperations.ReplaceRuntimeTop(finished with { PrepDiscard = finished.PrepDiscard!with { TargetPayment = ownerCost ? finished.PrepDiscard.TargetPayment : finalPayment, OwnerPayment = ownerCost ? finalPayment : finished.PrepDiscard.OwnerPayment } });
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new PrepDiscardPaidEvent(f.Id, d.Source, d.GameplayHash, d.ActualTurnNumber, d.ActualTurnOwnerSeat, payer, ownerCost, finalPayment.SequenceBefore, finalPayment.SequenceAfter, finalPayment.ActualCount, finalPayment.NonEquipmentCount));
        if (!_coreRecoveryReplacementOperations.TryBeginQueuedRecoveryReplacement(f.Id, PostEventContinuation.AwaitedProgramMovement) && !_coreHpChangeProgramsOperations.TryBeginHpChangedProgramWindow(f.Id, PostEventContinuation.AwaitedProgramMovement) && !_coreCardMovementProgramsOperations.TryBeginCardsMovedProgramWindow(f.Id))
            _coreRuntimeOperations.ReturnRuntimeProgramMovement(f.Id);
    }

    [ProgramContinuation(ProgramContinuationKind.MovementTail, 40)]
    internal bool TryReturnPrepDiscardMovement(ProgramSkillFrame f)
    {
        if (f.PrepDiscard is not { Stage: PrepDiscardStage.TargetChildren or PrepDiscardStage.OwnerChildren or PrepDiscardStage.ImmediateDrawChildren } && f.PrepDiscardEndingDraw is null)
            return false;
        _coreRuntimeOperations.ReplaceRuntimeTop(f with { PendingMovementContinuation = null });
        _coreRuntimeOperations.AdvanceRuntimeProgram(f.Id);
        return true;
    }

    [ProgramAiChoice(SkillProgramEffectOp.ResolvePrepDiscardOrEnding, SkillProgramEffectOp.ResolvePrepDiscardOrImmediateDraw)]
    internal PromptChoice SelectAiPrepDiscard(PendingDecision decision, ProgramSkillFrame f)
    {
        var d = f.PrepDiscard!;
        var snapshot = _corePlayerViewProjectionOperations.CreateSnapshot(decision.PlayerSeat);
        if (d.Stage == PrepDiscardStage.ChoosingTarget)
            return decision.Choices.OrderByDescending(c => _coreAiBrainsAiBrainsAccess._aiBrains[f.OwnerSeat].ScoreProgramTarget(snapshot, c.Targets.Single(), new(0, 0, 0, 0, 0, 1, false, false)) * Math.Min(PrepDiscardCards(f, c.Targets.Single()).Count, Math.Max(1, snapshot.Players[c.Targets.Single()].HandCount - snapshot.Players[c.Targets.Single()].Hp))).ThenBy(c => c.Targets.Single()).First();
        if (d.Stage == PrepDiscardStage.ChoosingBenefit)
        {
            var pay = decision.Choices.FirstOrDefault(c => c.Parameters.GetValueOrDefault("prep-discard-step") == "pay");
            var benefit = _coreAiBrainsAiBrainsAccess._aiBrains[f.OwnerSeat].ScoreProgramTarget(snapshot, d.TargetSeat!.Value, new(0, 0, 0, 1, 0, 0, false, false));
            return pay is not null && d.TargetPayment!.NonEquipmentCount > 0 && benefit < 0 ? pay : decision.Choices.Single(c => c.Parameters.GetValueOrDefault("prep-discard-step") == (IsImmediatePrepDiscard(f) ? "draw" : "ending"));
        }

        // Only own exposed identities are scored. Opponent opaque hand slots
        // receive a fixed public prior, without hidden lookup or RNG use.
        return decision.Choices.OrderBy(c => c.Cards.Count == 1 ? CoreNativeAiDecisionsRuntime.GetKeepValue(_coreCardAttackStateOperations.GetAttackCard(c.Cards[0]), _coreMatchParticipantsPlayersAccess._players[f.OwnerSeat]) : 5d).ThenBy(c => c.Id.Value, StringComparer.Ordinal).First();
    }

    SkillProgramStepOutcome IPrepDiscardEndingProgramHost.ResolvePrepDiscardOrEnding(ProgramSkillFrame f, string binding) => ResolvePrepDiscardOrEnding(f, binding);
    SkillProgramStepOutcome IPrepDiscardEndingProgramHost.ResolvePrepDiscardOrImmediateDraw(ProgramSkillFrame f) => ResolvePrepDiscardOrEnding(f, "");
    SkillProgramStepOutcome IPrepDiscardEndingProgramHost.DrawPrepDiscardEnding(ProgramSkillFrame f) => _corePrepDiscardEndingPromisesOperations.DrawPrepDiscardEnding(f);
}
