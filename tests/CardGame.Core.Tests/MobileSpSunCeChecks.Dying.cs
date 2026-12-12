using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MobileSpSunCeChecks
{
    internal static void Dying()
    {
        RescueInSeries(victim: 1);
        RescueInSeries(victim: 0);
    }

    private static void RescueInSeries(int victim)
    {
        const int handSize = 6;
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: handSize);
        var peach = Hand(probe, 2)[0];
        stock[peach - 1] = new("standard:peach", Suit.Heart, 3);
        if (victim == 0)
            foreach (var id in Hand(probe, 1))
                stock[id - 1] = new("standard:slash", Suit.Spade, 7);

        var (game, registry) = Opening(stock, hand: handSize);
        var hand = Hand(game, 0);
        var top = Pile(game);
        var duels = View(game, victim).Hp;
        var otherHp = View(game, 1 - victim).Hp;
        var parent = ChooseTarget(game, 1);
        Answer(game, c => c.Parameters["value"] == "red");
        if (victim == 0)
        {
            for (var i = 0; i < duels; i++)
            {
                Require(Next(game) is { PlayerSeat: 1, Kind: DecisionKind.RespondSlash, IncomingCard: CardKind.Duel },
                    "The target can answer each Duel with a Slash that Sun Ce cannot match.");
                Answer(game, c => c.Cards.Count == 1);
            }
        }

        var remaining = hand.Skip(duels).ToArray();
        Require(Next(game) is { Kind: DecisionKind.RescueDying, PlayerSeat: 2 } && View(game, victim).Hp == 0 &&
            remaining.Length > 0 && Hand(game, 0).Order().SequenceEqual(remaining.Order()) && Pile(game).SequenceEqual(top),
            "Dying suspends Liantao before its reward, with matching cards still in Sun Ce's hand.");
        CheckReveal(game, parent, hand);
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([peach]));
        AtPlay(game, 0);
        var reward = victim == 1 ? duels : 1;
        Require(game.Events.Select(e => e.Payload).OfType<DyingResolvedEvent>().Single() is { Survived: true } saved &&
            saved.VictimSeat == victim && !Hand(game, 2).Contains(peach) &&
            View(game, victim).Hp == 1 && View(game, 1 - victim).Hp == otherHp &&
            game.Events.Count(e => e.Payload is CardUseDeclaredEvent { SourceSeat: 0, CardKind: CardKind.Duel }) == duels,
            "Either participant entering dying ends the series even when another player saves them with Peach.");
        Require(Hand(game, 0).Order().SequenceEqual(remaining.Concat(top.Take(reward)).Order()) &&
            Pile(game).SequenceEqual(top.Skip(reward)),
            "Unused red cards stay in hand and Sun Ce draws once for his own damage total or one for zero damage.");
        ReplayAll(Cold(game, registry), registry);
    }
}
