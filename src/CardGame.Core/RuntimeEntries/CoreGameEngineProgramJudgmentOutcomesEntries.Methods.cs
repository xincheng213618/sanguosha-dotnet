#nullable enable
namespace CardGame.Core.RuntimeEntries;
internal sealed partial class CoreGameEngineProgramJudgmentOutcomesEntries
{
    internal bool HasRecipientJudgmentOutcomePrevention(int targetSeat) => _resolve().HasRecipientJudgmentOutcomePrevention(targetSeat);
    internal bool IsJudgmentOutcomePrevention(SkillProgramTrigger trigger) => _resolve().IsJudgmentOutcomePrevention(trigger);
    internal bool IsUnclaimedJudgmentOutcomeCard(JudgmentFrame judgment, int cardId) => _resolve().IsUnclaimedJudgmentOutcomeCard(judgment, cardId);
    internal bool IsValidProgramJudgmentOutcome(ProgramSkillFrame frame, ProgramJudgmentOutcomeBinding outcome) => _resolve().IsValidProgramJudgmentOutcome(frame, outcome);
    internal SkillProgramEffect? JudgmentOutcomeInstruction(ProgramSkillFrame frame, int instructionIndex) => _resolve().JudgmentOutcomeInstruction(frame, instructionIndex);
    internal ProgramJudgmentOutcomeBinding RecordProgramJudgmentOutcome(ProgramSkillFrame frame, GameEngine.JudgmentCompletionReceipt receipt, string name) =>
        _resolve().RecordProgramJudgmentOutcome(frame, receipt, name);
    internal bool TryReturnProgramJudgmentOutcome(ProgramSkillFrame frame, GameEngine.JudgmentCompletionReceipt receipt) => _resolve().TryReturnProgramJudgmentOutcome(frame, receipt);
}
