using System.Collections.Immutable;
using CardGame.Core.EngineStates.Contracts;

namespace CardGame.Core;

internal sealed class ReduceTurnOwnerHandLimitDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ReduceTurnOwnerHandLimit;
    public override ISkillProgramEffectHandler Handler => this;
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GrantTurnRuleModifier,
        static (_, context) => context.PublicControlValue(1));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.AfterDamageApplied)];
    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int seat,
        ISkillProgramEffectHost host) => host.GetCapability<IProgramFrameOperation<ReduceTurnOwnerHandLimitDescriptor>>().Begin(frame);
}

internal sealed class DrawForTurnPenaltiesDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.DrawForTurnPenalties;
    public override ISkillProgramEffectHandler Handler => this;
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(1));
    public override ProgramFactRequirements FactRequirements => new(Triggered:
        ProgramTrackedFact.NativeLogicalDiscard | ProgramTrackedFact.ActualDiscardRecoveryPhase |
        ProgramTrackedFact.NativeProgramDiscardSource);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.AfterTurnEnded)];
    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int seat,
        ISkillProgramEffectHost host) => host.GetCapability<IProgramFrameOperation<DrawForTurnPenaltiesDescriptor>>().Begin(frame);
}

internal sealed record HengjiangReward(string Instance, string GameplayHash, int Count);

