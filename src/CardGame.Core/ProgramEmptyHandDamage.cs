namespace CardGame.Core;

internal sealed class IncreaseDamageToEmptyHandDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.IncreaseDamageToEmptyHand;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramContextCapability RequiredCapabilities => ProgramContextCapability.PendingDamage;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Damage,
        static (_, context) => context.PublicControlValue(1));
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.BeforeDamageApplied)];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host)
    {
        if (frame.WindowContext is not { Window: SkillProgramTriggerWindow.BeforeDamageApplied, Amount: > 0,
                TargetSeat: { } recipient } || targetSeat != frame.OwnerSeat)
            throw new InvalidOperationException("An empty-hand damage increase requires a pending damage recipient.");

        // Read after any preceding movement windows, including draws caused by losing equipment.
        if (host.GetCapability<ISkillProgramExecutionHost>().GetActor(recipient) is { IsAlive: true, Context.HandCount: 0 })
            host.GetCapability<IProgramDamageAdjustment>().AdjustCurrentDamage(frame, 1);
        return SkillProgramStepOutcome.Continue;
    }
}
