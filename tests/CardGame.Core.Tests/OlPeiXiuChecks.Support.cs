using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlPeiXiuChecks
{
    internal static void Langya()
    {
        var (game, registry) = ToReward(4, "↑");
        var pile = Pile(game);
        void CheckPrivateOrder()
        {
            Require(game.CreateSnapshot(0).PendingDecision?.DeckReorder?.Cards.Select(c => c.Id)
                .SequenceEqual(pile.Take(5)) == true &&
                Enumerable.Range(1, 3).Select(seat => game.CreateSnapshot(seat))
                    .All(view => view.PendingDecision is null && view.PrivateRevealedCards is null),
                "Only the recipient sees the ordering window and the five faces.");
        }
        Answer(game, c => c.Parameters["map-skill"] == "ol:map-langya");
        var prompt = Next(game);
        Require(prompt is { Kind: DecisionKind.ProgramTopReorder, PlayerSeat: 0, IsPrivate: true } &&
            prompt.ValidCardIds.SequenceEqual(pile.Take(5)), "Langya shows the five real top cards.");
        CheckPrivateOrder();
        Answer(game, c => c.Cards.SequenceEqual([pile[3]]));
        var revision = game.Revision;
        Require(!game.Submit(new AnswerPromptCommand(0, prompt.PromptId, prompt.Choices[0].Id, revision)).Accepted &&
            revision == game.Revision, "A stale ordering answer cannot consume another card.");
        Answer(game, c => c.Cards.SequenceEqual([pile[1]]));
        Answer(game, c => c.Parameters["action"] == "finish-top");
        game = Cold(game, registry);
        CheckPrivateOrder();
        foreach (var index in new[] { 4, 0, 2 })
            Answer(game, c => c.Cards.SequenceEqual([pile[index]]));
        AtPlay(game, 1);
        Require(Pile(game).SequenceEqual(new[] { pile[3], pile[1] }.Concat(pile.Skip(5))
            .Concat([pile[2], pile[0], pile[4]])), "Both ordered ends survive resume, with the middle untouched.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void Donghai()
    {
        var (game, registry) = ToReward(4, "↓↑");
        Answer(game, c => c.Parameters["map-skill"] == "ol:map-donghai");
        var prompt = Next(game);
        Require(prompt is { IsPrivate: true, ValidTargetSeats.Count: 4 } && prompt.Choices.Count == 4 &&
            prompt.Choices.All(c => c.Targets.Count == 1), "Donghai requires one living player, including self.");
        var top = Pile(game)[0];
        var hand = Hand(game, 2);
        Answer(game, c => c.Targets.SequenceEqual([2]));
        AtPlay(game, 1);
        game = Cold(game, registry);
        Require(Pile(game)[0] == top && Hand(game, 2).SequenceEqual(hand), "Another player's phase cannot spend Donghai.");
        Pass(game, 1);
        AtPlay(game, 2);
        Require(Hand(game, 2).SequenceEqual(hand.Append(top)), "The next real Draw phase grants exactly one extra card.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
        SkippedDonghai();
    }

    private static void SkippedDonghai()
    {
        var stock = Stock();
        Array.Fill(stock, new("standard:dodge", Suit.Heart, 2));
        var probe = Opening(stock, seed: 4).Game;
        var road = Hand(probe, 0).Take(2).ToArray();
        var shortage = Hand(probe, 1)[0];
        stock[road[0] - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[road[1] - 1] = new("standard:crossbow", Suit.Diamond, 1);
        stock[shortage - 1] = new("standard:supply_shortage", Suit.Spade, 10);
        var (game, registry) = Opening(stock, seed: 4);
        foreach (var id in road)
        {
            Play(game, 0, id);
            Require(Next(game).SkillPrompt?.SkillId == Jinlan, "Open the road to Donghai.");
            Activate(game);
            AtPlay(game, 0);
        }
        Pass(game, 0);
        Next(game);
        Answer(game, c => c.Parameters["map-skill"] == "ol:map-donghai");
        Next(game);
        Answer(game, c => c.Targets.SequenceEqual([2]));
        AtPlay(game, 1);
        var hand = Hand(game, 2);
        Play(game, 1, shortage, 2);
        Pass(game, 1);
        AtPlay(game, 2);
        Require(Hand(game, 2).SequenceEqual(hand) && game.Events.Any(e => e.Payload is
            ActualPhaseSkippedEvent { ActorSeat: 2, Kind: ActualDiscardRecoveryPhaseKind.Draw }),
            "A skipped Draw phase does not pay out Donghai.");
        game = Cold(game, registry);
        Pass(game, 2);
        Pass(game, 3);
        Pass(game, 0);
        if (Next(game).SkillPrompt?.SkillId == Maozhu)
        {
            Answer(game, _ => true);
            if (Next(game).Kind == DecisionKind.ProgramTrigger)
                Answer(game, c => c.Targets.Count == 0 && c.Cards.Count == 0);
        }
        AtPlay(game, 1);
        Require(game.CreateSnapshot(0).Players[0].Skills?.Any(s => s.Id == "ol:map-donghai") != true,
            "The original grant expires before the beneficiary's next normal draw.");
        var top = Pile(game)[0];
        Pass(game, 1);
        AtPlay(game, 2);
        Require(Hand(game, 2).SequenceEqual(hand.Append(top)), "Donghai survives both the skip and grant expiry.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void Xuzhou()
    {
        var stock = Stock();
        Array.Fill(stock, new("standard:dodge", Suit.Heart, 2));
        var probe = Opening(stock, seed: 4).Game;
        int slash = Hand(probe, 1)[0], equipment = Hand(probe, 2)[1];
        stock[slash - 1] = new("standard:slash", Suit.Heart, 5);
        stock[equipment - 1] = new("standard:crossbow", Suit.Heart, 1);
        var (game, registry) = Opening(stock, seed: 4);
        Pass(game, 0);
        Next(game);
        Answer(game, c => c.Parameters["map-skill"] == "ol:map-xuzhou");
        Require(Next(game) is { ValidTargetSeats: [1, 2, 3], Choices.Count: 4 }, "Xuzhou can be declined, excluding self.");
        var declined = Cold(game, registry);
        Answer(declined, c => c.Targets.Count == 0);
        Answer(game, c => c.Targets.SequenceEqual([2]));
        game = Cold(game, registry);
        foreach (var run in new[] { declined, game })
        {
            AtPlay(run, 1);
            var top = Pile(run)[0];
            Play(run, 1, slash, 2);
            Require(Next(run) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 2 }, "The selected player can use Dodge.");
            Answer(run, c => c.Cards.SequenceEqual([Hand(run, 2)[0]]));
            AtPlay(run, 1);
            Require(Hand(run, 2).Contains(top) == (run == game) && !Hand(run, 0).Contains(top),
                "Only the selected off-turn user draws for the completed response use.");
            Pass(run, 1);
            AtPlay(run, 2);
            var before = Hand(run, 2).Length;
            Play(run, 2, equipment);
            AtPlay(run, 2);
            Require(Hand(run, 2).Length == before - 1, "The beneficiary's own turn is excluded.");
            Same(run, GameReplay.Replay(run.CreateCheckpoint().Options, run.AcceptedCommands, registry));
        }
    }

    internal static void Xuchang()
    {
        var stock = Stock();
        Array.Fill(stock, new("standard:dodge", Suit.Heart, 2));
        var ids = Hand(Opening(stock, seed: 15).Game, 0);
        var path = "↓←←";
        for (int i = 0; i < path.Length; i++)
            stock[ids[i] - 1] = new(i == 2 ? "fixture:pei-xiu-bow" : "standard:crossbow",
                OlPeiXiuMapChecks.Direction(path[i]), 1);
        var (game, registry) = Opening(stock, seed: 15);
        foreach (var id in ids.Take(3))
        {
            Play(game, 0, id);
            Require(Next(game).SkillPrompt?.SkillId == Jinlan, "The road leads through Runan to Xuchang.");
            Activate(game);
            AtPlay(game, 0);
        }
        Pass(game, 0);
        Next(game);
        Answer(game, c => c.Parameters["map-skill"] == "ol:map-xuchang");
        Require(Next(game) is { ValidTargetSeats: [1, 2, 3] }, "Only shorter ranges are eligible.");
        int range = game.GetAttackRange(0);
        Answer(game, c => c.Targets.SequenceEqual([2]));
        AtPlay(game, 1);
        game = Cold(game, registry);
        Require(range > 1 && game.GetAttackRange(2) == range && game.GetAttackRange(3) == 1,
            "The chosen recipient gains only the difference in attack range.");
        for (int seat = 1; seat <= 3; seat++) Pass(game, seat);
        Pass(game, 0);
        Next(game);
        Require(game.GetAttackRange(2) == 1, "Expiry removes the range contribution of this grant.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }
}
