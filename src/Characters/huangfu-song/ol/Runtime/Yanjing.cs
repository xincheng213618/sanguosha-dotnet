using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class ResolveYanjingDescriptor : ProgramOwnerChoiceDescriptor<ResolveYanjingDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveYanjing;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Damage,
        static (_, context) => context.PublicControlValue(8));
    public override ProgramFactRequirements FactRequirements => new(Triggered: ProgramTrackedFact.ActualDiscardRecoveryPhase);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.TurnStartBeforeNormalFlow)];
}

internal sealed record YanjingChoice(int Turn, int? Target);

public sealed partial record ProgramSkillFrame
{
    internal YanjingChoice? Yanjing { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Yanjing(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IMatchParticipantStateAccess players, IProgramTurnQueries turn,
    CoreGameEngineSkillProgramsEntries damage, IProgramPhaseSkips skips) : IProgramFrameOperation<ResolveYanjingDescriptor>
{
    private const int Order = 924710;
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.ResolveYanjing;
    private const string Skill = "ol:yanjing", Binding = "ignite", Target = "yanjing-target";

    [ProgramCatalogValidation(Order)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op == Op)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == Op))) return;
        if (program.Id != Skill || program.Activations.Count != 0 || program.ViewAs.Count != 0 ||
            program.Modifiers.Count != 0 || program.Triggers is not
            [{ Id: Binding, Window: SkillProgramTriggerWindow.TurnStartBeforeNormalFlow,
               Subject: SkillProgramTriggerSubject.Owner, TurnOwnerScope: SkillProgramTurnOwnerScope.Own,
               Optional: true, IsSkillInvocation: true, MarkerCost: null, UsageLimit: null, UsageScope: null,
               DynamicUsageLimit: null, Condition.Kind: SkillProgramTriggerConditionKind.Always,
               Effects: [{ Op: Op, Target: SkillProgramEffectTarget.Owner }] }])
            throw new InvalidOperationException($"{path}: Yanjing requires a single optional owner Preparation.");
    }

    private bool Current(ProgramSkillFrame frame) =>
        frame is { SkillId: Skill, TriggerId: Binding, InstructionIndex: 1,
            WindowContext: { Window: SkillProgramTriggerWindow.TurnStartBeforeNormalFlow } context } &&
        frame.OwnerSeat == turn.TurnOwnerSeat && context.OwnerSeat == frame.OwnerSeat &&
        frames.ParentOf(frame.Id)?.Id == context.ParentFrameId && frame.GameplayHash == content.Skill(Skill).Program!.GameplayHash;

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, Order, Op)]
    internal bool Eligible(ProgramTriggerLegalityContext gate) => gate.OwnerSeat == turn.TurnOwnerSeat &&
        players.Players.Any(p => p.IsAlive && p.Seat != gate.OwnerSeat);

    private PromptChoice[] Options(ProgramSkillFrame frame) => players.Players
        .Where(p => p.IsAlive && p.Seat != frame.OwnerSeat)
        .Select(p => new PromptChoice(new(FormattableString.Invariant($"{Target}.{frame.Id}.{p.Seat}")), p.Name,
            [], [p.Seat], new Dictionary<string, string> { ["program-action"] = Target })).ToArray();

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (!Current(frame) || frame.Yanjing is not null)
            throw new InvalidOperationException("Yanjing lost its original Preparation.");
        var options = Options(frame);
        if (options.Length == 0) return SkillProgramStepOutcome.Continue;
        var skill = content.Skill(Skill);
        frames.ReplaceTop(frame with { Yanjing = new(turn.TurnNumber, null) });
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, "选择一名其他角色，对其造成1点火焰伤害。",
            [], options.Select(c => c.Targets.Single()).ToArray(), frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = options,
            SkillPrompt = new(Skill, skill.Name, skill.Name, skill.Description)
        }, players.At(frame.OwnerSeat).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramAiChoice(Op)]
    internal PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame) =>
        prompt.Choices.OrderBy(c => players.At(c.Targets.Single()).Hp).First();

    [ProgramAnswer(Target)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { Yanjing: { Target: null } state } frame ||
            !Current(frame) || state.Turn != turn.TurnNumber ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Skill } prompt || prompt.PlayerSeat != frame.OwnerSeat ||
            Options(frame).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            supplied.Cards.Count != 0 || !choice.Targets.SequenceEqual(supplied.Targets) ||
            !choice.Parameters.SequenceEqual(supplied.Parameters))
            throw new InvalidOperationException("Yanjing needs one other living player from the original offer.");
        prompts.Clear();
        var target = choice.Targets.Single();
        frames.ReplaceTop(frame = frame with { Yanjing = state with { Target = target } });
        damage.BeginProgramSkillDamage(frame, target, 1, nature: DamageNature.Fire);
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long id)
    {
        if (frames.Top is not ProgramSkillFrame { Yanjing: { Target: { } target } state } frame || frame.Id != id) return false;
        if (frame.AttackAttempt is not null) return true;
        if (!Current(frame) || state.Turn != turn.TurnNumber)
            throw new InvalidOperationException("Yanjing cannot issue phase skips outside its Preparation.");
        // Read X only on damage return, including any dying and rescue decisions.
        skips.Schedule(frame, target, Math.Max(0, players.At(target).Hp));
        frames.ReplaceTop(frame with { Yanjing = null });
        frames.AdvanceProgram(id);
        return true;
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    internal bool Drain(ProgramSkillFrame frame) => frame.Yanjing?.Target is not null;
}
