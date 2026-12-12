using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlJieXinXianyingChecks
{
    private static ProgramCardsRevealedEvent[] Reveals(GameEngine game) =>
        game.Events.Select(e => e.Payload).OfType<ProgramCardsRevealedEvent>()
            .Where(e => e.SkillId == Zhongjian).ToArray();

    private static bool CanCompare(GameEngine game) =>
        game.GetLegalActions(0).Any(a => a.ProgramSkillId == Zhongjian);

    private static UseProgramSkillCommand Compare(GameEngine game, int target, params int[] selected) =>
        new(0, Zhongjian, "compare", selected, [target], game.Revision, P(game)!.PromptId);

    private static void Pick(GameEngine game, int card, int target = 1)
    {
        AtPlay(game, 0);
        Accept(game, Compare(game, target));
        Require(Next(game) is { PlayerSeat: 0, IsPrivate: true, SkillPrompt.SkillId: Zhongjian } &&
            Enumerable.Range(1, 3).All(seat => game.CreateSnapshot(seat).PendingDecision is null),
            "Only Xin Xianying sees the cards she can choose to reveal.");
        Answer(game, c => c.Cards.SequenceEqual([card]));
    }

    private static void Reward(GameEngine game, string action)
    {
        Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: Zhongjian, Choices.Count: 2 },
            "Matching colors offer a draw or a discard.");
        Answer(game, c => c.Parameters["program-action"] == "ol-jie-zhongjian-" + action);
    }

    internal static void RevealOrder()
    {
        var (game, registry) = Opening(Stock(), wounded: true);
        var other = Hand(game, 1);
        var own = Hand(game, 0);
        var before = game.Revision;
        Require(!game.Submit(Compare(game, 0)).Accepted &&
            !game.Submit(Compare(game, 1, own[0])).Accepted && game.Revision == before && Reveals(game).Length == 0,
            "Reject self-targeting and premature card submission without sampling the other hand.");
        Accept(game, Compare(game, 1));
        var prompt = Next(game);
        var first = Reveals(game).Single();
        Require(first.Bind == "zhongjian-target" && first.Cards.Count == 2 &&
            first.Cards.Select(c => c.Id).Distinct().Count() == 2 && first.Cards.All(c => other.Contains(c.Id)) &&
            Hand(game, 1).SequenceEqual(other) && prompt.Choices.SelectMany(c => c.Cards).Order().SequenceEqual(own.Order()) &&
            prompt.IsPrivate && Enumerable.Range(1, 3).All(seat => game.CreateSnapshot(seat).PendingDecision is null),
            "First reveal exactly current HP cards, without replacement, before the owner chooses one.");
        Require(Enumerable.Range(0, 4).All(seat =>
            game.CreateSnapshot(seat).PublicRevealedCards.SequenceEqual(first.Cards)),
            "Everyone sees only the sampled cards while the owner decides.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([own[2]]));
        var both = Reveals(game);
        Require(both.Length == 2 && both[1].Bind == "zhongjian-owner" && both[1].Cards.Single().Id == own[2] &&
            both[0].FrameId == both[1].FrameId && both[0].Cards.SequenceEqual(first.Cards),
            "Restore the actual sampled faces and append the owner's one public reveal.");
        Require(Enumerable.Range(0, 4).All(seat => game.CreateSnapshot(seat).PublicRevealedCards
            .SequenceEqual(both.SelectMany(reveal => reveal.Cards))),
            "The public comparison includes the owner's card only after selection.");
        game = Cold(game, registry);
        Reward(game, "draw");
        AtPlay(game, 0);
        Require(Hand(game, 0).Length == own.Length + 1 && CanCompare(game) &&
            Enumerable.Range(0, 4).All(seat => game.CreateSnapshot(seat).PublicRevealedCards.Count == 0),
            "Color and name each grant their benefit and the comparison leaves the table.");
        Pick(game, own[2]);
        Reward(game, "draw");
        AtPlay(game, 0);
        Require(Hand(game, 0).Length == own.Length + 2 && !CanCompare(game) && !game.Submit(Compare(game, 1)).Accepted,
            "Two identical matches still allow only two uses in the phase.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void NameWithoutColor()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, 3);
        var own = Hand(probe, 0);
        stock[own[0] - 1] = new("standard:fire_slash", Suit.Heart, 8);
        stock[own[1] - 1] = new("standard:duel", Suit.Club, 2);
        foreach (var id in Hand(probe, 1)) stock[id - 1] = new("standard:slash", Suit.Spade, 9);
        var (game, registry) = Opening(stock, 3);
        var limit = Owner(game).HandLimit;
        Pick(game, own[0]);
        AtPlay(game, 0);
        Require(Hand(game, 0).SequenceEqual(own) && CanCompare(game),
            "A red Fire Slash matches the name of a black Slash without a color reward.");
        NextRound(game);
        Pick(game, own[1], 2);
        AtPlay(game, 0);
        Require(!CanCompare(game) && Owner(game).HandLimit == limit && Hand(game, 0).SequenceEqual(own),
            "The allowance expired. Same rank without name or color gives no reward and no classic penalty.");
        Cold(game, registry);
    }

    internal static void ColorWithoutName()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock);
        var chosen = Hand(probe, 0)[0];
        stock[chosen - 1] = new("standard:peach", Suit.Diamond, 2);
        var (game, registry) = Opening(stock);
        var other = Hand(game, 1);
        Pick(game, chosen);
        Reward(game, "discard");
        if (Next(game).Kind != DecisionKind.PlayCard)
        {
            var discard = P(game)!;
            Require(discard.PlayerSeat == 0 && discard.Choices.All(c => c.Cards.Count == 0),
                "A face-down hand selection cannot expose unshown card IDs.");
            game = Cold(game, registry);
            Answer(game, _ => true);
        }
        AtPlay(game, 0);
        var moved = other.Except(Hand(game, 1)).Single();
        Require(game.CardMovements.Any(m => m.CardId == moved && m.From == CardLocation.Hand(1) &&
                m.To == CardLocation.DiscardPile) && Hand(game, 0).Length == 4 && !CanCompare(game),
            "Same color and rank with another name discards only from the selected opponent, with no extra use.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void ShortHand()
    {
        var (game, registry) = Opening(Stock(), 1);
        Pick(game, Hand(game, 0).Single());
        Require(Reveals(game)[0].Cards.Single().Id == Hand(game, 1).Single(),
            "A target with fewer cards than HP reveals all available cards.");
        Reward(game, "discard");
        if (Next(game).Kind != DecisionKind.PlayCard) Answer(game, _ => true);
        AtPlay(game, 0);
        Require(Hand(game, 1).Length == 0 && CanCompare(game) && !game.Submit(Compare(game, 1)).Accepted &&
            game.GetLegalActions(0).Single(a => a.ProgramSkillId == Zhongjian).SelectableTargetSeats.Order().SequenceEqual([2, 3]),
            "The new allowance cannot target an empty hand.");
        Cold(game, registry);
    }
}
