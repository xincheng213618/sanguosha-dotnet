using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class ClanLuYuShengChecks
{
    private static void Dismantle(GameEngine game, int actor, int use, int target, int card)
    {
        var action = game.GetLegalActions(actor).Single(a => a.CardId == use &&
            a.TargetSeats.SequenceEqual([target]) && a.TargetCardId == card);
        Accept(game, new PlayCardCommand(actor, use, action.TargetSeats, game.Revision, P(game)!.PromptId,
            action.PlayedCardKind, action.TargetCardId));
    }

    internal static void ZelieField()
    {
        foreach (var clan in new[] { false, true })
        {
            var seats = Seats(2);
            if (clan) seats[0] = "classic:lu-xun";
            var stock = Stock();
            var (probe, _) = Opening(stock, seats: seats);
            var equipment = Hand(probe, 0)[0];
            var hand = Hand(probe, 1);
            stock[equipment - 1] = new("standard:crossbow", Suit.Club, 1);
            stock[hand[0] - 1] = new("standard:supply_shortage", Suit.Spade, 10);
            stock[hand[1] - 1] = new("standard:dismantlement", Suit.Club, 3);
            stock[hand[2] - 1] = new("standard:dismantlement", Suit.Spade, 4);
            var (game, registry) = Opening(stock, seats: seats);
            Play(game, 0, equipment);
            AtPlay(game, 0);
            EndToNext(game, 0);
            AtPlay(game, 1);
            Play(game, 1, hand[0], 0);
            AtPlay(game, 1);
            Dismantle(game, 1, hand[1], 0, hand[0]);
            AtPlay(game, 1);
            Require(game.CardMovements.Any(m => m.CardId == hand[0] && m.From == CardLocation.Judgment(0)) &&
                game.CardMovements.Last(m => m.CardId == equipment).To == CardLocation.Equipment(0),
                "Losing one judgment card with equipment remaining cannot trigger Zelie.");
            Dismantle(game, 1, hand[2], 0, equipment);
            if (clan)
            {
                Require(Next(game) is { PlayerSeat: 2, SkillPrompt.SkillId: Zelie },
                    "Classic Lu Xun counts as Lu kin when losing the last equipment.");
                game = Cold(game, registry);
                Skip(game);
            }
            AtPlay(game, 1);
            Require(game.CardMovements.Count(m => m.CardId == equipment && m.From == CardLocation.Equipment(0)) == 1,
                "A same-faction stranger gives no offer, and a declined kin loss never reopens.");
            ReplayAll(game, registry);
        }
    }

    internal static void ZelieFollowup()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: 8, owner: 1, hp: 3);
        var hand = Hand(probe, 0);
        stock[hand[0] - 1] = new("standard:indulgence", Suit.Club, 6);
        stock[hand[1] - 1] = new("standard:dismantlement", Suit.Spade, 4);
        stock[hand[2] - 1] = new("standard:draw_two", Suit.Heart, 7);
        stock[hand[3] - 1] = new("standard:fire_attack", Suit.Diamond, 12);
        stock[hand[5] - 1] = new("fixture:cold-slash", Suit.Spade, 7);
        var (game, registry) = Opening(stock, hand: 8, owner: 1, hp: 3);
        Play(game, 0, hand[0], 1);
        AtPlay(game, 0);
        Dismantle(game, 0, hand[1], 1, hand[0]);
        Require(Next(game) is { PlayerSeat: 1, SkillPrompt.SkillId: Zelie },
            "The holder's own last judgment departure offers Zelie.");
        Activate(game);
        Require(Next(game) is { PlayerSeat: 1, IsPrivate: true } offered && offered.Choices.Count == 4 &&
            offered.Choices.Select(c => c.Targets.Single()).Order().SequenceEqual([0, 1, 2, 3]),
            "Every living player is eligible, including the holder, with no draw/discard preselection.");
        var expired = Cold(game, registry);
        Choose(expired, "zelie-target", c => c.Targets.SequenceEqual([1]));
        AtPlay(expired, 0);
        EndToNext(expired, 0);
        AtPlay(expired, 1);
        EndToNext(expired, 1);
        AtPlay(expired, 2);
        Require(Facts<NativeLogicalDiscardInvocationRecordedEvent>(expired).Any(f =>
            f.ExecutorSeat == 1 && f.Reason == CardMoveReasons.HandLimitDiscard) &&
            !Facts<NativeLogicalDiscardInvocationRecordedEvent>(expired).Any(f => f.Reason.Value == "skill-program.clan:zelie.discard"),
            "The recipient's actual discard on a later turn cannot use a previous turn's permission.");
        ReplayAll(expired, registry);
        game = Cold(game, registry);
        Choose(game, "zelie-target", c => c.Targets.SequenceEqual([0]));
        AtPlay(game, 0);
        Require(Hand(game, 0).Length == 6, "The discard which caused the offer cannot consume it retroactively.");

        var drawFirst = Cold(game, registry);
        Play(drawFirst, 0, hand[2]);
        AtPlay(drawFirst, 0);
        Require(Hand(drawFirst, 0).Length == 8 && Rewards(drawFirst) == (1, 0),
            "A single Draw Two instruction receives one extra draw.");
        PayFire(drawFirst);
        AtPlay(drawFirst, 0);
        Require(Rewards(drawFirst) == (1, 0), "A later discard cannot collect another follow-up after a draw.");
        ReplayAll(drawFirst, registry);

        var discardFirst = Cold(game, registry);
        PayFire(discardFirst);
        PayExtra(ref discardFirst);
        AtPlay(discardFirst, 0);
        Play(discardFirst, 0, hand[2]);
        AtPlay(discardFirst, 0);
        Require(Rewards(discardFirst) == (0, 1), "A later draw cannot collect another follow-up after a discard.");
        ReplayAll(discardFirst, registry);

        var sequential = Cold(game, registry);
        Play(sequential, 0, hand[5], 3);
        Answer(sequential, c => c.Cards.Count == 0);
        Answer(sequential, c => c.Parameters.GetValueOrDefault("action") == "cold-replace");
        Answer(sequential, c => c.Parameters.GetValueOrDefault("action") == "cold-discard");
        Require(Next(sequential).Choices.All(c => c.Parameters.GetValueOrDefault("action") == "cold-discard") &&
            Facts<ColdDamageDiscardedEvent>(sequential).Count() == 1 && Rewards(sequential) == (0, 0),
            "The first payment of Cold damage cannot settle the two-card instruction.");
        sequential = Cold(sequential, registry);
        Answer(sequential, c => c.Parameters.GetValueOrDefault("action") == "cold-discard");
        PayExtra(ref sequential);
        AtPlay(sequential, 0);
        Require(Facts<ColdDamageCompletedEvent>(sequential).Single() is { Prevented: true, DiscardedCount: 2 } &&
            Facts<NativeLogicalDiscardInvocationRecordedEvent>(sequential).Count(f =>
                f.ExecutorSeat == 0 && f.SubjectSeat == 3 && f.ActualCount == 2) == 1 && Rewards(sequential) == (0, 1),
            "The final Cold payment issues one logical discard and one extra payment by the executor.");
        ReplayAll(sequential, registry);

        EndToNext(game, 0);
        Require(Facts<NativeLogicalDiscardInvocationRecordedEvent>(game).Any(f =>
            f.ExecutorSeat == 0 && f.Reason == CardMoveReasons.HandLimitDiscard && f.ActualCount >= 2),
            "The hand-limit fixture paid several cards in a single logical discard.");
        PayExtra(ref game);
        AtPlay(game, 1);
        Require(Rewards(game) == (0, 1), "A multi-card discard produces only one extra card payment.");
        ReplayAll(game, registry);
        ZelieShortened();

        void PayFire(GameEngine branch)
        {
            Play(branch, 0, hand[3], 2);
            Answer(branch, c => c.Parameters.GetValueOrDefault("response") == "fire-attack-reveal");
            Answer(branch, c => c.Cards.SequenceEqual([hand[4]]));
        }

        void PayExtra(ref GameEngine branch)
        {
            Require(Next(branch) is { PlayerSeat: 0, SkillPrompt.SkillId: Zelie, IsPrivate: true } discard &&
                discard.Choices.All(c => c.Cards.Count == 1 && c.Parameters.GetValueOrDefault("program-action") == "zelie-discard"),
                "The affected player privately chooses one additional discard.");
            branch = Cold(branch, registry);
            Choose(branch, "zelie-discard", c => !c.Cards.Contains(hand[2]));
        }

        static (int Draws, int Discards) Rewards(GameEngine branch) => (
            Facts<NativeDrawInvocationRecordedEvent>(branch).Count(f =>
                f.OwnerSeat == 0 && f.ActualCount == 1 && f.Reason.Value == "skill-program.clan:zelie.draw"),
            Facts<NativeLogicalDiscardInvocationRecordedEvent>(branch).Count(f =>
                f.ExecutorSeat == 0 && f.ActualCount == 1 && f.Reason.Value == "skill-program.clan:zelie.discard"));
    }

    private static void ZelieShortened()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: 1, draw: 3, owner: 1);
        var hand = Hand(probe, 0);
        stock[hand[0] - 1] = new("standard:indulgence", Suit.Club, 6);
        stock[hand[1] - 1] = new("standard:dismantlement", Suit.Spade, 4);
        stock[hand[2] - 1] = new("fixture:cold-slash", Suit.Spade, 7);
        var (game, registry) = Opening(stock, hand: 1, draw: 3, owner: 1);
        Play(game, 0, hand[0], 1);
        AtPlay(game, 0);
        Dismantle(game, 0, hand[1], 1, hand[0]);
        Choose(game, "activate");
        Choose(game, "zelie-target", c => c.Targets.SequenceEqual([0]));
        AtPlay(game, 0);
        Play(game, 0, hand[2], 3);
        Answer(game, c => c.Cards.Count == 0);
        Answer(game, c => c.Parameters.GetValueOrDefault("action") == "cold-replace");
        Answer(game, c => c.Parameters.GetValueOrDefault("action") == "cold-discard");
        Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: Zelie } && Hand(game, 3).Length == 0 &&
            game.ResolutionStack.OfType<ColdDamageReplacementFrame>().Single().Discards.Count == 1 &&
            !game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Any(),
            "Running out of target cards closes the original instruction without reopening the first movement.");
        game = Cold(game, registry);
        Choose(game, "zelie-discard", c => c.Cards.SequenceEqual([hand[3]]));
        AtPlay(game, 0);
        Require(Hand(game, 0).Length == 0 &&
            Facts<ColdDamageCompletedEvent>(game).Single() is { Prevented: true, DiscardedCount: 1 } &&
            Facts<NativeLogicalDiscardInvocationRecordedEvent>(game).Count(f =>
                f.ExecutorSeat == 0 && f.SubjectSeat == 3 && f.ActualCount == 1) == 1,
            "A shortened Cold replacement and the one extra discard both complete exactly once.");
        ReplayAll(game, registry);
    }
}
