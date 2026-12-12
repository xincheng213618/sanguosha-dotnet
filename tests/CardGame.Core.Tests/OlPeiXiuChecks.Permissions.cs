using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlPeiXiuChecks
{
    private static (GameEngine Game, ContentRegistry Registry, int[] Cards) UseReward(
        int seed, string road, string name, params string[] kinds)
    {
        var stock = Stock();
        Array.Fill(stock, new("standard:dodge", Suit.Heart, 2));
        var probe = Opening(stock, seed: seed).Game;
        var owner = Hand(probe, 0);
        var actor = Hand(probe, 1);
        for (int i = 0; i < road.Length; i++)
            stock[owner[i] - 1] = new("standard:crossbow", OlPeiXiuMapChecks.Direction(road[i]), 1);
        for (int i = 0; i < kinds.Length; i++) stock[actor[i] - 1] = new($"standard:{kinds[i]}", Suit.Spade, 8);
        if (name == "baxi")
            foreach (var card in Pile(probe).Take(4)) stock[card - 1] = new("standard:slash", Suit.Heart, 7);
        var (game, registry) = Opening(stock, seed: seed);
        foreach (var card in owner.Take(road.Length))
        {
            Play(game, 0, card);
            Require(Next(game).SkillPrompt?.SkillId == Jinlan, "A known road opens.");
            Activate(game);
            AtPlay(game, 0);
        }
        Pass(game, 0);
        string skill = $"ol:map-{name}";
        Require(Next(game).Choices.Any(c => c.Parameters.GetValueOrDefault("map-skill") == skill),
            $"Reach {name} in {Journey(game).Map.Name}.");
        Answer(game, c => c.Parameters["map-skill"] == skill);
        var offer = Next(game);
        Require(offer.IsPrivate && offer.ValidTargetSeats.Contains(0) == (name == "donglai") &&
            offer.Choices.Any(c => c.Targets.Count == 0), "Only Donglai allows the holder, and all three are optional.");
        Answer(game, c => c.Targets.SequenceEqual([1]));
        AtPlay(game, 1);
        return (Cold(game, registry), registry, actor);
    }

    internal static void Permissions()
    {
        var (game, registry, cards) = UseReward(8, "→→↑", "donglai", "slash", "slash", "slash");
        Play(game, 1, cards[0], 3);
        Dodge(game, 3);
        AtPlay(game, 1);
        Require(game.GetLegalActions(1).All(a => a.CardId != cards[1] || !a.TargetSeats.Contains(3)),
            "Donglai applies to exactly one use, including a distant Slash.");
        Play(game, 1, cards[1], 2);
        Dodge(game, 2);
        AtPlay(game, 1);
        Require(game.GetLegalActions(1).All(a => a.CardId != cards[2]), "Only the second Slash spent an ordinary use.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        (game, registry, cards) = UseReward(6, "↑", "baxi", "draw_two", "slash", "slash");
        var top = Pile(game).Take(2).ToArray();
        Play(game, 1, cards[0]);
        AtPlay(game, 1);
        Play(game, 1, top[0], 2);
        Dodge(game, 2);
        AtPlay(game, 1);
        game = Cold(game, registry);
        Require(game.GetLegalActions(1).All(a => a.CardId != top[1] && (a.CardId != cards[1] || !a.TargetSeats.Contains(3))),
            "Baxi excludes later draws and gives no range.");
        foreach (int id in cards[1..3])
        {
            Play(game, 1, id, 2);
            Dodge(game, 2);
            AtPlay(game, 1);
        }
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        var probe = ContentRegistry.Build(new StandardContentPackage(), new Fixture(Stock(), 4, 0));
        int qin = Enumerable.Range(1, 15).Append(21).First(seed => Journey(Start(probe, seed)).Map.Name == "秦州");
        (game, registry, cards) = UseReward(qin, "", "qinzhou", "arrow_barrage", "slash");
        Play(game, 1, cards[0]);
        Dodge(game, 2);
        game = Cold(game, registry);
        Dodge(game, 3);
        AtPlay(game, 1);
        Require(game.Events.Any(e => e.Payload is CardEffectSkippedEvent { TargetSeat: 0, CardKind: CardKind.ArrowBarrage }),
            "Only the holder is protected from this use.");
        Play(game, 1, cards[1], 0);
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 0 }, "The next Slash is unprotected.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        // Responding with Dodge counts as using the next card. Playing a
        // Slash to answer Duel does not use up Qinzhou's protection.
        foreach (bool respondWithDodge in new[] { true, false })
        {
            var stock = Stock();
            Array.Fill(stock, new("standard:dodge", Suit.Heart, 2));
            var initial = Opening(stock, seed: qin).Game;
            int ask = Hand(initial, 1)[0];
            var responder = Hand(initial, 2);
            stock[ask - 1] = new(respondWithDodge ? "standard:slash" : "standard:duel", Suit.Heart, 7);
            stock[responder[0] - 1] = new(respondWithDodge ? "standard:dodge" : "standard:slash", Suit.Heart, 7);
            stock[responder[1] - 1] = new("standard:barbarian_assault", Suit.Heart, 7);
            (game, registry) = Opening(stock, seed: qin);
            Pass(game, 0);
            Next(game);
            Answer(game, c => c.Parameters["map-skill"] == "ol:map-qinzhou");
            Next(game);
            Answer(game, c => c.Targets.SequenceEqual([2]));
            AtPlay(game, 1);
            Play(game, 1, ask, 2);
            Require(Next(game).PlayerSeat == 2, "The marked participant answers before taking a turn.");
            Answer(game, c => c.Cards.SequenceEqual([responder[0]]));
            if (Next(game).Kind == DecisionKind.RespondSlash) Answer(game, c => c.Cards.Count == 0);
            Pass(game, 1);
            AtPlay(game, 2);
            game = Cold(game, registry);
            int hp = game.State.Players[0].Hp;
            Play(game, 2, responder[1]);
            while (Next(game).Kind == DecisionKind.RespondSlash) Answer(game, c => c.Cards.Count == 0);
            AtPlay(game, 2);
            Require(game.State.Players[0].Hp == hp - (respondWithDodge ? 1 : 0),
                "Qinzhou distinguishes an actual response use from a played response.");
            Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
        }

        static void Dodge(GameEngine g, int seat)
        {
            Require(Next(g) is { Kind: DecisionKind.RespondDodge } response && response.PlayerSeat == seat,
                $"Seat {seat} has a normal response.");
            Answer(g, c => c.Cards.Count == 1);
        }
    }

    internal static void RedirectedSlash()
    {
        var stock = Stock();
        GameEngine Begin(out ContentRegistry registry)
        {
            registry = ContentRegistry.Build(new StandardContentPackage(), new PassiveSetup(stock, 3, ["jingzhao"], redirect: true));
            return Start(registry, 7, PassiveHero);
        }
        var hand = Hand(Begin(out _), 1);
        stock[hand[0] - 1] = new("standard:duel", Suit.Club, 1);
        stock[hand[1] - 1] = new("standard:qinggang_sword", Suit.Spade, 6);
        stock[hand[2] - 1] = new("standard:slash", Suit.Spade, 8);
        var game = Begin(out var registry);
        Pass(game, 0);
        AtPlay(game, 1);
        Play(game, 1, hand[0], 0);
        if (Next(game).Kind == DecisionKind.RespondSlash) Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, 1);
        int hp = game.State.Players[0].Hp;
        Play(game, 1, hand[1]);
        AtPlay(game, 1);
        Play(game, 1, hand[2], 3);
        Require(Next(game).SkillPrompt?.SkillId == "classic:liuli", "The original target may redirect the Slash.");
        Activate(game);
        Next(game);
        Answer(game, c => c.Targets.SequenceEqual([0]));
        Next(game);
        game = Cold(game, registry);
        Answer(game, c => c.Cards.Count == 1);
        AtPlay(game, 1);
        Require(game.State.Players[0].Hp == hp && game.Events.Count(e => e.Payload is
            CardEffectSkippedEvent { CardKind: CardKind.Slash, TargetSeat: 0 }) == 1,
            "Jingzhao protects the new target after Liuli redirects the Slash.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void Jingzhao()
    {
        foreach (bool slashFirst in new[] { true, false })
        {
            var stock = Stock();
            var hand = Hand(WithMapSkills(stock, 3, "jingzhao").Game, 1);
            stock[hand[0] - 1] = new("standard:slash", Suit.Spade, 8);
            stock[hand[1] - 1] = new("standard:duel", Suit.Club, 1);
            var (game, registry) = WithMapSkills(stock, 3, "jingzhao");
            int hp = game.State.Players[0].Hp;
            Pass(game, 0);
            AtPlay(game, 1);
            foreach (int id in slashFirst ? hand[..2] : hand[..2].Reverse())
            {
                Play(game, 1, id, 0);
                if (Next(game).Kind is DecisionKind.RespondDodge or DecisionKind.RespondSlash)
                    Answer(game, c => c.Cards.Count == 0);
                AtPlay(game, 1);
                game = Cold(game, registry);
            }
            Require(game.State.Players[0].Hp == hp - 1 &&
                game.Events.Count(e => e.Payload is CardEffectSkippedEvent { TargetSeat: 0 }) == 1,
                "The other category is ineffective in either order.");
            Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
        }
    }
}
