using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class BianXiTrickChecks
{
    private const int Owner = 0, User = 1;

    internal static void Run()
    {
        var (game, registry, dismantle, drawTwo, _) = MarkedTurn(8);
        CheckDismantlement(game, registry, dismantle);
        CheckDrawTwo(game, registry, drawTwo);

        var (dying, rescueRegistry, _, pendingDraw, peach) = MarkedTurn(2);
        CheckDrawTwo(dying, rescueRegistry, pendingDraw, peach);
    }

    private static (GameEngine, ContentRegistry, int, int, int) MarkedTurn(int hp)
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 40).ToArray();
        var (probe, _) = BianXiDunxiChecks.Start(stock, hp);
        var assault = Hand(probe, Owner)[0];
        var user = Hand(probe, User);
        stock[assault - 1] = new("standard:barbarian_assault", Suit.Spade, 7);
        stock[user[0] - 1] = new("standard:dismantlement", Suit.Spade, 3);
        stock[user[1] - 1] = new("standard:draw_two", Suit.Heart, 7);
        stock[user[2] - 1] = new("standard:peach", Suit.Heart, 9);
        foreach (var id in new[] { user[3], Hand(probe, 2)[0], Hand(probe, 3)[0] })
            stock[id - 1] = new("standard:slash", Suit.Spade, 7);

        var (game, registry) = BianXiDunxiChecks.Start(stock, hp);
        Play(game, Owner, assault);
        Offer(game);
        Activate(game);
        Next(game);
        Answer(game, choice => choice.Targets.SequenceEqual([User]));
        ResolveGroup(game, Owner, User, 1);
        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, P(game)!.PromptId));
        AtPlay(game, User);
        Require(game.CreateSnapshot(User).Players[User].Hp == hp - 1, "The marked user took one actual Assault damage.");
        return (game, registry, user[0], user[1], user[2]);
    }

    private static void CheckDismantlement(GameEngine opening, ContentRegistry registry, int card)
    {
        // Same three possible recipients and random state. At least one original target must change.
        foreach (var original in new[] { 2, 3 })
        {
            var game = Cold(opening, registry);
            var before = Hand(game, original);
            var hp = game.CreateSnapshot(User).Players[User].Hp;
            Accept(game, new PlayCardCommand(User, card, [original], game.Revision, P(game)!.PromptId)
                { TargetHandSlot = 0 });
            var prompt = Next(game);
            CheckMarks(game, User, 0);
            if (prompt.Kind == DecisionKind.PlayCard)
            {
                Require(prompt.PlayerSeat == 2 && game.CreateSnapshot(User).Players[User].Hp == hp - 1 &&
                    Hand(game, original).SequenceEqual(before.Skip(1)),
                    "An unchanged Dismantlement keeps its original preselection and ends the user's Play.");
                continue;
            }

            Require(prompt is { Kind: DecisionKind.SelectTargetCard, PlayerSeat: User, IsPrivate: true } &&
                prompt.TargetSeat is { } target && target != User && target != original &&
                prompt.Choices.All(choice => choice.Cards.Count == 0 && choice.Targets.SequenceEqual([target])),
                "A new target requires a fresh opaque hand slot, even when both hands have equal size.");
            var actual = prompt.TargetSeat!.Value;
            var discarded = Hand(game, actual)[1];
            game = Cold(game, registry);
            Answer(game, choice => choice.Parameters.GetValueOrDefault("slot-index") == "1");
            AtPlay(game, User);
            Require(Hand(game, original).SequenceEqual(before) && game.CreateSnapshot(User).Players[User].Hp == hp,
                "Changing the target preserves the old hand and the user's HP.");
            var path = game.CardMovements.Where(move => move.CardId == discarded)
                .TakeLast(2).Select(move => (move.From, move.To));
            Require(path.SequenceEqual([(CardLocation.Hand(actual), CardLocation.Processing),
                (CardLocation.Processing, CardLocation.DiscardPile)]),
                "Dismantlement moves the newly selected card through Processing to discard.");
            Require(game.Events.Count(e => e.Payload is CardUseFinishedEvent done && done.CardId == card) == 1,
                "Dismantlement must finish exactly once after reselection.");
            Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
            return;
        }
        throw new InvalidOperationException("Neither seeded Dismantlement redirected to a fresh hand.");
    }

    private static void CheckDrawTwo(GameEngine game, ContentRegistry registry, int card, int? rescue = null)
    {
        var hp = game.CreateSnapshot(User).Players[User].Hp;
        var start = game.CardMovements.Count;
        var events = game.Events.Count;
        Play(game, User, card);
        if (rescue is { } peach)
        {
            Require(Next(game) is { Kind: DecisionKind.RescueDying, PlayerSeat: User } &&
                game.CreateSnapshot(User).Players[User].Hp == 0 &&
                !game.CardMovements.Skip(start).Any(move => move.From == CardLocation.DrawPile) &&
                !game.Events.Skip(events).Any(e => e.Payload is CardUseFinishedEvent done && done.CardId == card),
                "The only legal Draw Two target is its user. HP loss reaches dying before any draw.");
            CheckMarks(game, User, 0);
            game = Cold(game, registry);
            Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "peach" &&
                choice.Cards.SequenceEqual([peach]));
        }

        AtPlay(game, 2);
        CheckMarks(game, User, 0);
        var moves = game.CardMovements.Skip(start).ToArray();
        var effects = game.Events.Skip(events).Select(e => e.Payload).ToArray();
        Require(game.CreateSnapshot(User).Players[User].Hp == (rescue.HasValue ? 1 : hp - 1) &&
            effects.OfType<ProgramSkillHpLostEvent>().Single() is { SkillId: "card:dunxi", TargetSeat: User, Amount: 1 } &&
            !effects.OfType<DamageAppliedEvent>().Any() &&
            moves.Count(move => move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(User)) == 2 &&
            moves.Count(move => move.CardId == card && move.To == CardLocation.DiscardPile) == 1 &&
            effects.OfType<CardUseFinishedEvent>().Count(done => done.CardId == card) == 1,
            "One Dun is paid once, then the original Draw Two resolves once and Play ends, including after rescue.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }
}
