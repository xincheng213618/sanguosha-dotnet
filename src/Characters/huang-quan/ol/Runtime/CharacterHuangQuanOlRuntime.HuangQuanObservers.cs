#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterHuangQuanOlRuntime
{
    private bool ValidDianhuDrawOrigin(ProgramSkillFrame frame, HuangQuanPending pending) =>
        frame.SkillId == "ol:dianhu" && pending.Kind == "dianhu" && pending.Source == HuangQuanSource(frame) &&
        pending.GameplayHash == frame.GameplayHash && pending.InstructionIndex == frame.InstructionIndex && frame.InstructionIndex == 1 &&
        pending.RecipientSeat == frame.OwnerSeat && pending.Occurrence is { ActualAmount: > 0 } occurrence &&
        frame.WindowContext?.Dianhu == occurrence && occurrence.TargetSeat == occurrence.Relation.TargetSeat &&
        occurrence.Relation.Source.OwnerSeat == frame.OwnerSeat && occurrence.Relation.Source.SkillId == frame.SkillId &&
        occurrence.Relation.Source.SkillInstanceId == frame.SkillInstanceId && occurrence.Relation.GameplayHash == frame.GameplayHash;

    private static NativeDrawOutcome? CompletedDianhuDraw(ProgramSkillFrame frame, HuangQuanPending pending) =>
        NativeDrawProducerRuntime.CompletedOperationDraw(frame, frame.InstructionIndex, SkillProgramEffectOp.DrawForDianhuActualOccurrence, DianhuDrawReason)
            is { RequestedCount: 1 } draw && draw.RecipientSeat == pending.RecipientSeat &&
        draw.SequenceBefore >= pending.Before && draw.SequenceAfter >= draw.SequenceBefore ? draw : null;

    internal bool ValidHuangQuanDraw(ProgramSkillFrame f)
    {
        if (f.SkillId == "guandu:yuanlve")
            return _coreGuanduGeneralNativeCardsOperations.ValidGuanduYuanlveOffer(f);
        if (f.SkillId == "dragonboat:jianji" && f.HuangQuan is { Stage: "drawing" } waiting)
            return _coreDragonBoatActivitiesOperations.IsDragonBoatActivity && waiting.Source == HuangQuanSource(f) && waiting.GameplayHash == f.GameplayHash && waiting.InstructionIndex == f.InstructionIndex && f.InstructionIndex == 1 && waiting.Kind == "jianji" && waiting.Before == waiting.After && waiting.CardIds.Count == 0 && waiting.Occurrence is null && f.PendingMovementContinuation is null && f.NativeDraw is { ReturnKind: NativeDrawAttemptReturnKind.ProgramOperation, Operation: SkillProgramEffectOp.DrawAndOfferJianjiExactCard, RequestedCount: 1 } draw && draw.Recipients.SequenceEqual([waiting.RecipientSeat]);
        if (f.HuangQuan is { Kind: "dianhu", Stage: "drawing" } dianhu)
            return ValidDianhuDrawOrigin(f, dianhu) && dianhu.Before == dianhu.After && dianhu.CardIds.Count == 0 &&
                f.PendingMovementContinuation is null && NativeDrawProducerRuntime.PendingOperationDraw(f, SkillProgramEffectOp.DrawForDianhuActualOccurrence, DianhuDrawReason)
                    is { RequestedCount: 1 } issued && issued.Recipients.SequenceEqual([dianhu.RecipientSeat]);
        if (f.HuangQuan is not { } p || p.Source != HuangQuanSource(f) || p.GameplayHash != f.GameplayHash || p.InstructionIndex != f.InstructionIndex || f.InstructionIndex != 1 || p.Kind is not ("jianji" or "dianhu") || p.Stage is not ("draw-paid" or "offer" or "issuing" or "native-use" or "returned") || p.Before < 0 || p.After < p.Before || p.After > _coreCardMovementJournalCardMovementsMovementSequenceAccess._movementSequence || p.CardIds.Count > 1 || p.CardIds.Distinct().Count() != p.CardIds.Count || _contentRegistryOperations._contentRegistry.GetSkill(f.SkillId).Program?.GameplayHash != f.GameplayHash)
            return false;
        if (_corePrivateOfferReturnsOperations.GetPausedPrivateOfferEffect(f)?.Op != (p.Kind == "jianji" ? SkillProgramEffectOp.DrawAndOfferJianjiExactCard : SkillProgramEffectOp.DrawForDianhuActualOccurrence))
            return false;
        if (p.Kind == "jianji" && (f.TriggerId is not null || p.RecipientSeat == f.OwnerSeat || f.SelectedTargetSeats is not [var target] || target != p.RecipientSeat))
            return false;
        if (p.Kind == "dianhu")
            return p.Stage == "draw-paid" && ValidDianhuDrawOrigin(f, p) && CompletedDianhuDraw(f, p) is { } outcome &&
                outcome.SequenceBefore == p.Before && outcome.SequenceAfter == p.After && outcome.ActualDrawIds.SequenceEqual(p.CardIds);
        return _coreAlternatingBenefitsOperations.CompleteProgramEventHistory().OfType<HuangQuanDrawPaidEvent>().Count(e => e.FrameId == f.Id && e.Source == p.Source && e.GameplayHash == p.GameplayHash && e.Kind == p.Kind && e.RecipientSeat == p.RecipientSeat && e.ActualTurn == p.ActualTurn && e.TurnOwner == p.TurnOwner && e.ActualPhase == p.ActualPhase && e.Before == p.Before && e.After == p.After && e.CardCount == p.CardIds.Count && e.Occurrence == p.Occurrence) == 1 && _coreCardMovementJournalCardMovementsMovementSequenceAccess._cardMovements.Count(m => m.Sequence > p.Before && m.Sequence <= p.After && m.To == CardLocation.Hand(p.RecipientSeat) && m.Reason.Value == "program." + p.Kind + ".draw") == p.CardIds.Count && p.CardIds.All(id => _coreCardMovementJournalCardMovementsMovementSequenceAccess._cardMovements.Count(m => m.Sequence > p.Before && m.Sequence <= p.After && m.CardId == id && m.To == CardLocation.Hand(p.RecipientSeat) && m.Reason.Value == "program." + p.Kind + ".draw") == 1);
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
        if (p.Kind == "dianhu" && child is NativeDrawAttemptFrame attempt)
            return p.Stage == "drawing" && NativeDrawProducerRuntime.MatchesOperationAttempt(root, attempt,
                SkillProgramEffectOp.DrawForDianhuActualOccurrence, DianhuDrawReason);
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
