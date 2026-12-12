using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class ShanLiuHongChecks
{
    private static void GrantToNext(GameEngine game)
    {
        GrantTo(game, 1);
        Skip(game);
        AtPlay(game, 0);
    }

    private static void ReachBahuDraw(GameEngine game)
    {
        var before = Hand(game, 1).Length;
        Accept(game, new EndPlayPhaseCommand(0, game.Revision, Next(game).PromptId));
        Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: Julian }, "The lord may decline collection.");
        Skip(game);
        Require(Next(game) is { PlayerSeat: 1, SkillPrompt.SkillId: Julian } &&
            Hand(game, 1).Length == before + 1, "Bahu draws in Preparation and the Qun recipient can decline Julian.");
        Skip(game);
    }

    internal static void FeiyangPayment()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 64).ToArray();
        var (probe, _) = Opening(stock, hand: 5);
        var delays = Hand(probe, 0)[..2];
        var cards = Hand(probe, 1);
        stock[delays[0] - 1] = new("standard:indulgence", Suit.Club, 6);
        stock[delays[1] - 1] = new("standard:supply_shortage", Suit.Spade, 10);
        foreach (var id in cards[2..]) stock[id - 1] = new("standard:slash", Suit.Spade, 7);

        var (game, registry) = Opening(stock, hand: 5);
        GrantToNext(game);
        foreach (var id in delays)
        {
            Play(game, 0, id, 1);
            AtPlay(game, 0);
        }
        ReachBahuDraw(game);
        Require(Next(game) is { PlayerSeat: 1, SkillPrompt.SkillId: Feiyang } &&
            game.CreateSnapshot(1).Players[1].Judgment.Count == 2, "Feiyang waits until Judgment starts.");
        Activate(game);
        Require(Next(game).ValidCardIds.Order().SequenceEqual(Hand(game, 1).Order()),
            "The delayed cards cannot be used to pay their own removal.");
        Answer(game, c => c.Cards.SequenceEqual([cards[0]]));
        Require(Next(game).Choices.All(c => c.Cards.Count == 1 && !c.Cards.Contains(cards[0])) &&
            Hand(game, 1).Length == 6, "The first choice neither pays nor permits an early finish.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([cards[1]]));
        AtPlay(game, 1);
        var paid = game.CardMovements.Where(m => m.From == CardLocation.Hand(1) && m.To == CardLocation.DiscardPile).ToArray();
        var cleared = game.CardMovements.Where(m => m.From == CardLocation.Judgment(1) && m.To == CardLocation.DiscardPile).ToArray();
        Require(paid.Select(m => m.CardId).Order().SequenceEqual(cards[..2].Order()) &&
            cleared.Select(m => m.CardId).Order().SequenceEqual(delays.Order()) &&
            paid.Max(m => m.Sequence) < cleared.Min(m => m.Sequence) &&
            !game.Events.Any(e => e.Payload is JudgmentRequestedEvent { TargetSeat: 1 }),
            "Both costs arrive before all delayed cards are discarded without judgment.");
        foreach (var id in cards[2..4])
        {
            Play(game, 1, id, 2);
            Require(Next(game) is { PlayerSeat: 2, Kind: DecisionKind.RespondDodge },
                "Each permitted Slash enters its own response window.");
            Answer(game, c => c.Cards.Count == 1);
            AtPlay(game, 1);
        }
        Require(Hand(game, 1).Contains(cards[4]) && !game.GetLegalActions(1).Any(a => a.CardId == cards[4]),
            "Bahu grants exactly one additional Slash, leaving the third in hand.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void FeiyangShortfall()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 48).ToArray();
        var (probe, _) = Opening(stock, hand: 1, draw: 1);
        GrantToNext(probe);
        var hand = Hand(probe, 0);
        stock[hand[0] - 1] = new("standard:slash", Suit.Spade, 7);
        stock[hand[1] - 1] = new("standard:indulgence", Suit.Club, 6);
        var (game, registry) = Opening(stock, hand: 1, draw: 1);
        GrantToNext(game);
        Play(game, 0, hand[0], 1);
        Require(Next(game).Kind == DecisionKind.RespondDodge, "The recipient spends the only initial hand card.");
        Answer(game, c => c.Cards.Count == 1);
        AtPlay(game, 0);
        Play(game, 0, hand[1], 1);
        AtPlay(game, 0);
        ReachBahuDraw(game);
        AtPlay(game, 1);
        Require(game.Events.Count(e => e.Payload is JudgmentRequestedEvent { TargetSeat: 1 }) == 1 &&
            Hand(game, 1).Length == 2, "One card at Judgment cannot pay Feiyang. The real judgment and Draw proceed.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }
}
