#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterCaiFuRenOlRuntime
{

    internal bool CanContinueIssuedOrdinaryCaiFuRen(ProgramSkillFrame f)
    {
        if (IsIssuedOrdinaryCaiFuRenXianzhou(f))
            return true;
        if (f.OrdinaryQieting is not { Paid: true })
            return false;
        return true;
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, 27595)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, 27595)]
    internal bool PermitPaidOrdinaryCaiFuRen(ProgramSkillFrame f) => CanContinueIssuedOrdinaryCaiFuRen(f);
    private bool ValidOrdinaryQietingEquipment(ProgramSkillFrame frame, OrdinaryQietingReceipt receipt)
    {
        if (receipt is not { Paid: true, Stage: OrdinaryQietingStage.MovementChildren, Option: "equipment", CardId: { } cardId, EquipmentMovements: { } moves } ||
            moves.Entry.CardKind != receipt.PrintedKind || moves.Replacement?.CardKind != receipt.MobileSelection?.ReplacedKind)
            return false;
        return moves.Matches(cardId, CardLocation.Equipment(receipt.Qualification.TurnOwnerSeat), CardLocation.Equipment(frame.OwnerSeat),
            new(OrdinaryQietingMoveReason), receipt.MobileSelection?.ReplacedCardId, receipt.Before, receipt.After,
            _coreCardMovementJournalCardMovementsMovementSequenceAccess._cardMovements);
    }

    private bool IsPaidQietingMovement(OrdinaryQietingReceipt receipt, CardMovementRecord move) =>
        move.Sequence > receipt.Before && move.Sequence <= receipt.After &&
        (move.Reason != CardMoveReasons.WoodenOxTransfer || receipt.GrainIds.Contains(move.CardId)) &&
        _coreCardMovementJournalCardMovementsMovementSequenceAccess._cardMovements.Contains(move);

    internal bool IsOrdinaryQietingPaidMovement(ProgramSkillFrame f, CardMovementRecord m)
    {
        if (f.OrdinaryQieting is not { Paid: true } r || !IsPaidQietingMovement(r, m))
            return false;
        if (r.Stage == OrdinaryQietingStage.MovementChildren)
        {
            if (r.Option == "equipment")
                return ValidOrdinaryQietingEquipment(f, r) && r.EquipmentMovements!.IncludesMovement(m);
            return r.Option == "hand" && CharacterCaiFuRenBoundaryMobileRuntime.IsBoundaryMobileQieting(f) &&
                m.CardId == r.CardId && m.CardKind == r.PrintedKind && m.From == CardLocation.Hand(r.Qualification.TurnOwnerSeat) &&
                m.To == CardLocation.Hand(f.OwnerSeat) && m.Reason.Value == CharacterCaiFuRenBoundaryMobileRuntime.BoundaryMobileQietingHandReason;
        }
        return r.Stage == OrdinaryQietingStage.DrawChildren && r.DrawOutcome is { } o && (o.ActualDrawIds.Contains(m.CardId) && m.From == CardLocation.DrawPile && m.To == CardLocation.Hand(f.OwnerSeat) && m.Reason.Value == OrdinaryQietingDrawReason || m.From == CardLocation.DiscardPile && m.To == CardLocation.DrawPile && m.Reason == CardMoveReasons.Reshuffle);
    }

    private bool HasQietingSilverLionDeparture(ProgramSkillFrame frame, OrdinaryQietingReceipt receipt, int holder,
        int? cardId = null, CardMoveReason? reason = null) =>
        ValidOrdinaryQietingEquipment(frame, receipt) && receipt.EquipmentMovements!.HasSilverLionDeparture(holder, cardId, reason);

    internal bool OrdinaryQietingFirstChild(ProgramSkillFrame f, ResolutionFrame child)
    {
        if (f.OrdinaryQieting is not { Paid: true } r)
            return false;
        if (r.Stage == OrdinaryQietingStage.Draw && f.NativeDraw is not null)
            return CoreGameEngineNativeDrawAttemptsRuntime.NativeDrawAttemptRidesOn(child, f);
        if (child is ProgramLifecycleTriggerWindowFrame { Window: SkillProgramTriggerWindow.SkillsChanged } skills)
            return skills.ResumeProgramFrameId == f.Id && skills.Continuation == ProgramLifecycleContinuation.ResumeParentProgram;
        if (child is ProgramLifecycleTriggerWindowFrame state)
            return state.ResumeProgramFrameId == f.Id && state.Continuation == ProgramLifecycleContinuation.ResumeCharacterStateChange && _coreProgramEventHistoryOperations.Value.ProgramEventHistory<CharacterStateChangedEvent>().Any(e => e.Change.Id == state.Id && e.Change.ParentFrameId == f.Id);
        if (child is RecoveryReplacementFrame recovery)
            return IsOrdinaryCaiFuRenRecoveryParent(f, recovery);
        if (child is HpChangedTriggerWindowFrame hp)
            return hp.ResumeFrameId == f.Id && hp.Continuation == PostEventContinuation.AwaitedProgramMovement &&
                hp.Change.ParentFrameId == f.Id && hp.Change.Kind == HpChangeKind.Recovery && hp.Change.Amount == 1 &&
                hp.Change.SourceSeat == hp.Change.TargetSeat && HasQietingSilverLionDeparture(f, r, hp.Change.TargetSeat);
        if (child is not CardsMovedTriggerWindowFrame moved || !CoreDamageObserverCursorQueriesRuntime.ProgramMovementReturnMatches(f, moved))
            return false;
        if (r is { Stage: OrdinaryQietingStage.MovementChildren, Option: "equipment" })
            return ValidOrdinaryQietingEquipment(f, r) && r.EquipmentMovements!.IncludesBatch(moved.Batch) &&
                moved.Batch.Movements.All(move => IsPaidQietingMovement(r, move));
        return moved.Batch.Movements.All(move => IsOrdinaryQietingPaidMovement(f, move));
    }

    internal bool OrdinaryQietingObserverSuffix(int index) => _coreObserverSubtreesOperations.HasObserverSuffix(index, (n) => _coreObserverSubtreesOperations.IsMovementObserverEdge(n) || _coreSameNameHandDiscardOrDamageObserversOperations.IsSameNameHandObserverEdge(n) || _characterYanPuOlOperations.IsYanPuDyingExitEdge(n) || _coreRecoveryReplacementDamageRidesOperations.RecoveryReplacementFrameRidesOn(_resolutionStackOperations2._resolutionStack()[n], _resolutionStackOperations2._resolutionStack()[n - 1]) || CoreGameEngineNativeDrawAttemptsRuntime.NativeDrawAttemptRidesOn(_resolutionStackOperations2._resolutionStack()[n], _resolutionStackOperations2._resolutionStack()[n - 1]), (n, dying) => _coreObserverSubtreesOperations.IsSuspendedOrPaidRescueObserverSuffix(n, dying));
    internal ProgramSkillFrame? OrdinaryQietingObserverRoot() => _coreObserverSubtreesOperations.FindProgramObserverRoot((f, child) => this.OrdinaryQietingFirstChild(f, child), (index) => this.OrdinaryQietingObserverSuffix(index));
    [ProgramRecoveryParent(ProgramRecoveryParentPhase.RecoveryCursor, 300)]
    [ProgramRecoveryParent(ProgramRecoveryParentPhase.DamageCursor, 290)]
    internal bool IsOrdinaryCaiFuRenRecoveryParent(ProgramSkillFrame f, RecoveryReplacementFrame recovery)
    {
        if (f.OrdinaryQieting is not { Paid: true } r)
            return false;
        if (recovery.ParentFrameId == f.Id)
        {
            var attempt = recovery.Attempt;
            return _coreRecoveryReplacementDamageRidesOperations.RecoveryReplacementFrameRidesOn(recovery, f) &&
                recovery.Return.Continuation == PostEventContinuation.AwaitedProgramMovement &&
                attempt.Completion.Producer == RecoveryAttemptProducer.SilverLion &&
                attempt.SourceSeat == attempt.TargetSeat && attempt.Amount == 1 && attempt.Completion.MoveReason is { } reason &&
                HasQietingSilverLionDeparture(f, r, attempt.TargetSeat, attempt.Completion.CardId, reason);
        }
        var i = _resolutionStackOperations._resolutionStack.FindIndex(p => p.Id == f.Id);
        var j = _resolutionStackOperations._resolutionStack.FindIndex(p => p.Id == recovery.Id);
        return i >= 0 && j > i + 1 && OrdinaryQietingFirstChild(f, _resolutionStackOperations._resolutionStack[i + 1]) && OrdinaryQietingObserverSuffix(i) && _coreRecoveryReplacementDamageRidesOperations.RecoveryReplacementFrameRidesOn(recovery, _resolutionStackOperations._resolutionStack[j - 1]);
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterResponseHealth, 27596)]
    internal bool AdvanceOrdinaryQietingChildren() => _corePendingDecisionPolicyPipelineOperations._pendingDecision is null && OrdinaryQietingObserverRoot()is not null && _coreObserverSubtreesOperations.TryAdvanceObserverSubtree(true);
}
