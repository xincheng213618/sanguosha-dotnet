using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MobileJiYueJinChecks
{
    internal static void ZheruiLoss()
    {
        const string liDian = "mobile:ji-li-dian";
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: 6);
        var own = Hand(probe, 0);
        var other = Hand(probe, 1);
        stock[own[0] - 1] = stock[other[2] - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[own[1] - 1] = stock[own[2] - 1] = new("standard:slash", Suit.Spade, 7);
        stock[other[3] - 1] = new("standard:bagua", Suit.Club, 2);
        stock[other[4] - 1] = new("standard:renwang_shield", Suit.Club, 2);
        stock[other[5] - 1] = new("standard:slash", Suit.Diamond, 9);

        foreach (var role in new[] { Role.Loyalist, Role.Rebel })
        {
            var seats = Seats();
            var partner = Enumerable.Range(1, 3).First(s => View(probe, s).Role == role);
            seats[partner] = liDian;
            var (game, registry) = Opening(stock, hand: 6, seats: seats);
            Require(View(game, partner).Role == role &&
                registry.Generals[liDian].SkillIds.Contains("mobile:ji-li-dian-heyu"),
                "The fixture uses the real Ji Li Dian in the selected camp.");
            Play(game, 0, own[0]);
            AtPlay(game, 0);
            foreach (var (index, slot) in new[] { (0, EquipmentSlot.Weapon), (1, EquipmentSlot.Armor) })
            {
                var slash = own[index + 1];
                Play(game, 0, slash, 1);
                Require(Next(game).SkillPrompt?.SkillId == Xianjian, "Each single-target Slash offers placement.");
                Activate(game);
                Choose(game, "xianjian-equip");
                Dodge(game, 1, other[index]);
                if (Next(game).SkillPrompt?.SkillId == "mobile:duanjin") Skip(game);
                ChooseSlot(game, slot);
                AtPlay(game, 0);
                CheckPlacement(game, slash, slot);
            }

            EndToNext(game, 0);
            AtPlay(game, 1);
            var top = Pile(game);
            var before = View(game, 1).Hp;
            var draws = role == Role.Loyalist ? 1 : 0;
            if (draws == 1) LoseTogether(Cold(game, registry), registry, own, other[5]);
            for (var n = 0; n < 3; n++)
            {
                Play(game, 1, other[n + 2]);
                if (Next(game).SkillPrompt?.SkillId == "mobile:kaigong") Skip(game);
                AtPlay(game, 1);
                var lost = n < 2 ? own[n + 1] : other[3];
                var expected = Math.Min(2, n + 1);
                Require(game.CardMovements.Count(m => m.CardId == lost &&
                        m.From == CardLocation.Equipment(1) && m.To == CardLocation.DiscardPile) == 1 &&
                    View(game, 1).Equipment.Any(c => c.Id == other[n + 2]) &&
                    View(game, 1).Hp == before - expected &&
                    game.Events.Count(e => e.Payload is DamageAppliedEvent { SourceSeat: 0, TargetSeat: 1,
                        Amount: 1, SourceLess: false, SourceCardUseResolutionId: null }) == expected,
                    "Each replaced Xianjian hits its former holder once. Ordinary equipment replacement deals no damage.");
                Require(Pile(game).SequenceEqual(top.Skip(draws)) && Hand(game, 0).Contains(top[0]) == (draws == 1) &&
                    game.CardMovements.Count(m => m.To == CardLocation.Hand(0) &&
                        m.Reason.Value == "skill-program.mobile:ji-yue-jin-heyu.draw") == draws,
                    "Only the first marked loss in the actual turn draws, and only with allied Ji Li Dian.");
                if (n == 0) game = Cold(game, registry);
            }
            ReplayAll(game, registry);
        }
    }

    private static void LoseTogether(GameEngine game, ContentRegistry registry, int[] original, int slash)
    {
        var top = Pile(game);
        var hp = View(game, 1).Hp;
        var dodge = Hand(game, 2)[0];
        Play(game, 1, slash, 2);
        CheckBranches(game, 1, ZheruiSkill);
        Choose(game, "xianjian-draw");
        Choose(game, "xianjian-discard", c => c.Cards.SequenceEqual([original[1]]));
        game = Cold(game, registry);
        Choose(game, "xianjian-discard", c => c.Cards.SequenceEqual([original[2]]));
        while (Next(game).SkillPrompt?.SkillId == "mobile:kaigong") Skip(game);
        var departures = game.CardMovements.Where(m => m.From == CardLocation.Equipment(1) &&
            (m.CardId == original[1] || m.CardId == original[2])).ToArray();
        Require(departures.Length == 2 && departures[0].BatchId == departures[1].BatchId &&
            departures[0].MarkedEquipmentDeparture is { Mark: Xianjian, Slot: EquipmentSlot.Weapon, IsFirstThisTurn: true } &&
            departures[1].MarkedEquipmentDeparture is { Mark: Xianjian, Slot: EquipmentSlot.Armor, IsFirstThisTurn: false } &&
            View(game, 1).Hp == hp - 2 && View(game, 1).Equipment.Count == 0 &&
            game.Events.Count(e => e.Payload is DamageAppliedEvent { SourceSeat: 0, TargetSeat: 1, Amount: 1,
                SourceCardUseResolutionId: null }) == 2 &&
            Pile(game).SequenceEqual(top.Skip(2)) && top.Take(2).All(Hand(game, 0).Contains) &&
            game.CardMovements.Count(m => m.Reason.Value == "skill-program.mobile:ji-yue-jin-heyu.draw") == 1,
            "Two marked cards discarded in one batch each deal damage. The branch draw and first-loss draw resolve once each.");
        Dodge(game, 2, dodge);
        if (Next(game).SkillPrompt?.SkillId == "mobile:duanjin") Skip(game);
        AtPlay(game, 1);
        ReplayAll(game, registry);
    }
}
