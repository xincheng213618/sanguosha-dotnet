#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreGameEngineFinalizedCardTargetsRuntime
{
    internal bool HasFinalizedTargetProgram(CardKind kind)
    {
        if (_contentRegistryOperations._contentRegistry.ProgramDependencies.RequiresFact(ProgramTrackedFact.ActualCardUseHistory))
            return true;
        if (_coreProgramTargetWindowProtocolsOperations.TargetWindowProtocols.HasCardWindow(ProgramTargetWindowStage.FinalizedBeforeActivity, new(kind)))
            return true;
        if (_modeRulesOperations._modeRules.RuntimeRequirements.TracksFinalizedCardTargets)
            return true;
        if (_coreActivityOrdinaryTricksOperations.HasActivityOrdinaryTrickProjection && (kind is CardKind.AllianceFeast or CardKind.SowBeans or CardKind.TransplantWood or CardKind.ReturnSoul || CoreGameEngineWenheCardsRuntime.IsWenheCard(kind) || CoreGameEngineDragonBoatCardsRuntime.IsDragonBoatTrick(kind) || CoreGameEngineGuanduCardsRuntime.IsGuanduTrick(kind)) && _coreMatchParticipantsPlayersAccess._players.Where(player => player.IsAlive).Any(player => _coreNationalSkillsOperations.GetSkillBindingShard(player).GetInstanceTriggers(SkillProgramTriggerWindow.CardUseTargetsFinalized).Any(binding => binding.Trigger.CardKinds.Contains(kind))))
            return true;
        var category = CardCatalog.Get(kind).CategoryName switch
        {
            "基本牌" => SkillProgramCardCategory.Basic,
            "装备牌" => SkillProgramCardCategory.Equipment,
            _ => SkillProgramCardCategory.Trick
        };
        // Response exchanges and paired responses need the original trick's
        // accepted Use identity even without a target-changing subscriber.
        return _coreProgramTargetWindowProtocolsOperations.TargetWindowProtocols.HasCardWindow(ProgramTargetWindowStage.FinalizedAfterCategory, new(kind, category)) || _contentRegistryOperations._contentRegistry.ProgramDependencies.HasFinalizedCardTrigger(kind, category) || (_coreProgramTargetWindowProtocolsOperations.TargetWindowProtocols.HasCardWindow(ProgramTargetWindowStage.FinalizedInstantTrickRequirement, new(kind, category)) && CoreNativeCardClassificationsRuntime.IsOrdinaryTrick(kind) && _contentRegistryOperations._contentRegistry.ProgramDependencies.HasFinalizedCardTrigger(kind, SkillProgramCardCategory.InstantTrick));
    }

    internal IReadOnlyList<int> GetImplicitSelfCardUseTargets(CardKind kind, int sourceSeat, IReadOnlyList<int> targets) => (_contentRegistryOperations._contentRegistry.ProgramDependencies.RequiresFact(ProgramTrackedFact.ActualCardUseHistory) || _coreProgramTargetWindowProtocolsOperations.TargetWindowProtocols.HasCardWindow(ProgramTargetWindowStage.ImplicitSelfDrawTwo, new(kind))) && kind == CardKind.DrawTwo && targets.Count == 0 ? [sourceSeat] : targets.Count == 0 && (HasFinalizedTargetProgram(kind) && (kind == CardKind.Alcohol || CardCatalog.Get(kind).CategoryName == "装备牌") || _coreProgramCardUseNullificationOperations.Value.HasBeforeTargetCardProgram(kind) && kind is CardKind.Alcohol or CardKind.DrawTwo) ? [sourceSeat] : targets;

    internal CardActionContext ApplyFinalizedUseAdjustments(CardActionContext action, bool allowAdditions)
    {
        if (_resolutionStackOperations._resolutionStack.LastOrDefault() is not CardUseFrame use ||
            action.Type != CardActionType.Use || use.Action != action || use.TargetIndex != 0 ||
            use.CardKind != action.EffectiveKind || !use.TargetSeats.SequenceEqual(action.TargetSeats))
            return action;

        var protocols = _coreProgramTargetWindowProtocolsOperations.TargetWindowProtocols;
        var added = allowAdditions ? protocols.FinalizedUseAdditions(use).Distinct().ToArray() : [];
        if (added.Length == 0)
            return protocols.ResolveSoleTarget(use);
        if (added.Any(seat => (uint)seat >= (uint)_coreMatchParticipantsPlayersAccess._players.Count ||
                !_coreMatchParticipantsPlayersAccess._players[seat].IsAlive || use.TargetSeats.Contains(seat)))
            throw new InvalidOperationException("A finalized use addition must designate a new living target.");

        var targets = Array.AsReadOnly(use.TargetSeats.Concat(added).ToArray());
        var updated = _coreDesignatedExtraTargetsOperations.CloneDesignatedExtraTargetAction(action, targets);
        _coreProgramCardUseRolesOperations.UpdateProgramRoleCardUse(use with
        {
            TargetSeats = targets,
            Action = updated,
            TargetsAdjusted = true,
            Enhancements = use.Enhancements | CurrentCardEnhancement.ExtraTarget
        }, updated);
        return updated;
    }

    internal bool TryBeginEquipmentTargetPrograms(CharacterState source, Card equipment, long frameId)
    {
        if (_characterWeiYanHappyGodOperations.TryHappyWeiYanEquipmentCommitted(frameId, equipment) || _characterChengYuMouOperations.TryMouCyEquipmentCommitted(frameId, equipment) || _characterHuangZhongAnniversaryGodOperations.TryAnniversaryHzEquipmentCommitted(frameId, equipment) || _characterCaoZhenBoundaryMobileOperations.Value.TryBoundarySidiEquipmentCommitted(frameId, equipment))
            return true;
        // Material claims and active suit deposits can require the original Processing entry.
        if ((_deposits.HasLivePlayDeposit(source.Seat) ||
             _resolutionStackOperations._resolutionStack.LastOrDefault() is CardUseFrame equipmentUse && equipmentUse.Id == frameId &&
             _coreProgramTargetWindowProtocolsOperations.TargetWindowProtocols.RequiresCommitBeforePlacement(equipmentUse)) &&
            _coreCardUseLifecycleOperations.TryBeginCommittedCardUse(
                frameId, ProgramCardContinuation.CommittedSimpleCard,
                simple: new(equipment.Id, SimpleCardUseEffect.EquipmentPlacement)))
            return true;
        if (!HasFinalizedTargetProgram(equipment.Kind))
            return false;
        // Ordinary equipment commitment observes its installed slot after target hooks finish.
        if (!TryBeginFinalizedSimpleCardPrograms(frameId, new(equipment.Id, SimpleCardUseEffect.EquipmentPlacement)))
            _coreNativeEquipmentUseOperations.CompleteEquipmentUse(source, equipment, frameId);
        return true;
    }

    internal bool TryBeginFinalizedSimpleCardPrograms(long frameId, ProgramSimpleCardContinuation continuation)
    {
        var use = _resolutionStackOperations._resolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == frameId);
        if (continuation.Effect == SimpleCardUseEffect.Equipment || !HasFinalizedTargetProgram(use.CardKind) || !_coreCardUseLifecycleOperations.TryMarkFinalizedSimpleProgramsStarted(frameId))
            return false;
        var action = use.Action ?? throw new InvalidOperationException("A finalized card use lost its action.");
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new CardActionAcceptedEvent(action));
        return _coreCardActionsOperations.TryBeginProgramCardWindow(null, action, SkillProgramTriggerWindow.CardUseTargetsFinalized, action.TargetSeats, ProgramCardContinuation.FinalizedSimpleCard, simpleContinuation: continuation);
    }
}
