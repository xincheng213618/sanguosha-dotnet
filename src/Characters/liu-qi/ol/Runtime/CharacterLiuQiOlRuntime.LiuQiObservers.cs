#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterLiuQiOlRuntime
{
    internal bool LiuQiFirstChild(ProgramSkillFrame root, ResolutionFrame child)
    {
        if (child is not CardsMovedTriggerWindowFrame moved || !CanContinueLiuQi(root) ||
            root.LiuQi?.GiftSettlement is not { MovementBatchId: { } batchId } settlement)
            return false;

        return moved.Batch.Id == batchId && moved.Batch.ParentFrameId == root.Id && moved.Batch.AwaitingProgramFrameId == root.Id &&
            moved.ResumeProgramFrameId is null && moved.Batch.OriginOwnerSeat == root.OwnerSeat &&
            moved.Batch.OriginSkillId == root.SkillId && moved.Batch.OriginSkillInstanceId == root.SkillInstanceId &&
            moved.Batch.Movements.SequenceEqual(settlement.Movements);
    }

    internal ProgramSkillFrame? LiuQiObserverRoot() => _coreObserverSubtreesOperations.FindProgramObserverRoot((r, c) => this.LiuQiFirstChild(r, c), (i) => _coreSameNameHandDiscardOrDamageObserversOperations.SameNameHandObserverSuffix(i));
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterResponseHealth, 220)]
    internal bool TryAdvanceLiuQiSubtree() => _corePendingDecisionPolicyPipelineOperations._pendingDecision is null && LiuQiObserverRoot()is not null && _coreObserverSubtreesOperations.TryAdvanceObserverSubtree(advanceRecoveryReplacement: true);
}
