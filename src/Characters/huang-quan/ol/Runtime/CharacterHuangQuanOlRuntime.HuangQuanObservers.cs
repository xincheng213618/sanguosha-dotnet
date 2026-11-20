#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterHuangQuanOlRuntime
{
    private bool ValidHuangQuanDrawOrigin(ProgramSkillFrame frame, HuangQuanPending pending)
    {
        if (pending.Kind is not ("jianji" or "dianhu") || pending.Source != HuangQuanSource(frame) ||
            pending.GameplayHash != frame.GameplayHash || pending.InstructionIndex != frame.InstructionIndex || frame.InstructionIndex != 1 ||
            _contentRegistryOperations._contentRegistry.GetSkill(frame.SkillId).Program?.GameplayHash != frame.GameplayHash ||
            _corePrivateOfferReturnsOperations.GetPausedPrivateOfferEffect(frame)?.Op != HuangQuanDrawOperation(pending.Kind))
            return false;

        if (pending.Kind == "jianji")
            return frame.TriggerId is null && pending.Occurrence is null && frame.SelectedTargetSeats is [var target] &&
                target == pending.RecipientSeat && target != frame.OwnerSeat &&
                (frame.SkillId != "dragonboat:jianji" || _coreDragonBoatActivitiesOperations.IsDragonBoatActivity);

        return frame.SkillId == "ol:dianhu" && pending.RecipientSeat == frame.OwnerSeat &&
            pending.Occurrence is { ActualAmount: > 0 } occurrence && frame.WindowContext?.Dianhu == occurrence &&
            occurrence.TargetSeat == occurrence.Relation.TargetSeat && occurrence.Relation.Source.OwnerSeat == frame.OwnerSeat &&
            occurrence.Relation.Source.SkillId == frame.SkillId && occurrence.Relation.Source.SkillInstanceId == frame.SkillInstanceId &&
            occurrence.Relation.GameplayHash == frame.GameplayHash;
    }

    private static NativeDrawOutcome? CompletedHuangQuanDraw(ProgramSkillFrame frame, HuangQuanPending pending) =>
        NativeDrawProducerRuntime.CompletedOperationDraw(frame, frame.InstructionIndex, HuangQuanDrawOperation(pending.Kind), HuangQuanDrawReason(pending.Kind))
            is { RequestedCount: 1 } draw && draw.RecipientSeat == pending.RecipientSeat &&
        draw.SequenceBefore >= pending.Before && draw.SequenceAfter >= draw.SequenceBefore && draw.ActualDrawIds.Count <= 1 &&
        (draw.Replacement is null || draw.ActualDrawIds.Count == 0) ? draw : null;

    internal bool ValidHuangQuanDraw(ProgramSkillFrame f)
    {
        if (f.SkillId == "guandu:yuanlve")
            return _coreGuanduGeneralNativeCardsOperations.ValidGuanduYuanlveOffer(f);
        if (f.HuangQuan is not { } p || !ValidHuangQuanDrawOrigin(f, p) || p.Before < 0 ||
            p.After < p.Before || p.After > _coreCardMovementJournalCardMovementsMovementSequenceAccess._movementSequence)
            return false;
        if (p.Stage == "drawing")
            return p.Before == p.After && p.CardIds.Count == 0 && f.PendingMovementContinuation is null &&
                NativeDrawProducerRuntime.PendingOperationDraw(f, HuangQuanDrawOperation(p.Kind), HuangQuanDrawReason(p.Kind))
                    is { RequestedCount: 1 } issued && issued.Recipients.SequenceEqual([p.RecipientSeat]);

        return (p.Stage == "draw-paid" || p.Kind == "jianji" && p.Stage is ("offer" or "issuing" or "native-use" or "returned")) &&
            f.NativeDraw is null && CompletedHuangQuanDraw(f, p) is { } outcome && outcome.SequenceBefore == p.Before &&
            outcome.SequenceAfter == p.After && outcome.ActualDrawIds.SequenceEqual(p.CardIds);
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, 230)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, 230)]
    internal bool CanContinueIssuedHuangQuan(ProgramSkillFrame f)
    {
        if (f.HuangQuan is null)
            return false;
        return true;
    }
    internal bool HuangQuanFirstChild(ProgramSkillFrame root, ResolutionFrame child)
    {
        if (!ValidHuangQuanDraw(root) || root.HuangQuan is not { } p)
            return false;
        if (child is NativeDrawAttemptFrame attempt)
            return p.Stage == "drawing" && NativeDrawProducerRuntime.MatchesOperationAttempt(root, attempt,
                HuangQuanDrawOperation(p.Kind), HuangQuanDrawReason(p.Kind));
        if (_coreJianjiDeclarationsOperations.Value.IsJianjiDeclarationChild(root, child))
            return true;
        if (child is CardUseFrame use)
            return JianjiNativeUseRidesOn(use, root);
        return p.Stage == "draw-paid" && child is CardsMovedTriggerWindowFrame moved && moved.Batch.ParentFrameId == root.Id && moved.Batch.AwaitingProgramFrameId == root.Id && moved.Batch.OriginOwnerSeat == root.OwnerSeat && moved.Batch.OriginSkillId == root.SkillId && moved.Batch.OriginSkillInstanceId == root.SkillInstanceId && moved.Batch.Movements.Count > 0 && moved.Batch.Movements.All(m => m.Sequence > p.Before && m.Sequence <= p.After && p.CardIds.Contains(m.CardId) && _coreCardMovementJournalCardMovementsMovementSequenceAccess._cardMovements.Contains(m));
    }

    internal ProgramSkillFrame? HuangQuanObserverRoot() => _coreObserverSubtreesOperations.FindProgramObserverRoot((r, c) => this.HuangQuanFirstChild(r, c), (i) => _coreJianjiDeclarationsOperations.Value.HuangQuanDeclarationObserverSuffix(i));
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterResponseHealth, 300)]
    internal bool TryAdvanceHuangQuanSubtree() => _corePendingDecisionPolicyPipelineOperations._pendingDecision is null && HuangQuanObserverRoot()is not null && _coreObserverSubtreesOperations.TryAdvanceObserverSubtree(advanceRecoveryReplacement: true);
}
