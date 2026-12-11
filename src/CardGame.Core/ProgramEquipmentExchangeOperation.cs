namespace CardGame.Core;

internal sealed class ExchangeSelectedTargetEquipmentProgramOperationDescriptor : ProgramOperationDescriptorBase
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ExchangeSelectedTargetEquipment;
    public override ISkillProgramEffectHandler Handler { get; } = new ExchangeSelectedTargetEquipmentSkillProgramEffectHandler();
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.ExchangeSelectedTargetHands,
        static (_, _) => { });
    public override SkillProgramEffect Parse(ProgramOperationNodeReader r)
    {
        r.AllowOnly("op", "target", "condition", "targetKind");
        var target = FilterBoundCardsProgramOperationDescriptor.Owner(r);
        var kind = r.Has("targetKind") ? r.RequiredEnum<SkillProgramTargetKind>("targetKind") : (SkillProgramTargetKind?)null;
        if (kind is not (null or SkillProgramTargetKind.LivingPairDistinct))
            throw new InvalidOperationException($"Invalid skill program at {r.Path}.targetKind: expected livingPairDistinct.");
        var effect = new SkillProgramEffect(Op, target, 0, r.Condition(), targetKind: kind);
        RequireAlways(effect, r.Path);
        return effect;
    }
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new ReadTargetSet(2, 2)];
}

public sealed class ExchangeSelectedTargetEquipmentSkillProgramEffectHandler : ISkillProgramEffectHandler
{
    public SkillProgramEffectOp Op => SkillProgramEffectOp.ExchangeSelectedTargetEquipment;
    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame,
        int targetSeat, ISkillProgramEffectHost host) => host.ExchangeSelectedTargetEquipment(frame, effect.TargetKind);
}
