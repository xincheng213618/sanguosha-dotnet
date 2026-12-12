using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlHuangfuSongChecks
{
    internal static void FenyueCycle()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: 3, targetHp: 6);
        var own = Hand(probe, 0);
        var attack = Hand(probe, 1)[0];
        var fire = Hand(probe, 2)[0];
        stock[own[0] - 1] = stock[attack - 1] = new("standard:slash", Suit.Spade, 7);
        stock[fire - 1] = new("standard:fire_slash", Suit.Heart, 4);
        var (game, registry) = Opening(stock, hand: 3, targetHp: 6);
        var top = Pile(game);
        Activate(game);
        Choose(game, "yanjing-target", c => c.Targets.SequenceEqual([1]));
        FenyueOffer(game, 0, SkillPolarity.Yang);
        Require(Facts<ActualPhaseSkippedEvent>(game).Any(e => e is
                { ActorSeat: 0, TurnNumber: 1, Kind: ActualDiscardRecoveryPhaseKind.Ending }),
            "The fire damage offers Yang at the actual turn end despite the skipped Ending phase.");
        game = Cold(game, registry);
        Activate(game);
        AtPlay(game, 1);
        Require(Polarity(game) == SkillPolarity.Yin && Hand(game, 0).Order().SequenceEqual(own.Concat(top.Take(2)).Order()) &&
            Pile(game).SequenceEqual(top.Skip(2)), "Yang draws exactly two cards, then leaves Yin ready for another turn.");

        Hit(game, 1, attack, 0);
        EndToNext(game, 1);
        FenyueOffer(game, 1, SkillPolarity.Yin);
        var declined = Cold(game, registry);
        Skip(declined);
        AtPlay(declined, 2);
        Require(Polarity(declined) == SkillPolarity.Yin && Hand(declined, 0).Contains(own[0]),
            "Declining Yin preserves both the polarity and the available card.");
        ReplayAll(declined, registry);

        Activate(game);
        var use = Next(game);
        Require(use is { IsPrivate: true, PlayerSeat: 0 } && Polarity(game) == SkillPolarity.Yin &&
            Enumerable.Range(1, 3).All(s => game.CreateSnapshot(s).PendingDecision is null) &&
            use.Choices.Any(c => c.Parameters.GetValueOrDefault("program-action") == "material-use" &&
                c.Cards.SequenceEqual([own[0]]) && c.Targets.SequenceEqual([3])),
            "At another player's turn end, Yin offers a private legal Slash without revealing it in advance.");
        game = Cold(game, registry);
        Choose(game, "material-use", c => c.Cards.SequenceEqual([own[0]]) && c.Targets.SequenceEqual([3]));
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 3, SourceSeat: 0 } &&
            Polarity(game) == SkillPolarity.Yin && Facts<ProgramConversionPolarityCommittedEvent>(game).Count() == 1,
            "Yin remains current until the actual Slash and its response return.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.Count == 1);
        AtPlay(game, 2);
        Require(Polarity(game) == SkillPolarity.Yang && !Hand(game, 0).Contains(own[0]) && View(game, 3).Hp == 4 &&
            Facts<CardUseFinishedEvent>(game).Count(e => e.CardId == own[0] && e.CardKind == CardKind.Slash) == 1,
            "The defended Slash finishes once and commits the return to Yang.");

        Hit(game, 2, fire, 3);
        EndToNext(game, 2);
        FenyueOffer(game, 2, SkillPolarity.Yang);
        Activate(game);
        AtPlay(game, 3);
        Require(Polarity(game) == SkillPolarity.Yin && Pile(game).SequenceEqual(top.Skip(4)) &&
            Hand(game, 0).Order().SequenceEqual(own.Skip(1).Concat(top.Take(4)).Order()) &&
            Facts<ProgramConversionPolarityCommittedEvent>(game).Where(e => e.SkillId == Fenyue)
                .Select(e => (e.TurnNumber, e.PreviousState, e.CurrentState)).SequenceEqual([
                    (1, SkillPolarity.Yang, SkillPolarity.Yin), (2, SkillPolarity.Yin, SkillPolarity.Yang),
                    (3, SkillPolarity.Yang, SkillPolarity.Yin)]),
            "Elemental damage between two other seats qualifies. Three actual turns commit exactly three polarity changes.");
        ReplayAll(Cold(game, registry), registry);
    }

    internal static void FenyueDamage()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: 3);
        var attack = Hand(probe, 1)[0];
        var duel = Hand(probe, 2)[0];
        var fire = Hand(probe, 3)[0];
        stock[attack - 1] = new("standard:slash", Suit.Spade, 7);
        stock[duel - 1] = new("standard:duel", Suit.Club, 1);
        stock[fire - 1] = new("standard:fire_slash", Suit.Heart, 4);
        var (game, registry) = Opening(stock, hand: 3);
        Skip(game);
        AtPlay(game, 0);
        EndToNext(game, 0);
        AtPlay(game, 1);
        Hit(game, 1, attack, 2);
        EndToNext(game, 1);
        AtPlay(game, 2);
        Require(Facts<DamageAppliedEvent>(game).Single() is { TargetSeat: 2, Nature: DamageNature.Normal } &&
            Polarity(game) == SkillPolarity.Yang, "Ordinary damage to a different character never offers Fenyue.");
        Play(game, 2, duel, 0);
        AtPlay(game, 2);
        EndToNext(game, 2);
        FenyueOffer(game, 2, SkillPolarity.Yang);
        Require(Facts<DamageAppliedEvent>(game).Last() is { TargetSeat: 0, Nature: DamageNature.Normal },
            "Ordinary damage to Huangfu Song qualifies on another player's turn.");
        Activate(game);
        AtPlay(game, 3);
        Require(Polarity(game) == SkillPolarity.Yin && View(game, 0).Hand.All(c => c.Kind == CardKind.Dodge),
            "Yang leaves a hand with no usable card for Yin.");
        Hit(game, 3, fire, 2);
        EndToNext(game, 3);
        Require(P(game) is { PlayerSeat: 0, SkillPrompt.SkillId: Yanjing } && Polarity(game) == SkillPolarity.Yin &&
            Facts<ProgramConversionPolarityCommittedEvent>(game).Count(e => e.SkillId == Fenyue) == 1,
            "Without a legal Yin use, elemental damage cannot create a dead-end prompt or change the polarity.");
        ReplayAll(Cold(game, registry), registry);
    }

    internal static void FenyueReset()
    {
        var (game, registry) = Opening(Stock(), hand: 2);
        var original = Hand(game, 0);
        var top = Pile(game);
        Activate(game);
        Choose(game, "yanjing-target", c => c.Targets.SequenceEqual([1]));
        FenyueOffer(game, 0, SkillPolarity.Yang);
        Skip(game);
        AtPlay(game, 1);
        Require(Polarity(game) == SkillPolarity.Yang && Hand(game, 0).SequenceEqual(original),
            "Declining Yang after the fire damage draws nothing and keeps the same polarity.");
        game = Cold(game, registry);
        EndToNext(game, 1);
        AtPlay(game, 2);
        Require(Facts<TurnEndedEvent>(game).Select(e => e.ActorSeat).SequenceEqual([0, 1]) &&
            Facts<DamageAppliedEvent>(game).Single() is { Nature: DamageNature.Fire, TargetSeat: 1 } &&
            !Facts<ProgramConversionPolarityCommittedEvent>(game).Any(e => e.SkillId == Fenyue) &&
            Polarity(game) == SkillPolarity.Yang && Pile(game).SequenceEqual(top),
            "The damage-free next turn ends without inheriting the previous turn's Fenyue offer.");
        ReplayAll(game, registry);
    }

    internal static void YanjingRescue()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: 1, draw: 1, targetHp: 1);
        var peach = Hand(probe, 1).Single();
        stock[peach - 1] = new("standard:peach", Suit.Heart, 3);
        var (game, registry) = Opening(stock, hand: 1, draw: 1, targetHp: 1);
        Activate(game);
        Choose(game, "yanjing-target", c => c.Targets.SequenceEqual([1]));
        Require(Next(game) is { Kind: DecisionKind.RescueDying, PlayerSeat: 1 } &&
            Facts<DamageAppliedEvent>(game).Single() is { TargetSeat: 1, RemainingHp: 0, Nature: DamageNature.Fire } &&
            !Facts<ActualPhaseSkippedEvent>(game).Any(),
            "The fire damage reduces the target to zero. Yanjing must wait for the rescue before counting phases.");

        var saved = Cold(game, registry);
        Answer(saved, c => c.Cards.SequenceEqual([peach]));
        AtPlay(saved, 0);
        Require(Facts<DyingResolvedEvent>(saved).Single() is { VictimSeat: 1, Survived: true } &&
            View(saved, 1).Hp == 1 && !Hand(saved, 1).Contains(peach) && Hand(saved, 0).Length == 2,
            "After a real Peach rescue, the target has one HP and Huangfu Song still draws and plays.");
        EndToNext(saved, 0);
        FenyueOffer(saved, 0, SkillPolarity.Yang);
        saved = Cold(saved, registry);
        Skip(saved);
        AtPlay(saved, 1);
        Require(Facts<ActualPhaseSkippedEvent>(saved).ToArray() is
            [{ TurnNumber: 1, ActorSeat: 0, Kind: ActualDiscardRecoveryPhaseKind.Judgment },
             { TurnNumber: 2, ActorSeat: 1, Kind: ActualDiscardRecoveryPhaseKind.Preparation }] &&
            Hand(saved, 1).Length == 1, "The rescued target sets X to one, skipping Judgment now and Preparation next turn.");
        ReplayAll(saved, registry);

        Answer(game, c => c.Parameters.GetValueOrDefault("response") == "let-die");
        AtPlay(game, 0);
        Require(Facts<DyingResolvedEvent>(game).Single() is { VictimSeat: 1, Survived: false } && !View(game, 1).IsAlive,
            "Declining the same rescue leaves the target dead at zero HP.");
        EndToNext(game, 0);
        FenyueOffer(game, 0, SkillPolarity.Yang);
        Skip(game);
        AtPlay(game, 2);
        Require(!Facts<ActualPhaseSkippedEvent>(game).Any(),
            "At X zero no phase is skipped for Huangfu Song or the next living player.");
        ReplayAll(Cold(game, registry), registry);
    }

    private static void Hit(GameEngine game, int actor, int card, int target)
    {
        Play(game, actor, card, target);
        Require(Next(game) is { Kind: DecisionKind.RespondDodge } defense && defense.PlayerSeat == target,
            "The Slash reaches its intended target.");
        Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, actor);
    }

    private static SkillPolarity? Polarity(GameEngine game) =>
        View(game, 0).SkillRuntimeStates!.Single(s => s.SkillId == Fenyue).Polarity;

    private static void FenyueOffer(GameEngine game, int actor, SkillPolarity polarity) =>
        Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: Fenyue } offer &&
            Facts<TurnEndedEvent>(game).Last().ActorSeat == actor && Polarity(game) == polarity &&
            offer.Choices.Select(c => c.Parameters["program-action"]).Order().SequenceEqual(["activate", "skip"]),
            $"Fenyue offers {polarity} after seat {actor}'s actual turn has ended.");
}
