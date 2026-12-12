namespace CardGame.Core;

internal sealed class ClaimDyingDamageCardsDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ClaimDyingDamageCards;
    public override ISkillProgramEffectHandler Handler => this;
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.ClaimDamageCards,
        static (_, context) => context.PublicControlValue(1));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.DyingEntering)];

    [ProgramCatalogValidation(925710)]
    internal static void Validate(string path, SkillProgram program)
    {
        const SkillProgramEffectOp claim = SkillProgramEffectOp.ClaimDyingDamageCards;
        const string id = "ol:map-xuantu";
        if (program.Id != id && !program.Triggers.Any(t => t.Effects.Any(e => e.Op == claim)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == claim))) return;
        if (program.Id != id || program.Activations.Count != 0 || program.Triggers is not
            [{ Id: "claim", Window: SkillProgramTriggerWindow.DyingEntering, Subject: SkillProgramTriggerSubject.Any,
               Optional: false, IsSkillInvocation: true, MarkerCost: null, UsageScope: SkillUsageScope.Turn,
               UsageLimit: 1, DynamicUsageLimit: null, Condition.Kind: SkillProgramTriggerConditionKind.Always,
               Effects: [{ Op: claim, Target: SkillProgramEffectTarget.Owner }] }])
            throw new InvalidOperationException($"{path}: Xuantu requires a mandatory once-per-turn claim at any dying entry.");
    }

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host)
    {
        host.GetCapability<IProgramDamageCardClaims>().ClaimDying(frame, new($"skill-program.{frame.SkillId}.ClaimDamageCards"));
        return host.GetCapability<IBoundCardMovementContinuationHost>().AwaitBoundCardMovements(frame.Id, frame.OwnerSeat);
    }
}
