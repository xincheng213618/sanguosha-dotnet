namespace CardGame.Core;

internal sealed class ScheduleAdditionalEndingPhasesDescriptor : ProgramOperationDescriptorBase
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ScheduleAdditionalEndingPhases;
    public override ISkillProgramEffectHandler Handler { get; } = new ScheduleAdditionalEndingPhasesHandler();
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.InsertPhase,
        static (effect, context) => context.InsertPhase(effect));

    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target", "phases", "condition");
        var target = reader.RequiredEnum<SkillProgramEffectTarget>("target");
        var phases = reader.RequiredEnumArray<TurnPhase>("phases");
        if (target != SkillProgramEffectTarget.Owner ||
            phases is not ([TurnPhase.Draw] or [TurnPhase.Play] or [TurnPhase.Draw, TurnPhase.Play]))
            throw new InvalidOperationException($"Invalid skill program at {reader.Path}: an additional Ending grant requires the owner and Draw, Play, or Draw followed by Play.");
        return new(Op, target, 0, reader.Condition()) { AdditionalEndingPhases = phases };
    }

    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.TurnEnding), new RequireOwnTurnBoundary()];

    public override ProgramFactRequirements FactRequirementsFor(SkillProgramEffect effect) =>
        new(Triggered: ProgramTrackedFact.ActualPhaseEnd);
}

internal sealed class ScheduleAdditionalEndingPhasesHandler : ISkillProgramEffectHandler
{
    public SkillProgramEffectOp Op => SkillProgramEffectOp.ScheduleAdditionalEndingPhases;

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int target,
        ISkillProgramEffectHost host)
    {
        host.GetCapability<IProgramAdditionalEndingPhaseSchedule>().Queue(frame,
            effect.AdditionalEndingPhases ?? throw new InvalidOperationException("An additional Ending grant has no phases."));
        return SkillProgramStepOutcome.Continue;
    }
}

internal sealed class SkipTurnPhasesProgramOperationDescriptor : ProgramOperationDescriptorBase
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.SkipTurnPhases;
    public override ISkillProgramEffectHandler Handler { get; } = new SkipTurnPhasesSkillProgramEffectHandler();
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Automatic;
    public override ProgramContextCapability RequiredCapabilities => ProgramContextCapability.PhaseSubstitution;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.InsertPhase,
        static (_, _) => { });

    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target", "phases", "condition");
        var target = reader.RequiredEnum<SkillProgramEffectTarget>("target");
        var phases = reader.RequiredEnumArray<SkillProgramTurnPhase>("phases");
        if (target != SkillProgramEffectTarget.Owner || phases.Count == 0 ||
            phases.Distinct().Count() != phases.Count)
            throw new InvalidOperationException($"Invalid skill program at {reader.Path}: phase substitution requires an owner and distinct phases.");
        var effect = new SkillProgramEffect(Op, target, 0, reader.Condition(), skippedPhases: phases);
        return effect;
    }

    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) => [];
}

// Active instructions opting into a normal, counted zero-material Slash must
// validate their own paid state before the native issuer checks targets again.
internal interface ICountedPlayVirtualSlash
{
    bool CanIssueSlash(ProgramSkillFrame frame);
}

internal sealed class UseVirtualCardProgramOperationDescriptor : ProgramOperationDescriptorBase
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.UseVirtualCard;
    public override ISkillProgramEffectHandler Handler { get; } = new UseVirtualCardSkillProgramEffectHandler();
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Automatic;
    public override ProgramContextCapability RequiredCapabilities => ProgramContextCapability.VirtualSlashUse;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.UseSelectedCardsAs,
        static (effect, context) => context.VirtualSlash(effect));

    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target", "outputKind", "targetRestriction", "condition", "useCardActionWindows", "resultBind");
        var target = reader.RequiredEnum<SkillProgramEffectTarget>("target");
        var kind = reader.RequiredEnum<CardKind>("outputKind");
        var restriction = reader.RequiredEnum<SkillProgramCardTargetRestriction>("targetRestriction");
        if (target != SkillProgramEffectTarget.SelectedTarget || kind != CardKind.Slash ||
            restriction is not (SkillProgramCardTargetRestriction.DistanceUnlimitedAgainstTarget or SkillProgramCardTargetRestriction.NormalSlashTarget))
            throw new InvalidOperationException($"Invalid skill program at {reader.Path}: virtual card use currently supports one selected Slash with normal or unlimited distance.");
        var effect = new SkillProgramEffect(Op, target, 0, reader.Condition(), outputKind: kind,
            targetRestriction: restriction, useCardActionWindows: reader.Has("useCardActionWindows") && reader.RequiredBool("useCardActionWindows"),
            resultBind: reader.OptionalIdentifier("resultBind"));
        if (effect.Condition.Kind is not (SkillProgramConditionKind.Always or SkillProgramConditionKind.ChoiceIs))
            throw new InvalidOperationException($"Invalid skill program at {reader.Path}.condition: a virtual card use accepts always or a named-choice branch.");
        return effect;
    }

    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        ProgramCardUseResultResources.Append(effect, [new ReadSelectedTarget()]);
}
