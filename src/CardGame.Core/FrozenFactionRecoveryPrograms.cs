namespace CardGame.Core;

public sealed record FrozenFactionRecoveryReceipt(int InstructionIndex, long DyingFrameId, bool DrawIssued = false);
public sealed record FrozenFactionRecoveryCapturedEvent(long FrameId, CardConversionSource Source,
    long DyingFrameId, int FactionCount, int GameDamagePoints) : IGameEvent;
public sealed record FrozenFactionHandDrawIssuedEvent(long FrameId, int OwnerSeat, int FactionCount, int DrawCount) : IGameEvent;
internal interface IFrozenFactionRecoveryProgramHost
{
    void FreezeLivingFactionRecovery(ProgramSkillFrame frame, bool captureDamagePoints);
    void DrawToFrozenFactionCount(ProgramSkillFrame frame);
}
internal abstract class FrozenFactionRecoveryDescriptor : ProgramOperationDescriptorBase
{
    public override SkillProgramEffect Parse(ProgramOperationNodeReader r)
    {
        r.AllowOnly("op", "target");
        return new(Op, FilterBoundCardsProgramOperationDescriptor.Owner(r), 0,
            new(SkillProgramConditionKind.Always, 0, []));
    }
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect e) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.SelfDyingResponse)];
}
internal sealed class FreezeLivingFactionRecoveryDescriptor : FrozenFactionRecoveryDescriptor
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.FreezeLivingFactionRecovery;
    public override ISkillProgramEffectHandler Handler { get; } = new FreezeLivingFactionRecoveryHandler();
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.RecoverTo,
        static (effect, c) =>
        {
            c.RecoverTo(new(SkillProgramEffectOp.RecoverTo, SkillProgramEffectTarget.Owner, 0,
                new(SkillProgramConditionKind.Always, 0, []), numberExpression: SkillProgramNumberExpression.LivingFactionCount,
                minimumValue: 1, clampToMaxHp: true));
            // The frozen history is unknown to a draft estimate. Preserve the
            // old conservative one-turnover prior, formerly priced by the tail op.
            if (effect.BooleanValue is not false)
                c.TurnOver(new(SkillProgramEffectOp.TurnOver, SkillProgramEffectTarget.Owner, 0,
                    new(SkillProgramConditionKind.Always, 0, [])));
        });

    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target", "captureDamagePoints");
        return new(Op, FilterBoundCardsProgramOperationDescriptor.Owner(reader), 0,
            new(SkillProgramConditionKind.Always, 0, []),
            booleanValue: reader.Has("captureDamagePoints") ? reader.RequiredBool("captureDamagePoints") : null);
    }

    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect e) =>
        e.BooleanValue is false
            ? [.. base.Resources(e), new CreateNumberBinding(FrozenFactionRecoveryComposition.FactionNumber)]
            : [.. base.Resources(e), new CreateNumberBinding(FrozenFactionRecoveryComposition.FactionNumber),
            new CreateNumberBinding(FrozenFactionRecoveryComposition.DamageNumber)];
}
internal sealed class DrawToFrozenFactionCountDescriptor : FrozenFactionRecoveryDescriptor
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.DrawToFrozenFactionCount;
    public override ISkillProgramEffectHandler Handler { get; } = new DrawToFrozenFactionCountHandler();
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, c) => c.Draw(new(SkillProgramEffectOp.Draw, SkillProgramEffectTarget.Owner, 3,
            new(SkillProgramConditionKind.Always, 0, []))));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect e) =>
        [.. base.Resources(e), new ReadNumberBinding(FrozenFactionRecoveryComposition.FactionNumber)];
}
public sealed class FreezeLivingFactionRecoveryHandler : ISkillProgramEffectHandler
{
    public SkillProgramEffectOp Op => SkillProgramEffectOp.FreezeLivingFactionRecovery;
    public SkillProgramStepOutcome Execute(SkillProgramEffect e, ProgramSkillFrame f, int s, ISkillProgramEffectHost h)
    { h.GetCapability<IFrozenFactionRecoveryProgramHost>().FreezeLivingFactionRecovery(f, e.BooleanValue is not false); return SkillProgramStepOutcome.Continue; }
}
public sealed class DrawToFrozenFactionCountHandler : ISkillProgramEffectHandler
{
    public SkillProgramEffectOp Op => SkillProgramEffectOp.DrawToFrozenFactionCount;
    public SkillProgramStepOutcome Execute(SkillProgramEffect e, ProgramSkillFrame f, int s, ISkillProgramEffectHost h)
    { h.GetCapability<IFrozenFactionRecoveryProgramHost>().DrawToFrozenFactionCount(f); return SkillProgramStepOutcome.Continue; }
}
internal static class FrozenFactionRecoveryComposition
{
    internal const string FactionNumber = "faction-count",DamageNumber = "game-damage-points";

    internal static void Validate(string path, IReadOnlyList<SkillProgramEffect> effects,
        SkillProgramTriggerWindow window, SkillProgramTriggerSubject? subject,
        SkillUsageScope? usageScope, int? usageLimit)
    {
        if (!effects.Any(e => e.Op is SkillProgramEffectOp.FreezeLivingFactionRecovery or SkillProgramEffectOp.DrawToFrozenFactionCount)) return;
        if (window != SkillProgramTriggerWindow.SelfDyingResponse || subject != SkillProgramTriggerSubject.Owner ||
            usageScope != SkillUsageScope.Game || usageLimit != 1 || effects.Count < 2 ||
            effects[0].Op != SkillProgramEffectOp.FreezeLivingFactionRecovery ||
            effects[1].Op != SkillProgramEffectOp.DrawToFrozenFactionCount ||
            effects.Skip(2).Any(e => e.Op is SkillProgramEffectOp.FreezeLivingFactionRecovery or SkillProgramEffectOp.DrawToFrozenFactionCount))
            throw new InvalidOperationException($"Invalid skill program at {path}: frozen faction recovery requires one game-limited own dying recover/draw prefix.");
        if (effects[0].BooleanValue is not false && (effects.Count != 3 ||
            effects[2] is not { Op: SkillProgramEffectOp.TurnOver, Target: SkillProgramEffectTarget.Owner, TargetReference: null,
                Condition: { Kind: SkillProgramConditionKind.Expression, Expression: { Op: ">", Args:
                    [{ Op: "number", Name: FactionNumber }, { Op: "number", Name: DamageNumber }] } } }))
            throw new InvalidOperationException($"Invalid skill program at {path}: frozen faction recovery with damage points requires the faction-versus-damage turnover.");
    }
}
