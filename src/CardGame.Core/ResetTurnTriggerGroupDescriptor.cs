namespace CardGame.Core;

internal sealed class ResetTurnTriggerGroupDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResetTurnTriggerGroup;
    public override ISkillProgramEffectHandler Handler => this;
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) => [];
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GrantSkills, static (_, _) => { });

    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target", "skillId", "group", "condition");
        var group = reader.RequiredIdentifier("group");
        if (!char.IsAsciiLetter(group[0]) || group.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-' or '.')))
            throw new InvalidOperationException($"Invalid skill program at {reader.Path}: invalid turn trigger group.");
        return new(Op, FilterBoundCardsProgramOperationDescriptor.Owner(reader), 0, reader.Condition(),
            stateId: group, skillIds: [reader.RequiredIdentifier("skillId")]);
    }

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host)
    {
        host.GetCapability<IProgramTurnTriggerGroups>().Reset(frame.OwnerSeat, effect.SkillIds.Single(), effect.StateId!);
        return SkillProgramStepOutcome.Continue;
    }
}
