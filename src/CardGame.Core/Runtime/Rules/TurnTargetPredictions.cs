using System.Globalization;
using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;

namespace CardGame.Core;

internal sealed record TurnTargetPrediction(int Turn, int Actor, ProgramTriggerCandidate Ending, int Number,
    int? Actual = null, long? SettlementWindow = null);

public sealed partial record ActualTurnProgression
{
    internal IReadOnlyList<TurnTargetPrediction> TargetPredictions { get; init; } = [];
}

internal sealed class PredictTurnTargetCountDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.PredictTurnTargetCount;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
    public override ProgramFactRequirements FactRequirements => new(Triggered: ProgramTrackedFact.ActualCardUseHistory | ProgramTrackedFact.ActualRound);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(1));

    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target", "amount", "condition");
        var effect = new SkillProgramEffect(Op, FilterBoundCardsProgramOperationDescriptor.Owner(reader),
            DrawProgramOperationDescriptor.Amount(reader, 20), reader.Condition());
        RequireAlways(effect, reader.Path);
        return effect;
    }

    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.OtherActualTurnStarted)];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<ITurnTargetPredictions>().Offer(frame, effect.Amount);
}

internal interface ITurnTargetPredictions : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Offer(ProgramSkillFrame frame, int upper);
    TurnTargetPrediction Claim(ProgramSkillFrame frame);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class TurnTargetPredictions(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IMatchParticipantStateAccess players, IAttackRangeQueries range,
    IKernelSkillRuntimeStateAccess state, IActualCardUseHistoryQueries history,
    ICoreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess turns,
    IProgramWindowCandidateQueries candidates) : ITurnTargetPredictions
{
    private const int Order = 924470;
    private const SkillProgramEffectOp Predict = SkillProgramEffectOp.PredictTurnTargetCount;
    private const SkillProgramEffectOp Settle = SkillProgramEffectOp.SettleTurnTargetCount;
    private const string Choose = "predict-target-count";

    private ActualTurnProgression Turn => turns._turnProgression;
    private bool Current(int owner) => Turn.TurnNumber == turns._turnNumber && Turn.OwnerSeat == turns._currentSeat &&
        owner != Turn.OwnerSeat && players.At(owner).IsAlive && players.At(Turn.OwnerSeat).IsAlive;
    private int[] Available(ProgramTriggerCandidate candidate, int upper) =>
        Enumerable.Range(0, upper + 1).Where(number => state._skillRuntimeState.CanChooseRoundNumber(
            candidate.OwnerSeat, candidate.SkillId, candidate.SkillInstanceId, number)).ToArray();

    [ProgramTriggerProof(ProgramTriggerProofPhase.NativeWindow, Order, SkillProgramTriggerWindow.OtherActualTurnStarted)]
    internal bool Starting(ProgramTriggerCandidate candidate, ProgramSkillWindowContext context) =>
        context.Window == SkillProgramTriggerWindow.OtherActualTurnStarted && Current(candidate.OwnerSeat) &&
        context.OwnerSeat == candidate.OwnerSeat && context.SourceSeat == Turn.OwnerSeat && context.TargetSeat == Turn.OwnerSeat &&
        frames.Find(context.ParentFrameId) is ForeignActualTurnStartWindowFrame parent &&
        parent.OwnerSeat == Turn.OwnerSeat && parent.ActualTurnNumber == Turn.TurnNumber &&
        (uint)parent.CandidateIndex < (uint)parent.Candidates.Count && parent.Candidates[parent.CandidateIndex] == candidate &&
        content.Skill(candidate.SkillId).Program?.Triggers.Any(t => t.Id == candidate.BindingId &&
            t.Effects is [{ Op: Predict }]) == true;

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, Order, Predict)]
    internal bool CanOffer(ProgramTriggerLegalityContext gate) => Starting(gate.Candidate, gate.Context) &&
        range.IsWithinAttackRange(gate.OwnerSeat, Turn.OwnerSeat) &&
        Available(gate.Candidate, gate.Trigger.Effects[0].Amount).Length > 0;

    private ProgramTriggerCandidate RequireOpening(ProgramSkillFrame frame)
    {
        if (frame.InstructionIndex != 1 || frame.WindowContext is not { } context ||
            frames.ParentOf(frame.Id) is not ForeignActualTurnStartWindowFrame parent || parent.Id != context.ParentFrameId ||
            (uint)parent.CandidateIndex >= (uint)parent.Candidates.Count ||
            !Starting(parent.Candidates[parent.CandidateIndex], context) ||
            !RuntimeSkills.RuntimeRules_Core_DamageTargetMountObserver.MountObserverCandidateMatches(frame,
                parent.Candidates[parent.CandidateIndex]) || !range.IsWithinAttackRange(frame.OwnerSeat, Turn.OwnerSeat))
            throw new InvalidOperationException("The prediction lost its actual turn opening or source.");
        return parent.Candidates[parent.CandidateIndex];
    }

    private static PromptChoice Option(long id, int number) => new(
        new(FormattableString.Invariant($"{Choose}.{id}.{number}")), number.ToString(CultureInfo.InvariantCulture),
        [], [], new Dictionary<string, string>
        {
            ["program-action"] = Choose, ["number"] = number.ToString(CultureInfo.InvariantCulture)
        });

    public SkillProgramStepOutcome Offer(ProgramSkillFrame frame, int upper)
    {
        frame = frames.ActiveProgram(frame.Id);
        var candidate = RequireOpening(frame);
        var choices = Available(candidate, upper).Select(n => Option(frame.Id, n)).ToArray();
        if (choices.Length == 0) throw new InvalidOperationException("No private number remains for this round.");
        var skill = content.Skill(frame.SkillId);
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat,
            $"秘密选择一个数字，预测{players.At(Turn.OwnerSeat).Name}本回合对你使用牌的次数。", [], [], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(frame.SkillId, skill.Name, skill.Name, skill.Description)
        }, players.At(frame.OwnerSeat).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramAiChoice(Predict)]
    internal PromptChoice ChooseNumber(PendingDecision decision, ProgramSkillFrame frame) =>
        decision.Choices.FirstOrDefault(c => c.Parameters["number"] == "1") ?? decision.Choices[^1];

    [ProgramAnswer(Choose)]
    internal void Answer(PromptChoice choice)
    {
        if (frames.Top is not ProgramSkillFrame frame ||
            prompts.Current is not { IsPrivate: true } prompt || prompt.PlayerSeat != frame.OwnerSeat ||
            !int.TryParse(choice.Parameters.GetValueOrDefault("number"), NumberStyles.None,
                CultureInfo.InvariantCulture, out var number) || choice.Id != Option(frame.Id, number).Id ||
            choice.Cards.Count != 0 || choice.Targets.Count != 0)
            throw new InvalidOperationException("A private prediction requires its original choice.");
        var candidate = RequireOpening(frame);
        var program = content.Skill(candidate.SkillId).Program!;
        var start = program.Triggers.Single(t => t.Id == candidate.BindingId);
        var ending = program.Triggers.Single(t => t.Effects is [{ Op: Settle }]);
        if (!Available(candidate, start.Effects[0].Amount).Contains(number) ||
            Turn.TargetPredictions.Any(p => p.Ending.OwnerSeat == frame.OwnerSeat &&
                p.Ending.SkillId == frame.SkillId && p.Ending.SkillInstanceId == frame.SkillInstanceId))
            throw new InvalidOperationException("A private prediction was already accepted.");
        var entry = new TurnTargetPrediction(Turn.TurnNumber, Turn.OwnerSeat,
            candidate with { BindingId = ending.Id, Priority = ending.Priority }, number);
        prompts.Clear();
        state._skillRuntimeState.CommitRoundNumber(frame, number);
        turns._turnProgression = Turn with
        {
            TargetPredictions = Array.AsReadOnly<TurnTargetPrediction>([.. Turn.TargetPredictions, entry])
        };
        frames.AdvanceProgram(frame.Id);
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.Collection, Order, Settle)]
    internal bool CollectSettlement(SkillProgramTrigger trigger) => false;

    // The original actual turn owns the obligation. Freeze the count at entry to
    // Ending, before any other ending skills can issue a new card.
    [ProgramPipelineHook(ProgramPipelinePhase.AppendTurnEndingItems, Order)]
    internal void Append(List<TurnEndingBoundaryItem> items)
    {
        if (Turn.TargetPredictions.Count == 0) return;
        var cutoff = new CardUseHistoryPoint(Turn.TurnNumber, Turn.OwnerSeat, history.CardUseHistoryCursor);
        var predictions = Turn.TargetPredictions.ToArray();
        for (var i = 0; i < predictions.Length; i++)
        {
            var prediction = predictions[i];
            var c = prediction.Ending;
            if (prediction.Actual is not null || !Current(c.OwnerSeat) || prediction.Turn != Turn.TurnNumber ||
                prediction.Actor != Turn.OwnerSeat || c.GameplayHash != content.Skill(c.SkillId).Program?.GameplayHash) continue;
            predictions[i] = prediction with { Actual = ActualCardUseTargets.CountUsesOn(history, cutoff, prediction.Actor, c.OwnerSeat) };
            items.Add(new(TurnEndingBoundaryItemKind.Program, c.Priority,
                $"program:{c.SkillId}:{c.BindingId}:{c.SkillInstanceId}", c, candidates.Capture(players.At(c.OwnerSeat))));
        }
        turns._turnProgression = Turn with { TargetPredictions = Array.AsReadOnly(predictions) };
    }

    [ProgramPipelineHook(ProgramPipelinePhase.IssuedTriggerCandidate, Order)]
    internal bool Issued(ProgramTriggerCandidate candidate, ProgramSkillWindowContext context) =>
        context.Window == SkillProgramTriggerWindow.TurnEnding && Turn.TargetPredictions.Count != 0 &&
        Current(candidate.OwnerSeat) && candidate.OwnerSeat == context.OwnerSeat &&
        context.SourceSeat == Turn.OwnerSeat && context.TargetSeat == Turn.OwnerSeat &&
        frames.Find(context.ParentFrameId) is TurnEndingBoundaryFrame parent &&
        parent.TurnNumber == Turn.TurnNumber && parent.OwnerSeat == Turn.OwnerSeat &&
        (uint)parent.ItemIndex < (uint)parent.Items.Count && parent.Items[parent.ItemIndex].Candidate == candidate &&
        Turn.TargetPredictions.Any(p => p.Ending == candidate && p.Actor == parent.OwnerSeat && p.Turn == parent.TurnNumber &&
            p.Actual is not null && (p.SettlementWindow is null || p.SettlementWindow == parent.Id)) &&
        content.Skill(candidate.SkillId).Program?.GameplayHash == candidate.GameplayHash;

    public TurnTargetPrediction Claim(ProgramSkillFrame frame)
    {
        if (frame.WindowContext is not { } context || frame.InstructionIndex != 1 ||
            frames.ParentOf(frame.Id) is not TurnEndingBoundaryFrame parent || context.ParentFrameId != parent.Id ||
            (uint)parent.ItemIndex >= (uint)parent.Items.Count || parent.Items[parent.ItemIndex].Candidate is not { } candidate ||
            !Issued(candidate, context) ||
            !RuntimeSkills.RuntimeRules_Core_DamageTargetMountObserver.MountObserverCandidateMatches(frame, candidate))
            throw new InvalidOperationException("The ending lost its issued prediction.");
        var predictions = Turn.TargetPredictions.ToArray();
        var index = Array.FindIndex(predictions, p => p.Ending == candidate && p.SettlementWindow is null);
        if (index < 0) throw new InvalidOperationException("The prediction has already been settled.");
        var receipt = predictions[index] = predictions[index] with { SettlementWindow = parent.Id };
        turns._turnProgression = Turn with { TargetPredictions = Array.AsReadOnly(predictions) };
        return receipt;
    }
}
