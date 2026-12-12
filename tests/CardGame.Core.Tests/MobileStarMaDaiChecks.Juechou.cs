using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MobileStarMaDaiChecks
{
    internal static void Juechou()
    {
        const int owner = 1;
        var stock = Stock();
        var wounds = new Dictionary<int, int> { [2] = 2, [3] = 1, [4] = 2, [5] = 3 };
        var (probe, _) = Opening(stock, ownerSeat: owner, count: 6, initialHp: wounds);
        var first = Hand(probe, 0)[0];
        var next = Hand(probe, 2)[0];
        foreach (var card in new[] { first, next }) stock[card - 1] = new("standard:slash", Suit.Spade, 7);
        var (game, registry) = Opening(stock, ownerSeat: owner, count: 6, initialHp: wounds);
        WoundOwner(game, 0, first);
        End(game, 0);
        game = Cold(game, registry);
        Require(View(game, owner) is { Hp: 3, MaxHp: 4 } &&
            game.GetLegalActions(owner).Single(a => a.ProgramSkillId == JuechouSkill) is
                { ProgramActivationId: "equalize", MinCardCount: 0, MaxCardCount: 0, MinTargetCount: 0, MaxTargetCount: 0 },
            "Juechou needs neither materials nor a manually chosen target.");
        var revision = game.Revision;
        Require(!game.Submit(new UseProgramSkillCommand(owner, JuechouSkill, "equalize", [], [4], revision,
                P(game)!.PromptId)).Accepted && game.Revision == revision,
            "A submitted target cannot override Juechou's distance or spend the limited use.");

        var hand = Hand(game, owner);
        var draws = Pile(game).Take(4).ToArray();
        var start = game.Events.Count;
        Equalize(game, owner);
        Require(View(game, owner) is { Hp: 3, MaxHp: 3 } && View(game, 2) is { Hp: 2, MaxHp: 2 } &&
            View(game, 3) is { Hp: 1, MaxHp: 1 } && View(game, 5) is { Hp: 3, MaxHp: 3 } &&
            View(game, 4) is { Hp: 2, MaxHp: 4 } && View(game, 0).Hp == View(game, 0).MaxHp,
            "The owner and both distance-two seats reached by Mashu are included. The opposite seat remains out of range.");
        var changes = game.Events.Skip(start).Select(e => e.Payload).Where(e =>
            e is MaximumHpChangedEvent { SkillId: JuechouSkill } ||
            e is CardMovedEvent move && move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(owner)).ToArray();
        Require(changes is [
                MaximumHpChangedEvent { PlayerSeat: owner, Delta: -1 }, CardMovedEvent,
                MaximumHpChangedEvent { PlayerSeat: 2, Delta: -2 }, CardMovedEvent,
                MaximumHpChangedEvent { PlayerSeat: 3, Delta: -3 }, CardMovedEvent,
                MaximumHpChangedEvent { PlayerSeat: 5, Delta: -1 }, CardMovedEvent
            ] && changes.OfType<CardMovedEvent>().Select(e => e.CardId).SequenceEqual(draws) &&
            Hand(game, owner).Order().SequenceEqual(hand.Concat(draws).Order()),
            "Each real maximum HP change finishes one Longxiao draw before advancing, independent of points lost. " +
            string.Join(" ", changes.Select(e => e is MaximumHpChangedEvent m ? $"seat={m.PlayerSeat},delta={m.Delta}" : $"draw={((CardMovedEvent)e).CardId}")));
        game = Cold(game, registry);
        End(game, owner);
        WoundOwner(game, 2, next);
        foreach (var seat in new[] { 2, 3, 4, 5, 0 }) End(game, seat);
        game = Cold(game, registry);
        revision = game.Revision;
        Require(View(game, owner) is { Hp: 2, MaxHp: 3 } &&
            !game.GetLegalActions(owner).Any(a => a.ProgramSkillId == JuechouSkill) &&
            !game.Submit(new UseProgramSkillCommand(owner, JuechouSkill, "equalize", [], [], revision,
                P(game)!.PromptId)).Accepted && game.Revision == revision,
            "A fresh wound and a new Play phase cannot renew the once-per-game skill.");
        ReplayAll(game, registry);
        DefensiveHorse();

        static void WoundOwner(GameEngine game, int attacker, int slash)
        {
            Play(game, attacker, slash, owner);
            ResolveDodge(game, owner, dodge: false);
            Yinfeng(game, claim: false);
            AtPlay(game, attacker);
        }

        static void Equalize(GameEngine game, int seat)
        {
            Accept(game, new UseProgramSkillCommand(seat, JuechouSkill, "equalize", [], [], game.Revision, P(game)!.PromptId));
            AtPlay(game, seat);
        }

        static void DefensiveHorse()
        {
            const int actor = 2;
            var stock = Stock();
            var wounds = new Dictionary<int, int> { [0] = 2, [1] = 3 };
            var (probe, _) = Opening(stock, ownerSeat: actor, initialHp: wounds);
            var horse = Hand(probe, 0)[0];
            stock[horse - 1] = new("standard:defensive_horse", Suit.Heart, 5);
            var (game, registry) = Opening(stock, ownerSeat: actor, initialHp: wounds);
            Play(game, 0, horse);
            AtPlay(game, 0);
            End(game, 0);
            End(game, 1);
            Require(View(game, 0) is { Hp: 3, MaxHp: 5 } && View(game, 0).Equipment.Single().Id == horse,
                "The distant wounded player has equipped a defensive horse.");
            var before = Hand(game, actor).Length;
            Equalize(game, actor);
            Require(View(game, 0) is { Hp: 3, MaxHp: 5 } && View(game, 1) is { Hp: 3, MaxHp: 3 } &&
                Hand(game, actor).Length == before + 1,
                "The defensive horse offsets Mashu. Unchanged maximum HP does not trigger Longxiao.");
            ReplayAll(Cold(game, registry), registry);
        }
    }
}
