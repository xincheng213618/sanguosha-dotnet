using System.Text.Json.Serialization;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal interface IProgramBorrowedActivation : IProgramRuntimeOperations
{
    void Begin(ProgramSkillFrame parent, int actorSeat, int targetSeat, int effectLimit);
}

// No skill instance is granted. The issuing activation owns one admitted child
// until its native effects and their children return.
internal sealed record ProgramBorrowedActivationReceipt(long ParentId, int ParentInstructionIndex,
    int SourceSeat, string SkillInstanceId, string SkillId, string ActivationId, string GameplayHash,
    long ChildId, int ActorSeat, int TargetSeat, int EffectLimit);

public sealed partial record ProgramSkillFrame
{
    [JsonIgnore]
    internal ProgramBorrowedActivationReceipt? BorrowedActivation { get; init; }

    [JsonIgnore]
    internal bool IsBorrowedActivation => BorrowedActivation?.ChildId == Id;
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class ProgramBorrowedActivationRuntime(IProgramRuntimeFrames frames,
    IProgramRuntimePrompts prompts, IMatchParticipantStateAccess participants, IProgramContentQueries content,
    CoreGameEngineProgramLifecycleEntries source) : IProgramBorrowedActivation
{
    public void Begin(ProgramSkillFrame parent, int actorSeat, int targetSeat, int effectLimit)
    {
        if (!ReferenceEquals(frames.Top, parent) || parent.TriggerId is not null || parent.WindowContext is not null ||
            parent.BorrowedActivation is not null || parent.RuntimeOrigin?.Program is not { } origin ||
            !origin.Matches(parent) || string.IsNullOrEmpty(parent.SkillInstanceId) || prompts.Current is not null ||
            !Alive(parent.OwnerSeat) || !Alive(actorSeat) || !Alive(targetSeat) || !source.CanInvokeProgramSkill(parent))
            throw new InvalidOperationException("A borrowed activation requires its still-valid, active issuing program and living participants.");

        var program = content.Skill(parent.SkillId).Program ??
            throw new InvalidOperationException("The borrowed activation has no compiled program.");
        var plan = ProgramInstructionResolver.Default.Resolve(parent, program);
        if (effectLimit <= 0 || effectLimit >= parent.InstructionIndex || parent.InstructionIndex > plan.Instructions.Count)
            throw new InvalidOperationException("A borrowed activation requires an already resolved instruction prefix.");

        var receipt = new ProgramBorrowedActivationReceipt(parent.Id, parent.InstructionIndex, parent.OwnerSeat,
            parent.SkillInstanceId, parent.SkillId, parent.ActivationId, parent.GameplayHash,
            frames.NextId(), actorSeat, targetSeat, effectLimit);
        frames.ReplaceTop(parent with { BorrowedActivation = receipt });
        frames.Push(new ProgramSkillFrame(receipt.ChildId, actorSeat, parent.SkillId, parent.ActivationId,
            parent.GameplayHash, 0, [], Array.AsReadOnly(new[] { targetSeat }))
        {
            SkillInstanceId = parent.SkillInstanceId,
            BorrowedActivation = receipt
        });
        frames.AdvanceProgram(receipt.ChildId);
    }

    private bool Alive(int seat) => (uint)seat < (uint)participants.Players.Count && participants.At(seat).IsAlive;

    internal static bool Allows(ProgramSkillFrame child, ResolutionFrame? parent) =>
        child.BorrowedActivation is { } receipt && child.Id == receipt.ChildId &&
        child.RuntimeOrigin is { ParentId: var parentId, ParentKind: ResolutionFrameKind.ProgramSkill, Program: { } childOrigin } &&
        parentId == receipt.ParentId && childOrigin.Matches(child) &&
        parent is ProgramSkillFrame issuer && issuer.Id == receipt.ParentId && issuer.BorrowedActivation == receipt &&
        issuer.RuntimeOrigin?.Program is { } parentOrigin && parentOrigin.Matches(issuer) &&
        issuer.InstructionIndex == receipt.ParentInstructionIndex &&
        issuer.OwnerSeat == receipt.SourceSeat && child.OwnerSeat == receipt.ActorSeat &&
        issuer.SkillInstanceId == receipt.SkillInstanceId && child.SkillInstanceId == receipt.SkillInstanceId &&
        issuer.SkillId == receipt.SkillId && child.SkillId == receipt.SkillId &&
        issuer.ActivationId == receipt.ActivationId && child.ActivationId == receipt.ActivationId &&
        issuer.GameplayHash == receipt.GameplayHash && child.GameplayHash == receipt.GameplayHash &&
        child.SelectedCardIds.Count == 0 && child.SelectedTargetSeats is [var target] && target == receipt.TargetSeat &&
        receipt.EffectLimit > 0 && receipt.EffectLimit < receipt.ParentInstructionIndex &&
        child.InstructionIndex >= 0 && child.InstructionIndex <= receipt.EffectLimit;

    internal static int InstructionCount(ProgramSkillFrame frame, ProgramExecutionPlan plan)
    {
        if (!frame.IsBorrowedActivation) return plan.Instructions.Count;
        if (frame.BorrowedActivation is not { EffectLimit: > 0 } receipt || receipt.EffectLimit >= plan.Instructions.Count)
            throw new InvalidOperationException("The borrowed activation has an invalid instruction boundary.");
        return receipt.EffectLimit;
    }
}
