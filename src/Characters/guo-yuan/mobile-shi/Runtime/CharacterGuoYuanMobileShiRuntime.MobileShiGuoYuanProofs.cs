#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterGuoYuanMobileShiRuntime
{
    internal bool ValidShiGy(ProgramSkillFrame f) =>
        f.ShiGuoYuan is { } r && f.InstructionIndex == 1 && r.Source == ShiGySource(f) &&
        r.Hash == f.GameplayHash && r.Turn == _coreActualTurnProgressCurrentSeatPhaseTurnNumberAccess._turnNumber &&
        r.WindowId == f.WindowContext?.ParentFrameId && Enum.IsDefined(r.Stage) && r.Before >= 0 &&
        r.After >= r.Before && r.After <= _coreCardMovementJournalCardMovementsMovementSequenceAccess._movementSequence &&
        (r.Stage != ShiGyStage.Drawing || r.RequestedDraw > 0);
    internal bool ShiGyMovement(ProgramSkillFrame f, SkillProgramEffect? effect, ProgramMovementContinuation p)
    {
        if (f.ShiGuoYuan is not { } r || p != f.PendingMovementContinuation || p.SubjectSeat != f.OwnerSeat || p.BeforeCount != 0 || p.CoverageResultBind is not null || !ValidShiGy(f) || effect?.Op is not (SkillProgramEffectOp.ResolveMobileShiGuoYuanQingdao or SkillProgramEffectOp.ResolveMobileShiGuoYuanXiugeng or SkillProgramEffectOp.ResolveMobileShiGuoYuanChenshe))
            return false;
        return r.Stage is ShiGyStage.Movement or ShiGyStage.DrawChildren or ShiGyStage.RecoveryChildren or ShiGyStage.LostSkillChildren || r.Stage == ShiGyStage.NativeTail && r.Returned && r.Native is not null;
    }

    internal bool IsShiGyNativeSettlementBatch(ProgramSkillFrame f, CardMovementBatchContext b) => f.ShiGuoYuan is { Stage: ShiGyStage.NativeTail, Returned: true, Native: { } n } r && ValidShiGy(f) && r.NativeBatches.Contains(b.Id) && b.ParentFrameId == n.UseId && b.AwaitingProgramFrameId is null && b.OriginOwnerSeat == f.OwnerSeat && b.OriginSkillId == f.SkillId && b.OriginSkillInstanceId == f.SkillInstanceId && b.Movements.All(m => m.Sequence > r.Before && m.Sequence <= r.After && _coreCardMovementJournalCardMovementsMovementSequenceAccess._cardMovements.Contains(m)) && _coreProgramEventHistoryOperations.Value.ProgramEventHistory<ShiGyNativeBatchEvent>().Count(e => e == new ShiGyNativeBatchEvent(f.Id, n.UseId, b.Id)) == 1;
    internal bool ShiGyFirstChild(ProgramSkillFrame f, ResolutionFrame child)
    {
        if (f.ShiGuoYuan is not { } r || !ValidShiGy(f))
            return false;
        if (child is NativeDrawAttemptFrame draw)
            return r.Stage == ShiGyStage.Drawing && CoreGameEngineNativeDrawAttemptsRuntime.MatchesProgramDrawAttempt(f, draw, r.Victim, r.RequestedDraw);
        if (child is CardUseFrame use)
            return r.Stage == ShiGyStage.NativeUse && IsShiGyNative(use);
        if (child is CardDeclarationFrame d)
            return MatchesShiGyDeclaration(f, d);
        if (child is CardsMovedTriggerWindowFrame moved)
            return f.PendingMovementContinuation is { } p && ShiGyMovement(f, _corePrivateOfferReturnsOperations.GetPausedPrivateOfferEffect(f), p) && CoreDamageObserverCursorQueriesRuntime.ProgramMovementReturnMatches(f, moved) && (IsShiGyNativeSettlementBatch(f, moved.Batch) || moved.Batch.ParentFrameId == f.Id && moved.Batch.Movements.All(m => m.Sequence > r.Before && m.Sequence <= r.After && _coreCardMovementJournalCardMovementsMovementSequenceAccess._cardMovements.Contains(m)));
        if (child is RecoveryReplacementFrame recovery)
            return recovery.ParentFrameId == f.Id && recovery.Return.ResumeFrameId == f.Id && recovery.Return.Continuation == PostEventContinuation.AwaitedProgramMovement;
        if (child is HpChangedTriggerWindowFrame hp)
            return hp.ResumeFrameId == f.Id && hp.Change.ParentFrameId == f.Id && hp.Continuation == PostEventContinuation.AwaitedProgramMovement;
        return child is ProgramLifecycleTriggerWindowFrame state && state.ResumeProgramFrameId == f.Id && (state.Window == SkillProgramTriggerWindow.SkillsChanged && state.Continuation == ProgramLifecycleContinuation.ResumeParentProgram || state.Continuation == ProgramLifecycleContinuation.ResumeCharacterStateChange && state.CharacterStateContinuation == CharacterStateContinuation.Program);
    }

    internal bool ShiGyChildSuffix(int i) => _coreObserverSubtreesOperations.HasObserverSuffix(i, (index) => _coreSameNameHandDiscardOrDamageObserversOperations.IsSameNameHandObserverEdge(index) || this.ShiGyDeclarationEdge(index), (index, dying) => _coreObserverSubtreesOperations.IsSuspendedOrPaidRescueObserverSuffix(index, dying) || _coreTieredRoundZeroReturnsOperations.TieredRoundZeroDyingRescueRide(index, dying) || _coreDrawFundedDistinctBasicReturnsOperations.DrawFundedDistinctBasicDyingRescueRide(index, dying) || _characterHuanShuJunOlOperations.HuanpeiDyingRescueRide(index, dying));
    internal ProgramSkillFrame? ShiGyObserverRoot() => _coreObserverSubtreesOperations.FindProgramObserverRoot((f, child) => this.ShiGyFirstChild(f, child), (i) => this.ShiGyChildSuffix(i));
    internal bool ShiGyDeclarationEdge(int i)
    {
        if (i < 1 || _resolutionStackOperations._resolutionStack[i - 1] is not CardDeclarationFrame d || _resolutionStackOperations._resolutionStack.SingleOrDefault(f => f.Id == d.Return.ParentFrameId)is not ProgramSkillFrame root || !MatchesShiGyDeclaration(root, d))
            return false;
        if (_resolutionStackOperations._resolutionStack[i] is CardDeclarationChallengeFrame challenge)
            return d.Stage == CardDeclarationStage.Challenging && challenge.ParentFrameId == d.Id && challenge.SeatIndex >= 0 && challenge.SeatIndex < challenge.EligibleSeats.Count;
        if (_resolutionStackOperations._resolutionStack[i] is CardsMovedTriggerWindowFrame moved)
            return d.Stage is CardDeclarationStage.Paying or CardDeclarationStage.Cleaning && d.ActiveChildFrameId == moved.Id && moved.ResumeDeclarationFrameId == d.Id && moved.Batch.ParentFrameId == d.Id && moved.Batch.Movements is [var m] && _coreCardMovementJournalCardMovementsMovementSequenceAccess._cardMovements.Contains(m) && m.CardId == d.Payment.Cost.CardId && (d.Stage == CardDeclarationStage.Paying ? m.From == d.Payment.Cost.From && m.To == CardLocation.Processing && m.Reason.Value == "conversion.declaration.pay" : m.From == CardLocation.Processing && m.To == CardLocation.DiscardPile && m.Reason.Value is "conversion.declaration.failed" or "conversion.declaration.cancelled");
        return _resolutionStackOperations._resolutionStack[i] is ProgramLifecycleTriggerWindowFrame skills && d.Stage == CardDeclarationStage.Granting && skills.Window == SkillProgramTriggerWindow.SkillsChanged && skills.ResumeProgramFrameId == d.Id && skills.Continuation == ProgramLifecycleContinuation.ResumeCardDeclaration;
    }
    [ProgramDyingProof(ProgramDyingProofPhase.Runtime, 48100)]
    internal bool ShiGyDyingChild() => _coreDyingCursorRuntimeOperations.Value.ActiveDying is { } d && ShiGyObserverRoot()is { } f && _resolutionStackOperations._resolutionStack.FindIndex(x => x.Id == d.Id) > _resolutionStackOperations._resolutionStack.FindIndex(x => x.Id == f.Id);
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, 48100)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, 48100)]
    internal bool RetainShiGy(ProgramSkillFrame f) => f.ShiGuoYuan is not null && ValidShiGy(f);
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterResponseHealth, 48100)]
    internal bool AdvanceShiGyChildren() => _corePendingDecisionPolicyPipelineOperations._pendingDecision is null && ShiGyObserverRoot()is not null && _coreObserverSubtreesOperations.TryAdvanceObserverSubtree(true);
    [ProgramRecoveryParent(ProgramRecoveryParentPhase.RecoveryCursor, 48100)]
    [ProgramRecoveryParent(ProgramRecoveryParentPhase.DamageCursor, 48100)]
    internal bool ShiGyRecoveryParent(ProgramSkillFrame f, RecoveryReplacementFrame recovery)
    {
        if (f.ShiGuoYuan is null)
            return false;
        var parent = _resolutionStackOperations._resolutionStack.FindIndex(x => x.Id == f.Id);
        var child = _resolutionStackOperations._resolutionStack.FindIndex(x => x.Id == recovery.Id);
        return parent >= 0 && child > parent && ShiGyFirstChild(f, _resolutionStackOperations._resolutionStack[parent + 1]) && (child == parent + 1 || ShiGyChildSuffix(parent)) && _coreRecoveryReplacementDamageRidesOperations.RecoveryReplacementFrameRidesOn(recovery, _resolutionStackOperations._resolutionStack[child - 1]);
    }

    internal IReadOnlyList<ProgramPublicRuleStateSnapshot> MobileShiGuoYuanPublicStates(CharacterState owner, string skillId)
    {
        var recordRule = ShiGuoYuanEditions.Xiugeng(skillId);
        var rescue = ShiGuoYuanEditions.Chenshe(skillId);
        if (!IsShiGyQingdao(skillId) && recordRule is null && rescue is null)
            return [];
        var states = new List<ProgramPublicRuleStateSnapshot>();
        foreach (var instance in _coreNationalSkillsOperations.GetSkillBindingShard(owner).ProgramInstances.Where(i => i.SkillId == skillId))
        {
            var id = instance.SkillInstanceId;
            if (recordRule is { } rule)
            {
                states.Add(new(id, "xiugeng-maximum", ProgramPublicRuleStateKind.GameActivationProgress, rule.Maximum));
                states.Add(new(id, "xiugeng-hand-limit", ProgramPublicRuleStateKind.PersistentHandLimit, ShiGyHandLimitBonus(owner.Seat)));
                foreach (var hand in SkillState.RecordedHands(owner.Seat, skillId, id))
                    states.Add(new(id, "xiugeng-seat-" + hand.Target, ProgramPublicRuleStateKind.GameActivationProgress, hand.HandCount));
            }
            else if (rescue is ChensheRule.LimitedSameSuit or ChensheRule.LimitedSameColor)
                states.Add(new(id, "chenshe-ready", ProgramPublicRuleStateKind.ActivationLimit, 1,
                    SkillState.GetUsage(owner.Seat, skillId, "other-dying@" + id, SkillUsageScope.Game), SkillUsageScope.Game));
            else
                states.Add(new(id, IsShiGyQingdao(skillId) ? "qingdao-ready" : "chenshe-ready", ProgramPublicRuleStateKind.GameActivationProgress, 1));
        }

        return states.ToArray();
    }

    [ProgramPipelineHook(ProgramPipelinePhase.IsProgramMovementSettlement, 500)]
    internal bool WindowSettlement_IsShiGyNativeSettlementBatch(ProgramSkillFrame frame, CardMovementBatchContext batch) => IsShiGyNativeSettlementBatch(frame, batch);
}
