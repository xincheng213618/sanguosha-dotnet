namespace CardGame.Core;

internal sealed class DiscardOwnerAndDamageSourceDescriptor : ProgramOwnerChoiceDescriptor<DiscardOwnerAndDamageSourceDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.DiscardOwnerAndDamageSource;

    [ProgramCatalogValidation(925660)]
    internal static void Validate(string path, SkillProgram program)
    {
        const SkillProgramEffectOp pair = SkillProgramEffectOp.DiscardOwnerAndDamageSource;
        const string id = "ol:map-zangke";
        if (program.Id != id && !program.Triggers.Any(t => t.Effects.Any(e => e.Op == pair)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == pair))) return;
        if (program.Id != id || program.Activations.Count != 0 || program.Triggers is not
            [{ Id: "pair", Window: SkillProgramTriggerWindow.AfterDamageApplied, Subject: SkillProgramTriggerSubject.Owner,
               DamageOccurrence: SkillProgramDamageOccurrence.PerDamage, Optional: true, IsSkillInvocation: true,
               MarkerCost: null, UsageLimit: null, UsageScope: null, DynamicUsageLimit: null,
               Condition.Kind: SkillProgramTriggerConditionKind.Always,
               Effects: [{ Op: pair, Target: SkillProgramEffectTarget.Owner }] }])
            throw new InvalidOperationException($"{path}: the optional paired discard needs the original damaged owner and source.");
    }

    public override ProgramContextCapability RequiredCapabilities => ProgramContextCapability.Damage;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.SelectTargets,
        static (_, context) => context.PublicControlValue(1));
    public override ProgramFactRequirements FactRequirements => new(Triggered: ProgramTrackedFact.NativeLogicalDiscard |
        ProgramTrackedFact.NativeProgramDiscardSource);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.AfterDamageApplied)];
}
