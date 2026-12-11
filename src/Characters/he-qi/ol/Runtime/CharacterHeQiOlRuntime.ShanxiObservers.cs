#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterHeQiOlRuntime
{
    internal bool HeQiFirstChild(ProgramSkillFrame root, ResolutionFrame child)
    {
        if (!CanContinueHeQi(root) || root.HeQi is not { } r || child is not CardsMovedTriggerWindowFrame moved)
            return false;
        var batch = moved.Batch;
        if (batch.ParentFrameId != root.Id || batch.AwaitingProgramFrameId != root.Id || moved.ResumeProgramFrameId is not null ||
            batch.OriginOwnerSeat != root.OwnerSeat || batch.OriginSkillId != root.SkillId || batch.OriginSkillInstanceId != root.SkillInstanceId ||
            batch.Movements.Count == 0)
            return false;

        var journal = _coreCardMovementJournalCardMovementsMovementSequenceAccess._cardMovements;
        if (r.Stage != HeQiStage.ObtainChildren)
            return batch.Movements.All(m => journal.Contains(m) && m.Sequence > r.Before && m.Sequence <= r.After &&
                m.Reason.Value == HeQiReason(r.Stage) && r.Paid.Any(p => p.CardId == m.CardId && p.From == m.From));

        if (r.ObtainSettlement is not { MovementBatchId: { } paidBatch, Movements: [var paid] })
            return false;
        return batch.Id == paidBatch
            ? batch.Movements is [var move] && move == paid
            : paid.CardKind == CardKind.WoodenOx && paid.From == CardLocation.Equipment(r.TargetSeat) &&
                batch.ParentBatchId == paidBatch && batch.Movements.All(m => journal.Contains(m) && m.Sequence > paid.Sequence &&
                    m.From == CardLocation.WoodenOxGrain(r.TargetSeat) && m.To == CardLocation.DiscardPile &&
                    m.Reason == CardMoveReasons.WoodenOxGrainDiscard);
    }

    internal ProgramSkillFrame? HeQiObserverRoot() => _coreObserverSubtreesOperations.FindProgramObserverRoot((r, c) => this.HeQiFirstChild(r, c), (i) => _coreSameNameHandDiscardOrDamageObserversOperations.SameNameHandObserverSuffix(i));
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterResponseHealth, 170)]
    internal bool TryAdvanceHeQiSubtree() => _corePendingDecisionPolicyPipelineOperations._pendingDecision is null && HeQiObserverRoot()is not null && _coreObserverSubtreesOperations.TryAdvanceObserverSubtree(advanceRecoveryReplacement: true);
}
