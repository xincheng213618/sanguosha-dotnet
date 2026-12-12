using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MobileJiZhangLiaoChecks
{
    internal static void DangshiRound()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: 7);
        var own = Hand(probe, 0);
        foreach (var card in own.Take(6)) stock[card - 1] = new("standard:duel", Suit.Spade, 1);
        stock[own[6] - 1] = new("standard:crossbow", Suit.Club, 1);
        var (game, registry) = Opening(stock, hand: 7);
        Play(game, 0, own[6]);
        AtPlay(game, 0);
        Require(!game.Events.Any(e => e.Payload is ProgramBindingStartedEvent { SkillId: Dangshi }),
            "A completed equipment card does not offer Dangshi.");

        FinishDuel(game, own[0], 1);
        var skipped = Cold(game, registry);
        Skip(skipped);
        AtPlay(skipped, 0);
        Require(Hand(skipped, 1).Length == 7 && View(skipped, 1).Hp == 3,
            "Skipping Dangshi leaves only the original Duel damage.");
        ReplayAll(skipped, registry);
        SelectDangshi(game, 1, [1]);
        PayDangshi(ref game, registry, 1, 1);

        FinishDuel(game, own[1], 2);
        SelectDangshi(game, 2, [2]);
        game = Cold(game, registry);
        Choose(game, "dangshi-damage");
        AtPlay(game, 0);
        Require(View(game, 2).Hp == 2 && Hand(game, 2).Length == 7 &&
            game.Events.Count(e => e.Payload is DamageAppliedEvent { SourceSeat: 0, TargetSeat: 2, Amount: 1,
                SourceLess: false, SourceCardUseResolutionId: null }) == 1,
            "Choosing damage issues one separate point from Zhang Liao and spends no cards.");

        // All three participants share the counter. The intervening damage did not increment it.
        foreach (var (index, target, cost) in new[] { (2, 3, 1), (3, 2, 2), (4, 1, 3) })
        {
            FinishDuel(game, own[index], target);
            SelectDangshi(game, target, [target]);
            PayDangshi(ref game, registry, target, cost);
        }

        for (var seat = 0; seat < 4; seat++)
        {
            EndToNext(game, seat);
            AtPlay(game, (seat + 1) % 4);
        }
        FinishDuel(game, own[5], 3);
        SelectDangshi(game, 3, [3]);
        PayDangshi(ref game, registry, 3, 1);
        ReplayAll(game, registry);
    }

    internal static void DangshiHeyu()
    {
        const string liDian = "mobile:ji-li-dian";
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: 6);
        var own = Hand(probe, 0);
        stock[own[0] - 1] = new("standard:arrow_barrage", Suit.Heart, 1);
        stock[own[1] - 1] = new("standard:duel", Suit.Spade, 1);
        foreach (var role in new[] { Role.Loyalist, Role.Rebel })
        {
            var seats = Seats();
            var partner = Enumerable.Range(1, 3).First(seat => View(probe, seat).Role == role);
            var target = partner == 1 ? 2 : 1;
            seats[partner] = liDian;
            var (game, registry) = Opening(stock, hand: 6, seats: seats);
            Require(View(game, partner).Role == role && registry.Generals[liDian].SkillIds.Contains("mobile:duanjin"),
                "The real Ji Li Dian joins the lord as either a loyalist or a rebel.");
            Play(game, 0, own[0]);
            var dodges = 0;
            for (var i = 0; i < 9 && Next(game).SkillPrompt?.SkillId != Dangshi; i++)
            {
                var p = Next(game);
                if (p.SkillPrompt?.SkillId == Chonglei) Choose(game, "chonglei-take");
                else if (p.SkillPrompt?.SkillId == "mobile:duanjin") Skip(game);
                else
                {
                    Require(p.Kind == DecisionKind.RespondDodge && ++dodges <= 3,
                        "Only the three Dodge responses and their triggered skills precede completion.");
                    Answer(game, c => c.Cards.Count == 1);
                }
            }
            Require(dodges == 3 && Next(game).SkillPrompt?.SkillId == Dangshi &&
                !game.Events.Any(e => e.Payload is DamageAppliedEvent) && Hand(game, target).Length == 4,
                "All Dodge and Chonglei windows close before the undamaging use completes.");
            SelectDangshi(game, target, [1, 2, 3]);
            PayDangshi(ref game, registry, target, role == Role.Loyalist ? 3 : 1);
            if (role == Role.Loyalist)
            {
                FinishDuel(game, own[1], target);
                SelectDangshi(game, target, [target]);
                AtPlay(game, 0);
                Require(View(game, target).Hp == 2 && Hand(game, target).Length == 1,
                    "One card is insufficient for the fixed three-card cost and the target keeps it.");
            }
            ReplayAll(game, registry);
        }
    }

    private static void FinishDuel(GameEngine game, int duel, int target)
    {
        Play(game, 0, duel, target);
        if (Next(game).Kind == DecisionKind.RespondSlash) Answer(game, c => c.Cards.Count == 0);
        Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: Dangshi } &&
            game.Events.Any(e => e.Payload is CardUseFinishedEvent finished && finished.CardId == duel),
            "Only the completed Duel can open Dangshi.");
    }

    private static void SelectDangshi(GameEngine game, int seat, int[] expected)
    {
        Activate(game);
        var menu = Next(game);
        Require(menu is { IsPrivate: true, PlayerSeat: 0, SkillPrompt.SkillId: Dangshi } &&
            menu.Choices.Select(c => c.Targets.Single()).Order().SequenceEqual(expected) &&
            menu.Choices.All(c => c.Cards.Count == 0), "Zhang Liao can choose only a living target of that use.");
        Choose(game, "dangshi-target", c => c.Targets.SequenceEqual([seat]));
    }

    private static void PayDangshi(ref GameEngine game, ContentRegistry registry, int seat, int cost)
    {
        var branch = Next(game);
        Require(branch is { IsPrivate: true, SkillPrompt.SkillId: Dangshi } && branch.PlayerSeat == seat &&
            branch.Choices.Select(c => c.Parameters["program-action"]).Order()
                .SequenceEqual(["dangshi-damage", "dangshi-discard"]) && game.CreateSnapshot(0).PendingDecision is null,
            "Only the chosen target chooses damage or discard.");
        var original = Hand(game, seat);
        var paid = original.Take(cost).ToArray();
        var before = game.CardMovements.Count;
        Choose(game, "dangshi-discard");
        for (var index = 0; index < cost; index++)
        {
            var prompt = Next(game);
            Require(prompt is { IsPrivate: true, SkillPrompt.SkillId: Dangshi } && prompt.PlayerSeat == seat &&
                game.CreateSnapshot(0).PendingDecision is null && Hand(game, seat).SequenceEqual(original) &&
                prompt.Choices.Select(c => c.Cards.Single()).Order().SequenceEqual(original.Skip(index).Order()),
                "Only the payer sees remaining legal cards and all selected cards stay put until the full payment.");
            var revision = game.Revision;
            Require(!game.Submit(new AnswerPromptCommand(0, prompt.PromptId, prompt.Choices[0].Id, revision)).Accepted &&
                game.Revision == revision && P(game)?.PromptId == prompt.PromptId, "Zhang Liao cannot choose the target's cards.");
            if (index == cost - 1) game = Cold(game, registry);
            Choose(game, "dangshi-card", c => c.Cards.SequenceEqual([paid[index]]));
        }
        AtPlay(game, 0);
        var moves = game.CardMovements.Skip(before).Where(m => m.From == CardLocation.Hand(seat) &&
            m.To == CardLocation.DiscardPile).ToArray();
        Require(moves.Select(m => m.CardId).Order().SequenceEqual(paid.Order()) &&
            moves.Select(m => m.BatchId).Distinct().Count() == 1 && Hand(game, seat).Length == original.Length - cost,
            $"The target discards exactly {cost} cards as one movement batch.");
    }
}
