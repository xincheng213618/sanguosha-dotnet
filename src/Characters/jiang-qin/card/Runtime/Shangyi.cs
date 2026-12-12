using CardGame.Core.EngineOwners;

namespace CardGame.Core;

internal sealed class InspectHandsAndDiscardBlackSuitsDescriptor :
    ProgramOwnerChoiceDescriptor<InspectHandsAndDiscardBlackSuitsDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.InspectHandsAndDiscardBlackSuits;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Reveal,
        static (_, context) => context.PublicControlValue(1));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new ReadSelectedTarget(), new RequireSelectedTargetKind(SkillProgramTargetKind.OtherLiving)];

    [ProgramCatalogValidation(926500)]
    internal static void Validate(string path, SkillProgram program)
    {
        const SkillProgramEffectOp op = SkillProgramEffectOp.InspectHandsAndDiscardBlackSuits;
        if (program.Id != Shangyi.Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op == op)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == op))) return;
        if (program.Id != Shangyi.Skill || program.Triggers.Count != 0 || program.Activations is not
            [{ Id: "inspect", MinCards: 0, MaxCards: 0, MinTargets: 1, MaxTargets: 1,
               TargetKind: SkillProgramTargetKind.OtherLiving, UsesPerTurn: null, UsesPerPhase: 1, UsesPerGame: null,
               Condition.Kind: SkillProgramConditionKind.Always, Effects: [{ Op: op }] }])
            throw new InvalidOperationException($"{path}: Shangyi requires one other player and one inspection per Play phase.");
    }
}

internal sealed record HandInspection(int Viewer, int Holder, IReadOnlyList<int> Viewed, int? First = null);

public sealed partial record ProgramSkillFrame
{
    internal HandInspection? ShangyiInspection { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Shangyi(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IMatchParticipantStateAccess players, IProgramTargetFacts teams,
    IProgramBoundCardFacts cards, IProgramCardSnapshotQueries snapshots, INativeLogicalDiscardOperations discards,
    IBoundCardMovementContinuationHost movements) : IProgramFrameOperation<InspectHandsAndDiscardBlackSuitsDescriptor>
{
    internal const string Skill = "card:shangyi";
    private const string Action = "shangyi-inspect";

    private int Target(ProgramSkillFrame frame)
    {
        if (frames.Top?.Id != frame.Id || frame is not { SkillId: Skill, ActivationId: "inspect", TriggerId: null,
                InstructionIndex: 1, SelectedTargetSeats: [var target], SelectedCardIds.Count: 0, PendingMovementContinuation: null } ||
            target == frame.OwnerSeat || target < 0 || target >= players.Players.Count ||
            frame.GameplayHash != content.Skill(Skill).Program!.GameplayHash)
            throw new InvalidOperationException("Shangyi lost its original Play target.");
        return target;
    }

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        int target = Target(frame);
        if (frame.ShangyiInspection is not null) throw new InvalidOperationException("This inspection has already started.");
        if (!players.At(frame.OwnerSeat).IsAlive || !players.At(target).IsAlive) return SkillProgramStepOutcome.Continue;
        if (Inspect(frame, target, frame.OwnerSeat) || Inspect(frame, frame.OwnerSeat, target))
            return SkillProgramStepOutcome.AwaitChoice;
        return SkillProgramStepOutcome.Continue;
    }

    private bool Inspect(ProgramSkillFrame frame, int viewer, int holder)
    {
        var hand = cards.Hand(holder);
        if (hand.Count == 0) return false;
        Offer(frame, new(viewer, holder, Array.AsReadOnly(hand.Select(c => c.Id).ToArray())));
        return true;
    }

    private void Offer(ProgramSkillFrame frame, HandInspection state)
    {
        frames.ReplaceTop(frame = frame with { ShangyiInspection = state });
        var choices = Options(frame, state).ToArray();
        var text = $"观看{cards.Name(state.Holder)}的手牌。" + (state.Viewer != frame.OwnerSeat ? "" :
            state.First is null ? "可以选择黑色手牌，每种花色至多一张。" : "再选另一种黑色花色，一并弃置，或只弃置已选牌。");
        var skill = content.Skill(Skill);
        prompts.Set(new(DecisionKind.ProgramTrigger, state.Viewer, text,
            choices.SelectMany(c => c.Cards).ToArray(), [], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(Skill, skill.Name, skill.Name, text)
        }, cards.IsHuman(state.Viewer));
    }

    [ProgramViewContributor(ProgramViewContribution.PrivateCards, 926500)]
    internal IEnumerable<CardSnapshot> Viewed(int viewer)
    {
        if (frames.Top is not ProgramSkillFrame { SkillId: Skill, ShangyiInspection: { } state } frame ||
            state.Viewer != viewer || prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Skill } prompt ||
            prompt.PlayerSeat != viewer || !Current(frame, state)) return [];
        return cards.Hand(state.Holder).Select(snapshots.Snapshot);
    }

