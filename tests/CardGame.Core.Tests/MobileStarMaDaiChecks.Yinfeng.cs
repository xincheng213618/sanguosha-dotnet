using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MobileStarMaDaiChecks
{
    internal static void YinfengChecks()
    {
        BlockBothParticipants();
        ClaimBeforeDying();
        ShareOnePhysicalCard();
    }

    private static void Yinfeng(GameEngine game, bool claim)
    {
        var prompt = Next(game);
        Require(prompt.SkillPrompt?.SkillId == YinfengSkill && prompt.Choices.Count == 2 &&
            prompt.Choices.Select(c => c.Parameters.GetValueOrDefault("option-id")).Order().SequenceEqual(["block", "claim"]),
            "Yinfeng is a mandatory choice between blocking recovery and taking the damage card.");
        Answer(game, c => c.Parameters.GetValueOrDefault("option-id") == (claim ? "claim" : "block"));
    }

    private static void BlockBothParticipants()
    {
        var stock = Stock();
        var wounds = new Dictionary<int, int> { [0] = 3, [2] = 2 };
        var (probe, _) = Opening(stock, ownerSeat: 1, initialHp: wounds);
        var slash = Hand(probe, 0)[0];
        var garden = Hand(probe, 0)[1];
        var peach = Hand(probe, 1)[0];
        stock[slash - 1] = new("standard:slash", Suit.Spade, 7);
        stock[garden - 1] = new("standard:peach_garden", Suit.Heart, 7);
        stock[peach - 1] = new("standard:peach", Suit.Heart, 3);
        var (game, registry) = Opening(stock, ownerSeat: 1, initialHp: wounds);
        var source = View(game, 0);
        Require(source.Hp < source.MaxHp, "The source starts wounded even with the lord bonus.");
        var unrelated = Cold(game, registry);
        Play(unrelated, 0, slash, 3);
        ResolveDodge(unrelated, 3, dodge: false);
        AtPlay(unrelated, 0);
        Require(View(unrelated, 3) is { Hp: 3, MaxHp: 4 }, "Unrelated damage never offers Yinfeng.");

        Play(game, 0, slash, 1);
        ResolveDodge(game, 1, dodge: false);
        Require(Next(game).PlayerSeat == 1, "The damaged owner makes the choice.");
        Yinfeng(game, claim: false);
        AtPlay(game, 0);
        game = Cold(game, registry);
        Play(game, 0, garden);
        AtPlay(game, 0);
        Require(View(game, 0).Hp == source.Hp && View(game, 1) is { Hp: 3, MaxHp: 4 } && View(game, 2).Hp == 3 &&
            game.Events.Select(item => item.Payload).OfType<RecoveryAppliedEvent>().ToArray() is [{ TargetSeat: 2, Amount: 1 }],
            "Only the unrelated wounded player recovers from Peach Garden this turn.");
        End(game, 0);
        Play(game, 1, peach);
        AtPlay(game, 1);
        Require(View(game, 1).Hp == 4, "The next real turn expires the recovery block.");
        ReplayAll(game, registry);
    }

    private static void ClaimBeforeDying()
    {
        var stock = Stock();
        var wounds = new Dictionary<int, int> { [1] = 1 };
        var (probe, _) = Opening(stock, initialHp: wounds);
        var slash = Hand(probe, 0)[0];
        var peach = Hand(probe, 1)[0];
        var assist = Hand(probe, 2)[0];
        stock[slash - 1] = new("standard:slash", Suit.Spade, 7);
        stock[peach - 1] = new("standard:peach", Suit.Heart, 3);
        stock[assist - 1] = new("standard:peach", Suit.Heart, 4);
        var (game, registry) = Opening(stock, initialHp: wounds);
        Play(game, 0, slash, 1);
        ResolveDodge(game, 1, dodge: false);
        Require(Next(game).PlayerSeat == 0, "The source makes the choice when dealing damage.");

        var blocked = Cold(game, registry);
        Yinfeng(blocked, claim: false);
        foreach (var (seat, card) in new[] { (1, peach), (2, assist) })
        {
            Require(Next(blocked) is { Kind: DecisionKind.RescueDying } prompt && prompt.PlayerSeat == seat &&
                View(blocked, 1).Hp == 0, "A failed rescue passes to the next responder with a Peach.");
            blocked = Cold(blocked, registry);
            Answer(blocked, c => c.Parameters.GetValueOrDefault("response") == "peach" && c.Cards.SequenceEqual([card]));
        }
        AtPlay(blocked, 0);
        Require(!View(blocked, 1).IsAlive && !blocked.Events.Any(item => item.Payload is RecoveryAppliedEvent) &&
            blocked.Events.Count(item => item.Payload is DyingResponseEvent { UsedPeach: true }) == 2,
            "Both paid Peaches resolve once without restoring HP or reopening an exhausted rescue.");
        ReplayAll(blocked, registry);

        Yinfeng(game, claim: true);
        Require(Next(game) is { Kind: DecisionKind.RescueDying, PlayerSeat: 1 } &&
            View(game, 1) is { Hp: 0, MaxHp: 4 } && Hand(game, 1).Contains(slash),
            "The damaged player has the actual Slash during rescue and still has the previous maximum HP.");
        var death = Cold(game, registry);
        for (var i = 0; i < 2; i++)
            Answer(death, c => c.Parameters.GetValueOrDefault("response") == "let-die");
        AtPlay(death, 0);
        Require(!View(death, 1).IsAlive && !death.Events.Any(item => item.Payload is
            MaximumHpChangedEvent { PlayerSeat: 1, SkillId: YinfengSkill }),
            "The issued loss expires when its original recipient dies.");
        ReplayAll(death, registry);

        game = Cold(game, registry);
        Answer(game, c => c.Parameters.GetValueOrDefault("response") == "peach" && c.Cards.SequenceEqual([peach]));
        AtPlay(game, 0);
        var facts = game.Events.Select(e => e.Payload).ToArray();
        Require(View(game, 1) is { Hp: 1, MaxHp: 3 } && Hand(game, 1).Contains(slash) &&
            facts.Where(e => e is ProgramDamageCardsClaimedEvent or DamageAppliedEvent or RecoveryAppliedEvent
                or MaximumHpChangedEvent).ToArray() is [
                    ProgramDamageCardsClaimedEvent { SkillId: YinfengSkill, OwnerSeat: 1 },
                    DamageAppliedEvent { TargetSeat: 1 }, RecoveryAppliedEvent { TargetSeat: 1 },
                    MaximumHpChangedEvent { PlayerSeat: 1, SkillId: YinfengSkill, Delta: -1 }],
            "The issued maximum HP loss resumes only after the real Peach rescue.");
        ReplayAll(game, registry);
    }

    private static void ShareOnePhysicalCard()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock);
        var assault = Hand(probe, 0)[0];
        stock[assault - 1] = new("standard:barbarian_assault", Suit.Spade, 7);
        var (game, registry) = Opening(stock);
        Play(game, 0, assault);
        for (var seat = 1; seat <= 3; seat++)
        {
            if (Next(game).Kind == DecisionKind.RespondSlash)
                Answer(game, c => c.Cards.Count == 0);
            Yinfeng(game, claim: true);
            _ = Next(game);
            Require(View(game, seat) is { Hp: 3, MaxHp: 3 } && Hand(game, 1).Contains(assault),
                "Each group recipient loses maximum HP. Only the first recipient can claim the physical card.");
            if (seat == 1) game = Cold(game, registry);
        }
        AtPlay(game, 0);
        Require(game.Events.Count(item => item.Payload is ProgramDamageCardsClaimedEvent { SkillId: YinfengSkill }) == 1 &&
            game.CardMovements.Last(m => m.CardId == assault).To == CardLocation.Hand(1),
            "Group cleanup respects the original claim and cannot deliver the same material twice.");
        ReplayAll(game, registry);
    }
}
