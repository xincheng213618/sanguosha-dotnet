#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreGameEngineProgramTurnPhaseRuntime
{
    internal SkillProgramStepOutcome SkipProgramTurnPhases(ProgramSkillFrame frame, IReadOnlyList<SkillProgramTurnPhase> phases)
    {
        var active = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
        if (active.TriggerId is null || active.WindowContext is not { } context || context.OwnerSeat != _coreActualTurnProgressCurrentSeatTurnProgressionAccess._currentSeat || active.OwnerSeat != _coreActualTurnProgressCurrentSeatTurnProgressionAccess._currentSeat || _resolutionStackOperations._resolutionStack.Count < 2 || _resolutionStackOperations._resolutionStack[^2] is not ProgramLifecycleTriggerWindowFrame parent || parent.Id != context.ParentFrameId || parent.Window != context.Window || phases.Count == 0 || phases.Distinct().Count() != phases.Count)
            throw new InvalidOperationException("Phase substitution requires the current lifecycle program.");
        var first = context.Window == SkillProgramTriggerWindow.TurnStartBeforeNormalFlow && phases.All(phase => phase is SkillProgramTurnPhase.Judgment or SkillProgramTurnPhase.Draw or SkillProgramTurnPhase.Play);
        var second = context.Window == SkillProgramTriggerWindow.AfterNormalDraw && phases.Count == 1 && phases[0] == SkillProgramTurnPhase.Play;
        var third = context.Window == SkillProgramTriggerWindow.DiscardPhaseStarting && phases.Count == 1 && phases[0] == SkillProgramTurnPhase.Discard;
        var actualJudgment = context.Window == SkillProgramTriggerWindow.JudgmentPhaseStarting && phases.SequenceEqual([SkillProgramTurnPhase.Judgment]);
        var actualDraw = context.Window == SkillProgramTriggerWindow.DrawPhaseStarting && phases.SequenceEqual([SkillProgramTurnPhase.Draw]);
        if (!first && !second && !third && !actualJudgment && !actualDraw)
            throw new InvalidOperationException("The configured phase substitution does not match its boundary.");
        _coreShanheS5ShensuOperations.RecordShanheS5PhaseSkipCost(active, phases, parent);
        if (actualDraw && parent.ResumeDrawPhaseObligationFrameId is not null)
        {
            _coreAlternativePhaseCostProgramsOperations.Value.RecordAlternativePhaseSkip(active, phases);
            return SkillProgramStepOutcome.Continue;
        }

        foreach (var phase in phases)
            _coreDelayedTurnEffectsPendingTurnDelayedEffectsAccess._pendingTurnDelayedEffects |= phase switch
            {
                SkillProgramTurnPhase.Judgment => GameEngine.DelayedTurnEffects.SkipJudgmentPhase,
                SkillProgramTurnPhase.Draw => GameEngine.DelayedTurnEffects.SkipDrawPhase,
                SkillProgramTurnPhase.Play => GameEngine.DelayedTurnEffects.SkipPlayPhase,
                SkillProgramTurnPhase.Discard => GameEngine.DelayedTurnEffects.SkipDiscardPhase,
                _ => throw new InvalidOperationException("Unknown turn phase.")};
        _coreAlternativePhaseCostProgramsOperations.Value.RecordAlternativePhaseSkip(active, phases);
        return SkillProgramStepOutcome.Continue;
    }

    internal SkillProgramStepOutcome BeginProgramVirtualCardUse(ProgramSkillFrame frame, int targetSeat, CardKind cardKind, bool ignoreDistance) =>
        BeginProgramVirtualCardUse(frame, [targetSeat], cardKind, ignoreDistance, useFullNativeProtocol: false);

    internal SkillProgramStepOutcome BeginProgramVirtualSlash(ProgramSkillFrame frame, IReadOnlyList<int> targetSeats) =>
        BeginProgramVirtualCardUse(frame, targetSeats, CardKind.Slash, ignoreDistance: false, useFullNativeProtocol: true);

    internal IReadOnlyList<int> ProgramVirtualSlashTargets(CardConversionSource provenance, bool countsTowardLimit = false)
    {
        if (!_coreTableSeatQueriesOperations.IsValidPlayerSeat(provenance.OwnerSeat) ||
            _coreMatchParticipantsPlayersAccess._players[provenance.OwnerSeat] is not { IsAlive: true } source)
            return [];
        return _coreNativeTargetLegalityOperations.GetVirtualSlashTargetSeats(source, _coreMatchParticipantsPlayersAccess._players,
            physicalSuit: Suit.None, physicalCardIds: [], conversionSource: provenance, countsTowardLimit: countsTowardLimit);
    }

    private SkillProgramStepOutcome BeginProgramVirtualCardUse(ProgramSkillFrame frame, IReadOnlyList<int> targetSeats,
        CardKind cardKind, bool ignoreDistance, bool useFullNativeProtocol)
    {
        var active = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
        var instruction = ProgramInstructionResolver.Default.Resolve(active, _contentRegistryOperations._contentRegistry.GetSkill(active.SkillId).Program!).GetPausedInstruction(active.InstructionIndex).Effect;
        var countedPlay = active.TriggerId is null && useFullNativeProtocol && active.CommittedUseSlash is null &&
            targetSeats.Count == 1 && ProgramOperationCatalog.Default.Resolve(instruction.Op) is ICountedPlayVirtualSlash issuer &&
            issuer.CanIssueSlash(active);
        if (active.TriggerId is null && !countedPlay && instruction.Op is not (SkillProgramEffectOp.OfferUnlimitedVirtualSlash or SkillProgramEffectOp.UseVirtualCard) ||
            targetSeats.Count == 0 || !useFullNativeProtocol && targetSeats.Count != 1 ||
            !active.SelectedTargetSeats.SequenceEqual(targetSeats) || targetSeats.Distinct().Count() != targetSeats.Count ||
            targetSeats.Any(seat => !_coreTableSeatQueriesOperations.IsValidPlayerSeat(seat)) || cardKind != CardKind.Slash ||
            _coreActiveNativeAttackQueriesOperations.ActiveCardAttack is not null || _coreNativeCardContinuationCursorsOperations.ActiveDuel is not null)
            throw new InvalidOperationException(useFullNativeProtocol ? "A virtual Slash must keep the current ordered selected targets." :
                "Virtual card use requires one current selected Slash target.");
        var source = _coreMatchParticipantsPlayersAccess._players[active.OwnerSeat];
        var targetSeat = targetSeats[0];
        var target = _coreMatchParticipantsPlayersAccess._players[targetSeat];
        CardConversionSource Provenance() => new(active.SkillId, CoreGameEngineProgramLifecycleRuntime.GetProgramBindingId(active), active.OwnerSeat, active.SkillInstanceId);
        var activeUse = countedPlay || active.TriggerId is null && instruction.Op == SkillProgramEffectOp.UseVirtualCard;
        var counted = countedPlay || active.CommittedUseSlash?.CountsTowardLimit == true;
        var phaseControlParticipant = _corePhaseStartControlPoliciesOperations.HasPhaseStartCardUseParticipant(source.Seat);
        if ((phaseControlParticipant || activeUse || _coreShanheS5ShensuOperations.IsShanheS5ShensuFrame(active) || _coreShanheXingtianOperations.HasShanheXingtianSeal(source.Seat)) && (_coreCardUseModulesOperations.IsCardUseForbidden(source.Seat, cardKind, CardActionType.Use) || _coreCardUseModulesOperations.HasTurnCardTargetRestriction(source.Seat, SkillProgramCardTargetRestriction.SelfOnly)))
            return SkillProgramStepOutcome.Continue;
        if (active.WindowContext is { Window: SkillProgramTriggerWindow.RoundStarting } round && (!instruction.UseCardActionWindows || round.Facts?.RoundTurnSeatCount != 1 || _coreActualRoundProgressRoundTurnSeatsAccess._roundTurnSeats.Count != 1 || _coreActualTurnProgressCurrentSeatTurnProgressionAccess._turnProgression.Kind == ActualTurnKind.Extra || _resolutionStackOperations._resolutionStack.Count < 2 || _resolutionStackOperations._resolutionStack[^2] is not ProgramLifecycleTriggerWindowFrame parent || parent.Id != round.ParentFrameId || parent.Window != SkillProgramTriggerWindow.RoundStarting || parent.Continuation != ProgramLifecycleContinuation.RoundProgramsTurnStart))
            throw new InvalidOperationException("A round-first virtual Slash lost its actual normal-turn boundary and native continuation.");
        if (active.WindowContext?.Window == SkillProgramTriggerWindow.RoundStarting && (_coreCardUseModulesOperations.IsCardUseForbidden(source.Seat, CardKind.Slash, CardActionType.Use) || _coreCardUseModulesOperations.HasTurnCardTargetRestriction(source.Seat, SkillProgramCardTargetRestriction.SelfOnly)))
            return SkillProgramStepOutcome.Continue;
        if (useFullNativeProtocol)
        {
            var legalTargets = ProgramVirtualSlashTargets(Provenance(), counted);
            if (!targetSeats.All(legalTargets.Contains))
                return SkillProgramStepOutcome.Continue;
        }
        else if (!source.IsAlive || !target.IsAlive || source.Seat == target.Seat || _coreShanheS5ShensuOperations.IsShanheS5ShensuFrame(active) && !_coreNativeTargetLegalityOperations.CanUseVirtualSlashTarget(source, target, physicalSuit: Suit.None, physicalCardIds: [], ignoreDistance: ignoreDistance, countsTowardLimit: false) || _coreDirectedTurnCardPoliciesOperations.IsDirectedCardTargetProhibited(source.Seat, targetSeat, cardKind) || _coreNativeDamagePoliciesOperations.IsSlashProhibited(target) || !ignoreDistance && !(_characterCaiWenJiLeOperations.HasBeifenPreUsePrivilege(source) || _characterHuangGaiMouMobileOperations.HasMouZhaJiangPreUsePrivilege(source)) && !_attackRanges.IsWithinAttackRange(source.Seat, targetSeat))
            return SkillProgramStepOutcome.Continue;
        var declaredTargets = Array.AsReadOnly(targetSeats.ToArray());
        var resolutionId = ++_coreResolutionIdentityBoundaryOperations._resolutionSequence;
        var nativeWindows = useFullNativeProtocol || instruction.UseCardActionWindows || _coreCurrentSlashFireOffersOperations.HasCommittedSlashFireCapability(source) || _characterLuBuHappyGodOperations.HasHappyLuBuWuqianCapability(source) || _characterLeJiuAnniversaryOperations.Value.HasAnniversaryLeJiuUseObserver(source);
        var captureAction = nativeWindows || _characterHuangYueyingOlMouOperations.HasMouHuangYueyingBingcaiCapability || _characterZhouQunOlOperations.Value.HasZhouQunCapability || _characterKongShuOlOperations.HasKongShuCapability || _characterMaChengOlOperations.HasMaChengCapability || _characterCuiYanOlOperations.HasCuiYanCapability || _characterLiYiOlOperations.HasLiYiCapability || _characterCaiWenJiLeOperations.HasLeCaiWenJiBeifenCapability || _characterLiuYanOlOperations.HasLiuYanCapability || _coreNativeLogicalDiscardsOperations.TracksNativeLogicalDiscards || _characterLiuZanMobileOperations.TracksAlternateActualUseColor || _coreSoleTargetProtectionOperations.Value.HasSoleTargetProtectionParticipant || phaseControlParticipant || _characterSunHaoOlOperations.Value.HasSunHaoCanshiCapability ||
            _programPipelineHooksOperations._programPipelineHooks.RequiresVirtualSlashAction(source.Seat);
        var action = captureAction
            ? _coreProgramFactionActionRewardOperations.CaptureFactionAction(new CardActionContext(++_coreGameEngineCardActionsCardActionSequenceAccess._cardActionSequence, _resolutionStackOperations._resolutionStack.OfType<CardUseFrame>().LastOrDefault()?.Action?.ActionId, CardActionType.Use, source.Seat, source.Seat, null, null, null, cardKind, declaredTargets, [], [Provenance()], effectiveSuit: Suit.None, effectiveRank: 0)) : null;
        var follow = active.CommittedUseSlash;
        if (follow is not null)
        {
            if (!useFullNativeProtocol || follow.Direction is not (1 or -1) || follow.UseId != 0 ||
                action is null || action.ParentActionId != follow.ParentActionId || follow.ActorSeat != source.Seat ||
                targetSeats.Count != 1 || targetSeat != follow.TargetSeat)
                throw new InvalidOperationException("A following Slash lost its issuing use or direction.");
            _coreRuntimeOperations.ReplaceRuntimeTop(active with
            {
                CommittedUseSlash = follow with { UseId = resolutionId, ActionId = action.ActionId }
            });
        }
        const int legacyBaseDamage = 1;
        _coreRuntimeOperations.PushRuntimeFrame(new CardUseFrame(resolutionId, source.Seat, 0, cardKind, declaredTargets, PhysicalCardIds: [])
        {
            NativeRepresentation = new(0, cardKind, Suit.None, 0),
            Action = action,
            // Legacy uses skip BeginSlashTargetResolution on their first target.
            // Freeze the original amount before a target window can add another seat.
            ProgramAdjustedSlashBaseDamage = action is null ? legacyBaseDamage : null,
            UsesStandardZeroEntityAttackCompletion = useFullNativeProtocol,
            UnlimitedUse = useFullNativeProtocol && !counted,
            ProgramResultSink = instruction.ResultBind is { } bind
                ? new(active.Id, active.InstructionIndex, bind, source.Seat, source.Seat, declaredTargets) : null
        });
        if (counted)
            _coreCardUseDebitsOperations.RecordSlashUseDebit(resolutionId, source.Seat);
        if (action is not null)
            _corePhaseNamePredictionOperations.ObservePhaseNamePredictionUse(action);
        else
            _corePhaseNamePredictionOperations.RecordPredictionNativeCardUse(resolutionId, source.Seat, cardKind);
        if ((useFullNativeProtocol || instruction.Op == SkillProgramEffectOp.OfferUnlimitedVirtualSlash || instruction.TargetRestriction == SkillProgramCardTargetRestriction.NormalSlashTarget || _coreCurrentSlashFireOffersOperations.HasCommittedSlashFireCapability(source) || phaseControlParticipant || activeUse || _coreShanheS5ShensuOperations.IsShanheS5ShensuFrame(active)) && action is not null)
        {
            _characterLuMengMouOperations.RecordYingboCardUse(resolutionId, source.Seat, cardKind);
            _coreAlternativeViewAsCostsOperations.RecordProgramUsedBasicCard(source.Seat, cardKind);
            _coreNativeOwnedCardQueriesOperations.MarkSlashUsedOrPlayedDuringCurrentPlayPhase(source.Seat, cardKind);
            _coreActualPlayPhaseCardUsesOperations.RecordActualPlayPhaseUse(action);
        }

        if (action is not null && _corePlayCardHistoryOperations.TracksPlayCardHistory)
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new CardUseAppearanceCapturedEvent(action));
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new CardUseDeclaredEvent(resolutionId, 0, cardKind, source.Seat));
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new TargetsConfirmedEvent(resolutionId, declaredTargets));
        var attack = _kernelCoreMainOperations.CreateCardAttackHandle(resolutionId, source.Seat, targetSeat, card: null, damageAmount: nativeWindows ? 1 + source.AlcoholDamageBonus + _coreShanheS5ShensuOperations.ShanheS5ShensuBaseDamageBonus(active) : legacyBaseDamage, playedCardKind: cardKind, ignoresArmor: nativeWindows && _coreDirectedCardPolicyQueriesOperations.HasCardArmorBypass(source, target, cardKind), conversionSource: action?.ConversionChain.Single(), programSkillCardUseFrameId: frame.Id);
        if (nativeWindows && action is not null)
        {
            _coreAlcoholSlashSuppressionsOperations.Value.CaptureProgramAlcoholConsumption(resolutionId, source);
            source.HasAlcoholEffect = false;
        }

        _coreActiveNativeAttackQueriesOperations.ActiveCardAttack = attack;
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new CardUsedEvent(0, cardKind, source.Seat, targetSeat));
        if (action is not null)
        {
            _coreCardUseLifecycleOperations.TryMarkProgramUseCommitted(resolutionId);
            if (!_coreCardActionsOperations.TryBeginProgramCardWindow(attack, action, SkillProgramTriggerWindow.CardUseCommitted, action.TargetSeats, ProgramCardContinuation.CommittedSlash))
                _coreNativeSlashUseOperations.BeginSlashTargetResolution(attack);
        }
        else if (!_coreFirstSlashDuelLegacyWindowsOperations.TryBeginFirstSlashDuelLegacyWindow(attack))
            _coreNativeSlashUseOperations.BeginLegacySlashTargetResolution(attack);
        return SkillProgramStepOutcome.AwaitChild;
    }
}
