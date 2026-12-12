using System.Text.Json.Serialization;
using CardGame.Core.EngineOwners;

namespace CardGame.Core;

public sealed record BeiyuCard(int Id, long Entry, Suit Suit);
public sealed record BeiyuOrder(IReadOnlyList<BeiyuCard> Hand, Suit? Selected, IReadOnlyList<int> BottomFirst);

public sealed partial record ProgramSkillFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BeiyuOrder? Beiyu { get; init; }
}

internal sealed class PlaceHandSuitAtBottomDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.PlaceHandSuitAtBottom;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.ChooseOption,
        static (_, context) => context.PublicControlValue(-4));
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) => [];

    [ProgramCatalogValidation(924360)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != BeiyuSelection.Skill &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == SkillProgramEffectOp.PlaceHandSuitAtBottom)) &&
            !program.Triggers.Any(t => t.Effects.Any(e => e.Op == SkillProgramEffectOp.PlaceHandSuitAtBottom))) return;
        if (program.Id != BeiyuSelection.Skill || program.Triggers.Count != 0 ||
            program.Modifiers.Count != 0 || program.ViewAs.Count != 0 ||
            program.Activations is not [{ Id: "beiyu", MinCards: 0, MaxCards: 0, MinTargets: 0, MaxTargets: 0,
                TargetKind: SkillProgramTargetKind.AnyLiving, UsesPerTurn: null, UsesPerPhase: 1, UsesPerGame: null,
                MarkerCost: null, CardCountExpression: null, Condition.Kind: SkillProgramConditionKind.Always,
                Effects: [
                    { Op: SkillProgramEffectOp.Draw, Target: SkillProgramEffectTarget.Owner, TargetReference: null,
                      FromBottom: false, AwaitMovementTriggers: true, OnUnknownAmount: SkillProgramUnknownAmountBehavior.CancelBinding,
                      Condition.Kind: SkillProgramConditionKind.Always, AmountExpression: { Op: "max", Args: [
                          { Op: "int", Literal: 0 }, { Op: "-", Args: [
                              { Op: "maxHp", Args: [{ Op: "owner" }] }, { Op: "handCount", Args: [{ Op: "owner" }] }] }] } },
                    { Op: SkillProgramEffectOp.PlaceHandSuitAtBottom, Target: SkillProgramEffectTarget.Owner }] }])
            throw new InvalidOperationException($"{path}: Beiyu requires one play-phase refill to maximum HP and one whole suit.");
    }

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host)
    {
        var frames = host.GetCapability<IProgramRuntimeFrames>();
        var facts = host.GetCapability<IProgramBoundCardFacts>();
        var content = host.GetCapability<IProgramBoundInstructionFacts>();
        frame = frames.ActiveProgram(frame.Id);
        if (frames.Top?.Id != frame.Id || frame.OwnerSeat != targetSeat || frame.Beiyu is not null ||
            !BeiyuSelection.Current(frame, content))
            throw new InvalidOperationException("Beiyu must follow the same owner's completed refill.");
        // Take the new hand only after draw replacements and hand-gain triggers have returned.
        var hand = BeiyuSelection.Materials(targetSeat, facts, host.GetCapability<ICardZoneEntryQueries>());
        if (hand.Length == 0) return SkillProgramStepOutcome.Continue;
        BeiyuSelection.Publish(frame, new(Array.AsReadOnly(hand), null, []), frames,
            host.GetCapability<IProgramRuntimePrompts>(), facts, content);
        return SkillProgramStepOutcome.AwaitChoice;
    }
}

