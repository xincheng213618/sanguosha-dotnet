using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlPeiXiuChecks
{
    internal static void Contests()
    {
        const string judge = "ol:map-juancheng", contest = "ol:map-lujiang";
        var (game, registry) = Prepared(11, "↑←", 2);
        var own = Hand(game, 0);
        var top = Pile(game);
        Answer(game, c => c.Parameters["map-skill"] == judge);
        AtPlay(game, 1);
        Require(Hand(game, 0).SequenceEqual(own.Concat(top.Take(2))) && Pile(game).SequenceEqual(top.Skip(3)) &&
            game.Events.Select(e => e.Payload).OfType<JudgmentResolvedEvent>()
                .Where(e => e.Reason == "鄄城" && e.TargetSeat == 0)
                .Select(e => e.Succeeded).SequenceEqual([true, true, false]) &&
            game.Events.Count(e => e.Payload is ProgramJudgmentCardClaimedEvent { SkillId: judge }) == 2 &&
            game.CardMovements.Any(m => m.CardId == top[2] && m.From == CardLocation.Judgment(0) &&
                m.To == CardLocation.DiscardPile),
            "Juancheng claims spade and club without prompting, then discards the heart and stops.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        (game, registry) = ToReward(12, "←↓");
        Answer(game, c => c.Parameters["map-skill"] == contest);
        Require(Next(game) is { IsPrivate: true, SkillPrompt.SkillId: contest, PlayerSeat: 0 },
            "The holder can decline Lujiang.");
        Answer(game, c => c.Targets.Count == 0);
        AtPlay(game, 1);
        Require(!game.Events.Any(e => e.Payload is PindianResultDeterminedEvent),
            "Declining commits no comparison.");

        foreach (var rank in new[] { 1, 2, 13 })
        {
            (game, registry) = Prepared(12, "←↓", rank);
            own = Hand(game, 0);
            var other = Hand(game, 2);
            top = Pile(game);
            Answer(game, c => c.Parameters["map-skill"] == contest);
            Require(Next(game).ValidTargetSeats.SequenceEqual([1, 2, 3]), "Lujiang excludes self.");
            Answer(game, c => c.Targets.SequenceEqual([2]));
            Require(Next(game) is { PlayerSeat: 0, IsPrivate: true, SkillPrompt.SkillId: contest },
                "The holder selects a comparison card privately.");
            Answer(game, c => c.Cards.SequenceEqual([own[0]]));
            Require(Next(game) is { PlayerSeat: 2, IsPrivate: true, SkillPrompt.SkillId: contest } &&
                game.CreateSnapshot(1).PendingDecision is null, "Only the opponent receives the reply.");
            if (rank == 1) game = Cold(game, registry);
            Answer(game, c => c.Cards.SequenceEqual([other[0]]));
            AtPlay(game, 1);
            Require(game.Events.Count(e => e.Payload is PindianResultDeterminedEvent { SkillId: contest }) == 1 &&
                Hand(game, 0).SequenceEqual(own.Skip(1).Concat(top.Take(rank > 2 ? 2 : 0))) &&
                Hand(game, 2).SequenceEqual(other.Skip(1).Concat(top.Take(rank < 2 ? 2 : 0))) &&
                Pile(game).SequenceEqual(top.Skip(rank == 2 ? 0 : 2)),
                "Only the winner draws two. Neither side draws for equal ranks.");
            Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
        }

        static (GameEngine Game, ContentRegistry Registry) Prepared(int seed, string path, int rank)
        {
            var stock = Stock();
            Array.Fill(stock, new("standard:dodge", Suit.Heart, 2));
            var probe = Opening(stock, seed: seed).Game;
            var ids = Hand(probe, 0);
            for (int i = 0; i < path.Length; i++)
                stock[ids[i] - 1] = new("standard:crossbow", OlPeiXiuMapChecks.Direction(path[i]), 1);
            stock[ids[2] - 1] = new("standard:dodge", Suit.Spade, rank);
            if (seed == 11)
            {
                // Both black suits already in hand, so Maozhu leaves the judgment cards in place.
                var deck = Pile(probe);
                stock[ids[3] - 1] = new("standard:dodge", Suit.Club, 2);
                stock[deck[2] - 1] = new("standard:dodge", Suit.Spade, 4);
                stock[deck[3] - 1] = new("standard:dodge", Suit.Club, 6);
            }
            var setup = Opening(stock, seed: seed);
            foreach (var id in ids.Take(path.Length))
            {
                Play(setup.Game, 0, id);
                Require(Next(setup.Game).SkillPrompt?.SkillId == Jinlan, "The slide reaches a known road.");
                Activate(setup.Game);
                AtPlay(setup.Game, 0);
            }
            Pass(setup.Game, 0);
            Require(Next(setup.Game).SkillPrompt?.SkillId == Maozhu, "Maozhu offers the visited city.");
            return setup;
        }
    }
}
