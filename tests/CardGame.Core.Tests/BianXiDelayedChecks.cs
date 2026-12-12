using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class BianXiDelayedChecks
{
    private const int Owner = 0, User = 1, NextSeat = 2;

    internal static void Run()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 40).ToArray();
        var (probe, _) = BianXiDunxiChecks.Start(stock, markedHp: 2);
        var owner = Hand(probe, Owner);
        var user = Hand(probe, User);
        stock[owner[0] - 1] = new("standard:indulgence", Suit.Club, 6);
        stock[owner[1] - 1] = new("standard:barbarian_assault", Suit.Spade, 7);
        stock[user[0] - 1] = new("standard:supply_shortage", Suit.Spade, 10);
        stock[user[1] - 1] = new("standard:indulgence", Suit.Heart, 6);
        stock[user[2] - 1] = new("standard:peach", Suit.Heart, 9);
        foreach (var id in new[] { user[3], Hand(probe, NextSeat)[0], Hand(probe, 3)[0] })
            stock[id - 1] = new("standard:slash", Suit.Spade, 7);

        var (opening, registry) = BianXiDunxiChecks.Start(stock, markedHp: 2);
        Play(opening, Owner, owner[0], NextSeat);
        AtPlay(opening, Owner);
        Play(opening, Owner, owner[1]);
        Offer(opening);
        Activate(opening);
        Next(opening);
        Answer(opening, c => c.Targets.SequenceEqual([User]));
        ResolveGroup(opening, Owner, User, 1);
        Accept(opening, new EndPlayPhaseCommand(Owner, opening.Revision, P(opening)!.PromptId));
        AtPlay(opening, User);
        Require(opening.CreateSnapshot(User).Players[NextSeat].Judgment.Single().Id == owner[0],
            "The adjacent player already holds an Indulgence.");

        // Both cards have two legal seats. Distance excludes seat 3 for Supply
        // Shortage, while the existing Indulgence excludes seat 2 for Indulgence.
        CheckPlacements(opening, registry, user[0], user[2], [Owner, NextSeat]);
        CheckPlacements(opening, registry, user[1], user[2], [Owner, 3]);
    }

    private static void CheckPlacements(GameEngine opening, ContentRegistry registry, int card, int peach, int[] legal)
    {
        var targets = opening.GetLegalActions(User).Where(a => a.CardId == card)
            .SelectMany(a => a.TargetSeats).Distinct().Order();
        Require(targets.SequenceEqual(legal), "The delayed card has exactly its two intended legal targets.");
        var assigned = new List<int>();
        foreach (var original in legal)
        {
            var game = Cold(opening, registry);
            var start = game.Events.Count;
            Play(game, User, card, original);
            var decision = Next(game);
            var assignment = game.Events.Skip(start).Select(e => e.Payload).OfType<SoleTargetAssignment>().Single();
            var actual = assignment.AssignedSeat;
            assigned.Add(actual);
            Require(assignment is { SkillId: "card:dunxi", ActorSeat: User } &&
                assignment.OriginalSeat == original && legal.Contains(actual),
                "Dunxi must draw from the legal delayed-card targets, including the original.");
            CheckMarks(game, User, 0);
            if (actual == original)
            {
                Require(decision is { Kind: DecisionKind.RescueDying, PlayerSeat: User } &&
                    game.CreateSnapshot(User).Players[User].Hp == 0 &&
                    game.CardMovements.Last(m => m.CardId == card).To == CardLocation.Processing,
                    "Retaining the target reaches dying before placing the delayed card.");
                game = Cold(game, registry);
                Answer(game, c => c.Parameters.GetValueOrDefault("response") == "peach" && c.Cards.SequenceEqual([peach]));
                AtPlay(game, NextSeat);
            }
            else
                AtPlay(game, User);

            game = Cold(game, registry);
            var events = game.Events.Skip(start).Select(e => e.Payload).ToArray();
            var placement = events.OfType<DelayedCardPlacedEvent>().Single(e => e.CardId == card);
            Require(placement.SourceSeat == User && placement.TargetSeat == actual &&
                placement.ResolutionId == assignment.UseId &&
                events.OfType<CardUseFinishedEvent>().Single(e => e.CardId == card).ResolutionId == assignment.UseId &&
                game.CardMovements.Single(m => m.CardId == card && m.From == CardLocation.Processing &&
                    m.Reason == CardMoveReasons.DelayedCardPlace).To == CardLocation.Judgment(actual),
                "The same physical card enters the assigned player's Judgment area exactly once.");
            if (actual == original && actual == NextSeat)
                Require(events.OfType<DelayedCardResolvedEvent>().Single(e => e.CardId == card).TargetSeat == actual,
                    "If Play ended, the next player has already judged the placed card.");
            else
                Require(game.CreateSnapshot(User).Players[actual].Judgment.Any(c => c.Id == card),
                    "The assigned recipient retains the physical delayed card until Judgment.");
            CheckMarks(game, User, 0);
            Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
        }
        Require(assigned[0] == assigned[1], "The same seeded choice redirects one use and leaves the other unchanged.");
    }
}
