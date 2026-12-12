using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MouZhangRangChecks
{
    internal static void TuishengPreparation()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: 3);
        var slashes = Enumerable.Range(1, 3).Select(s => Hand(probe, s)[0]).ToArray();
        stock[slashes[0] - 1] = new("standard:slash", Suit.Heart, 7);
        stock[slashes[1] - 1] = new("standard:fire_slash", Suit.Heart, 4);
        stock[slashes[2] - 1] = new("standard:thunder_slash", Suit.Club, 6);
        var (game, registry) = Opening(stock, hand: 3, stopBeforeTuisheng: true);
        var initial = Hand(game, 0);
        var hp = View(game, 0).Hp;
        var empty = Cold(game, registry);
        Activate(empty);
        Choose(empty, "tuisheng-gain");
        AtPlay(empty, 0);
        Require(Hand(empty, 0).SequenceEqual(initial) && View(empty, 0).Hp == hp,
            "With no previous names the gain branch takes no unrelated card and cannot overheal.");
        ReplayAll(empty, registry);

        Skip(game);
        UseLucun(game, CardKind.FireSlash, 1);
        Answer(game, c => c.Cards.Count == 1);
        Choose(game, "lucun-offer", c => c.Cards.Single() != slashes[0]);
        AtPlay(game, 0);
        EndToNext(game, 0);
        for (var seat = 1; seat <= 3; seat++)
        {
            AtPlay(game, seat);
            Play(game, seat, slashes[seat - 1], seat == 2 ? 3 : seat - 1);
            Answer(game, c => c.Cards.Count == 0);
            AtPlay(game, seat);
            EndToNext(game, seat);
        }

        Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: Tuisheng } && View(game, 0).Hp == hp - 1 &&
            Facts<RoundStartedEvent>(game).Last().RoundNumber == 2, "Skipping leaves the limited skill ready in round two.");
        Activate(game);
        Require(Next(game) is { PlayerSeat: 0, IsPrivate: true, SkillPrompt.SkillId: Tuisheng } choices &&
            choices.Choices.Select(c => c.Parameters["program-action"]).ToHashSet().SetEquals(["tuisheng-store", "tuisheng-gain"]) &&
            game.CreateSnapshot(1).PendingDecision is null, "Only Zhang Rang chooses the branch after the reset.");

        var store = Cold(game, registry);
        var storedHand = Hand(store, 0);
        Choose(store, "tuisheng-store");
        AtPlay(store, 0);
        var placed = store.CardMovements.Where(m => m.Reason.Value == "skill-program.mou:tuisheng.store").ToArray();
        Require(Hand(store, 0).Length == 0 && placed.Select(m => m.CardId).ToHashSet().SetEquals(storedHand) &&
            placed.All(m => m.From == CardLocation.Hand(0) && m.To is { Zone: CardZoneKind.PublicPersistentPile, OwnerSeat: 0 }) &&
            View(store, 0).Hp == hp && Facts<RecoveryAppliedEvent>(store).Single() is { TargetSeat: 0, Amount: 1 },
            "The original hand is added to the public Lu pile and the owner recovers once.");
        Require(OpenLucun(store).Choices.Any(c => LucunName(c, CardKind.FireSlash)), "Storing the hand also resets the name.");
        ReplayAll(store, registry);

        game = Cold(game, registry);
        Choose(game, "tuisheng-gain");
        AtPlay(game, 0);
        var gains = game.CardMovements.Where(m => m.Reason.Value == "skill-program.mou:tuisheng.gain").ToArray();
        Require(gains.Length == 2 && gains.Select(m => m.CardId).Distinct().Count() == 2 &&
            gains.All(m => slashes.Contains(m.CardId) && m.From == CardLocation.DiscardPile && m.To == CardLocation.Hand(0)) &&
            initial.All(Hand(game, 0).Contains) && View(game, 0).Hp == hp,
            "Round two samples two actual cards without replacement across the recorded Slash family only.");
        var reset = OpenLucun(game);
        Require(reset.Choices.Any(c => LucunName(c, CardKind.Slash)) &&
            reset.Choices.Any(c => LucunName(c, CardKind.FireSlash)),
            "The old Slash name remains available to the sampler but is again legal for a new declaration.");
        ReplayAll(game, registry);
    }

    internal static void TuishengDying()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, owner: 1);
        var attacker = Hand(probe, 0);
        var duel = Hand(probe, 1)[0];
        var counter = Hand(probe, 3)[0];
        stock[attacker[0] - 1] = new("standard:crossbow", Suit.Spade, 1);
        stock[attacker[1] - 1] = stock[attacker[2] - 1] = stock[counter - 1] = new("standard:slash", Suit.Spade, 7);
        stock[duel - 1] = new("standard:duel", Suit.Spade, 1);
        var (game, registry) = Opening(stock, owner: 1);
        Play(game, 0, attacker[0]);
        foreach (var id in attacker.Skip(1).Take(2))
        {
            AtPlay(game, 0);
            Play(game, 0, id, 1);
            Answer(game, c => c.Cards.Count == 0);
        }
        AtPlay(game, 0);
        EndToNext(game, 0);
        Require(Next(game) is { PlayerSeat: 1, SkillPrompt.SkillId: Tuisheng } && View(game, 1).Hp == 1,
            "The wounded owner may defer the Preparation opportunity.");
        Skip(game);
        UseLucun(game, CardKind.DrawTwo, 1, owner: 1);
        Choose(game, "lucun-offer", c => c.Cards.Single() != duel);
        UseLucun(game, CardKind.Slash, 2, owner: 1);
        Answer(game, c => c.Cards.Count == 0);
        Choose(game, "lucun-offer");
        AtPlay(game, 1);
        Play(game, 1, duel, 3);
        Answer(game, c => c.Cards.SequenceEqual([counter]));
        if (Next(game).Kind == DecisionKind.RespondSlash) Answer(game, c => c.Cards.Count == 0);
        Require(Next(game) is { PlayerSeat: 1, SkillPrompt.SkillId: Tuisheng } && View(game, 1).Hp == 0,
            "Tuisheng is offered on the original dying entry before ordinary rescue.");
        game = Cold(game, registry);
        Activate(game);
        Choose(game, "tuisheng-gain");
        AtPlay(game, 1);
        Require(View(game, 1).Hp == 1 && Facts<RecoveryAppliedEvent>(game).Single() is { TargetSeat: 1, Amount: 1 } &&
            game.CardMovements.Single(m => m.Reason.Value == "skill-program.mou:tuisheng.gain").CardKind == CardKind.Slash &&
            !game.GetLegalActions(1).Any(a => a.ProgramSkillId == Lucun),
            "Round one returns one Slash and resumes the original Duel without reopening either round allowance.");
        foreach (var seat in new[] { 1, 2, 3, 0 })
        {
            AtPlay(game, seat);
            EndToNext(game, seat);
        }
        AtPlay(game, 1);
        var menu = OpenLucun(game, owner: 1);
        Require(menu.Choices.Any(c => LucunName(c, CardKind.DrawTwo)) && menu.Choices.Any(c => LucunName(c, CardKind.Slash)),
            "Spending the dying opportunity also closes Preparation. Only the next round refreshes both allowances.");
        ReplayAll(game, registry);
    }
}
