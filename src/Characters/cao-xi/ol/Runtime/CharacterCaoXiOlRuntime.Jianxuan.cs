#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterCaoXiOlRuntime
{
    private const int JianxuanDrawCount = 1;
    private const SkillProgramEffectOp JianxuanDrawOperation = SkillProgramEffectOp.ResolveJianxuanRepeatedDraw;
    private static CardMoveReason JianxuanDrawReason => new("skill-program.cao-xi.jianxuan.draw");

    private static int JianxuanDeliveredCards(NativeDrawOutcome? outcome, int priorActualDrawCount) =>
        outcome is null ? priorActualDrawCount : outcome.Replacement?.GainedIds.Count ?? outcome.ActualDrawIds.Count;

    internal void IssueCaoXiDraw(ProgramSkillFrame f)
    {
        var r = f.CaoXiJianxuan!;
        var before = _coreCardMovementJournalCardMovementsMovementSequenceAccess._movementSequence;
        _coreRuntimeOperations.ReplaceRuntimeTop(f = f with
        {
            CaoXiJianxuan = r with { Stage = CaoXiJianxuanStage.Drawing, Cursor = checked(r.Cursor + 1), Before = before, After = before, ActualDrawCount = 0 }
        });
        _programOperationDraws.BeginOperationProgramDraw(f, r.RecipientSeat!.Value, JianxuanDrawCount, JianxuanDrawReason);
    }

    [ProgramNativeDrawReturn(JianxuanDrawOperation)]
    internal void ReturnCaoXiDraw(ProgramSkillFrame f, NativeDrawOutcome outcome)
    {
        f = _coreProgramLifecycleOperations.GetActiveProgramFrame(f.Id);
        if (f.CaoXiJianxuan is not { Stage: CaoXiJianxuanStage.Drawing } r || f.NativeDraw is not null ||
            NativeDrawProducerRuntime.CompletedOperationDraw(f, f.InstructionIndex, JianxuanDrawOperation, JianxuanDrawReason) != outcome ||
            outcome.RecipientSeat != r.RecipientSeat || outcome.RequestedCount != JianxuanDrawCount ||
            outcome.SequenceBefore < r.Before || outcome.SequenceAfter < outcome.SequenceBefore ||
            outcome.SequenceAfter > _coreCardMovementJournalCardMovementsMovementSequenceAccess._movementSequence ||
            outcome.ActualDrawIds.Count > JianxuanDrawCount || outcome.Replacement is not null && outcome.ActualDrawIds.Count != 0)
            throw new InvalidOperationException("Jianxuan requires the exact native Draw1 return for its original recipient.");

        var actual = outcome.ActualDrawIds.Count;
        _coreRuntimeOperations.ReplaceRuntimeTop(f = f with
        {
            CaoXiJianxuan = r with { Stage = CaoXiJianxuanStage.DrawChildren, Before = outcome.SequenceBefore, After = outcome.SequenceAfter, ActualDrawCount = actual }
        });
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new CaoXiJianxuanDrawPaidEvent(
            f.Id, r.Cursor, outcome.RecipientSeat, actual, outcome.SequenceBefore, outcome.SequenceAfter));
        _coreRuntimeOperations.AdvanceRuntimeProgram(f.Id);
    }
}
