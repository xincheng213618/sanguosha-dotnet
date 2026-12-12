using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlPeiXiuChecks
{
    internal static void MapCards()
    {
        SearchMapDeck();

        // The same two-option award must permit either the province or the visited city.
        var stock = Stock();
        Array.Fill(stock, new("standard:dodge", Suit.Heart, 2));
        var (probe, _) = Opening(stock, seed: 3);
        var ids = Hand(probe, 0);
        var pile = Pile(probe);
        stock[ids[0] - 1] = new("standard:crossbow", Suit.Heart, 1);
        stock[ids[1] - 1] = new("standard:dodge", Suit.Spade, 8);
        stock[ids[2] - 1] = new("standard:dodge", Suit.Club, 7);
        stock[ids[3] - 1] = new("standard:dodge", Suit.Diamond, 2);
        stock[pile[2] - 1] = new("standard:arrow_barrage", Suit.Heart, 1);
        stock[pile[4] - 1] = new("standard:arrow_barrage", Suit.Heart, 2);
        var (game, registry) = Opening(stock, seed: 3);
        Visit(game, ids[0]);
        Require(Journey(game) is { Map.Name: "冀州", Visited: 2 } && Hand(game, 0).Contains(pile[0]),
            "The initial city draw precedes the grant of Changshan.");
        var city = Cold(game, registry);
        SelectReward(game, "ol:map-jizhou", CardLocation.DrawPile, [pile[2]], 1);
        SelectReward(city, "ol:map-changshan", CardLocation.DrawPile, [pile[1], pile[3]], 2);
        Require(Pile(game).SequenceEqual(pile.Skip(1).Except([pile[2]])) &&
            Pile(city).SequenceEqual(pile.Skip(1).Except([pile[1], pile[3]])),
            "Each branch takes the first matching entries and leaves all others in order.");
        Same(city, GameReplay.Replay(city.CreateCheckpoint().Options, city.AcceptedCommands, registry));

        Array.Fill(stock, new("standard:dodge", Suit.Heart, 2));
        (probe, _) = Opening(stock, hand: 7, seed: 8);
        ids = Hand(probe, 0);
        stock[ids[0] - 1] = new("standard:crossbow", Suit.Diamond, 1);
        foreach (var id in ids[1..5]) stock[id - 1] = new("standard:dodge", Suit.Club, 7);
        stock[ids[5] - 1] = new("standard:dodge", Suit.Spade, 8);
        (game, registry) = Opening(stock, hand: 7, seed: 8);
        Accept(game, new UseProgramSkillCommand(0, CaifengId, "exchange", ids[1..6], [], game.Revision, P(game)!.PromptId));
        AtPlay(game, 0);
        Visit(game, ids[0]);
        Require(Journey(game) is { Map.Name: "青州", Visited: 4 }, "The slide north lights only Linzi.");
        game = Cold(game, registry);
        var remaining = Pile(game);
        SelectReward(game, "ol:map-linzi", CardLocation.DiscardPile, ids[1..5], 3);
        Require(Pile(game).SequenceEqual(remaining), "Linzi leaves the draw pile intact.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        static void Visit(GameEngine game, int id)
        {
            Play(game, 0, id);
            Require(Next(game).SkillPrompt?.SkillId == Jinlan, "The opening slide is available.");
            Activate(game);
            Pass(game, 0);
            Require(Next(game).SkillPrompt?.SkillId == Maozhu, "A reward is offered after the turn.");
        }

        static void SelectReward(GameEngine game, string skillId, CardLocation from, int[] eligible, int count)
        {
            var before = game.CardMovements.Count;
            Answer(game, c => c.Parameters.GetValueOrDefault("map-skill") == skillId);
            AtPlay(game, 1);
            var moves = game.CardMovements.Skip(before).Where(m => m.To == CardLocation.Hand(0)).ToArray();
            Require(moves.Length == count && moves.Select(m => m.CardId).Distinct().Count() == count &&
                moves.All(m => m.From == from && m.BatchId > 0 && m.BatchId == moves[0].BatchId &&
                    m.Reason.Value == $"skill-program.{skillId}.obtain" && eligible.Contains(m.CardId)) &&
                Enumerable.Range(1, 3).All(seat => game.CreateSnapshot(seat).Players[0].Hand.Count == 0),
                $"{skillId}: one exact acquisition batch with no ordinary draw or leaked hand.");
        }
    }

    private static void SearchMapDeck()
    {
        // Listed top first. Use different weapon kinds of equal range and one printed override.
        CardKind[] kinds = [CardKind.Slash, CardKind.ThunderSlash, CardKind.FireSlash, CardKind.IronChain,
            CardKind.QinggangSword, CardKind.CixiongDoubleSwords, CardKind.Dawan, CardKind.Dilu,
            CardKind.Crossbow, CardKind.Crossbow, CardKind.QilinBow, CardKind.FireAttack, CardKind.Dodge];
        var top = kinds.Select((kind, i) => new Card(i + 1, kind, Suit.Heart, 2)).ToArray();
        top[9] = top[9] with { PrintedAttackRange = 4 };
        var pile = top.Reverse().ToArray();
        Check("beiping", [1, 2]);
        Check("lean", [2, 4]);
        Check("longxi", [8]);
        Check("yanmen", [5, 7]);
        Check("juyan", [5, 9, 10]);
        Check("wuxiang", [12]);
        Check("changshan", [13]);
        Check("jizhou", []);
        Check("fufeng", [4], top[0]);
        Check("fufeng", [5], top[0], top[3]);
        Check("fufeng", [], top[0], top[3], top[4]);

        void Check(string name, int[] expected, params Card[] hand) =>
            Require(PeiXiuCardRewards.FromDeck("ol:map-" + name, pile, hand).Select(c => c.Id).SequenceEqual(expected),
                $"{name}: select the earliest qualifying cards without duplicating a group or inventing missing cards.");
    }
}
