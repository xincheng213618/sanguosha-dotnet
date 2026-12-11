namespace CardGame.Core;

internal interface IProgramDamageAdjustment
{
    void AdjustCurrentDamage(ProgramSkillFrame frame, int delta);
}

internal sealed record ProgramPendingDamageAiContext(
    int Amount, int? SourceSeat, int TargetSeat, Func<int, double> ScoreDamage, Func<int, SkillProgramAiHint, double> ScoreTarget)
{
    internal double ScoreAdjustment(int delta) =>
        ScoreDamage(Math.Max(0, checked(Amount + delta))) - ScoreDamage(Amount);

    internal bool TryScoreDraw(SkillProgramEffect effect, int count, out int? recipient, out double score)
    {
        recipient = null;
        score = 0;
        if (effect.TargetReference?.Kind is not (ProgramParticipantRef.EventSource or ProgramParticipantRef.EventTarget))
            return false;
        recipient = effect.TargetReference.Kind == ProgramParticipantRef.EventSource ? SourceSeat : TargetSeat;
        if (recipient is { } seat)
            score = ScoreTarget(seat, new(0, 0, 0, count, 0, 0, false, false));
        return true;
    }
}

internal sealed class AdjustCurrentDamageDescriptor : ProgramOperationDescriptorBase
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.AdjustCurrentDamage;
    public override ISkillProgramEffectHandler Handler { get; } = new AdjustCurrentDamageHandler();
    public override ProgramContextCapability RequiredCapabilities => ProgramContextCapability.PendingDamage;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Damage,
        static (effect, context) => context.AdjustDamageReceived(effect.Amount));

    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target", "amount", "condition");
        var delta = reader.RequiredInt("amount");
        if (delta == 0 || delta is < -20 or > 20)
            throw new InvalidOperationException($"Invalid skill program at {reader.Path}.amount: requires a nonzero amount in -20..20.");
        var effect = new SkillProgramEffect(Op, FilterBoundCardsProgramOperationDescriptor.Owner(reader), delta, reader.Condition());
        if (effect.Condition.Kind != SkillProgramConditionKind.ChoiceIs)
            RequireAlways(effect, reader.Path);
        return effect;
    }

    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) => [];

    internal static void ValidateComposition(string path, IReadOnlyList<SkillProgramEffect> effects)
    {
        var adjustments = effects.Where(effect => effect.Op == SkillProgramEffectOp.AdjustCurrentDamage)
            .Select(effect => effect.Condition).ToArray();
        if (adjustments.Length <= 1)
            return;
        var source = adjustments[0].SourceBind;
        if (adjustments.Any(condition => condition.Kind != SkillProgramConditionKind.ChoiceIs || condition.SourceBind != source) ||
            adjustments.Select(condition => condition.OptionId).Distinct(StringComparer.Ordinal).Count() != adjustments.Length)
            throw new InvalidOperationException($"Invalid skill program at {path}: multiple damage adjustments require distinct options of the same choice.");
    }
}

internal sealed class AdjustCurrentDamageHandler : ISkillProgramEffectHandler
{
    public SkillProgramEffectOp Op => SkillProgramEffectOp.AdjustCurrentDamage;

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host)
    {
        host.GetCapability<IProgramDamageAdjustment>().AdjustCurrentDamage(frame, effect.Amount);
        return SkillProgramStepOutcome.Continue;
    }
}
