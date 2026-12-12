using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MobileJiZhangLiaoChecks
{
    internal static void HeyuAllies()
    {
        const string yue = "mobile:ji-yue-jin", li = "mobile:ji-li-dian";
        var stock = Stock();
        var (probe, _) = Opening(stock, loyalists: 2);
        var loyal = Enumerable.Range(1, 3).Where(i => View(probe, i).Role == Role.Loyalist).ToArray();
        var target = Enumerable.Range(1, 3).Single(i => View(probe, i).Role == Role.Rebel);
        var seats = Seats();
        seats[loyal[0]] = yue;
        seats[loyal[1]] = li;
        var duel = Hand(probe, 0)[0];
        var slash = Hand(probe, target)[0];
        stock[duel - 1] = new("standard:duel", Suit.Spade, 1);
        stock[slash - 1] = new("standard:slash", Suit.Club, 7);
        var (game, registry) = Opening(stock, seats: seats, loyalists: 2);
        Require(loyal.All(i => View(game, i).Role == Role.Loyalist) &&
            View(game, loyal[0]).GeneralId == yue && View(game, loyal[1]).GeneralId == li &&
            View(game, target).Hand.Single(c => c.Id == slash) is { Kind: CardKind.Slash, IdentityKind: CardKind.Dodge },
            "Both named allies are present together and even the rebel's printed Slash has Dodge identity.");
        Play(game, 0, duel, target);
        Require(Next(game).SkillPrompt?.SkillId == Dangshi && View(game, target).Hp == 3 &&
            Hand(game, target).Contains(slash) && !game.Events.Any(e => e.Payload is ResponseRequestedEvent),
            "Yue Jin prevents a Slash answer to this Duel. No response means no hand acquisition.");
        SelectDangshi(game, target, [target]);
        PayDangshi(ref game, registry, target, 3);
        Require(Hand(game, target).Length == 1 && !game.Events.Any(e => e.Payload is
            ProgramBindingStartedEvent { SkillId: Chonglei }), "Li Dian's fixed cost also applies on that same Duel.");
        ReplayAll(Cold(game, registry), registry);
    }
}
