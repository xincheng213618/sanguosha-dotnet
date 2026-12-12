using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlPeiXiuChecks
{
    internal static void Transfers()
    {
        const string hanzhong = "ol:map-hanzhong", pengcheng = "ol:map-pengcheng", jiangxia = "ol:map-jiangxia";
        var (game, registry) = ToReward(6, "←↑→↑");
        SelectReward(game, hanzhong);
        var own = Hand(game, 0);
        var other = Hand(game, 2);
        var before = game.CardMovements.Count;
        var skipped = Cold(game, registry);
        Answer(skipped, c => c.Targets.Count == 0);
        AtPlay(skipped, 1);
        Require(Hand(skipped, 0).SequenceEqual(own) && Hand(skipped, 2).SequenceEqual(other),
            "Declining Hanzhong leaves both hands alone.");
        Answer(game, c => c.Targets.SequenceEqual([2]));
        AtPlay(game, 1);
        var swaps = game.CardMovements.Skip(before).Where(m => m.Reason.Value == "skill-program.ol:map-hanzhong.swap").ToArray();
        Require(own.Length != other.Length && Hand(game, 0).SequenceEqual(other) && Hand(game, 2).SequenceEqual(own) &&
            swaps.Length == own.Length + other.Length && swaps.All(m => m.BatchId == swaps[0].BatchId && m.BatchId > 0) &&
            !game.Events.Any(e => e.Payload is NativeCardsGivenEvent) &&
            game.CreateSnapshot(3).Players[0].Hand.Count == 0 && game.CreateSnapshot(3).Players[2].Hand.Count == 0,
            "Hanzhong exchanges two unequal complete hands privately in one batch without any Give.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        (game, registry) = ToReward(7, "↓→");
        SelectReward(game, jiangxia);
        own = Hand(game, 0);
        other = Hand(game, 2);
        var top = Pile(game).Take(2).ToArray();
        var pass = Cold(game, registry);
        Answer(pass, c => c.Targets.Count == 0);
        AtPlay(pass, 1);
        Require(Hand(pass, 2).SequenceEqual(other) && Pile(pass).Take(2).SequenceEqual(top),
            "Declining Jiangxia issues no draw.");
        Answer(game, c => c.Targets.SequenceEqual([2]));
        CheckGiver(game, jiangxia, 2);
        Require(Hand(game, 2).SequenceEqual(other.Concat(top)) && Hand(game, 0).SequenceEqual(own),
            "Jiangxia completes the two-card draw before the recipient selects their gift.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([top[1]]));
        AtPlay(game, 1);
        Require(Hand(game, 0).SequenceEqual(own.Append(top[1])) && Hand(game, 2).SequenceEqual(other.Append(top[0])) &&
            game.Events.Count(e => e.Payload is NativeCardsGivenEvent { Giver: 2, Recipient: 0, Count: 1 }) == 1,
            "The recipient may choose a newly drawn card, with exactly one draw and one Give across restore.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        var stock = Stock();
        Array.Fill(stock, new("standard:dodge", Suit.Heart, 2));
        var slash = Hand(Opening(stock, seed: 4).Game, 0)[0];
        stock[slash - 1] = new("standard:slash", Suit.Heart, 7);
        (game, registry) = Opening(stock, seed: 4);
        var hp = game.State.Players[1].Hp;
        Play(game, 0, slash, 1);
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 1 }, "The future giver can take the hit.");
        Answer(game, c => c.Cards.Count == 0);
        Require(Next(game).SkillPrompt?.SkillId == Jinlan, "A heart goes west to Pengcheng in Xuzhou.");
        Activate(game);
        Pass(game, 0);
        Require(Next(game).SkillPrompt?.SkillId == Maozhu, "The visited city is available at turn end.");
        SelectReward(game, pengcheng);
        Answer(game, c => c.Targets.SequenceEqual([1]));
        CheckGiver(game, pengcheng, 1);
        Require(game.State.Players[1].Hp == hp - 1, "Pengcheng cannot recover before the Give.");
        game = Cold(game, registry);
        var gift = Hand(game, 1)[1];
        Answer(game, c => c.Cards.SequenceEqual([gift]));
        AtPlay(game, 1);
        var effects = game.Events.Select(e => e.Payload).Where(e => e is NativeCardsGivenEvent or RecoveryAppliedEvent).ToArray();
        Require(Hand(game, 0).Contains(gift) && !Hand(game, 1).Contains(gift) && game.State.Players[1].Hp == hp &&
            effects is [NativeCardsGivenEvent { Giver: 1, Recipient: 0, Count: 1 },
                RecoveryAppliedEvent { SourceSeat: 0, TargetSeat: 1, Amount: 1 }],
            "Pengcheng gives one card to the holder, then recovers exactly one HP on the giver.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        static void SelectReward(GameEngine game, string id)
        {
            Answer(game, c => c.Parameters.GetValueOrDefault("map-skill") == id);
            var targets = Next(game);
            Require(targets is { IsPrivate: true, PlayerSeat: 0 } && targets.SkillPrompt?.SkillId == id &&
                targets.ValidTargetSeats.Order().SequenceEqual([1, 2, 3]) && targets.ValidCardIds.Count == 0,
                "Only other players can be selected. The holder receives no card ids.");
        }

        static void CheckGiver(GameEngine game, string id, int giver)
        {
            var prompt = Next(game);
            var revision = game.Revision;
            Require(prompt.IsPrivate && prompt.PlayerSeat == giver && prompt.SkillPrompt?.SkillId == id &&
                prompt.ValidCardIds.Order().SequenceEqual(Hand(game, giver).Order()) && prompt.Choices.All(c => c.Cards.Count == 1) &&
                Enumerable.Range(0, 4).Where(s => s != giver).All(s => game.CreateSnapshot(s).PendingDecision is null) &&
                !game.Submit(new AnswerPromptCommand(0, prompt.PromptId, prompt.Choices[0].Id, revision)).Accepted &&
                game.Revision == revision && P(game)?.PromptId == prompt.PromptId,
                "Only the chosen player sees and must answer the one-card gift prompt.");
        }
    }
}
