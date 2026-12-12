using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlPeiXiuChecks
{
    internal static void Targets()
    {
        MapDamageTargets();
        MapTrickRecipient();
        MapGroupTrickRecipient();
        MapCounterspellRecipient();
    }

    private static void MapDamageTargets()
    {
        var stock = Stock();
        var (probe, _) = WithMapSkills(stock, 4, "wuwei");
        var ids = Hand(probe, 0);
        stock[ids[0] - 1] = new("standard:slash", Suit.Spade, 8);
        stock[ids[1] - 1] = new("standard:duel", Suit.Club, 1);
        var (game, registry) = WithMapSkills(stock, 4, "wuwei", "handan");
        Play(game, 0, ids[0], 1);
        Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: "ol:map-wuwei" },
            "Wuwei is offered on a normal damage card.");
        var declined = Cold(game, registry);
        Activate(game);
        Require(Next(game) is { ValidTargetSeats: [3] },
            "Wuwei excludes the existing Slash target and keeps the distance restriction.");
        game = Cold(game, registry);
        Answer(game, c => c.Targets.SequenceEqual([3]));
        foreach (var seat in new[] { 1, 3 })
        {
            Require(Next(game) is { Kind: DecisionKind.RespondDodge } dodge && dodge.PlayerSeat == seat,
                "Each actual Slash target can respond once.");
            Answer(game, c => c.Cards.Count == 0);
        }
        AtPlay(game, 0);
        Play(game, 0, ids[1], 2);
        if (Next(game).Kind == DecisionKind.RespondSlash) Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, 0);
        Require(game.State.Players.Skip(1).All(p => p.Hp == 3),
            "Wuwei is spent once and Handan does not distribute the damage trick.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        Skip(declined);
        Require(Next(declined).Kind == DecisionKind.RespondDodge, "A declined Slash keeps its original target.");
        Answer(declined, c => c.Cards.Count == 1);
        AtPlay(declined, 0);
        Play(declined, 0, ids[1], 1);
        Require(Next(declined).SkillPrompt?.SkillId == "ol:map-wuwei", "Declining preserves the turn's use.");
        Activate(declined);
        Require(Next(declined).ValidTargetSeats.Order().SequenceEqual([2, 3]),
            "A Duel may add a distant target.");
        declined = Cold(declined, registry);
        Answer(declined, c => c.Targets.SequenceEqual([2]));
        while (Next(declined).Kind == DecisionKind.RespondSlash) Answer(declined, c => c.Cards.Count == 0);
        AtPlay(declined, 0);
        Require(declined.State.Players[1].Hp == 3 && declined.State.Players[2].Hp == 3 &&
            declined.State.Players[3].Hp == 4, "The native Duel completes for both designated targets.");
        Same(declined, GameReplay.Replay(declined.CreateCheckpoint().Options, declined.AcceptedCommands, registry));
    }

    private static void MapTrickRecipient()
    {
        var stock = Stock();
        var (probe, _) = WithMapSkills(stock, 4, "handan");
        var ids = Hand(probe, 0);
        foreach (var id in ids[..2]) stock[id - 1] = new("standard:draw_two", Suit.Heart, 7);
        var (game, registry) = WithMapSkills(stock, 4, "handan", "wuwei");
        Play(game, 0, ids[0]);
        var recipient = Next(game);
        Require(recipient.SkillPrompt?.SkillId == "ol:map-handan" && Hand(game, 0).Length == 5,
            $"Handan follows the completed draw. Got {recipient.Kind}/{recipient.SkillPrompt?.SkillId}, " +
            $"hand {Hand(game, 0).Length}, targets [{string.Join(",", recipient.ValidTargetSeats)}], " +
            $"moves {string.Join(",", game.CardMovements.Where(m => m.CardId == ids[0]).Select(m => m.To.Zone))}.");
        Require(Next(game).ValidTargetSeats.Order().SequenceEqual([0, 1, 2, 3]),
            "Handan immediately requires a living recipient, including the user.");
        game = Cold(game, registry);
        Answer(game, c => c.Targets.SequenceEqual([1]));
        AtPlay(game, 0);
        Play(game, 0, ids[1]);
        AtPlay(game, 0);
        Require(Hand(game, 1).Contains(ids[0]) && !Hand(game, 1).Contains(ids[1]) &&
            Hand(game, 0).Length == 6, "Handan moves the original single trick only once this turn.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void MapGroupTrickRecipient()
    {
        foreach (var kind in new[] { "standard:peach_garden", "standard:five_grains" })
        {
            var stock = Stock();
            var (probe, _) = WithMapSkills(stock, 2, "handan");
            var card = Hand(probe, 0)[0];
            stock[card - 1] = new(kind, Suit.Heart, 7);
            var (game, registry) = WithMapSkills(stock, 2, "handan");
            Play(game, 0, card);
            while (Next(game).Kind == DecisionKind.SelectHarvestCard) Answer(game, c => c.Cards.Count == 1);
            Require(Next(game).SkillPrompt?.SkillId == "ol:map-handan",
                $"Handan is offered after all targets of {kind} finish.");
            game = Cold(game, registry);
            Answer(game, c => c.Targets.SequenceEqual([3]));
            AtPlay(game, 0);
            Require(Hand(game, 3).Contains(card), $"The exact group trick {kind} reaches the chosen hand.");
            Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
        }
    }

    private static void MapCounterspellRecipient()
    {
        var stock = Stock();
        var (probe, _) = WithMapSkills(stock, 2, "handan");
        var counter = Hand(probe, 0)[0];
        var draw = Hand(probe, 1)[0];
        stock[counter - 1] = new("standard:nullification", Suit.Spade, 11);
        stock[draw - 1] = new("standard:draw_two", Suit.Heart, 7);
        var (game, registry) = WithMapSkills(stock, 2, "handan");
        Pass(game, 0);
        AtPlay(game, 1);
        Play(game, 1, draw);
        Require(Next(game) is { Kind: DecisionKind.Nullification, PlayerSeat: 0 }, "An off-turn response is legal.");
        Answer(game, c => c.Cards.SequenceEqual([counter]));
        var recipient = Next(game);
        Require(recipient.SkillPrompt?.SkillId == "ol:map-handan",
            $"Handan follows a used counterspell. Got {recipient.Kind}/{recipient.SkillPrompt?.SkillId}, " +
            $"moves {string.Join(",", game.CardMovements.Where(m => m.CardId == counter).Select(m => m.To.Zone))}.");
        game = Cold(game, registry);
        Answer(game, c => c.Targets.SequenceEqual([0]));
        if (Next(game).Kind == DecisionKind.Nullification) Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, 1);
        Require(Hand(game, 0).Contains(counter) && Hand(game, 1).Length == 1,
            "Returning the physical counterspell to its user does not undo the counter.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }
}
