namespace CardGame.Core;

internal sealed record RandomDeckEquipmentMovementReturn(long UseFrameId, IReadOnlyList<CardMovementBatchContext> Batches);

internal interface IDeckEquipmentProgramHost
{
    SkillProgramStepOutcome UseRandomDeckEquipment(ProgramSkillFrame frame, int targetSeat, string resultBind);
    void GrantRandomSkillAndSuitShield(ProgramSkillFrame frame, int targetSeat, IReadOnlyList<string> skills, Suit suit);
}

internal sealed class UseRandomDeckEquipmentDescriptor : ProgramOperationDescriptorBase
{
    internal const string Missing = "missing", Unavailable = "unavailable", Used = "used";

    public override SkillProgramEffectOp Op => SkillProgramEffectOp.UseRandomDeckEquipment;
    public override ISkillProgramEffectHandler Handler { get; } = new UseRandomDeckEquipmentHandler();
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Recover, static (_, _) => { });
    public override SkillProgramEffect Parse(ProgramOperationNodeReader r)
    {
        r.AllowOnly("op", "target", "resultBind", "targetRef", "condition", "sourceBind", "outcomeBind");
        var target = r.RequiredEnum<SkillProgramEffectTarget>("target");
        if (target != SkillProgramEffectTarget.Owner) throw new InvalidOperationException("Random deck equipment uses an owner placeholder and the selected participant.");
        var condition = r.Condition();
        if (condition.Kind is not (SkillProgramConditionKind.Always or SkillProgramConditionKind.ChoiceIs)) throw new InvalidOperationException("Random deck equipment requires an unconditional or exact choice branch.");
        var recipient = r.Has("targetRef") ? r.RequiredParticipantReference("targetRef") : null;
        if (recipient is not null && recipient.Kind != ProgramParticipantRef.Owner)
            throw new InvalidOperationException("Owner-origin random equipment requires an owner reference.");
        var result = r.RequiredIdentifier("resultBind");
        var source = r.OptionalIdentifier("sourceBind");
        var outcome = r.OptionalIdentifier("outcomeBind");
        if ((source is null) != (outcome is null) || source is not null &&
            (recipient is not null || condition.Kind != SkillProgramConditionKind.Always ||
             source == result || outcome == result || outcome == source))
            throw new InvalidOperationException("Slot-matched equipment requires an unconditional selected other, an abolished slot and distinct card and outcome bindings.");
        return new(Op, target, 0, condition, sourceBind: source, resultBind: result, targetReference: recipient)
            { OutcomeBind = outcome };
    }
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect e) =>
        e.SourceBind is { } slot ?
            [new ReadSelectedTarget(), new RequireSelectedTargetKind(SkillProgramTargetKind.OtherLiving),
             new ReadAbolishedEquipmentSlot(slot), new CreateCardSet(e.ResultBind!, 1, false, true),
             new CreateChoiceResult(e.OutcomeBind!, [Missing, Unavailable, Used])] :
        e.TargetReference is null ? [new ReadSelectedTarget(), new CreateCardSet(e.ResultBind!, 1, false, true)] :
            [new CreateCardSet(e.ResultBind!, 1, false, true)];
}

internal sealed class GrantRandomSkillAndSuitShieldDescriptor : ProgramOperationDescriptorBase
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.GrantRandomSkillAndSuitShield;
    public override ISkillProgramEffectHandler Handler { get; } = new GrantRandomSkillAndSuitShieldHandler();
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GrantSkills, static (e, c) => c.GrantSkills(e));
    public override SkillProgramEffect Parse(ProgramOperationNodeReader r)
    {
        r.AllowOnly("op", "target", "skillIds", "suits", "condition");
        var target = r.RequiredEnum<SkillProgramEffectTarget>("target");
        var suits = r.RequiredEnumArray<Suit>("suits");
        var skills = r.RequiredIdentifierArray("skillIds");
        if (target != SkillProgramEffectTarget.SelectedTarget || suits.Count != 1 || suits[0] == Suit.None || skills.Count == 0 || skills.Distinct().Count() != skills.Count)
            throw new InvalidOperationException("Random skill/shield requires one selected participant, one real suit and a distinct nonempty skill pool.");
        var e = new SkillProgramEffect(Op, target, 0, r.Condition(), skillIds: skills, suits: suits);
        RequireAlways(e, r.Path);
        return e;
    }
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect e) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.OwnerDied), new ReadSelectedTarget()];
}

public sealed class UseRandomDeckEquipmentHandler : ISkillProgramEffectHandler
{
    public SkillProgramEffectOp Op => SkillProgramEffectOp.UseRandomDeckEquipment;
    public SkillProgramStepOutcome Execute(SkillProgramEffect e, ProgramSkillFrame f, int seat, ISkillProgramEffectHost h) =>
        h.GetCapability<IDeckEquipmentProgramHost>().UseRandomDeckEquipment(f,
            e.TargetReference?.Kind == ProgramParticipantRef.Owner ? f.OwnerSeat : f.SelectedTargetSeats.Single(), e.ResultBind!);
}
public sealed class GrantRandomSkillAndSuitShieldHandler : ISkillProgramEffectHandler
{
    public SkillProgramEffectOp Op => SkillProgramEffectOp.GrantRandomSkillAndSuitShield;
    public SkillProgramStepOutcome Execute(SkillProgramEffect e, ProgramSkillFrame f, int seat, ISkillProgramEffectHost h)
    {
        h.GetCapability<IDeckEquipmentProgramHost>().GrantRandomSkillAndSuitShield(f, seat, e.SkillIds, e.Suits[0]);
        return SkillProgramStepOutcome.Continue;
    }
}