    private bool Current(ProgramSkillFrame frame, HandInspection state)
    {
        var target = Target(frame);
        return (state.Viewer == frame.OwnerSeat && state.Holder == target ||
                state.Viewer == target && state.Holder == frame.OwnerSeat && state.First is null) &&
            players.At(state.Viewer).IsAlive && players.At(state.Holder).IsAlive &&
            state.Viewed.SequenceEqual(cards.Hand(state.Holder).Select(c => c.Id));
    }

    private IEnumerable<PromptChoice> Options(ProgramSkillFrame frame, HandInspection state)
    {
        PromptChoice Option(string branch, string label, int? id = null) =>
            new(new($"{Action}.{frame.Id}.{state.Viewer}.{state.First}.{branch}.{id}"), label, id is { } n ? [n] : [], [],
                new Dictionary<string, string> { ["program-action"] = Action, ["branch"] = branch });
        if (state.Viewer != frame.OwnerSeat)
        {
            yield return Option("confirm", "已观看，继续");
            yield break;
        }

        var black = cards.Hand(state.Holder)
            .Select(c => (Card: c, Suit: cards.EffectiveSuit(state.Holder, c)))
            .Where(x => x.Suit is Suit.Spade or Suit.Club &&
                !cards.ForeignDiscardPrevented(frame.OwnerSeat, x.Card, CardLocation.Hand(state.Holder), OwnedCardMoveIntent.Discard))
            .ToArray();
        string Label(Card card, Suit suit) =>
            $"【{card.DisplayName}】{CoreNativeCardClassificationsRuntime.GetSuitDisplayName(suit)}{card.RankText}";
        Suit? selectedSuit = null;
        if (state.First is { } selected)
        {
            var first = black.Single(x => x.Card.Id == selected);
            selectedSuit = first.Suit;
            yield return Option("finish", $"只弃置{Label(first.Card, first.Suit)}");
            yield return Option("undo", "重新选择");
        }
        else yield return Option("finish", "不弃置");
        foreach (var (card, suit) in black)
            if (suit != selectedSuit)
                yield return Option("pick", (state.First is null ? "选择" : "一并弃置") + Label(card, suit), card.Id);
    }

    [ProgramAiChoice(SkillProgramEffectOp.InspectHandsAndDiscardBlackSuits)]
    internal PromptChoice Choose(PendingDecision pending, ProgramSkillFrame frame)
    {
        if (pending.PlayerSeat != frame.OwnerSeat) return pending.Choices.Single();
        if (!teams.SamePublicTeam(players.At(frame.OwnerSeat), players.At(Target(frame))) &&
            pending.Choices.FirstOrDefault(c => c.Cards.Count == 1) is { } pick) return pick;
        return pending.Choices.Single(c => c.Parameters["branch"] == "finish");
    }

    [ProgramAnswer(Action)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { ShangyiInspection: { } state } frame || !Current(frame, state) ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Skill } prompt || prompt.PlayerSeat != state.Viewer ||
            Options(frame, state).SingleOrDefault(c => c.Id == supplied.Id) is not { } option ||
            !option.Cards.SequenceEqual(supplied.Cards) || supplied.Targets.Count != 0 ||
            !option.Parameters.OrderBy(p => p.Key).SequenceEqual(supplied.Parameters.OrderBy(p => p.Key)))
            throw new InvalidOperationException("Shangyi requires the private viewer and a legal choice among the inspected cards.");
        prompts.Clear();
        var branch = option.Parameters["branch"];
        if (branch == "confirm" && Inspect(frame, frame.OwnerSeat, state.Viewer)) return;
        if (branch == "undo" || branch == "pick" && state.First is null)
        {
            Offer(frame, state with { First = branch == "undo" ? null : option.Cards.Single() });
            return;
        }

        // Both inspected hands are private. Only the final, single discard batch exposes card faces.
        frames.ReplaceTop(frame = frame with { ShangyiInspection = null });
        if (state.First is { } first)
        {
            discards.MoveProgram(frame, frame.OwnerSeat, [first, .. option.Cards], new($"skill-program.{Skill}.discard"));
            if (movements.AwaitBoundCardMovements(frame.Id, frame.OwnerSeat) == SkillProgramStepOutcome.AwaitChild) return;
        }
        frames.AdvanceProgram(frame.Id);
    }
}
