using CardGame.Core;
using static GuanduCardChecks;

internal static class Guandu2026RuleChecks
{
    public static void HoldTheLineUsesEachAcceptedConversionWithinItsActualTurn()
    {
        var (game, registry) = Start(CardKind.Slash, battleEvent: GuanduBattleEvent.HoldTheLine, ruleSet: GuanduRuleSet.Activity2026);
        var opening = V(game, 0);
        for (var i = 0; i < 2; i++)
        {
            Use(game, i == 0 ? "jianji" : "jianji-again", 7);
            Until(game, () => P(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 0 });
            Need(V(game, 0).HandLimit == opening.Hp - i,
                "A pending Dodge offer has not applied the next hand-limit debit.");
            Answer(game, choice => choice.Parameters.GetValueOrDefault("conversion-skill-id") == "guandu:battle-event");
            Play(game);
            Need(V(game, 0).HandLimit == opening.Hp - i - 1,
                "Each accepted native Slash-as-Dodge response applies one debit within the same actual turn.");
        }

        var paid = E<CardActionAcceptedEvent>(game).Select(fact => fact.Action).Where(action => action.ProviderSeat == 0 &&
            action.EffectiveKind == CardKind.Dodge && action.ConversionChain.Any(source => source is { SkillId: "guandu:battle-event", BindingId: "hold-line" })).ToArray();
        Need(paid.Length == 2 && paid.Select(action => action.PhysicalCards.Single().CardId).Distinct().Count() == 2 &&
            !E<GuanduHoldLineUsedEvent>(game).Any(),
            "The two legal responses pay distinct physical Slashes without issuing legacy round debt.");
        Cold(game, registry);

        Use(game, "extra");
        Play(game);
        var before = V(game, 0);
        var turn = game.State.TurnNumber;
        var round = game.State.GuanduActivity!.RoundNumber;
        var movementStart = game.CardMovements.Count;
        Accept(game, new EndPlayPhaseCommand(0, game.Revision, P(game)!.PromptId));
        Until(game, () => IsPlay(game) && game.State.TurnNumber > turn);

        var discarded = game.CardMovements.Skip(movementStart).Count(move =>
            move.From == CardLocation.Hand(0) && move.Reason == CardMoveReasons.HandLimitDiscard);
        Need(before.HandCount > opening.Hp && discarded == before.HandCount - before.HandLimit &&
            game.State.GuanduActivity!.RoundNumber == round && V(game, 0).HandLimit == V(game, 0).Hp &&
            !E<GuanduHoldLineConsumedEvent>(game).Any(),
            "Native discard uses the reduced current-turn limit. An extra actual turn in the same round starts without either debit.");
        Cold(game, registry);
    }

    public static void FriendlyKillDiscardsHandAndKeepsEquipment()
    {
        foreach (var ruleSet in new[] { GuanduRuleSet.Activity2026, GuanduRuleSet.Legacy })
        {
            var (game, registry) = Start(CardKind.Crossbow, ruleSet: ruleSet);
            var equipment = game.GetHumanLegalActions().First(action => action.Kind == LegalActionKind.Equip);
            Act(game, equipment);
            Play(game);

            var hand = V(game, 0).Hand.Select(card => card.Id).ToArray();
            Use(game, "kill", 1);
            Play(game);
            var killer = V(game, 0);
            Need(hand.Length > 0 && !V(game, 1).IsAlive && killer.HandCount == 0 &&
                hand.All(id => game.CardMovements.Count(move => move.CardId == id && move.From == CardLocation.Hand(0) &&
                    move.To == CardLocation.DiscardPile && move.Reason.Value == "guandu.friendly-kill") == 1),
                "A friendly kill discards the killer's complete native hand once in either edition.");
            Need(ruleSet == GuanduRuleSet.Activity2026
                    ? killer.Equipment.Single().Id == equipment.CardId
                    : killer.Equipment.Count == 0,
                "The new rule preserves the equipped weapon, while the legacy penalty discards it.");
            Cold(game, registry);
        }
    }
}
