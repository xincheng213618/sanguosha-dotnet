namespace CardGame.Core;

internal interface IProgramDamageAdjustment
{
    void AdjustCurrentDamage(ProgramSkillFrame frame, int delta);
}

internal sealed record PaidDamageAdjustment(long WindowId, int AdjustmentIndex, int Amount);

public sealed partial record ProgramSkillFrame
{
    [System.Text.Json.Serialization.JsonIgnore]
    internal PaidDamageAdjustment? PaidDamageAdjustment { get; init; }
}

[ProgramRuntimeModule]
internal sealed class PaidDamageAdjustmentRuntime(IProgramRuntimeFrames frames, IProgramContentQueries content)
{
    // Only the immediately following increase is paid. A later skill grant still needs a living owner.
    [ProgramRuleObserver(ProgramRulePhase.AfterEvent, 7101)]
    internal void CaptureLoss(ProgramSkillHpLostEvent loss)
    {
        if (frames.Top is not ProgramSkillFrame { WindowContext: { Window: SkillProgramTriggerWindow.BeforeDamageApplied } window } frame ||
            frame.Id != loss.FrameId || frame.SkillId != loss.SkillId || frame.OwnerSeat != loss.TargetSeat ||
            window.SourceSeat != loss.TargetSeat || window.Amount != loss.Amount || loss.Amount <= 0)
            return;
        var plan = ProgramInstructionResolver.Default.Resolve(frame, content.Skill(frame.SkillId).Program!);
        var index = frame.InstructionIndex;
        if (index > 0 && index < plan.Instructions.Count &&
            plan.Instructions[index - 1] is { Op: SkillProgramEffectOp.LoseHp, Target: SkillProgramEffectTarget.Owner,
                AmountExpression.Op: "windowAmount" } &&
            plan.Instructions[index] is { Op: SkillProgramEffectOp.AdjustCurrentDamage, AmountExpression.Op: "windowAmount",
                Condition.Kind: SkillProgramConditionKind.Always })
            frames.ReplaceTop(frame with { PaidDamageAdjustment = new(window.ParentFrameId, index, loss.Amount) });
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, 7101)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, 7101)]
    internal bool MayApplyPaidIncrease(ProgramSkillFrame frame) =>
        frame.PaidDamageAdjustment is { } paid && frame.InstructionIndex == paid.AdjustmentIndex &&
        frame.WindowContext is { Window: SkillProgramTriggerWindow.BeforeDamageApplied } context &&
        frames.ParentOf(frame.Id) is BeforeDamageProgramWindowFrame { Prevented: false } parent &&
        parent.Id == paid.WindowId && parent.Id == context.ParentFrameId && parent.Amount == paid.Amount &&
        context.Amount == paid.Amount && parent.SourceSeat == frame.OwnerSeat && parent.TargetSeat == context.TargetSeat;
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
    public override bool AllowsDeadTarget(in ProgramEffectContinuationContext context) =>
        context.Frame.PaidDamageAdjustment is { } paid && context.Frame.InstructionIndex == paid.AdjustmentIndex + 1 &&
        context.Frame.WindowContext?.ParentFrameId == paid.WindowId && context.Effect.AmountExpression?.Op == "windowAmount";
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Damage,
        static (effect, context) => context.AdjustDamageReceived(effect));

    internal static int Delta(SkillProgramEffect effect, int pendingAmount) =>
        effect.AmountExpression is null ? effect.Amount : pendingAmount;

    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target", "amount", "amountExpr", "condition");
        var expression = reader.AmountExpression();
        if (expression is { Op: not "windowAmount" })
            throw new InvalidOperationException($"Invalid skill program at {reader.Path}.amountExpr: only the pending windowAmount can be added.");
        var delta = expression is null ? reader.RequiredInt("amount") : 0;
        if (expression is null && (delta == 0 || delta is < -20 or > 20))
            throw new InvalidOperationException($"Invalid skill program at {reader.Path}.amount: requires a nonzero amount in -20..20.");
        var effect = new SkillProgramEffect(Op, FilterBoundCardsProgramOperationDescriptor.Owner(reader), delta, reader.Condition())
            { AmountExpression = expression };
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
        var delta = AdjustCurrentDamageDescriptor.Delta(effect, frame.WindowContext?.Amount ?? 0);
        host.GetCapability<IProgramDamageAdjustment>().AdjustCurrentDamage(frame, delta);
        return SkillProgramStepOutcome.Continue;
    }
}
