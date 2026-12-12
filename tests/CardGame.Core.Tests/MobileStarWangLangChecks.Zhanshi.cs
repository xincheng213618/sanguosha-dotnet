using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MobileStarWangLangChecks
{
    internal static void Zhanshi()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: 5);
        var hand = Hand(probe, 0);
        var peer = Hand(probe, 1)[0];
        stock[hand[0] - 1] = new("standard:defensive_horse", Suit.Heart, 5);
        stock[hand[1] - 1] = new("standard:slash", Suit.Spade, 7);
        stock[hand[2] - 1] = new("standard:dodge", Suit.Diamond, 13);
        var (game, registry) = Opening(stock, hand: 5);
        Play(game, 0, hand[0]);
        AtPlay(game, 0);
        Play(game, 0, hand[1], 1);
        BeginFuyu(game);
        CommitContestCard(game, 0, hand[2]);
        CommitContestCard(game, 1, peer);
        OfferZhanshi(game, 0);

        var skipped = Cold(game, registry);
        Skip(skipped);
        DodgeTwice(skipped);
        Require(Hand(skipped, 0).Order().SequenceEqual(hand.Skip(3).Order()) &&
            View(skipped, 0).Equipment.Single().Id == hand[0],
            "Declining Zhanshi spends nothing and the winning Fuyu Slash still resolves twice.");
        ReplayAll(skipped, registry);

        game = Predict(game, registry, 0, [0, 1], [0, 1]);
        var cost = ZhanshiChoices(game, 0, "pay-prediction");
        Require(cost.SelectMany(c => c.Cards).Order().SequenceEqual(new[] { hand[0], hand[3], hand[4] }.Order()),
            "Only uncommitted hand cards and equipment may be paid. Neither contest card can be reused.");
        var before = game.CardMovements.Count;
        var draws = Pile(game).Take(3).ToArray();
        var paid = cost.Single(c => c.Cards.SequenceEqual([hand[3]]));
        Answer(game, c => c.Id == paid.Id);
        game = Cold(game, registry);
        Require(ZhanshiChoices(game, 0, "pay-prediction").All(c => !c.Cards.Contains(hand[3])) &&
            game.CardMovements.Count == before, "The first choice is reserved until the entire payment is committed.");
        RejectRepeatedChoice(game, paid.Id);
        Answer(game, c => c.Cards.SequenceEqual([hand[0]]));
        DodgeTwice(game);
        var moves = game.CardMovements.Skip(before).ToArray();
        var payment = moves.Where(m => m.To == CardLocation.DiscardPile &&
            (m.From == CardLocation.Hand(0) || m.From == CardLocation.Equipment(0))).ToArray();
        Require(payment.Length == 2 && payment.Select(m => m.CardId).Order().SequenceEqual(new[] { hand[0], hand[3] }.Order()) &&
            payment[0].BatchId > 0 && payment[0].BatchId == payment[1].BatchId &&
            payment.Max(m => m.Sequence) < moves.First(m => m.Reason == CardMoveReasons.PindianReveal).Sequence,
            "The hand card and the equipped horse are discarded in one batch before either contest card is revealed.");
        Require(View(game, 0).Equipment.Count == 0 && Hand(game, 0).Order().SequenceEqual(draws.Append(hand[4]).Order()),
            "Predicting both sides pays two cards but only the one winning participant earns three draws.");
        CheckZhanshiDraws(game, 0, draws, 2);
        ReplayAll(Cold(game, registry), registry);

        static void DodgeTwice(GameEngine game)
        {
            for (var i = 0; i < 2; i++)
            {
                Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 1 },
                    "The contest returns to the original Slash and its one additional resolution.");
                Answer(game, c => c.Cards.Count == 1);
            }
            AtPlay(game, 0);
        }
    }

    internal static void ZhanshiGroup()
    {
        Group(2, 9, 11, [1, 2], 6);
        Group(13, 9, 11, [0], 3);
        Group(9, 9, 11, [0, 1], 0);

        static void Group(int sourceRank, int firstRank, int secondRank, int[] predicted, int reward)
        {
            const int observer = 3;
            var stock = Stock();
            var (probe, _) = Opening(stock, ownerSeat: observer, firstHero: "ol:wang-lang");
            var cards = Enumerable.Range(0, 3).Select(seat => Hand(probe, seat)[0]).ToArray();
            int[] ranks = [sourceRank, firstRank, secondRank];
            for (var i = 0; i < cards.Length; i++)
                stock[cards[i] - 1] = new("standard:dodge", Suit.Heart, ranks[i]);
            var (game, registry) = Opening(stock, ownerSeat: observer, firstHero: "ol:wang-lang");
            var original = Hand(game, observer);
            var draws = Pile(game).Take(reward).ToArray();
            Accept(game, new UseProgramSkillCommand(0, "ol:gushe", "simultaneous-pindian", [cards[0]], [1, 2],
                game.Revision, P(game)!.PromptId));
            CommitContestCard(game, 1, cards[1]);
            CommitContestCard(game, 2, cards[2]);
            OfferZhanshi(game, observer);
            game = Predict(game, registry, observer, [0, 1, 2], predicted);
            foreach (var card in original.Take(predicted.Length))
            {
                var payment = ZhanshiChoices(game, observer, "pay-prediction").Single(c => c.Cards.SequenceEqual([card]));
                Answer(game, c => c.Id == payment.Id);
            }

            // Pay Gushe consequences without drawing from the deck. A tie makes both sides pay.
            for (var step = 0; step < 4 && Next(game).Kind != DecisionKind.PlayCard; step++)
            {
                if (step == 0)
                {
                    game = Cold(game, registry);
                    Require(Hand(game, observer).Order().SequenceEqual(original.Skip(predicted.Length).Order()),
                        "Zhanshi has paid the full prediction before the comparisons finish, without drawing early.");
                }
                Answer(game, c => c.Parameters.GetValueOrDefault("branch") == "discard");
            }
            AtPlay(game, 0);
            Require(game.Events.Count(e => e.Payload is PindianResultDeterminedEvent) == 2 &&
                game.Events.Count(e => e.Payload is SimultaneousPindianCompletedEvent { CompletedComparisons: 2 }) == 1 &&
                Hand(game, observer).Order().SequenceEqual(original.Skip(predicted.Length).Concat(draws).Order()),
                "One group rewards each selected winner once. A tie, a repeated win or an unselected winner adds no extra cards.");
            CheckZhanshiDraws(game, observer, draws, 3);
            ReplayAll(game, registry);
        }
    }

    internal static void ZhanshiMaximum()
    {
        const int owner = 1;
        const string first = "wumiao:lu-kang";
        var stock = Stock();
        var (probe, _) = Opening(stock, ownerSeat: owner, firstHero: first);
        var source = Hand(probe, 0);
        var own = Hand(probe, owner);
        var maximum = Pile(probe)[3];
        stock[source[0] - 1] = new("standard:slash", Suit.Spade, 7);
        stock[maximum - 1] = new("standard:dodge", Suit.Heart, 12);
        var (game, registry) = Opening(stock, ownerSeat: owner, firstHero: first);
        Play(game, 0, source[0], owner);
        BeginFuyu(game, owner);
        CommitContestCard(game, owner, own[0]);
        Answer(game, c => c.Parameters.GetValueOrDefault("action") == "pindian-maximum");
        Require(Next(game) is { SkillPrompt.SkillId: "wumiao:shenduan", PlayerSeat: 0 },
            "The maximum selection must be paid before the prediction opens.");
        Answer(game, c => c.Cards.SequenceEqual([source[1]]));
        OfferZhanshi(game, owner);
        game = Predict(Cold(game, registry), registry, owner, [0, 1], [0]);
        Answer(game, c => c.Cards.SequenceEqual([own[1]]));
        Require(Next(game) is { SkillPrompt.SkillId: "ol:douyu", PlayerSeat: 0 },
            "A participant can still swap the paid maximum after the private prediction.");
        var swapped = Cold(game, registry);
        Activate(swapped);
        Answer(swapped, c => c.Parameters.GetValueOrDefault("branch") == "swap" && c.Targets.SequenceEqual([owner]));
        AtPlay(swapped, 0);
        var final = swapped.Events.Select(e => e.Payload).OfType<PindianResultDeterminedEvent>().Single().Result;
        Require(final.CardOf(owner) == maximum && final.WonBy(owner) &&
            Hand(swapped, owner).Order().SequenceEqual(own.Skip(2).Order()) &&
            swapped.CardMovements.Count(m => m.CardId == maximum && m.To == CardLocation.DrawPile) == 1,
            "The swap changes the winner, cancelling the Slash and leaving the original prediction unrewarded.");
        ReplayAll(Cold(swapped, registry), registry);

        Skip(game);
        DodgeFuyuSlash(game, owner, own[2]);
        DodgeFuyuSlash(game, owner, own[3]);
        AtPlay(game, 0);
        var result = game.Events.Select(e => e.Payload).OfType<PindianResultDeterminedEvent>().Single().Result;
        Require(result.CardOf(0) == maximum && result.WonBy(0) &&
            game.CardMovements.Count(m => m.CardId == maximum && m.To == CardLocation.Processing) == 1 &&
            game.CardMovements.Single(m => m.CardId == maximum && m.To == CardLocation.DrawPile).From == CardLocation.Processing &&
            Hand(game, owner).Length == 3, "A paid maximum is revealed once, bottomed once and counted as one win.");
        ReplayAll(Cold(game, registry), registry);
    }

    internal static void ZhanshiTop()
    {
        Run(topIsSource: false);
        Run(topIsSource: true);

        static void Run(bool topIsSource)
        {
            const int owner = 1;
            var stock = Stock();
            var (probe, _) = Opening(stock, ownerSeat: owner, firstHero: "classic:qin-mi");
            var actor = Hand(probe, 0)[0];
            var own = Hand(probe, owner);
            var peer = topIsSource ? Hand(probe, 2)[0] : own[0];
            var pile = Pile(probe);
            stock[actor - 1] = new("standard:slash", Suit.Spade, 7);
            stock[peer - 1] = new("standard:dodge", Suit.Club, 9);
            stock[pile[0] - 1] = new("standard:dodge", Suit.Heart, 2);
            stock[pile[1] - 1] = new("standard:dodge", Suit.Club, 3);
            var (game, registry) = Opening(stock, ownerSeat: owner, firstHero: "classic:qin-mi");
            if (topIsSource)
                Accept(game, new UseProgramSkillCommand(0, "classic:tianyi", "contest", [actor], [2],
                    game.Revision, P(game)!.PromptId));
            else
            {
                Play(game, 0, actor, owner);
                BeginFuyu(game, owner);
                CommitContestCard(game, owner, peer);
            }
            Require(Next(game) is { PlayerSeat: 0, IsPrivate: true }, "The Tianbian holder selects privately.");
            Answer(game, c => c.Parameters.GetValueOrDefault("action") == "pindian-top");
            if (topIsSource) CommitContestCard(game, 2, peer);
            OfferZhanshi(game, owner);
            game = Cold(game, registry);
            var reservation = game.CardMovements.Single(m => m.CardId == pile[0] && m.To == CardLocation.Processing);
            Require(reservation.From == CardLocation.DrawPile && Pile(game)[0] == pile[1],
                "The committed top card is set aside before Zhanshi, unavailable for an intervening draw.");
            game = Predict(game, registry, owner, topIsSource ? [0, 2] : [0, 1], [0]);
            game = Cold(game, registry);
            var cost = ZhanshiChoices(game, owner, "pay-prediction").Single(c => c.Cards.SequenceEqual([own[1]]));
            Require(Enumerable.Range(0, 4).Select(seat => game.CreateSnapshot(seat)).All(view =>
                    !view.PublicRevealedCards.Any(c => c.Id == pile[0]) &&
                    view.PrivateRevealedCards?.Any(c => c.Id == pile[0]) != true &&
                    view.PendingDecision?.Choices.Any(c => c.Cards.Contains(pile[0])) != true) &&
                !game.CardMovements.Any(m => m.Reason == CardMoveReasons.PindianReveal),
                "No viewer learns the reserved card before the prediction is paid.");
            Answer(game, c => c.Id == cost.Id);
            if (!topIsSource)
            {
                DodgeFuyuSlash(game, owner, own[2]);
                DodgeFuyuSlash(game, owner, own[3]);
            }
            AtPlay(game, 0);
            var result = game.Events.Select(e => e.Payload).OfType<PindianResultDeterminedEvent>().Single().Result;
            var payment = game.CardMovements.Single(m => m.CardId == own[1] && m.To == CardLocation.DiscardPile);
            var reveal = game.CardMovements.Single(m => m.CardId == peer && m.Reason == CardMoveReasons.PindianReveal);
            Require(payment.Reason.Value == $"skill-program.{ZhanshiSkill}.Discard" &&
                reservation.Sequence < payment.Sequence && payment.Sequence < reveal.Sequence &&
                game.CardMovements.Count(m => m.CardId == pile[0] && m.To == CardLocation.Processing) == 1 &&
                game.CardMovements.Count(m => m.CardId == pile[0] && m.Reason == CardMoveReasons.PindianFinish) == 1 &&
                result.CardOf(0) == pile[0] && result.WonBy(0) &&
                (topIsSource ? result.SourceRank : result.OpponentRank) == 13,
                "Tianbian compares the original reserved heart two as King against nine and cleans it exactly once.");
            CheckZhanshiDraws(game, owner, pile[1..4], 2);
            Require(Pile(game)[0] == pile[4] && pile[1..4].All(id => Hand(game, owner).Contains(id)),
                "Zhanshi rewards the actual winner from the three cards following the committed card.");
            ReplayAll(Cold(game, registry), registry);
        }
    }

    private static void CommitContestCard(GameEngine game, int seat, int id)
    {
        Require(Next(game) is { IsPrivate: true } offer && offer.PlayerSeat == seat,
            $"Seat {seat} privately selects a real contest card.");
        Answer(game, c => c.Cards.SequenceEqual([id]));
    }

    private static void OfferZhanshi(GameEngine game, int seat) =>
        Require(Next(game) is { SkillPrompt.SkillId: ZhanshiSkill } prompt && prompt.PlayerSeat == seat &&
            !game.CardMovements.Any(m => m.Reason == CardMoveReasons.PindianReveal) &&
            !game.Events.Any(e => e.Payload is PindianCardsRevealedEvent),
            "Zhanshi is offered after the last commitment and before the shared reveal.");

    private static GameEngine Predict(GameEngine game, ContentRegistry registry, int owner, int[] participants, int[] selected)
    {
        Activate(game);
        var choices = ZhanshiChoices(game, owner, "predict-participant");
        Require(choices.SelectMany(c => c.Targets).Order().SequenceEqual(participants) &&
            !P(game)!.Choices.Any(c => c.Parameters.GetValueOrDefault("program-action") == "confirm-prediction"),
            "Only the actual participants are available and a prediction cannot start empty.");
        var first = choices.Single(c => c.Targets.SequenceEqual([selected[0]]));
        Answer(game, c => c.Id == first.Id);
        game = Cold(game, registry);
        Require(!ZhanshiChoices(game, owner, "predict-participant").Any(c => c.Targets.Contains(selected[0])),
            "Already selected seats cannot be selected again.");
        RejectRepeatedChoice(game, first.Id);
        foreach (var seat in selected.Skip(1))
        {
            var option = ZhanshiChoices(game, owner, "predict-participant").Single(c => c.Targets.SequenceEqual([seat]));
            Answer(game, c => c.Id == option.Id);
        }
        var confirm = ZhanshiChoices(game, owner, "confirm-prediction").Single();
        Answer(game, c => c.Id == confirm.Id);
        return game;
    }

    private static PromptChoice[] ZhanshiChoices(GameEngine game, int owner, string action)
    {
        var prompt = Next(game);
        Require(prompt.PlayerSeat == owner && prompt.IsPrivate &&
            Enumerable.Range(0, 4).All(seat => seat == owner || game.CreateSnapshot(seat).PendingDecision is null),
            "Only the predicting player sees participant and payment choices.");
        return prompt.Choices.Where(c => c.Parameters.GetValueOrDefault("program-action") == action).ToArray();
    }

    private static void RejectRepeatedChoice(GameEngine game, ChoiceId stale)
    {
        var prompt = P(game)!;
        var revision = game.Revision;
        Require(!game.Submit(new AnswerPromptCommand(prompt.PlayerSeat, prompt.PromptId, stale, revision)).Accepted &&
            revision == game.Revision && P(game)!.PromptId == prompt.PromptId,
            "Reusing an earlier choice with the current prompt cannot add a duplicate participant or payment.");
    }

    private static void CheckZhanshiDraws(GameEngine game, int owner, int[] expected, int materialCount)
    {
        var reveal = game.CardMovements.First(m => m.Reason == CardMoveReasons.PindianReveal).Sequence;
        var cleanup = game.CardMovements.Where(m => m.Reason == CardMoveReasons.PindianFinish).ToArray();
        var gains = game.CardMovements.Where(m => m.Sequence > reveal &&
            m.From == CardLocation.DrawPile && m.To == CardLocation.Hand(owner)).ToArray();
        Require(cleanup.Length == materialCount && gains.Select(m => m.CardId).SequenceEqual(expected) &&
            gains.All(m => m.Sequence > cleanup[^1].Sequence && m.Reason.Value == $"skill-program.{ZhanshiSkill}.Draw"),
            "The reward follows cleanup of every contest material, including the shared source card.");
    }
}
