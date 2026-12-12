using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MouZhangRangChecks
{
    private static int[] Bribes(GameEngine game, int viewer = 0)
    {
        var owner = game.CreateSnapshot(viewer).Players[0];
        var cards = owner.PublicPersistentPiles is { } piles
            ? piles.Single(p => p.SourceSkillId == Lucun).Cards
            : owner.PublicPersistentPileSkillId == Lucun ? owner.PublicPersistentPileCards ?? [] : [];
        return cards.Select(c => c.Id).ToArray();
    }

    private static PendingDecision LucunPayment(GameEngine game, int payer)
    {
        var prompt = Next(game);
        Require(prompt is { SkillPrompt.SkillId: Lucun, IsPrivate: true } && prompt.PlayerSeat == payer &&
            prompt.Choices.All(c => c.Parameters.GetValueOrDefault("program-action") == "lucun-offer" &&
                c.Cards.Count == 1 && c.Targets.Count == 0) &&
            prompt.Choices.Select(c => c.Cards.Single()).Order().SequenceEqual(Hand(game, payer).Order()) &&
            Enumerable.Range(0, 4).Where(s => s != payer).All(s => game.CreateSnapshot(s).PendingDecision is null),
            "Only the randomly selected largest-hand target sees their current hand payment options.");
        return prompt;
    }

    internal static void LucunPileTurn()
    {
        var seats = Seats();
        seats[1] = "classic:lu-xun";
        var (game, registry) = Opening(Stock(), hand: 2, seats: seats);
        var opening = Hand(game, 0);
        UseLucun(game, CardKind.DrawTwo, 0);
        LucunPayment(game, 0);
        var drawn = Hand(game, 0).Except(opening).ToArray();
        Require(drawn.Length == 2, "Lucun finishes the original self-targeted draw before collecting a bribe.");
        Choose(game, "lucun-offer", c => c.Cards.SequenceEqual([drawn[0]]));
        AtPlay(game, 0);
        Require(Enumerable.Range(0, 4).All(s => Bribes(game, s).SequenceEqual([drawn[0]])) &&
            View(game, 0).PublicPersistentPileName == "赂" && !Hand(game, 0).Contains(drawn[0]),
            "The selected physical card enters the owner's public Lu pile.");

        UseLucun(game, CardKind.Slash, 1);
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 1 }, "Slash resolves its normal response first.");
        Answer(game, c => c.Cards.Count == 1);
        LucunPayment(game, 1);
        var other = Hand(game, 1).Single();
        Choose(game, "lucun-offer");
        var stored = new[] { drawn[0], other };
        Require(Next(game) is { PlayerSeat: 1, SkillPrompt.SkillId: "classic:lianying" } &&
            Hand(game, 1).Length == 0 && Bribes(game, 3).Order().SequenceEqual(stored.Order()),
            "Paying Lu Xun's final hand card opens the original loss trigger after the public placement.");
        game = Cold(game, registry);
        Choose(game, "activate");
        AtPlay(game, 0);
        Require(Hand(game, 1).Length == 1 && !Hand(game, 1).Contains(other) &&
            Bribes(game, 3).Order().SequenceEqual(stored.Order()) &&
            game.CardMovements.Count(m => m.To is { Zone: CardZoneKind.PublicPersistentPile, OwnerSeat: 0 } &&
                m.From.Zone == CardZoneKind.Hand && stored.Contains(m.CardId)) == 2,
            "Returning from Lianying consumes no extra card and leaves the two original bribes together.");
        var branch = Cold(game, registry);
        for (var seat = 0; seat < 3; ++seat)
        {
            var previous = Bribes(game);
            var hand = Hand(game, 0).Length;
            var before = game.CardMovements.Count;
            EndToNext(game, seat);
            AtPlay(game, seat + 1);
            EndToNext(branch, seat);
            AtPlay(branch, seat + 1);
            Same(game, branch);
            var moves = game.CardMovements.Skip(before).ToArray();
            var removals = moves.Where(m => m.From is { Zone: CardZoneKind.PublicPersistentPile, OwnerSeat: 0 } &&
                m.To == CardLocation.DiscardPile).ToArray();
            var rewards = moves.Where(m => m.From == CardLocation.DrawPile && m.To == CardLocation.Hand(0)).ToArray();
            if (seat == 2)
                Require(removals.Length == 0 && rewards.Length == 0 && Hand(game, 0).Length == hand,
                    "An empty Lu pile gives no turn-end draw.");
            else
                Require(removals.Length == 1 && previous.Contains(removals[0].CardId) &&
                    Bribes(game).Order().SequenceEqual(previous.Except([removals[0].CardId]).Order()) &&
                    rewards.Length == 1 && rewards[0].Sequence > removals[0].Sequence && Hand(game, 0).Length == hand + 1,
                    "Each actual turn end removes one random remaining bribe before drawing exactly one card.");
        }
        ReplayAll(game, registry);
    }

    internal static void LucunPileTargets()
    {
        foreach (var scenario in new[] { "unique", "tie", "empty" })
        {
            var (game, registry) = Opening(Stock(), hand: scenario == "empty" ? 1 : 2);
            UseLucun(game, CardKind.ArrowBarrage);
            for (var seat = 1; seat <= 3; ++seat)
            {
                Require(Next(game) is { Kind: DecisionKind.RespondDodge } dodge && dodge.PlayerSeat == seat,
                    "Arrow Barrage must finish every target's Dodge window before the Lu payment.");
                if (scenario == "tie" && seat == 3) game = Cold(game, registry);
                var pass = scenario == "unique" && seat == 2;
                Answer(game, c => c.Cards.Count == (pass ? 0 : 1));
            }
            if (scenario == "empty")
            {
                AtPlay(game, 0);
                Require(Bribes(game).Length == 0 && Hand(game, 0).Length == 1,
                    "An untargeted user cannot pay when every original target has emptied their hand.");
            }
            else
            {
                var payer = Next(game).PlayerSeat;
                Require(scenario == "unique" ? payer == 2 : payer is >= 1 and <= 3,
                    "Only surviving original targets with the most cards after the use enter the tie-break.");
                var payment = LucunPayment(game, payer);
                var id = payment.Choices.Last().Cards.Single();
                var revision = game.Revision;
                Require(!game.Submit(new AnswerPromptCommand(0, payment.PromptId, payment.Choices.Last().Id, revision)).Accepted &&
                    game.Revision == revision && Bribes(game).Length == 0, "The owner cannot submit the target's hand choice.");
                game = Cold(game, registry);
                LucunPayment(game, payer);
                Choose(game, "lucun-offer", c => c.Cards.SequenceEqual([id]));
                AtPlay(game, 0);
                Require(Bribes(game).SequenceEqual([id]) && game.CardMovements.Count(m => m.CardId == id &&
                    m.From == CardLocation.Hand(payer) && m.To.Zone == CardZoneKind.PublicPersistentPile) == 1,
                    "Exactly one hand card belonging to the selected target is collected.");
            }
            ReplayAll(game, registry);
        }
    }
}
