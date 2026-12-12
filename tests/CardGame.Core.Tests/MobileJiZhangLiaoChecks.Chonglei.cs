using System.Globalization;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MobileJiZhangLiaoChecks
{
    internal static void ChongleiIdentity()
    {
        const string yue = "mobile:ji-yue-jin";
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: 5);
        var own = Hand(probe, 0);
        var other = Hand(probe, 1);
        stock[own[0] - 1] = new("standard:slash", Suit.Spade, 7);
        stock[own[1] - 1] = stock[other[0] - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[own[2] - 1] = stock[other[1] - 1] = new("standard:duel", Suit.Diamond, 1);
        stock[other[2] - 1] = new("standard:slash", Suit.Club, 8);
        stock[other[3] - 1] = new("standard:peach", Suit.Heart, 3);
        foreach (var role in new[] { Role.Loyalist, Role.Rebel })
        {
            var seats = Seats();
            var partner = Enumerable.Range(1, 3).First(seat => View(probe, seat).Role == role);
            seats[partner] = yue;
            var (game, registry) = Opening(stock, hand: 5, seats: seats);
            Require(registry.Generals[Hero] is { BaseHp: 4, Gender: GeneralGender.Male, FactionId: "wei" } hero &&
                hero.SkillIds.Order().SequenceEqual(new[] { Chonglei, Dangshi, Heyu }.Order()) &&
                registry.Generals[yue].SkillIds.Contains("mobile:xianjian") && View(game, partner).Role == role &&
                View(game, 0).Role == Role.Lord, "The real Ji Yue Jin is a loyalist or a rebel beside lord Ji Zhang Liao.");
            var allied = role == Role.Loyalist;
            var expected = allied ? other : new[] { other[0], other[1], other[4] };
            Require(View(game, 0).Hand.All(c => c.IdentityKind is null) &&
                View(game, 1).Hand.Single(c => c.Id == other[0]) is { Kind: CardKind.Crossbow, IdentityKind: CardKind.Dodge } &&
                View(game, 1).Hand.Single(c => c.Id == other[2]).IdentityKind == (allied ? CardKind.Dodge : (CardKind?)null),
                "The wielder is unaffected. Only an allied Ji Yue Jin extends the non-basic restriction to basic cards.");
            var duel = Cold(game, registry);
            Play(duel, 0, own[2], 1);
            if (!allied)
            {
                Require(Next(duel) is { PlayerSeat: 1, Kind: DecisionKind.RespondSlash } defense &&
                    defense.Choices.Any(c => c.Cards.SequenceEqual([other[2]])),
                    "With no alliance the printed Slash remains available against Duel.");
                Answer(duel, c => c.Cards.Count == 0);
            }
            FinishChongleiUse(duel, 0);
            Require(View(duel, 1).Hp == 3 && Hand(duel, 1).Contains(other[2]) &&
                duel.Events.Count(e => e.Payload is ResponseRequestedEvent { TargetSeat: 1, IncomingCard: CardKind.Duel }) ==
                (allied ? 0 : 1), "With the alliance, even a real Slash cannot answer the Duel.");
            ReplayAll(duel, registry);
            Play(game, 0, own[0], 1);
            var prompt = Next(game);
            var payment = allied ? other[2] : other[1];
            var parameters = prompt.Choices.Single(c => c.Cards.SequenceEqual([payment])).Parameters;
            Require(prompt is { PlayerSeat: 1, Kind: DecisionKind.RespondDodge } &&
                prompt.Choices.SelectMany(c => c.Cards).Order().SequenceEqual(expected.Order()) &&
                parameters.GetValueOrDefault("conversion-skill-id") == Chonglei &&
                parameters.GetValueOrDefault("conversion-owner-seat") == "0" &&
                parameters.GetValueOrDefault("response-card-kind") == nameof(CardKind.Dodge),
                "Only legal Dodge materials appear and the forced conversion retains Zhang Liao as its source.");
            game = Cold(game, registry);
            Answer(game, c => c.Cards.SequenceEqual([payment]));
            TakeHidden(ref game, registry, 0, 1, other[3]);
            FinishChongleiUse(game, 0);
            Require(View(game, 1).Hp == 4 &&
                game.Events.Count(e => e.Payload is CardRespondedEvent
                    { ResponderSeat: 1, SourceSeat: 0, EffectiveCardKind: CardKind.Dodge } response && response.CardId == payment) == 1 &&
                game.CardMovements.Count(m => m.CardId == payment && m.From == CardLocation.Hand(1) &&
                    m.To == CardLocation.Processing && m.Reason == CardMoveReasons.Respond) == 1,
                "One printed card pays for the real Dodge, which prevents the Slash damage.");
            EndToNext(game, 0);
            AtPlay(game, 1);
            Require(View(game, 1).Hand.All(c => c.IdentityKind is null) &&
                game.GetLegalActions(1).Any(a => a.CardId == other[0]),
                "The remaining Crossbow can be played as equipment once Zhang Liao's Play ends.");
            ReplayAll(game, registry);
        }
    }

    internal static void ChongleiDuel()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: 5);
        var own = Hand(probe, 0);
        var other = Hand(probe, 1);
        stock[own[0] - 1] = new("standard:duel", Suit.Diamond, 1);
        stock[own[1] - 1] = stock[other[0] - 1] = stock[other[1] - 1] = new("standard:slash", Suit.Spade, 7);
        stock[other[2] - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[other[4] - 1] = new("standard:nullification", Suit.Spade, 11);
        var (game, registry) = Opening(stock, hand: 5);
        var hp = View(game, 0).Hp;
        Play(game, 0, own[0], 1);
        Require(Next(game).Kind == DecisionKind.RespondSlash &&
            View(game, 1).Hand.Single(c => c.Id == other[4]) is { Kind: CardKind.Nullification, IdentityKind: CardKind.Dodge },
            "The non-basic hand card cannot counter the Duel as a Nullification.");
        DuelAnswer(game, 1, other[0]);
        TakeHidden(ref game, registry, 0, 1, other[2]);
        Require(View(game, 0).Hand.Single(c => c.Id == other[2]) is { Kind: CardKind.Crossbow, IdentityKind: null },
            "The taken equipment immediately loses its former holder's forced Dodge identity.");
        DuelAnswer(game, 0, own[1]);
        DuelAnswer(game, 1, other[1]);
        TakeHidden(ref game, registry, 0, 1, other[3]);
        FinishChongleiUse(game, 0);
        Require(View(game, 0).Hp == hp - 1 && Hand(game, 1).SequenceEqual([other[4]]) &&
            game.Events.Count(e => e.Payload is ProgramBindingStartedEvent { SkillId: Chonglei }) == 2 &&
            game.Events.Count(e => e.Payload is CardUseFinishedEvent { CardKind: CardKind.Duel }) == 1,
            "Both opposing responses answer the original Duel. Zhang Liao's own Slash cannot trigger a self-transfer.");
        ReplayAll(game, registry);

        static void DuelAnswer(GameEngine game, int seat, int card)
        {
            Require(Next(game) is { Kind: DecisionKind.RespondSlash, IncomingCard: CardKind.Duel } p && p.PlayerSeat == seat,
                "The expected duelist answers the original Duel.");
            Answer(game, c => c.Cards.SequenceEqual([card]));
        }
    }

    internal static void ChongleiBorrowed()
    {
        var seats = Seats();
        (seats[0], seats[1]) = (seats[1], seats[0]);
        var stock = Stock();
        var (probe, _) = Opening(stock, seats: seats);
        var equipped = Hand(probe, 0);
        var own = Hand(probe, 1);
        stock[equipped[0] - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[equipped[1] - 1] = new("standard:slash", Suit.Spade, 7);
        stock[own[0] - 1] = new(Borrowed, Suit.Club, 12);
        var (game, registry) = Opening(stock, seats: seats);
        Play(game, 0, equipped[0]);
        AtPlay(game, 0);
        EndToNext(game, 0);
        AtPlay(game, 1);
        var request = game.GetLegalActions(1).Single(a => a.CardId == own[0] && a.TargetSeats.SequenceEqual([0, 1]));
        Accept(game, new PlayCardCommand(1, own[0], request.TargetSeats, game.Revision, P(game)!.PromptId, request.PlayedCardKind));
        Require(Next(game) is { Kind: DecisionKind.RespondSlash, PlayerSeat: 0, TargetSeat: 1 },
            "Borrowed Sword asks the equipped player to use a real Slash on Zhang Liao.");
        Answer(game, c => c.Cards.SequenceEqual([equipped[1]]));
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 1, SourceSeat: 0 },
            "The forced Slash is the other player's use. Zhang Liao is now the responder.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([own[1]]));
        TakeHidden(ref game, registry, 1, 0, equipped[3]);
        FinishChongleiUse(game, 1);
        Require(View(game, 0).Equipment.Single().Id == equipped[0] &&
            game.Events.Count(e => e.Payload is BorrowedSwordResolvedEvent
                { SourceSeat: 1, WeaponOwnerSeat: 0, SlashTargetSeat: 1, UsedSlash: true }) == 1 &&
            game.Events.Count(e => e.Payload is ProgramBindingStartedEvent { SkillId: Chonglei }) == 1,
            "Zhang Liao takes one hand card from the Slash user and the borrowed weapon stays equipped.");
        ReplayAll(game, registry);
    }

    internal static void ChongleiLimit()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: 6);
        var own = Hand(probe, 0);
        stock[own[0] - 1] = new("standard:crossbow", Suit.Club, 1);
        foreach (var id in own.Skip(1)) stock[id - 1] = new("standard:slash", Suit.Spade, 7);
        var (game, registry) = Opening(stock, hand: 6);
        Play(game, 0, own[0]);
        AtPlay(game, 0);
        for (var i = 1; i <= 5; i++)
        {
            if (i == 5)
            {
                for (var seat = 0; seat < 4; seat++)
                {
                    EndToNext(game, seat);
                    AtPlay(game, (seat + 1) % 4);
                }
            }
            var target = i is 1 or 3 ? 1 : 3;
            var hand = Hand(game, target);
            Play(game, 0, own[i], target);
            Require(Next(game) is { Kind: DecisionKind.RespondDodge } defense && defense.PlayerSeat == target,
                "Each Slash reaches its own response.");
            Answer(game, c => c.Cards.SequenceEqual([hand[0]]));
            if (i != 4) TakeHidden(ref game, registry, 0, target, hand[1]);
            FinishChongleiUse(game, 0);
            Require(Hand(game, target).Length == hand.Length - (i == 4 ? 1 : 2) &&
                game.Events.Count(e => e.Payload is ProgramBindingStartedEvent { SkillId: Chonglei }) == (i <= 3 ? i : i - 1),
                "Three other seats give three takes per Play. The fourth response pays only Dodge and the next Play resets.");
            foreach (var viewer in Enumerable.Range(0, 4))
            {
                var progress = game.CreateSnapshot(viewer).Players[0].SkillRuntimeStates!
                    .Single(s => s.SkillId == Chonglei).PublicRuleStates!.Single(s =>
                        s.Kind == ProgramPublicRuleStateKind.ActivationLimit && s.Scope == SkillUsageScope.Phase);
                Require(progress.Value == 3 && progress.Used == (i == 5 ? 1 : Math.Min(3, i)),
                    "The public skill counter follows the same phase limit as the actual hand acquisitions.");
            }
        }
        ReplayAll(Cold(game, registry), registry);
    }

    private static void FinishChongleiUse(GameEngine game, int actor)
    {
        if (Next(game).SkillPrompt?.SkillId == Dangshi) Skip(game);
        AtPlay(game, actor);
    }

    private static void TakeHidden(ref GameEngine game, ContentRegistry registry, int owner, int other, int card)
    {
        var current = game;
        var prompt = Next(current);
        var hand = Hand(current, other);
        var index = Array.IndexOf(hand, card);
        Require(index >= 0 && prompt is { IsPrivate: true, SkillPrompt.SkillId: Chonglei } && prompt.PlayerSeat == owner &&
            prompt.ValidCardIds.Count == 0 && current.CreateSnapshot(owner).Players[other].Hand.Count == 0 &&
            current.CreateSnapshot(owner).PendingDecision?.PromptId == prompt.PromptId &&
            Enumerable.Range(-1, 5).Where(s => s != owner).All(s => current.CreateSnapshot(s).PendingDecision is null) &&
            prompt.Choices.All(c => c.Cards.Count == 0 && !c.Parameters.ContainsKey("card-id") &&
                c.Parameters.GetValueOrDefault("program-action") == "chonglei-take" &&
                c.Parameters.GetValueOrDefault("source-zone") == nameof(CardZoneKind.Hand)) &&
            prompt.Choices.Select(c => int.Parse(c.Parameters["slot-index"], CultureInfo.InvariantCulture)).Order()
                .SequenceEqual(Enumerable.Range(0, hand.Length)),
            "Only Zhang Liao receives one mandatory, opaque choice per remaining hand position, with no card ID.");
        var option = prompt.Choices.Single(c => c.Parameters["slot-index"] == index.ToString(CultureInfo.InvariantCulture));
        var revision = current.Revision;
        Require(!current.Submit(new AnswerPromptCommand(other, prompt.PromptId, option.Id, revision)).Accepted &&
            current.Revision == revision && P(current)?.PromptId == prompt.PromptId,
            "The hand owner cannot answer Zhang Liao's choice.");
        var restored = Cold(current, registry);
        Answer(restored, c => c.Id == option.Id);
        Require(Hand(restored, owner).Contains(card) && !Hand(restored, other).Contains(card) &&
            restored.CardMovements.Any(m => m.CardId == card && m.From == CardLocation.Hand(other) &&
                m.To == CardLocation.Hand(owner)), "The restored blind choice delivers exactly the selected physical card.");
        game = restored;
    }
}