public sealed partial record ActualTurnProgression
{
    // The limit expires before the actual-turn return. One reward remains per issuer.
    internal ImmutableDictionary<int, HengjiangReward>? HengjiangRewards { get; init; }
    internal bool HengjiangOwnerDiscarded { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Hengjiang(IProgramRuntimeFrames frames, IProgramContentQueries content,
    ICoreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess turns,
    IMatchParticipantStateAccess players, IProgramTurnModifiers modifiers,
    IProgramOperationDraws draws, IProgramMovementWindows movements)
    : IProgramFrameOperation<ReduceTurnOwnerHandLimitDescriptor>, IProgramFrameOperation<DrawForTurnPenaltiesDescriptor>
{
    private const string Skill = "card:hengjiang";
    private const int Order = 927300;
    private const SkillProgramEffectOp Reduce = SkillProgramEffectOp.ReduceTurnOwnerHandLimit;
    private const SkillProgramEffectOp Reward = SkillProgramEffectOp.DrawForTurnPenalties;
    private static CardMoveReason DrawReason => new("skill-program.card:hengjiang.draw");
    private ActualTurnProgression Turn => turns._turnProgression;
    private bool Ongoing => Turn.TurnNumber > 0 && Turn.TurnNumber == turns._turnNumber &&
        Turn.OwnerSeat == turns._currentSeat && turns._phase is not (TurnPhase.NotStarted or TurnPhase.Finished);

    [ProgramCatalogValidation(Order)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op is Reduce or Reward)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op is Reduce or Reward))) return;
        if (program.Id != Skill || program.Activations.Count != 0 || program.Triggers is not [
            { Id: "reduce", Window: SkillProgramTriggerWindow.AfterDamageApplied, Subject: SkillProgramTriggerSubject.Owner,
              Optional: true, UsageLimit: null, DamageOccurrence: SkillProgramDamageOccurrence.PerDamagePoint,
              IsSkillInvocation: true, Condition.Kind: SkillProgramTriggerConditionKind.Always, Effects: [{ Op: Reduce }] },
            { Id: "reward", Window: SkillProgramTriggerWindow.AfterTurnEnded, Subject: SkillProgramTriggerSubject.Owner,
              Optional: false, UsageLimit: null, IsSkillInvocation: false, TurnOwnerScope: SkillProgramTurnOwnerScope.AnyLiving,
              Invocation.Source: SkillProgramInvocationSource.AfterTurnEnded, Condition.Kind: SkillProgramTriggerConditionKind.Always,
              Effects: [{ Op: Reward }] }])
            throw new InvalidOperationException($"{path}: Hengjiang requires one offer per damage point and one automatic turn return.");
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.AfterCondition, Order, Reduce)]
    private bool Eligible(ProgramTriggerLegalityContext gate) =>
        Ongoing && players.At(Turn.OwnerSeat).IsAlive && gate.WindowContext?.TargetSeat == gate.OwnerSeat;

    SkillProgramStepOutcome IProgramFrameOperation<ReduceTurnOwnerHandLimitDescriptor>.Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (!Ongoing || !players.At(Turn.OwnerSeat).IsAlive ||
            frame is not { SkillId: Skill, TriggerId: "reduce", InstructionIndex: 1,
                WindowContext: { Window: SkillProgramTriggerWindow.AfterDamageApplied, Amount: > 0 } context } ||
            context.TargetSeat != frame.OwnerSeat || context.OwnerSeat != frame.OwnerSeat ||
            frames.ParentOf(frame.Id) is not DamageTriggerWindowFrame parent || parent.Id != context.ParentFrameId ||
            parent.ParentFrameId != context.DamageFrameId || parent.TriggerWindow != context.Window ||
            parent.TargetSeat != frame.OwnerSeat || parent.Candidates.ElementAtOrDefault(parent.CandidateIndex) is not { } current ||
            current.OccurrenceIndex != context.OccurrenceIndex || current.OwnerSeat != frame.OwnerSeat ||
            current.ProgramId != Skill || current.ProgramTriggerId != "reduce" || current.SkillInstanceId != frame.SkillInstanceId ||
            current.GameplayHash != frame.GameplayHash || frame.GameplayHash != content.Skill(Skill).Program!.GameplayHash)
            throw new InvalidOperationException("Hengjiang lost its original damage point or actual turn.");

        modifiers.Grant(frame, SkillRuleQuery.HandLimit, SkillRuleOperation.Add, -1, affectedSeat: Turn.OwnerSeat);
        var rewards = Turn.HengjiangRewards ?? ImmutableDictionary<int, HengjiangReward>.Empty;
        var count = rewards.GetValueOrDefault(frame.OwnerSeat)?.Count ?? 0;
        turns._turnProgression = Turn with { HengjiangRewards = rewards.SetItem(frame.OwnerSeat,
            new(frame.SkillInstanceId, frame.GameplayHash, count + 1)) };
        return SkillProgramStepOutcome.Continue;
    }

    // Record even an earlier phase's payment. A later Ending can still cause damage.
    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, Order)]
    internal void Discarded(NativeLogicalDiscardInvocationRecordedEvent fact)
    {
        if (fact is not { ActualCount: > 0, Phase: { Kind: ActualDiscardRecoveryPhaseKind.Discard } phase } ||
            !Ongoing || Turn.HengjiangOwnerDiscarded || fact.TurnNumber != Turn.TurnNumber ||
            fact.ActualTurnOwnerSeat != Turn.OwnerSeat || fact.ExecutorSeat != Turn.OwnerSeat ||
            phase.TurnNumber != Turn.TurnNumber || phase.ActorSeat != Turn.OwnerSeat ||
            phase.ActualTurnOwnerSeat != Turn.OwnerSeat) return;
        turns._turnProgression = Turn with { HengjiangOwnerDiscarded = true };
    }

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, Order + 1)]
    internal void Retire(PlayerDiedEvent death)
    {
        if (Turn.HengjiangRewards is { } rewards && rewards.ContainsKey(death.VictimSeat))
            turns._turnProgression = Turn with { HengjiangRewards = rewards.Remove(death.VictimSeat) };
    }

    [ProgramPipelineHook(ProgramPipelinePhase.IncludeTriggerCandidate, Order)]
    internal IReadOnlyList<ProgramTriggerCandidate> Include(CharacterState owner, SkillProgramTriggerWindow window,
        IReadOnlyList<ProgramTriggerCandidate> ordinary)
    {
        if (window != SkillProgramTriggerWindow.AfterTurnEnded) return ordinary;
        var issued = Turn.HengjiangRewards?.GetValueOrDefault(owner.Seat);
        if (issued is null && !ordinary.Any(c => c.SkillId == Skill)) return ordinary;
        var candidates = ordinary.Where(c => c.SkillId != Skill).ToList();
        if (issued is not null && owner.IsAlive)
        {
            var trigger = content.Skill(Skill).Program!.Triggers.Single(t => t.Id == "reward");
            candidates.Add(new(owner.Seat, Skill, trigger.Id, issued.Instance, issued.GameplayHash, trigger.Priority));
        }
        return candidates.AsReadOnly();
    }

    [ProgramIssuedTrigger(Order, ProgramIssuedTriggerMatch.Decision)]
    internal bool? Due(ProgramTriggerCandidate candidate, ProgramSkillWindowContext context)
    {
        if (candidate is not { SkillId: Skill, BindingId: "reward" }) return null;
        return turns._phase == TurnPhase.Finished && turns._turnNumber == Turn.TurnNumber && turns._currentSeat == Turn.OwnerSeat &&
            context.Window == SkillProgramTriggerWindow.AfterTurnEnded && context.OwnerSeat == candidate.OwnerSeat &&
            context.SourceSeat == Turn.OwnerSeat && context.TargetSeat == Turn.OwnerSeat && players.At(candidate.OwnerSeat).IsAlive &&
            frames.Find(context.ParentFrameId) is DeferredTurnEndFrame { AfterTurnEnded: { } window } parent &&
            parent.TurnNumber == Turn.TurnNumber && parent.OwnerSeat == Turn.OwnerSeat &&
            window.Items.ElementAtOrDefault(window.ItemIndex) is { Candidate: { } current, Facts: { } facts } &&
            current == candidate && facts == context.Facts &&
            Turn.HengjiangRewards?.GetValueOrDefault(candidate.OwnerSeat) is { Count: > 0 } issued &&
            issued.Instance == candidate.SkillInstanceId && issued.GameplayHash == candidate.GameplayHash &&
            candidate.GameplayHash == content.Skill(Skill).Program!.GameplayHash;
    }

    SkillProgramStepOutcome IProgramFrameOperation<DrawForTurnPenaltiesDescriptor>.Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frame is not { SkillId: Skill, TriggerId: "reward", InstructionIndex: 1, WindowContext: { } context } ||
            frames.ParentOf(frame.Id) is not DeferredTurnEndFrame { AfterTurnEnded.CurrentChild: { } child } parent ||
            parent.Id != context.ParentFrameId || child.FrameId != frame.Id || child.Candidate.OwnerSeat != frame.OwnerSeat ||
            child.Candidate.SkillInstanceId != frame.SkillInstanceId || child.Candidate.GameplayHash != frame.GameplayHash ||
            Due(child.Candidate, context) != true)
            throw new InvalidOperationException("Hengjiang requires the original issued turn reward.");

        var rewards = Turn.HengjiangRewards!;
        int amount = Turn.HengjiangOwnerDiscarded ? 1 : rewards[frame.OwnerSeat].Count;
        turns._turnProgression = Turn with { HengjiangRewards = rewards.Remove(frame.OwnerSeat) };
        return draws.BeginOperationProgramDraw(frame, frame.OwnerSeat, amount, DrawReason);
    }

    [ProgramNativeDrawReturn(Reward)]
    internal void ReturnDraw(ProgramSkillFrame supplied, NativeDrawOutcome outcome)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frame is not { SkillId: Skill, TriggerId: "reward", InstructionIndex: 1, NativeDraw: null } ||
            frame.OwnerSeat != outcome.RecipientSeat || outcome.RequestedCount < 1 ||
            NativeDrawProducerRuntime.CompletedOperationDraw(frame, frame.InstructionIndex, Reward, DrawReason) != outcome)
            throw new InvalidOperationException("Hengjiang lost its issued draw.");
        frames.ReplaceTop(frame with { PendingMovementContinuation = new(frame.OwnerSeat, 0, null) });
        if (movements.Begin(frame.Id, frame.OwnerSeat)) return;
        frames.ReplaceTop(frames.ActiveProgram(frame.Id) with { PendingMovementContinuation = null });
        frames.AdvanceProgram(frame.Id);
    }
}
