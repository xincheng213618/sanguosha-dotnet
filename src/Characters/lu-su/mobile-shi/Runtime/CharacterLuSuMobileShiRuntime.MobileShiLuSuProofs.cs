#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterLuSuMobileShiRuntime
{
    internal bool ValidShiLs(ProgramSkillFrame f) =>
        f.ShiLuSu is { } r && f.InstructionIndex == 1 && r.Source == ShiLsSource(f) && r.Hash == f.GameplayHash &&
        r.Turn == _coreActualTurnProgressCurrentSeatPhaseTurnNumberAccess._turnNumber &&
        r.WindowId == f.WindowContext?.ParentFrameId && Enum.IsDefined(r.Stage) && r.Before >= 0 &&
        r.After >= r.Before && r.After <= _coreCardMovementJournalCardMovementsMovementSequenceAccess._movementSequence &&
        // Once the exchange is issued, its children may change hands or HP. Only recheck an open pair selection.
        (r.Stage != ShiLsStage.Pair || ShiLuSuComposition.IsDimeng(f.SkillId) &&
            ShiLsPairTargets(f.OwnerSeat, f.SkillId, r.Seats).Any()) &&
        _coreProgramEventHistoryOperations.Value.ProgramEventHistory<ShiLsStartedEvent>().Count(e =>
            e == new ShiLsStartedEvent(f.Id, r.Source, r.Hash, r.Turn, r.WindowId)) == 1;
    [ProgramCardLegality(ProgramCardLegalityStage.AfterLegalActionKind, 48900)]
    internal bool ShiLsRecastBan(ProgramLegalActionQuery q) => q.Action.Kind == LegalActionKind.Recast && q.Action.CardId is { } id && IsShiLsHandAccess(q.Actor, id);
    internal bool ShiLsMovementProof(ProgramSkillFrame f, SkillProgramEffect? e, ProgramMovementContinuation p) => f.ShiLuSu is { } r && ValidShiLs(f) && p == f.PendingMovementContinuation && p.SubjectSeat == f.OwnerSeat && p.BeforeCount == 0 && p.CoverageResultBind is null && r.Stage is ShiLsStage.ExchangeChildren or ShiLsStage.DiscardChildren or ShiLsStage.DrawChildren && e?.Op is SkillProgramEffectOp.ResolveMobileShiLuSuHaoshi or SkillProgramEffectOp.ResolveMobileShiLuSuDimeng or SkillProgramEffectOp.ResolveMobileShiLuSuHaoshiRefill;
    internal bool ShiLsFirstChild(ProgramSkillFrame f, ResolutionFrame child)
    {
        if (!ValidShiLs(f) || f.ShiLuSu is not { } r)
            return false;
        if (child is NativeDrawAttemptFrame draw)
            return r.Stage == ShiLsStage.Drawing && CoreGameEngineNativeDrawAttemptsRuntime.MatchesProgramDrawAttempt(f, draw, r.Target, r.X);
        if (child is CardsMovedTriggerWindowFrame moved)
            return f.PendingMovementContinuation is { } p && ShiLsMovementProof(f, _corePrivateOfferReturnsOperations.GetPausedPrivateOfferEffect(f), p) && CoreDamageObserverCursorQueriesRuntime.ProgramMovementReturnMatches(f, moved) && moved.Batch.ParentFrameId == f.Id && moved.Batch.Movements.All(m => m.Sequence > r.Before && m.Sequence <= _coreCardMovementJournalCardMovementsMovementSequenceAccess._movementSequence && _coreCardMovementJournalCardMovementsMovementSequenceAccess._cardMovements.Contains(m));
        if (child is RecoveryReplacementFrame rec)
            return rec.ParentFrameId == f.Id && rec.Return.ResumeFrameId == f.Id && rec.Return.Continuation == PostEventContinuation.AwaitedProgramMovement;
        if (child is HpChangedTriggerWindowFrame hp)
            return hp.ResumeFrameId == f.Id && hp.Change.ParentFrameId == f.Id && hp.Continuation == PostEventContinuation.AwaitedProgramMovement;
        return child is ProgramLifecycleTriggerWindowFrame state && state.ResumeProgramFrameId == f.Id && (state.Window == SkillProgramTriggerWindow.SkillsChanged && state.Continuation == ProgramLifecycleContinuation.ResumeParentProgram || state.Continuation == ProgramLifecycleContinuation.ResumeCharacterStateChange && state.CharacterStateContinuation == CharacterStateContinuation.Program);
    }

    internal bool ShiLsChildSuffix(int i) => _coreObserverSubtreesOperations.HasObserverSuffix(i, (index) => _coreSameNameHandDiscardOrDamageObserversOperations.IsSameNameHandObserverEdge(index), (index, dying) => _coreObserverSubtreesOperations.IsSuspendedOrPaidRescueObserverSuffix(index, dying) || _coreTieredRoundZeroReturnsOperations.TieredRoundZeroDyingRescueRide(index, dying) || _coreDrawFundedDistinctBasicReturnsOperations.DrawFundedDistinctBasicDyingRescueRide(index, dying) || _characterHuanShuJunOlOperations.HuanpeiDyingRescueRide(index, dying));
    internal ProgramSkillFrame? ShiLsObserverRoot() => _coreObserverSubtreesOperations.FindProgramObserverRoot((f, child) => this.ShiLsFirstChild(f, child), (i) => this.ShiLsChildSuffix(i));
    [ProgramDyingProof(ProgramDyingProofPhase.Runtime, 48900)]
    internal bool ShiLsDyingChild() => _coreDyingCursorRuntimeOperations.Value.ActiveDying is { } d && ShiLsObserverRoot()is { } f && _resolutionStackOperations._resolutionStack.FindIndex(x => x.Id == d.Id) > _resolutionStackOperations._resolutionStack.FindIndex(x => x.Id == f.Id);
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, 48900)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, 48900)]
    internal bool KeepShiLsPaid(ProgramSkillFrame f) => f.ShiLuSu is not null && ValidShiLs(f) || f.ShiLuSu is null && f.TriggerId == "shared-last-hand" && f.InstructionIndex is 0 or 1 && f.WindowContext is { } w && IssuedShiLsRefill(new(f.OwnerSeat, f.SkillId, f.TriggerId, f.SkillInstanceId, f.GameplayHash, 0), w);
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterResponseHealth, 48900)]
    internal bool AdvanceShiLsChildren() => _corePendingDecisionPolicyPipelineOperations._pendingDecision is null && ShiLsObserverRoot()is not null && _coreObserverSubtreesOperations.TryAdvanceObserverSubtree(true);
    internal IReadOnlyList<ProgramPublicRuleStateSnapshot> MobileShiLuSuPublicStates(CharacterState owner, string id)
    {
        if (!ShiLuSuComposition.IsHaoshi(id))
            return [];
        var grants = LiveShiLsGrants().Where(g => g.Source.OwnerSeat == owner.Seat && g.Source.SkillId == id).ToArray();
        var states = new List<ProgramPublicRuleStateSnapshot>();
        foreach (var grant in grants)
        {
            var instance = grant.Source.SkillInstanceId;
            states.Add(new(instance, "haoshi-beneficiary", ProgramPublicRuleStateKind.GameActivationProgress, grant.Beneficiary));
            var used = _coreProgramEventHistoryOperations.Value.ProgramEventHistory<ShiLsRefillIssuedEvent>()
                .Count(e => e.GrantId == grant.GrantId);
            if (ShiLuSuComposition.RefillLimit(id) is { } limit)
                states.Add(new(instance, "haoshi-refill", ProgramPublicRuleStateKind.ActivationLimit, limit, used, SkillUsageScope.Game));
            else
                states.Add(new(instance, "haoshi-refill-count", ProgramPublicRuleStateKind.GameActivationProgress, used));
        }

        if (id != ShiLuSuComposition.MobileHaoshi)
        {
            var refillTarget = ShiLuSuComposition.RefillTarget(id, owner);
            var instances = _coreNationalSkillsOperations.GetSkillBindingShard(owner).ProgramInstances
                .Where(instance => instance.SkillId == id).Select(instance => instance.SkillInstanceId)
                .Concat(grants.Select(grant => grant.Source.SkillInstanceId)).Distinct(StringComparer.Ordinal);
            states.AddRange(instances.Select(instance => new ProgramPublicRuleStateSnapshot(instance,
                "haoshi-refill-target", ProgramPublicRuleStateKind.GameActivationProgress, refillTarget)));
        }
        return states.ToArray();
    }
}
