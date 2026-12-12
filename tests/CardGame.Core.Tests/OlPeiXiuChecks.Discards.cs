using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlPeiXiuChecks
{
    internal static void Discards()
    {
        var stock = Stock();
        Array.Fill(stock, new("standard:dodge", Suit.Heart, 2));
        var probe = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, 4, 0));
        var seeds = new Dictionary<string, int>();
        foreach (var seed in Enumerable.Range(1, 15).Append(21))
        {
            seeds[Journey(Start(probe, seed)).Map.Name] = seed;
            if (seeds.ContainsKey("秦州") && seeds.ContainsKey("益州")) break;
        }
        Tianshui(seeds["秦州"], stock);
        Juchao();
        Linqiong(seeds["益州"]);
    }

    private static void Tianshui(int seed, ContentDeckPhysicalCard[] stock)
    {
        const string id = "ol:map-tianshui";
        var probe = Opening(stock, seed: seed).Game;
        var road = Hand(probe, 0)[0];
        var hand = Hand(probe, 2);
        stock[road - 1] = new("standard:crossbow", Suit.Spade, 1);
        stock[hand[0] - 1] = new("standard:fire_slash", Suit.Heart, 5);
        var (game, registry) = Opening(stock, seed: seed);
        Play(game, 0, road);
        Require(Next(game).SkillPrompt?.SkillId == Jinlan, "East leads to Tianshui.");
        Activate(game);
        Pass(game, 0);
        Next(game);
        Answer(game, c => c.Parameters["map-skill"] == id);
        Require(Next(game) is { PlayerSeat: 0, ValidTargetSeats.Count: 4 }, "Tianshui also permits one's own hand.");
        var own = Hand(game, 0);
        var top = Pile(game).Take(2).ToArray();
        var self = Cold(game, registry);
        Answer(self, c => c.Targets.SequenceEqual([0]));
        Require(Next(self).ValidCardIds.ToHashSet().SetEquals(own), "Self-selection excludes equipment.");
        Answer(self, c => c.Cards.SequenceEqual([own[0]]));
        AtPlay(self, 1);
        Require(Hand(self, 0).SequenceEqual(own.Skip(1).Concat(top)), "Self-discard can earn the two cards.");

        Answer(game, c => c.Targets.SequenceEqual([2]));
        var slots = Next(game);
        Require(slots is { IsPrivate: true, ValidCardIds.Count: 0 } && slots.Choices.Count == hand.Length &&
            slots.Choices.All(c => c.Cards.Count == 0 && c.Parameters.ContainsKey("slot-index")) &&
            Enumerable.Range(1, 3).All(seat => game.CreateSnapshot(seat).PendingDecision is null),
            "Tianshui hides card ids and kinds for the entire foreign hand.");
        var slash = Cold(game, registry);
        Answer(slash, c => c.Parameters["slot-index"] == "0");
        AtPlay(slash, 1);
        Require(Hand(slash, 0).SequenceEqual(own) && Hand(slash, 2).SequenceEqual(hand.Skip(1)) &&
            Pile(slash).Take(2).SequenceEqual(top), "An elemental Slash cannot earn the draw.");
        Answer(game, c => c.Parameters["slot-index"] == "1");
        AtPlay(game, 1);
        Require(Hand(game, 2).SequenceEqual(hand.Except([hand[1]])) && Hand(game, 0).SequenceEqual(own.Concat(top)),
            "The other hidden slot pays a non-Slash and the holder draws two.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void Juchao()
    {
        var (game, registry) = ToReward(12, "↓→");
        Answer(game, c => c.Parameters["map-skill"] == "ol:map-juchao");
        Require(Next(game).ValidTargetSeats.Order().SequenceEqual([1, 2, 3]), "Juchao selects one other holder.");
        var before = game.CardMovements.Count;
        var equipment = game.CreateSnapshot(0).Players[0].Equipment.Single().Id;
        var other = Hand(game, 1)[0];
        Answer(game, c => c.Targets.SequenceEqual([1]));
        Require(Next(game).ValidCardIds.Contains(equipment), "A held equipment card can pay the first half.");
        Answer(game, c => c.Cards.SequenceEqual([equipment]));
        Require(Next(game) is { PlayerSeat: 0, TargetSeat: 1, ValidCardIds.Count: 0 } &&
            game.CardMovements.Count == before, "No early payment when selecting a hidden card.");
        game = Cold(game, registry);
        Answer(game, c => c.Parameters["slot-index"] == "0");
        AtPlay(game, 1);
        var moves = game.CardMovements.Skip(before).Where(m => m.To == CardLocation.DiscardPile).ToArray();
        Require(moves.Length == 2 && moves.Select(m => m.CardId).ToHashSet().SetEquals([equipment, other]) &&
            moves.All(m => m.BatchId == moves[0].BatchId && m.NativeDiscard?.ExecutorSeat == 0) &&
            game.Events.Any(e => e.Payload is NativeLogicalDiscardInvocationRecordedEvent
                { InitiatorSeat: 0, ExecutorSeat: 0, SubjectSeat: null, ActualCount: 2, HandCount: 1 }),
            "Juchao is one discard by its holder, paid by two owners in one batch.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void Linqiong(int seed)
    {
        var (game, registry) = ToReward(seed, "←↓");
        Answer(game, c => c.Parameters["map-skill"] == "ol:map-linqiong");
        var first = Next(game);
        var before = game.CardMovements.Count;
        Require(first.ValidTargetSeats.Count == 4, "Linqiong permits any number of living payers including self.");
        Answer(game, c => c.Targets.SequenceEqual([3]));
        Require(!Next(game).ValidTargetSeats.Contains(3), "A payer cannot be chosen twice.");
        var decline = Cold(game, registry);
        Answer(decline, c => c.Parameters["program-action"] == "map-discard-pass");
        AtPlay(decline, 1);
        Require(decline.CardMovements.Count == before, "Declining a partial target list discards nothing.");
        Answer(game, c => c.Targets.SequenceEqual([1]));
        Next(game);
        Answer(game, c => c.Parameters["program-action"] == "map-discard-confirm");
        var cards = new List<int>();
        foreach (var seat in new[] { 1, 3 })
        {
            var prompt = Next(game);
            var revision = game.Revision;
            Require(prompt.IsPrivate && prompt.PlayerSeat == seat && prompt.ValidCardIds.ToHashSet().SetEquals(Hand(game, seat)) &&
                game.CardMovements.Count == before &&
                Enumerable.Range(0, 4).Where(p => p != seat).All(p => game.CreateSnapshot(p).PendingDecision is null) &&
                !game.Submit(new AnswerPromptCommand(0, prompt.PromptId, prompt.Choices[0].Id, revision)).Accepted &&
                game.Revision == revision, "Each payer chooses privately before any selected card moves.");
            game = Cold(game, registry);
            cards.Add(Hand(game, seat)[1]);
            Answer(game, c => c.Cards.SequenceEqual([cards[^1]]));
        }
        AtPlay(game, 1);
        var moves = game.CardMovements.Skip(before).Where(m => m.To == CardLocation.DiscardPile).ToArray();
        var actions = game.Events.Select(e => e.Payload).OfType<NativeLogicalDiscardInvocationRecordedEvent>()
            .Where(e => e.LastBatchId == moves[0].BatchId).ToArray();
        Require(moves.Length == 2 && moves.Select(m => m.CardId).ToHashSet().SetEquals(cards) &&
            moves.All(m => m.BatchId > 0 && m.BatchId == moves[0].BatchId && m.NativeDiscard?.ExecutorSeat == m.From.OwnerSeat) &&
            actions.Length == 2 && actions.Select(e => e.ExecutorSeat).ToHashSet().SetEquals([1, 3]) &&
            actions.All(e => e.InitiatorSeat == 0 && e.SubjectSeat == e.ExecutorSeat && e.ActualCount == 1),
            "Linqiong commits one simultaneous batch with separate logical discards by each payer.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }
}
