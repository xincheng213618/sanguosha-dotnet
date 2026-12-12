using CardGame.Core.EngineOwners;

namespace CardGame.Core;

// The activation still consumes its ordinary use. Only the allowance changes.
internal sealed class AddPhaseUseDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.AddPhaseUse;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationAiPolicy AiPolicy { get; } =
        new(ProgramOperationAiSemantic.ChooseOption, static (_, context) => context.PublicControlValue(1));

    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target", "maximum", "condition");
        var maximum = reader.RequiredInt("maximum");
        if (maximum is < 2 or > 20)
            throw new InvalidOperationException($"Invalid skill program at {reader.Path}.maximum: expected 2 to 20.");
        return new(Op, FilterBoundCardsProgramOperationDescriptor.Owner(reader), maximum, reader.Condition());
    }

    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) => [];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host)
    {
        host.GetCapability<IPhaseUseBonuses>().Add(frame, effect);
        return SkillProgramStepOutcome.Continue;
    }

    internal static string Key(string group) => $"extra-phase-use:{group}";
}

internal interface IPhaseUseBonuses : IProgramRuntimeOperations
{
    void Add(ProgramSkillFrame frame, SkillProgramEffect effect);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class PhaseUseBonuses(IKernelSkillRuntimeStateAccess state, IProgramBindingFacts bindings,
    IProgramRuntimeEvents events) : IPhaseUseBonuses
{
    public void Add(ProgramSkillFrame frame, SkillProgramEffect effect)
    {
        var plan = ProgramInstructionResolver.Default.Resolve(frame, bindings.Skill(frame.SkillId).Program!);
        if (plan.Activation is not { UsesPerPhase: { } initial } activation ||
            plan.GetPausedInstruction(frame.InstructionIndex).Effect != effect || effect.Amount <= initial)
            throw new InvalidOperationException("A bonus needs the original phase-limited activation.");
        var key = AddPhaseUseDescriptor.Key(activation.UsageGroup);
        var usage = state._skillRuntimeState;
        if (usage.TryConsumeUsage(frame.OwnerSeat, frame.SkillId, key, SkillUsageScope.Phase, effect.Amount - initial))
            events.AdvanceFact(new SkillUsageConsumedEvent(frame.OwnerSeat, frame.SkillId, key, SkillUsageScope.Phase,
                usage.GetUsage(frame.OwnerSeat, frame.SkillId, key, SkillUsageScope.Phase)));
    }
}

[ProgramSelectionModule(ProgramSelectionStage.PhaseLimit, 40, SkillProgramEffectOp.AddPhaseUse)]
internal sealed class ExtraPhaseUseLimit : IProgramSelectionPhaseLimitProvider
{
    public int? GetLimit(ProgramSelectionContext context, IProgramSelectionQueries queries) =>
        context.Activation.UsesPerPhase + queries.Get<IProgramSelectionPhaseLimitState>().PhaseUsage(
            context.OwnerSeat, context.SkillId, AddPhaseUseDescriptor.Key(context.Activation.UsageGroup));
}
