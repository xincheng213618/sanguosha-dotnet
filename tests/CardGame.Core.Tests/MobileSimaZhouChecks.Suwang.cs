using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MobileSimaZhouChecks
{
    internal static void SuwangDraw()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: 2);
        var first = Hand(probe, 0)[0];
        var second = Hand(probe, 2)[0];
        stock[first - 1] = stock[second - 1] = new("standard:duel", Suit.Spade, 1);
        var (game, registry) = Opening(stock, hand: 2);
        TargetSimaZhou(game, 0, first);
        var top = Pile(game);
        var initial = Hand(game, 1);
        OfferSuwangDraw(game, top[0]);
        game = Cold(game, registry);
        Skip(game);
        AtPlay(game, 1);
        Require(Hand(game, 1).Order().SequenceEqual(initial.Concat(top.Skip(1).Take(2)).Order()),
            "Declining Suwang preserves the pile and gives the normal two cards.");
        CheckSuwangPile(game, top[0]);

        End(game, 1);
        TargetSimaZhou(game, 2, second);
        Require(View(game, 1).Hp == 2, "One damage on each of two turns must qualify independently.");
        var next = Pile(game)[0];
        End(game, 2);
        CheckSuwangPile(game, top[0], next);
        End(game, 3);
        OfferSuwangDraw(game, top[0], next);
        var stockBefore = Pile(game);
        var held = Hand(game, 1);
        var cursor = game.CardMovements.Count;
        Activate(game);
        var menu = Next(game);
        Require(menu is { PlayerSeat: 1, SkillPrompt.SkillId: Suwang } &&
            menu.Choices.Count(c => c.Targets.Count == 0) == 1 && menu.Choices.All(c => c.Targets.Count <= 1) &&
            menu.Choices.SelectMany(c => c.Targets).Order().SequenceEqual([0, 2, 3]),
            "After gaining the pile, Sima Zhou can decline or let exactly one other living player draw.");
        CheckSuwangPile(game);
        var incoming = game.CardMovements.Skip(cursor).Where(m => m.To == CardLocation.Hand(1)).ToArray();
        Require(incoming.Length == 2 && incoming.All(m => m.From is { Zone: CardZoneKind.PublicPersistentPile, OwnerSeat: 1 }) &&
            Hand(game, 1).Order().SequenceEqual(held.Append(top[0]).Append(next).Order()) && Pile(game).SequenceEqual(stockBefore),
            "The original Suwang cards reach the hand before the optional beneficiary is chosen.");

        var declined = Cold(game, registry);
        Answer(declined, c => c.Targets.Count == 0);
        AtPlay(declined, 1);
        Require(Pile(declined).SequenceEqual(stockBefore) && Hand(declined, 1).SequenceEqual(Hand(game, 1)),
            "Declining the extra draw keeps the pile gain and suppresses the normal draw.");
        ReplayAll(declined, registry);

        game = Cold(game, registry);
        var recipient = Hand(game, 3);
        Answer(game, c => c.Targets.SequenceEqual([3]));
        AtPlay(game, 1);
        Require(Hand(game, 3).Order().SequenceEqual(recipient.Concat(stockBefore.Take(2)).Order()) &&
            Pile(game).SequenceEqual(stockBefore.Skip(2)) && Hand(game, 1).SequenceEqual(Hand(declined, 1)),
            "Only the named player draws the next two cards and the original draw remains replaced.");
        ReplayAll(Cold(game, registry), registry);
    }

    internal static void SuwangDamage()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock);
        var cards = Hand(probe, 0);
        stock[cards[0] - 1] = stock[cards[1] - 1] = new("standard:duel", Suit.Spade, 1);
        stock[cards[2] - 1] = new("standard:alcohol", Suit.Spade, 9);
        stock[cards[3] - 1] = new("standard:slash", Suit.Spade, 7);
        var (game, registry) = Opening(stock);

        var unrelated = Cold(game, registry);
        Play(unrelated, 0, cards[0], 2);
        AtPlay(unrelated, 0);
        NoDeposit(unrelated);

        var canceled = Cold(game, registry);
        TargetSimaZhou(canceled, 0, cards[0], cancel: true);
        Require(View(canceled, 1).Hp == 3 && !canceled.Events.Any(e => e.Payload is DamageAppliedEvent),
            "Bifeng cancels the sole Duel target and costs HP without inflicting damage.");
        OfferSuwangDraw(canceled, Pile(canceled)[0]);
        ReplayAll(canceled, registry);

        var boosted = Cold(game, registry);
        Play(boosted, 0, cards[2]);
        AtPlay(boosted, 0);
        Play(boosted, 0, cards[3], 1);
        Require(Next(boosted).SkillPrompt?.SkillId == Bifeng, "The boosted Slash offers Bifeng.");
        Skip(boosted);
        Require(Next(boosted) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 1 }, "The boosted Slash asks for Dodge.");
        Answer(boosted, c => c.Cards.Count == 0);
        AtPlay(boosted, 0);
        Require(boosted.Events.Select(e => e.Payload).OfType<DamageAppliedEvent>().Single() is { Amount: 2, TargetSeat: 1 },
            "A single two-point damage event exceeds the threshold.");
        NoDeposit(boosted);

        TargetSimaZhou(game, 0, cards[0]);
        Require(View(game, 1).Hp == 3, "One point of Duel damage is still eligible in identity mode.");
        var one = Cold(game, registry);
        OfferSuwangDraw(one, Pile(one)[0]);
        var mixed = Cold(game, registry);
        TargetSimaZhou(mixed, 0, cards[1], cancel: true);
        Require(View(mixed, 1).Hp == 2 && mixed.Events.Count(e => e.Payload is DamageAppliedEvent) == 1,
            "One damage plus one HP loss is still one damage.");
        OfferSuwangDraw(mixed, Pile(mixed)[0]);
        ReplayAll(mixed, registry);

        TargetSimaZhou(game, 0, cards[1]);
        Require(View(game, 1).Hp == 2 && game.Events.Count(e => e.Payload is DamageAppliedEvent { Amount: 1, TargetSeat: 1 }) == 2,
            "Two separate one-point hits accumulate in the same turn.");
        NoDeposit(game);

        void NoDeposit(GameEngine branch)
        {
            var before = Pile(branch);
            End(branch, 0);
            CheckSuwangPile(branch);
            Require(Pile(branch).SequenceEqual(before.Skip(2)) && !before.Take(2).Except(Hand(branch, 1)).Any(),
                "An ineligible turn leaves no pile and does not interrupt the normal draw.");
            ReplayAll(branch, registry);
        }
    }

    private static void TargetSimaZhou(GameEngine game, int user, int id, bool cancel = false)
    {
        Play(game, user, id, 1);
        Require(Next(game) is { PlayerSeat: 1, SkillPrompt.SkillId: Bifeng }, "The actual target can use Bifeng.");
        if (cancel) Activate(game);
        else Skip(game);
        AtPlay(game, user);
    }

    private static void OfferSuwangDraw(GameEngine game, params int[] expected)
    {
        Accept(game, new EndPlayPhaseCommand(0, game.Revision, P(game)!.PromptId));
        Require(Next(game) is { PlayerSeat: 1, SkillPrompt.SkillId: Suwang } offer &&
            offer.Choices.Any(c => c.Parameters.GetValueOrDefault("program-action") == "activate") &&
            offer.Choices.Any(c => c.Parameters.GetValueOrDefault("program-action") == "skip"),
            "A nonempty pile offers Suwang before any normal draw.");
        CheckSuwangPile(game, expected);
    }

    private static void CheckSuwangPile(GameEngine game, params int[] expected)
    {
        for (var viewer = 0; viewer < game.PlayerCount; ++viewer)
        {
            var owner = game.CreateSnapshot(viewer).Players[1];
            IEnumerable<CardSnapshot> pile = owner.PublicPersistentPiles is { } piles
                ? piles.Where(p => p.SourceSkillId == Suwang).SelectMany(p => p.Cards)
                : owner.PublicPersistentPileSkillId == Suwang ? owner.PublicPersistentPileCards ?? [] : [];
            Require(pile.Select(card => card.Id).Order().SequenceEqual(expected.Order()),
                $"Seat {viewer} must see exactly the physical cards stored by Suwang.");
        }
    }
}
