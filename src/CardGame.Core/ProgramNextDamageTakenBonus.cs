namespace CardGame.Core;

internal sealed class GrantNextDamageTakenBonusDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.GrantNextDamageTakenBonus;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(
        ProgramOperationAiSemantic.GrantTurnRuleModifier, static (_, _) => { });

    public override SkillProgramEffect Parse(ProgramOperationNodeReader r)
    {
        r.AllowOnly("op", "target", "targetRef", "amount", "condition");
        var recipient = r.RequiredParticipantReference("targetRef");
        if (recipient.Kind != ProgramParticipantRef.EventSource)
            throw new InvalidOperationException($"{r.Path}: the next damage bonus requires the movement source.");
        return new(Op, FilterBoundCardsProgramOperationDescriptor.Owner(r), DrawProgramOperationDescriptor.Amount(r, 20), r.Condition(),
            targetReference: recipient);
    }

    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardsMoved)];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame,
        int targetSeat, ISkillProgramEffectHost host)
    {
        host.GetCapability<IActualTurnNextDamage>().Grant(frame,
            host.ResolveParticipant(frame, effect.TargetReference!), effect.Amount);
        return SkillProgramStepOutcome.Continue;
    }
}
