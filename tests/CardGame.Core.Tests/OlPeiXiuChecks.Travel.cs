using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;
using static OlPeiXiuMapChecks;

internal static partial class OlPeiXiuChecks
{
    internal static void Travel()
    {
        // The same independent route table drives both the geometry checks and public commands.
        const int hand = 14;
        var stock = Stock();
        Array.Fill(stock, new("standard:dodge", Suit.Heart, 2));
        var probe = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, hand, 0, true));
        var setups = new Dictionary<string, (int Seed, int[] Hand, int[] Deck)>();
        var sampled = 0;
        foreach (var seed in Enumerable.Range(1, 15).Append(21))
        {
            var game = Start(probe, seed, Wounded);
            setups.Add(Journey(game).Map.Name, (seed, Hand(game, 0), Pile(game)));
        }

        EachRoute((name, start, _, cells, path, stops, lit) =>
        {
            var (seed, ids, deck) = setups[name];
            var cards = stock.ToArray();
            for (int i = 0; i < path.Length; i++)
                cards[ids[i] - 1] = new("standard:crossbow", Direction(path[i]), 1);
            cards[ids[7] - 1] = new("standard:crossbow", Direction(path[0]), 1);
            cards[ids[8] - 1] = new("standard:crossbow", Suit.Diamond, 1);
            for (int i = 0; i < 4; i++) cards[ids[9 + i] - 1] = new("standard:dodge", (Suit)i, 2);
            // Yong ends with a two-city slide. The final diamond is played on this slide,
            // so the buried diamond must be obtained only after the draw and recovery.
            var replenish = name == "雍州";
            if (replenish)
            {
                cards[ids[8] - 1] = new("standard:dodge", Suit.Heart, 2);
                cards[ids[12] - 1] = new("standard:dodge", Suit.Heart, 2);
                cards[deck[^1] - 1] = new("standard:dodge", Suit.Diamond, 8);
                cards[ids[13] - 1] = new("standard:dodge", Suit.Diamond, 9);
            }
            var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(cards, hand, 0, true));
            var game = Start(registry, seed, Wounded);
            var map = Journey(game).Map;
            Require(map.Name == name && map.Start == start, $"{name}: seeded map.");
            if (name == "司州")
            {
                Play(game, 0, ids[8]); // No road north at 13.
                AtPlay(game, 0);
            }
            Play(game, 0, ids[7]);
            Require(Next(game).SkillPrompt?.SkillId == Jinlan, $"{name}: optional slide.");
            Skip(game);
            AtPlay(game, 0);
            Require(Journey(game).Position == start && Journey(game).Visited == 0, $"{name}: passing never moves.");
            Accept(game, new UseProgramSkillCommand(0, CaifengId, "exchange", [ids[13]], [], game.Revision, P(game)!.PromptId));
            AtPlay(game, 0);

            var visited = 0;
            for (var i = 0; i < path.Length; i++)
            {
                var hp = game.State.Players[0].Hp;
                var count = Hand(game, 0).Length;
                var final = i == path.Length - 1;
                var rewards = lit[i].Select(cell => map.Cities.Single(city => city.Cell == cell)).ToArray();
                foreach (var cell in lit[i]) visited |= 1 << Array.IndexOf(cells, cell);
                Play(game, 0, ids[i]);
                Require(Next(game).SkillPrompt?.SkillId == Jinlan, $"{name}: missing slide prompt {i + 1}.");
                if (replenish && final) game = Cold(game, registry);
                Activate(game);
                AtPlay(game, 0);
                var current = Journey(game);
                Require(Hand(game, 0).Length == count - 1 + rewards.Where(c => c.Effect == PeiXiuEffect.Draw).Sum(c => c.Amount)
                        + (replenish && final ? 1 : 0) &&
                    game.State.Players[0].Hp == Math.Min(game.State.Players[0].MaxHp,
                        hp + rewards.Where(c => c.Effect == PeiXiuEffect.Recover).Sum(c => c.Amount)),
                    $"{name}: {path[..(i + 1)]} pays the cities exactly once.");
                Require(final ? current is { Number: 2, Visited: 0, Exchanged: false } &&
                        current.Completed.Single() == map && current.Position == current.Map.Start
                    : current is { Number: 1, Exchanged: true } && current.Position == stops[i] && current.Visited == visited,
                    $"{name}: {path[..(i + 1)]} updates the current map.");
                Require(game.GetLegalActions(0).Any(a => a.ProgramSkillId == CaifengId) == final,
                    $"{name}: only completion renews the exchange.");
            }
            if (replenish)
            {
                Require(Hand(game, 0).Contains(deck[^1]), "Maozhu replenishes a missing suit after the last city.");
                game = Cold(game, registry);
                Accept(game, new UseProgramSkillCommand(0, CaifengId, "exchange", [deck[^1]], [], game.Revision, P(game)!.PromptId));
                AtPlay(game, 0);
                Require(Journey(game).Exchanged, "The second map grants another usable exchange in this Play phase.");
                Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
            }

            // A finished province's cities stay eligible after opening the next map.
            var pool = map.Cities.Select(c => c.SkillId).Append(map.SkillId).Append(Journey(game).Map.SkillId)
                .Where(registry.Skills.ContainsKey).ToHashSet();
            if (pool.Count <= 3) return;
            Pass(game, 0);
            var offer = Next(game);
            var choices = offer.Choices.Select(c => c.Parameters.GetValueOrDefault("map-skill")).ToArray();
            Require(offer.SkillPrompt?.SkillId == Maozhu && choices.Length == 3 &&
                choices.Distinct().Count() == 3 && choices.All(id => id != null && pool.Contains(id)),
                $"{name}: choose three distinct registered skills without any unvisited city of the new map.");
            if (sampled++ == 0)
            {
                var restored = Cold(game, registry);
                Require(P(restored)!.Choices.Select(c => c.Id).SequenceEqual(offer.Choices.Select(c => c.Id)),
                    "The turn-end offer cannot reroll on restore.");
            }
        });
        Require(sampled > 0, "At least one route must exercise random sampling across maps.");
    }
}
