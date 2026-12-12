using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlPeiXiuChecks
{
    internal static void Recast()
    {
        const string hongnong = "ol:map-hongnong", nanyang = "ol:map-nanyang";
        var stock = Stock();
        Array.Fill(stock, new("standard:dodge", Suit.Heart, 2));
        var ids = Hand(Opening(stock, 3, seed: 21).Game, 0);
        stock[ids[0] - 1] = new("standard:crossbow", Suit.Heart, 1);
        stock[ids[1] - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[ids[2] - 1] = new("standard:crossbow", Suit.Heart, 1);
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, 3, 0, true));
        var game = Start(registry, 21, Wounded);
        Slide(game, ids[0]);
        Slide(game, ids[1]);
        var draft = Begin(game, hongnong);
        var hp = game.State.Players[0].Hp;
        var moves = game.CardMovements.Count;
        Require(draft.ValidCardIds.ToHashSet().SetEquals([ids[1], ids[2]]) &&
            !draft.Choices.Any(c => c.Parameters["program-action"] == "map-recast-pay"),
            "Hongnong can recast a positive number of owned equipment cards from either area.");
        var first = draft.Choices.Single(c => c.Cards.SequenceEqual([ids[2]]));
        Answer(game, c => c.Id == first.Id);
        var partial = Next(game);
        var revision = game.Revision;
        Require(partial.ValidCardIds.SequenceEqual([ids[1]]) &&
            !game.Submit(new AnswerPromptCommand(0, partial.PromptId, first.Id, revision)).Accepted &&
            game.Revision == revision && game.CardMovements.Count == moves,
            "An already selected material cannot be paid twice.");
        var skipped = Cold(game, registry);
        Answer(skipped, c => c.Parameters["program-action"] == "map-recast-pass");
        AtPlay(skipped, 1);
        Require(Hand(skipped, 0).Contains(ids[2]) && skipped.State.Players[0].Hp == hp &&
            !skipped.Events.Any(e => e.Payload is CardRecastEvent), "Cancelling the draft spends nothing and heals nobody.");
        var one = Cold(game, registry);
        Pay(one, registry, [ids[2]], [0]);
        Require(one.CreateSnapshot(0).Players[0].Equipment.Single().Id == ids[1], "Unselected equipment stays equipped.");
        Answer(game, c => c.Cards.SequenceEqual([ids[1]]));
        Require(Next(game).ValidCardIds.Count == 0 && game.CardMovements.Count == moves,
            "Selecting an equipped card does not pay before confirmation.");
        game = Cold(game, registry);
        Pay(game, registry, [ids[2], ids[1]], [0]);
        Require(game.CreateSnapshot(0).Players[0].Equipment.Count == 0 && game.State.Players[0].Hp == hp + 1,
            "Hongnong recovers only once after the entire group.");

        Array.Fill(stock, new("standard:dodge", Suit.Heart, 2));
        ids = Hand(Opening(stock, seed: 7).Game, 0);
        stock[ids[0] - 1] = new("standard:slash", Suit.Diamond, 7);
        stock[ids[1] - 1] = new("standard:crossbow", Suit.Spade, 1);
        stock[ids[2] - 1] = new("standard:draw_two", Suit.Heart, 3);
        stock[ids[3] - 1] = new("standard:indulgence", Suit.Heart, 6);
        registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, 4, 0, true));
        game = Start(registry, 7, Wounded);
        Play(game, 0, ids[0], 1);
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 1 }, "The partner can take one damage.");
        Answer(game, c => c.Cards.Count == 0);
        Require(Next(game).SkillPrompt?.SkillId == Jinlan, "The diamond Slash moves north.");
        Activate(game);
        AtPlay(game, 0);
        Slide(game, ids[1]);
        draft = Begin(game, nanyang);
        Require(draft.ValidCardIds.ToHashSet().SetEquals([ids[2], ids[3]]),
            "Nanyang accepts ordinary and delayed tricks, excluding equipment.");
        hp = game.State.Players[0].Hp;
        var partnerHp = game.State.Players[1].Hp;
        Answer(game, c => c.Cards.SequenceEqual([ids[3]]));
        Require(Next(game) is { ValidCardIds.Count: 0, ValidTargetSeats: [1, 2, 3] } &&
            Hand(game, 0).Contains(ids[3]), "Nanyang asks for a distinct partner before recasting.");
        game = Cold(game, registry);
        Pay(game, registry, [ids[3]], [0, 1]);
        Require(game.State.Players[0].Hp == hp + 1 && game.State.Players[1].Hp == partnerHp + 1 &&
            Hand(game, 0).Contains(ids[2]), "Nanyang heals both participants and only spends one trick.");

        (game, registry) = ToReward(7, "↑→");
        var hand = Hand(game, 0);
        Answer(game, c => c.Parameters["map-skill"] == nanyang);
        AtPlay(game, 1);
        Require(hand.SequenceEqual(Hand(game, 0)) && !game.Events.Any(e => e.Payload is CardRecastEvent),
            "With no trick, Nanyang issues neither a payment prompt nor a draw.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        static void Slide(GameEngine game, int card)
        {
            Play(game, 0, card);
            Require(Next(game).SkillPrompt?.SkillId == Jinlan, "The slide advances towards the recast city.");
            Activate(game);
            AtPlay(game, 0);
        }

        static PendingDecision Begin(GameEngine game, string skill)
        {
            Pass(game, 0);
            Require(Next(game).SkillPrompt?.SkillId == Maozhu, "The visited city must be eligible.");
            Answer(game, c => c.Parameters["map-skill"] == skill);
            var prompt = Next(game);
            Require(prompt.IsPrivate && prompt.SkillPrompt?.SkillId == skill &&
                Enumerable.Range(1, 3).All(s => game.CreateSnapshot(s).PendingDecision is null),
                "The recast materials stay private until payment.");
            return prompt;
        }

        static void Pay(GameEngine game, ContentRegistry registry, int[] materials, int[] recipients)
        {
            var before = game.CardMovements.Count;
            var events = game.Events.Count;
            var top = Pile(game).Take(materials.Length).ToArray();
            Answer(game, c => c.Parameters["program-action"] == "map-recast-pay" &&
                c.Targets.SequenceEqual(recipients.Skip(1)));
            AtPlay(game, 1);
            var movements = game.CardMovements.Skip(before).ToArray();
            var paid = movements.Where(m => m.Reason == CardMoveReasons.RecastDiscard).ToArray();
            var drawn = movements.Where(m => m.Reason == CardMoveReasons.RecastDraw).ToArray();
            var effects = game.Events.Skip(events).Select(e => e.Payload).ToArray();
            Require(paid.Select(m => m.CardId).SequenceEqual(materials) &&
                paid.All(m => m.BatchId > 0 && m.BatchId == paid[0].BatchId && m.To == CardLocation.DiscardPile) &&
                drawn.Select(m => m.CardId).SequenceEqual(top) &&
                drawn.All(m => m.To == CardLocation.Hand(0) && m.Sequence > paid[^1].Sequence) &&
                !effects.Any(e => e is NativeLogicalDiscardInvocationRecordedEvent) &&
                effects.OfType<CardRecastEvent>().Where(e => e.ActorSeat == 0 && e.DrawCount == 1)
                    .Select(e => e.CardId).SequenceEqual(materials),
                "Recast uses one payment group, one replacement per card and no logical discard.");
            Require(effects.OfType<RecoveryAppliedEvent>().Where(e => e.Amount == 1)
                .Select(e => e.TargetSeat).SequenceEqual(recipients) &&
                Array.FindLastIndex(effects, e => e is CardRecastEvent) < Array.FindIndex(effects, e => e is RecoveryAppliedEvent),
                "All recast draws settle before the recovery effects.");
            Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
        }
    }
}
