#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterCaoXiOlRuntime
{
    internal bool ValidCaoXiJianxuan(ProgramSkillFrame f)
    {
        if (f.CaoXiJianxuan is not { } r || f.SkillId != "ol:jianxuan" || f.InstructionIndex != 1 || r.InstructionIndex != 1 || r.Source != CaoXiSource(f) || r.GameplayHash != f.GameplayHash || r.ActualTurn != _coreActualTurnProgressTurnNumberAccess._turnNumber || !Enum.IsDefined(r.Stage) || f.SelectedCardIds.Count != 0 || f.SelectedTargetSeats.Count != 0 || f.WindowContext is not { Window: SkillProgramTriggerWindow.AfterDamageApplied, Amount: > 0 } c || c.ParentFrameId != r.ParentWindowId || c.DamageFrameId != r.DamageFrameId || c.TargetSeat != f.OwnerSeat || _corePrivateOfferReturnsOperations.GetPausedPrivateOfferEffect(f)?.Op != SkillProgramEffectOp.ResolveJianxuanRepeatedDraw || _coreAlternatingBenefitsOperations.CompleteProgramEventHistory().OfType<CaoXiJianxuanStartedEvent>().Count(e => e.FrameId == f.Id && e.Source == r.Source && e.GameplayHash == r.GameplayHash && e.ParentWindowId == r.ParentWindowId && e.DamageFrameId == r.DamageFrameId && e.ActualTurn == r.ActualTurn) != 1)
            return false;
        var i = _resolutionStackOperations._resolutionStack.FindIndex(x => x.Id == f.Id);
        if (i < 2 || _resolutionStackOperations._resolutionStack[i - 1] is not DamageTriggerWindowFrame w || w.Id != r.ParentWindowId || w.ParentFrameId != r.DamageFrameId || w.TargetSeat != f.OwnerSeat || w.TriggerWindow != SkillProgramTriggerWindow.AfterDamageApplied || w.CandidateIndex < 0 || w.CandidateIndex >= w.Candidates.Count || !CoreGameEngineDamageTargetMountObserverRuntime.MountObserverCandidateMatches(f, w.Candidates[w.CandidateIndex].ToProgramCandidate()) || _resolutionStackOperations._resolutionStack[i - 2] is not DamageFrame damage || damage.Id != r.DamageFrameId || damage.TargetSeat != f.OwnerSeat || damage.Amount != c.Amount || damage.Amount <= 0)
            return false;
        var recipients = _coreAlternatingBenefitsOperations.CompleteProgramEventHistory().OfType<CaoXiJianxuanRecipientEvent>().Where(e => e.FrameId == f.Id).ToArray();
        var paid = _coreAlternatingBenefitsOperations.CompleteProgramEventHistory().OfType<CaoXiJianxuanDrawPaidEvent>().Where(e => e.FrameId == f.Id).OrderBy(e => e.Cursor).ToArray();
        var compared = _coreAlternatingBenefitsOperations.CompleteProgramEventHistory().OfType<CaoXiJianxuanComparedEvent>().Where(e => e.FrameId == f.Id).OrderBy(e => e.Cursor).ToArray();
        if (r.Stage == CaoXiJianxuanStage.ChoosingRecipient)
            return f.NativeDraw is null && f.NativeOperationDrawReturns.Count == 0 && r.RecipientSeat is null && r.Cursor == 0 && r.Before == 0 && r.After == 0 && r.ActualDrawCount == 0 && recipients.Length == 0 && paid.Length == 0 && compared.Length == 0;
        var drawing = r.Stage == CaoXiJianxuanStage.Drawing;
        var nativeReturns = f.NativeOperationDrawReturns;
        // Earlier physical-only receipts can precede the native returns on a restored frame.
        var firstNativeReturn = paid.Length - nativeReturns.Count;
        if (r.RecipientSeat is not { } recipient || !_coreTableSeatQueriesOperations.IsValidPlayerSeat(recipient) || recipients is not [{ RecipientSeat: var chosen }] || chosen != recipient || r.Cursor < 1 || paid.Length != (drawing ? r.Cursor - 1 : r.Cursor) || compared.Length != r.Cursor - 1 || firstNativeReturn < 0 || r.Before < 0 || r.After < r.Before || r.After > _coreCardMovementJournalCardMovementsMovementSequenceAccess._movementSequence || r.ActualDrawCount is < 0 or > JianxuanDrawCount)
            return false;
        for (var n = 0; n < paid.Length; n++)
        {
            var p = paid[n];
            if (p.Cursor != n + 1 || p.RecipientSeat != recipient || p.ActualDrawCount is < 0 or > JianxuanDrawCount || p.Before < 0 || p.After < p.Before || p.After > _coreCardMovementJournalCardMovementsMovementSequenceAccess._movementSequence || _coreCardMovementJournalCardMovementsMovementSequenceAccess._cardMovements.Count(m => m.From == CardLocation.DrawPile && m.To == CardLocation.Hand(recipient) && m.Reason == JianxuanDrawReason && m.Sequence > p.Before && m.Sequence <= p.After) != p.ActualDrawCount)
                return false;
            var native = n < firstNativeReturn ? null : nativeReturns[n - firstNativeReturn];
            if (native is { Outcome: var outcome } && (native.InstructionIndex != r.InstructionIndex || native.Operation != JianxuanDrawOperation ||
                native.Reason != JianxuanDrawReason || outcome.RecipientSeat != recipient || outcome.RequestedCount != JianxuanDrawCount ||
                outcome.SequenceBefore != p.Before || outcome.SequenceAfter != p.After || outcome.ActualDrawIds.Count != p.ActualDrawCount))
                return false;
            if (n < compared.Length && (compared[n].Cursor != n + 1 || compared[n].RecipientSeat != recipient || !compared[n].Repeat || !compared[n].Numbers.Contains(compared[n].HandCount) || JianxuanDeliveredCards(native?.Outcome, p.ActualDrawCount) != JianxuanDrawCount))
                return false;
        }

        if (drawing)
            return r.Before == r.After && r.ActualDrawCount == 0 &&
                NativeDrawProducerRuntime.PendingOperationDraw(f, JianxuanDrawOperation, JianxuanDrawReason) is
                    { RequestedCount: JianxuanDrawCount, Recipients: [var pendingRecipient] } && pendingRecipient == recipient;

        var last = paid[^1];
        return f.NativeDraw is null && last.Before == r.Before && last.After == r.After && last.ActualDrawCount == r.ActualDrawCount;
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, 26810)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, 26810)]
    internal bool ContinuePaidCaoXi(ProgramSkillFrame f) => f.CaoXiJianxuan is
        { Stage: CaoXiJianxuanStage.Drawing or CaoXiJianxuanStage.DrawChildren, Cursor: > 0 } && ValidCaoXiJianxuan(f);
}
