using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlPeiXiuChecks
{
    internal static void Caifeng()
    {
        var stock = Stock();
        Array.Fill(stock, new("standard:dodge", Suit.Heart, 2));
        var (probe, _) = Opening(stock);
        var hand = Hand(probe, 0);
        var deck = Pile(probe);
        stock[hand[0] - 1] = new("standard:crossbow", Suit.Diamond, 1);
        stock[hand[1] - 1] = new("standard:crossbow", Suit.Club, 1);
        // Begin with all suits so Maozhu leaves both buried candidates in place.
        stock[hand[3] - 1] = new("standard:dodge", Suit.Spade, 6);
        stock[deck[5] - 1] = new("standard:dodge", Suit.Club, 3);
        stock[deck[8] - 1] = new("standard:dodge", Suit.Spade, 4);

        var (game, registry) = Opening(stock);
        foreach (var id in hand[..2])
        {
            Play(game, 0, id);
            if (Next(game).Kind != DecisionKind.PlayCard) Skip(game);
            AtPlay(game, 0);
        }
        var offer = game.GetLegalActions(0).Single(a => a.ProgramSkillId == CaifengId);
        Require(offer is { ProgramActivationId: "exchange", MinCardCount: 1, MaxCardCount: >= 3, MaxTargetCount: 0 } &&
            offer.SelectableCardIds.Order().SequenceEqual(hand[1..].Order()),
            "Caifeng accepts the equipped card and either hand card, but not the replaced equipment.");
        RejectCaifeng(game, []);
        RejectCaifeng(game, [hand[2], hand[2]]);
        RejectCaifeng(game, [hand[0]]);
        RejectCaifeng(game, [Hand(game, 1)[0]]);
        RejectCaifeng(game, [hand[2]], [1]);

        // With one heart paid, all three other suits are eligible. With a club
        // too, the replaced diamond and the buried spade are the only matches.
        var single = Cold(game, registry);
        PayCaifeng(single, [hand[2]], [hand[0], deck[5], deck[8]]);
        Same(single, GameReplay.Replay(single.CreateCheckpoint().Options, single.AcceptedCommands, registry));
        var shortage = Cold(game, registry);
        PayCaifeng(shortage, hand[1..], [hand[0]]);
        Require(Hand(shortage, 0).SequenceEqual([hand[0]]),
            "A short pool yields all matches without replacement or an ordinary draw.");
        PayCaifeng(game, hand[1..3], [hand[0], deck[8]]);
        Require(Pile(game).SequenceEqual(deck.Where(id => id != deck[8])) &&
            Hand(game, 0).Order().SequenceEqual(new[] { hand[3], hand[0], deck[8] }.Order()) &&
            game.CreateSnapshot(0).Players[0].Equipment.Count == 0 &&
            Enumerable.Range(1, 3).All(seat => game.CreateSnapshot(seat).Players[0].Hand.Count == 0),
            "The mixed gain preserves the remaining deck order and keeps the recipient's hand private.");
        game = Cold(game, registry);
        RejectCaifeng(game, [hand[3]]);

        Array.Fill(stock, new("standard:dodge", Suit.Heart, 2));
        var (miss, _) = Opening(stock);
        PayCaifeng(miss, [hand[0]], []);
        Require(Pile(miss).SequenceEqual(deck) && Hand(miss, 0).SequenceEqual(hand[1..]),
            "A failed search pays the card and spends the map exchange without recycling the piles.");
        NextRound(miss);
        Require(!Journey(miss).Exchanged && miss.GetLegalActions(0).Any(a => a.ProgramSkillId == CaifengId),
            "A new journey restores the exchange even after the previous search found no cards.");
    }

    private static void PayCaifeng(GameEngine game, int[] cards, int[] eligible)
    {
        var map = Journey(game);
        var before = game.CardMovements.Count;
        var events = game.Events.Count;
        Accept(game, new UseProgramSkillCommand(0, CaifengId, "exchange", cards, [], game.Revision, P(game)!.PromptId));
        AtPlay(game, 0);
        var moves = game.CardMovements.Skip(before).ToArray();
        var costs = moves.Where(m => m.To == CardLocation.DiscardPile).ToArray();
        var gains = moves.Where(m => m.To == CardLocation.Hand(0)).ToArray();
        Require(costs.Select(m => m.CardId).Order().SequenceEqual(cards.Order()) &&
            costs.All(m => m.BatchId > 0 && m.BatchId == costs[0].BatchId &&
                m.Reason.Value == "skill-program.ol:caifeng.DiscardSelected") &&
            gains.Length == Math.Min(cards.Length, eligible.Length) && gains.Select(m => m.CardId).Distinct().Count() == gains.Length &&
            gains.All(m => eligible.Contains(m.CardId) && m.Sequence > costs.Max(c => c.Sequence) &&
                m.BatchId > 0 && m.BatchId == gains[0].BatchId && m.Reason.Value == "skill-program.ol:caifeng.obtain" &&
                (m.From == CardLocation.DiscardPile || m.From == CardLocation.DrawPile)) &&
            Enumerable.Range(1, 3).All(seat => game.CreateSnapshot(seat).Players[0].Hand.Count == 0) &&
            !game.Events.Skip(events).Any(e => e.Payload is CardsDrawnEvent),
            "The entire payment precedes one gain batch sampled from both piles without a draw.");
        Require(Journey(game) == (map with { Exchanged = true }) && !game.GetLegalActions(0).Any(a => a.ProgramSkillId == CaifengId),
            "The exchange is spent for this map and does not advance the route.");
        RejectCaifeng(game, [Hand(game, 0)[0]]);
    }

    private static void RejectCaifeng(GameEngine game, int[] cards, int[]? targets = null)
    {
        var revision = game.Revision;
        var prompt = P(game)!.PromptId;
        var before = game.CardMovements.Count;
        Require(!game.Submit(new UseProgramSkillCommand(0, CaifengId, "exchange", cards, targets ?? [], revision, prompt)).Accepted &&
            game.Revision == revision && P(game)?.PromptId == prompt && game.CardMovements.Count == before,
            "An invalid or already spent exchange preserves the current prompt and moves no cards.");
    }
}
