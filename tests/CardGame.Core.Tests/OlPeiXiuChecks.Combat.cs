using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlPeiXiuChecks
{
    internal static void Combat()
    {
        MapOrdinaryTricks();
        MapChainedResponse();
        MapElementalAttacks();
        MapAttackerDiscard();
    }

    private static void MapOrdinaryTricks()
    {
        var stock = Stock();
        var (probe, _) = WithMapSkills(stock, 4, "peixian");
        var ids = Hand(probe, 0);
        var other = Hand(probe, 1);
        var counter = Hand(probe, 2)[0];
        stock[ids[0] - 1] = new("standard:duel", Suit.Club, 1);
        stock[ids[1] - 1] = new("standard:barbarian_assault", Suit.Spade, 7);
        stock[ids[2] - 1] = new("standard:arrow_barrage", Suit.Heart, 1);
        stock[ids[3] - 1] = new("standard:nullification", Suit.Spade, 11);
        stock[other[0] - 1] = new("standard:slash", Suit.Spade, 8);
        stock[other[1] - 1] = new("standard:draw_two", Suit.Heart, 7);
        stock[counter - 1] = new("standard:nullification", Suit.Club, 12);
        var (game, registry) = WithMapSkills(stock, 4, "peixian");
        Play(game, 0, ids[0], 1);
        AtPlay(game, 0);
        foreach (var id in ids[1..3])
        {
            Play(game, 0, id);
            AtPlay(game, 0);
        }
        Require(game.State.Players[1].Hp == 1 && game.State.Players[2].Hp == 2 &&
            Hand(game, 1).Length == 4 && Hand(game, 2).Contains(counter),
            "Peixian closes Duel, Assault and Barrage responses, including third-party counterspells.");
        Pass(game, 0);
        AtPlay(game, 1);
        Play(game, 1, other[1]);
        if (Next(game) is { Kind: DecisionKind.Nullification, PlayerSeat: 2 })
            Answer(game, c => c.Cards.Count == 0);
        Require(Next(game) is { Kind: DecisionKind.Nullification, PlayerSeat: 0 },
            "Other players' tricks can still be countered.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([ids[3]]));
        AtPlay(game, 1);
        Require(Hand(game, 1).Length == 3 && Hand(game, 2).Contains(counter),
            "Peixian's own counterspell cannot be countered.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void MapChainedResponse()
    {
        var stock = Stock();
        var (probe, _) = WithMapSkills(stock, 2, "yumen");
        var ids = Hand(probe, 0);
        stock[ids[0] - 1] = new("standard:iron_chain", Suit.Club, 9);
        stock[ids[1] - 1] = new("standard:arrow_barrage", Suit.Heart, 1);
        var (game, registry) = WithMapSkills(stock, 2, "yumen");
        Play(game, 0, ids[0], 1);
        AtPlay(game, 0);
        Play(game, 0, ids[1]);
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 2 } &&
            game.State.Players[1].Hp == 3 && Hand(game, 1).Length == 2,
            "Yumen prevents the chained first target's Dodge and leaves the next target free.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.Count == 1);
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 3 },
            "A restored Barrage checks each responder separately.");
        Answer(game, c => c.Cards.Count == 1);
        AtPlay(game, 0);
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void MapElementalAttacks()
    {
        var stock = Stock();
        var (probe, _) = WithMapSkills(stock, 6, "wudu");
        var ids = Hand(probe, 0);
        stock[ids[0] - 1] = new("standard:alcohol", Suit.Spade, 9);
        stock[ids[1] - 1] = new("standard:thunder_slash", Suit.Club, 5);
        stock[ids[2] - 1] = new("standard:alcohol", Suit.Club, 9);
        stock[ids[3] - 1] = new("standard:fire_slash", Suit.Heart, 4);
        stock[ids[4] - 1] = new("standard:fire_slash", Suit.Heart, 7);
        stock[ids[5] - 1] = new("standard:slash", Suit.Spade, 8);
        var (game, registry) = WithMapSkills(stock, 6, "wudu", "daifang", "dianchi");
        Play(game, 0, ids[0]);
        AtPlay(game, 0);
        Play(game, 0, ids[1], 1);
        AtPlay(game, 0);
        Require(game.State.Players[1].Hp == 2, "Thunder Slash cannot be dodged and does not offer Dianchi.");
        Play(game, 0, ids[2]);
        AtPlay(game, 0);
        Play(game, 0, ids[3], 3);
        Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: "ol:map-dianchi" } &&
            game.State.Players[3].Hp == 2, "The second wine and second Slash are legal. Fire damage offers Dianchi.");
        game = Cold(game, registry);
        Activate(game);
        AtPlay(game, 0);
        Require(game.State.Players[3].Hp == 1, "Dianchi costs the victim one HP for the entire damage instance.");
        Play(game, 0, ids[4], 1);
        AtPlay(game, 0);
        Require(game.State.Players[1].Hp == 1, "Dianchi cannot be offered again this turn.");
        Play(game, 0, ids[5], 1);
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 1 },
            "Daifang leaves normal Slash responses intact.");
        Answer(game, c => c.Cards.Count == 1);
        AtPlay(game, 0);
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void MapAttackerDiscard()
    {
        var stock = Stock();
        var (probe, _) = WithMapSkills(stock, 2, "liangzhou");
        var ids = Hand(probe, 1);
        stock[ids[0] - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[ids[1] - 1] = new("standard:fire_slash", Suit.Heart, 4);
        var (game, registry) = WithMapSkills(stock, 2, "liangzhou");
        Pass(game, 0);
        AtPlay(game, 1);
        Play(game, 1, ids[0]);
        AtPlay(game, 1);
        Play(game, 1, ids[1], 0);
        Require(Next(game) is { PlayerSeat: 1, SkillPrompt.SkillId: "ol:map-liangzhou" },
            "The Slash user must discard even with only equipment left.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([ids[0]]));
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 0 } &&
            game.CardMovements.Any(move => move.CardId == ids[0] && move.From == CardLocation.Equipment(1) &&
                move.To == CardLocation.DiscardPile), "Liangzhou resolves before the Dodge window.");
        Answer(game, c => c.Cards.Count == 1);
        AtPlay(game, 1);
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }
}