[ProgramRuntimeModule]
internal sealed class BeiyuSelection(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramBoundCardFacts facts, IProgramBoundInstructionFacts content, ICardZoneEntryQueries entries,
    IProgramBoundCardMovementOperations moves, IBoundCardMovementContinuationHost movements)
{
    internal const string Skill = "anniversary:beiyu";
    private const string ChooseSuit = "beiyu-suit", Order = "beiyu-order", Finish = "beiyu-finish";

    [ProgramActivationLegality(ProgramActivationLegalityPhase.AfterCommonStart, 924360, SkillProgramEffectOp.PlaceHandSuitAtBottom)]
    internal bool CanStart(ProgramActivationLegalityContext context) => context.SkillId == Skill &&
        facts.HasHpValue(context.OwnerSeat) && (facts.Hand(context.OwnerSeat).Count < facts.MaxHp(context.OwnerSeat) ||
            facts.Hand(context.OwnerSeat).Any(card => facts.EffectiveSuit(context.OwnerSeat, card) != Suit.None));

    internal static bool Current(ProgramSkillFrame frame, IProgramBoundInstructionFacts content) =>
        frame is { SkillId: Skill, ActivationId: "beiyu", TriggerId: null, InstructionIndex: 2,
            SelectedCardIds.Count: 0, SelectedTargetSeats.Count: 0, NativeDraw: null, PendingMovementContinuation: null } &&
        frame.GameplayHash == content.Skill(Skill).Program!.GameplayHash;

    internal static BeiyuCard[] Materials(int seat, IProgramBoundCardFacts facts, ICardZoneEntryQueries entries) =>
        facts.Hand(seat).Select(card => new BeiyuCard(card.Id,
            entries.CurrentEntry(CardLocation.Hand(seat), card.Id) ??
                throw new InvalidOperationException("A Beiyu card lost its original hand entry."),
            facts.EffectiveSuit(seat, card))).Where(item => item.Suit != Suit.None).ToArray();

    private static int[] Remaining(BeiyuOrder state) => state.Hand
        .Where(item => item.Suit == state.Selected && !state.BottomFirst.Contains(item.Id)).Select(item => item.Id).ToArray();

    private static PromptChoice[] Options(ProgramSkillFrame frame, BeiyuOrder state, IProgramBoundCardFacts facts)
    {
        if (state.Selected is null)
            return state.Hand.GroupBy(item => item.Suit).OrderBy(group => group.Key).Select(group =>
                new PromptChoice(new(FormattableString.Invariant($"{ChooseSuit}.{frame.Id}.{group.Key}")),
                    $"{CoreNativeCardClassificationsRuntime.GetSuitDisplayName(group.Key)}（{group.Count()}张）", [], [],
                    new Dictionary<string, string> { ["program-action"] = ChooseSuit, ["suit"] = group.Key.ToString() }))
                .ToArray();

        var hand = facts.Hand(frame.OwnerSeat).ToDictionary(card => card.Id);
        var choices = Remaining(state).Select(id => new PromptChoice(
            new(FormattableString.Invariant($"{Order}.{frame.Id}.{state.BottomFirst.Count}.{id}")),
            $"【{hand[id].DisplayName}】{hand[id].RankText}", [id], [],
            new Dictionary<string, string> { ["program-action"] = Order })).ToList();
        choices.Add(new(new(FormattableString.Invariant($"{Finish}.{frame.Id}.{state.BottomFirst.Count}")),
            "其余牌按手牌顺序放置", [], [], new Dictionary<string, string> { ["program-action"] = Finish }));
        return choices.ToArray();
    }

    internal static void Publish(ProgramSkillFrame frame, BeiyuOrder state, IProgramRuntimeFrames frames,
        IProgramRuntimePrompts prompts, IProgramBoundCardFacts facts, IProgramBoundInstructionFacts content)
    {
        var choices = Options(frame, state, facts);
        var skill = content.Skill(Skill);
        var label = state.Selected is null ? "备预：选择一种花色，将该花色的所有手牌置于牌堆底。" :
            $"备预：选择从牌堆底起第{state.BottomFirst.Count + 1}张牌，先选的先从底部摸到。";
        frames.ReplaceTop(frame with { Beiyu = state });
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, label,
            choices.SelectMany(choice => choice.Cards).ToArray(), [], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, TargetSeat = frame.OwnerSeat,
            SkillPrompt = new(Skill, skill.Name, skill.Name, skill.Description), Choices = Array.AsReadOnly(choices)
        }, facts.IsHuman(frame.OwnerSeat));
    }

    [ProgramAiChoice(SkillProgramEffectOp.PlaceHandSuitAtBottom)]
    internal PromptChoice Choose(PendingDecision decision, ProgramSkillFrame frame)
    {
        if (frame.Beiyu?.Selected is not null)
            return decision.Choices.Single(choice => choice.Parameters["program-action"] == Finish);
        // The owner knows this hand. Preserve Peach and Dodge when another suit costs less.
        var costs = facts.Hand(frame.OwnerSeat).GroupBy(card => facts.EffectiveSuit(frame.OwnerSeat, card))
            .ToDictionary(group => group.Key.ToString(), group => group.Sum(card => card.Kind switch
                { CardKind.Peach => 4, CardKind.Dodge or CardKind.Nullification => 2, _ => 1 }));
        return decision.Choices.OrderBy(choice => costs[choice.Parameters["suit"]]).First();
    }

    [ProgramAnswer(ChooseSuit, Order, Finish)]
    internal void Answer(PromptChoice selected)
    {
        if (frames.Top is not ProgramSkillFrame { Beiyu: { } state } frame || !Current(frame, content) ||
            prompts.Current is not { Kind: DecisionKind.ProgramTrigger, IsPrivate: true, SkillPrompt.SkillId: Skill } prompt ||
            prompt.PlayerSeat != frame.OwnerSeat || prompt.TargetSeat != frame.OwnerSeat ||
            !state.Hand.SequenceEqual(Materials(frame.OwnerSeat, facts, entries)) ||
            state.BottomFirst.Distinct().Count() != state.BottomFirst.Count ||
            state.BottomFirst.Any(id => !state.Hand.Any(item => item.Id == id && item.Suit == state.Selected)) ||
            state.Selected is not null && Remaining(state).Length < 2 ||
            Options(frame, state, facts).SingleOrDefault(choice => choice.Id == selected.Id) is not { } accepted ||
            accepted.Parameters["program-action"] != selected.Parameters.GetValueOrDefault("program-action") ||
            !accepted.Cards.SequenceEqual(selected.Cards) || selected.Targets.Count != 0)
            throw new InvalidOperationException("Beiyu requires the original hand, suit and private order.");

        var action = accepted.Parameters["program-action"];
        if (action == ChooseSuit)
            state = state with { Selected = Enum.Parse<Suit>(accepted.Parameters["suit"]) };
        else if (action == Order)
            state = state with { BottomFirst = Array.AsReadOnly(state.BottomFirst.Append(accepted.Cards.Single()).ToArray()) };
        prompts.Clear();
        var remaining = Remaining(state);
        if (remaining.Length > 1 && action != Finish)
        {
            Publish(frame, state, frames, prompts, facts, content);
            return;
        }

        var hand = facts.Hand(frame.OwnerSeat).ToDictionary(card => card.Id);
        var ordered = state.BottomFirst.Concat(remaining).Select(id => hand[id]).ToArray();
        frames.ReplaceTop(frame with { Beiyu = null });
        moves.MoveCards(ordered, CardLocation.Hand(frame.OwnerSeat), CardLocation.DrawPile,
            new("skill-program.anniversary:beiyu.bottom"), disclosure: CardMovementDisclosure.FaceDown);
        // A temporary card may retire instead of entering the pile.
        var placed = ordered.Where(card => facts.Location(card.Id) == CardLocation.DrawPile).Select(card => card.Id).ToArray();
        if (placed.Length > 0) moves.PlaceAtBottom(placed);
        if (movements.AwaitBoundCardMovements(frame.Id, frame.OwnerSeat) == SkillProgramStepOutcome.Continue)
            frames.AdvanceProgram(frame.Id);
    }
}
