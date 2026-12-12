namespace CardGame.Core;

internal sealed class CollectJulianDescriptor : ProgramOwnerChoiceDescriptor<CollectJulianDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.CollectJulian;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(4));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.TurnEnding)];
}

internal sealed record JulianHand(int Seat, IReadOnlyList<int> Cards);
internal sealed record JulianCollection(IReadOnlyList<JulianHand> Hands, IReadOnlyList<int> Selected);

public sealed partial record ProgramSkillFrame
{
    internal JulianCollection? JulianCollection { get; init; }
}

internal sealed partial class Julian
{
    private const string Slot = "julian-slot";
    private const SkillProgramEffectOp Collect = SkillProgramEffectOp.CollectJulian;

    private IEnumerable<int> Holders(int owner) =>
        players.Players.Where(p => OtherQun(owner, p.Seat) && zones.Count(CardLocation.Hand(p.Seat)) != 0)
            .Select(p => p.Seat).OrderBy(seat => table.RelativeTableOrder(owner, seat));

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.AfterCondition, Order, Collect)]
    internal bool CanCollect(ProgramTriggerLegalityContext gate) =>
        gate.Context is { Window: SkillProgramTriggerWindow.TurnEnding } &&
        gate.Context.TargetSeat == gate.OwnerSeat && Qualified(gate.OwnerSeat, gate.Candidate.SkillInstanceId) &&
        Holders(gate.OwnerSeat).Any();

    private bool Current(ProgramSkillFrame frame) =>
        frame is { SkillId: Skill, TriggerId: "collect", InstructionIndex: 1,
            WindowContext: { Window: SkillProgramTriggerWindow.TurnEnding } context } &&
        frames.ParentOf(frame.Id) is TurnEndingBoundaryFrame parent &&
        context.ParentFrameId == parent.Id && context.TargetSeat == frame.OwnerSeat &&
        parent.OwnerSeat == frame.OwnerSeat && content.Skill(Skill).Program?.GameplayHash == frame.GameplayHash &&
        Qualified(frame.OwnerSeat, frame.SkillInstanceId);

    SkillProgramStepOutcome IProgramFrameOperation<CollectJulianDescriptor>.Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (!Current(frame) || frame.JulianCollection is not null)
            throw new InvalidOperationException("Julian requires its own ending and a new collection.");
        var hands = Holders(frame.OwnerSeat).Select(seat => new JulianHand(seat, Array.AsReadOnly(
            zones.CardsAt(CardLocation.Hand(seat)).Select(card => card.Id).ToArray()))).ToArray();
        if (hands.Length == 0) return SkillProgramStepOutcome.Continue;
        var state = new JulianCollection(Array.AsReadOnly(hands), []);
        frames.ReplaceTop(frame = frame with { JulianCollection = state });
        Publish(frame, state);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    private static PromptChoice[] Options(ProgramSkillFrame frame, JulianHand hand) =>
        Enumerable.Range(0, hand.Cards.Count).Select(index => new PromptChoice(
            new(FormattableString.Invariant($"{Slot}.{frame.Id}.{hand.Seat}.{index}")),
            $"第{index + 1}张手牌", [], [hand.Seat],
            new Dictionary<string, string> { ["program-action"] = Slot })).ToArray();

    private void Publish(ProgramSkillFrame frame, JulianCollection state)
    {
        var hand = state.Hands[state.Selected.Count];
        var skill = content.Skill(Skill);
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat,
            $"选择{players.At(hand.Seat).Name}的一张手牌（{state.Selected.Count + 1}/{state.Hands.Count}）。",
            [], [hand.Seat], frame.OwnerSeat)
        {
            IsPrivate = true, PromptId = prompts.NextId(), Choices = Options(frame, hand),
            SkillPrompt = new(Skill, skill.Name, skill.Name, skill.Description)
        }, players.At(frame.OwnerSeat).IsHuman);
    }

    [ProgramAiChoice(Collect)]
    internal static PromptChoice Choose(PendingDecision decision, ProgramSkillFrame frame) => decision.Choices[0];

    [ProgramAnswer(Slot)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { JulianCollection: { } state } frame || !Current(frame) ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Skill } prompt ||
            prompt.PlayerSeat != frame.OwnerSeat || state.Selected.Count >= state.Hands.Count ||
            !Holders(frame.OwnerSeat).SequenceEqual(state.Hands.Select(h => h.Seat)) ||
            state.Hands.Any(h => !zones.CardsAt(CardLocation.Hand(h.Seat)).Select(c => c.Id).SequenceEqual(h.Cards)) ||
            state.Selected.Where((id, i) => !state.Hands[i].Cards.Contains(id)).Any())
            throw new InvalidOperationException("Julian lost the original hand positions.");
        var hand = state.Hands[state.Selected.Count];
        var index = Array.FindIndex(Options(frame, hand), option => option.Id == supplied.Id);
        if (index < 0 || supplied.Parameters.GetValueOrDefault("program-action") != Slot ||
            supplied.Cards.Count != 0 || supplied.Targets is not [var target] || target != hand.Seat)
            throw new InvalidOperationException("Julian requires the current holder's opaque slot.");
        prompts.Clear();
        state = state with { Selected = Array.AsReadOnly<int>([.. state.Selected, hand.Cards[index]]) };
        if (state.Selected.Count < state.Hands.Count)
        {
            frames.ReplaceTop(frame = frame with { JulianCollection = state });
            Publish(frame, state);
            return;
        }

        // Every choice precedes the first departure. Other seats never see a selected identity.
        var destination = CardLocation.Hand(frame.OwnerSeat);
        ProgramStageRuntime.Issue(frames, frame with
        {
            JulianCollection = null, PendingMovementContinuation = new(frame.OwnerSeat, zones.Count(destination), null)
        }, _ => movements.MoveMultipleSources(state.Selected, destination,
            new("skill-program.shan:julian.collect"), CardMovementDisclosure.FaceDown));
        if (windows.Begin(frame.Id, frame.OwnerSeat)) return;
        frames.ReplaceTop(frames.ActiveProgram(frame.Id) with { PendingMovementContinuation = null });
        frames.AdvanceProgram(frame.Id);
    }
}
