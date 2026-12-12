using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MobileSimaZhouChecks
{
    internal static void BifengGroup()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock);
        var arrows = Hand(probe, 0)[0];
        var assault = Hand(probe, 0)[1];
        var slash = Hand(probe, 2)[0];
        var lastSlash = Hand(probe, 3)[0];
        stock[arrows - 1] = new("standard:arrow_barrage", Suit.Heart, 1);
        stock[assault - 1] = new("standard:barbarian_assault", Suit.Spade, 7);
        stock[slash - 1] = stock[lastSlash - 1] = new("standard:slash", Suit.Spade, 8);
        var (game, registry) = Opening(stock);
        var original = Hand(game, 1);
        Play(game, 0, arrows);
        EvadeGroup(game);
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 2 },
            "Arrow Barrage skips only Sima Zhou and resumes at its second target.");
        Answer(game, c => c.Cards.Count == 1 && !c.Cards.Contains(slash));
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 3 } &&
            Hand(game, 1).SequenceEqual(original) && View(game, 1).Hp == 4,
            "The first accepted Dodge does not settle Bifeng early.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.Count == 1 && !c.Cards.Contains(lastSlash));
        AtPlay(game, 0);
        CheckGroupReturn(game, arrows, rewarded: true);
        var afterArrows = Hand(game, 1);
        Require(afterArrows.Length == original.Length + 2 && original.All(afterArrows.Contains) &&
            View(game, 1).Hp == 4 && View(game, 2).Hp == 4 && View(game, 3).Hp == 4,
            "Two different Dodge responders earn one reward of two cards.");

        Play(game, 0, assault);
        EvadeGroup(game);
        Require(Next(game) is { Kind: DecisionKind.RespondSlash, PlayerSeat: 2 },
            "The next card offers Bifeng independently in the same turn.");
        var unanswered = Cold(game, registry);
        Answer(unanswered, c => c.Cards.Count == 0);
        Require(Next(unanswered) is { Kind: DecisionKind.RespondSlash, PlayerSeat: 3 } &&
            View(unanswered, 1).Hp == 4 && View(unanswered, 2).Hp == 3,
            "Declining an earlier target's Slash does not settle the unanswered card yet.");
        Answer(unanswered, c => c.Cards.Count == 0);
        AtPlay(unanswered, 0);
        CheckGroupReturn(unanswered, assault, rewarded: false);
        Require(View(unanswered, 1).Hp == 3 && View(unanswered, 3).Hp == 3 &&
            Hand(unanswered, 1).SequenceEqual(afterArrows),
            "The earlier Barrage's responses do not count for an unanswered Assault.");
        ReplayAll(unanswered, registry);

        Answer(game, c => c.Cards.SequenceEqual([slash]));
        Require(Next(game) is { Kind: DecisionKind.RespondSlash, PlayerSeat: 3 } &&
            Hand(game, 1).SequenceEqual(afterArrows), "The successful Slash waits for the last target.");
        Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, 0);
        CheckGroupReturn(game, assault, rewarded: true);
        Require(Hand(game, 1).Length == afterArrows.Length + 2 && View(game, 1).Hp == 4 &&
            View(game, 2).Hp == 4 && View(game, 3).Hp == 3,
            "A single Slash suffices even when a later target takes damage.");
        ReplayAll(game, registry);
        BifengCounterspell(counter: false);
        BifengCounterspell(counter: true);
    }

    private static void BifengCounterspell(bool counter)
    {
        var stock = Stock();
        var (probe, _) = Opening(stock);
        var arrows = Hand(probe, 0)[0];
        var first = Hand(probe, counter ? 1 : 2)[0];
        stock[arrows - 1] = new("standard:arrow_barrage", Suit.Heart, 1);
        stock[first - 1] = new("standard:nullification", Suit.Club, 12);
        var second = Hand(probe, 3)[0];
        if (counter) stock[second - 1] = new("standard:nullification", Suit.Spade, 11);
        var (game, registry) = Opening(stock);
        Play(game, 0, arrows);
        EvadeGroup(game);
        Require(Next(game) is { Kind: DecisionKind.Nullification, TargetSeat: 2 } prompt &&
            prompt.PlayerSeat == (counter ? 1 : 2), "The first counterspell concerns a remaining group target.");
        Answer(game, c => c.Cards.SequenceEqual([first]));
        if (counter)
        {
            Require(Next(game) is { Kind: DecisionKind.Nullification, TargetSeat: 2, PlayerSeat: 3 },
                "A second player can answer Sima Zhou's own counterspell.");
            game = Cold(game, registry);
            Answer(game, c => c.Cards.SequenceEqual([second]));
        }
        for (var seat = counter ? 2 : 3; seat <= 3; seat++)
        {
            Require(Next(game) is { Kind: DecisionKind.RespondDodge } dodge && dodge.PlayerSeat == seat,
                "Only effective Barrage targets still need to answer.");
            Answer(game, c => c.Cards.Count == 0);
        }
        AtPlay(game, 0);
        CheckGroupReturn(game, arrows, rewarded: !counter);
        Require(View(game, 1).Hp == (counter ? 3 : 4) && Hand(game, 1).Length == (counter ? 3 : 6),
            "Only another player's direct Nullification counts. A counter to Sima Zhou's own response is indirect.");
        ReplayAll(game, registry);
    }

    internal static void BifengLimit()
    {
        foreach (var count in new[] { 5, 6 })
        {
            var stock = Stock();
            var (probe, _) = Opening(stock, count: count);
            var arrows = Hand(probe, 0)[0];
            stock[arrows - 1] = new("standard:arrow_barrage", Suit.Heart, 1);
            var (game, registry) = Opening(stock, count: count);
            Play(game, 0, arrows);
            if (count == 5) EvadeGroup(game);
            for (var seat = count == 5 ? 2 : 1; seat < count; seat++)
            {
                Require(Next(game) is { Kind: DecisionKind.RespondDodge } dodge && dodge.PlayerSeat == seat,
                    "Four targets allow cancellation. With five, Sima Zhou must answer normally.");
                Answer(game, c => c.Cards.Count == 1);
            }
            AtPlay(game, 0);
            Require(Hand(game, 1).Length == (count == 5 ? 6 : 3) &&
                Enumerable.Range(1, count - 1).All(seat => View(game, seat).Hp == 4) &&
                game.Events.Count(e => e.Payload is GroupResponseEvent { UsedResponse: true }) == (count == 5 ? 3 : 5),
                "Bifeng's four-target ceiling counts the original group, including Sima Zhou.");
            ReplayAll(game, registry);
        }
    }

    private static void EvadeGroup(GameEngine game)
    {
        Require(Next(game) is { PlayerSeat: 1, SkillPrompt.SkillId: Bifeng },
            "Sima Zhou may leave the group before its response sequence.");
        Activate(game);
    }

    private static void CheckGroupReturn(GameEngine game, int card, bool rewarded)
    {
        var finish = game.Events.Single(e => e.Payload is CardUseFinishedEvent use && use.CardId == card);
        var returns = game.Events.Where(e => e.Sequence > finish.Sequence &&
            e.Payload is CardsDrawnEvent { PlayerSeat: 1 } or ProgramSkillHpLostEvent { TargetSeat: 1 })
            .Select(e => e.Payload).ToArray();
        Require(rewarded ? returns is [CardsDrawnEvent { Count: 2 }] :
                returns is [ProgramSkillHpLostEvent { SkillId: Bifeng, Amount: 1 }],
            "Bifeng settles exactly once after the original group card has finished.");
        Require(!game.Events.Any(e => e.Payload is DamageAppliedEvent { TargetSeat: 1 }),
            "Sima Zhou never takes damage from an evaded group effect.");
    }
}
