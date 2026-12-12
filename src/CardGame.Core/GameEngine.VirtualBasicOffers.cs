namespace CardGame.Core;

public sealed record ProgramVirtualBasicDraft(int InstructionIndex, long? ChildFrameId = null)
{
    internal ProgramVirtualBasicReturn? AfterAttack { get; init; }
}

public sealed record ProgramVirtualBasicReturn(long ParentFrameId, int InstructionIndex)
{
    internal long? DyingFrameId { get; init; }
}

public sealed partial record ProgramSkillFrame
{
    internal long? CompletedRescueUseId { get; init; }
}
