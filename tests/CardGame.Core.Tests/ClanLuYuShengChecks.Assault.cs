using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class ClanLuYuShengChecks
{
    internal static void ShixiAssault()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: 2);
        var own = Hand(probe, 0);
        var target = Hand(probe, 1);
        stock[own[0] - 1] = new("standard:unexpected_assault", Suit.Heart, 5);
        stock[target[0] - 1] = new("standard:dodge", Suit.Spade, 8);
        var (game, registry) = Opening(stock, hand: 2);
        Play(game, 0, own[0], 1);
        Require(Next(game).Kind == DecisionKind.SelectTargetCard, "A real Unexpected Assault asks for a hidden slot.");
        Answer(game, c => c.Parameters.GetValueOrDefault("slot-index") == "0");
        AtPlay(game, 0);
        Require(Facts<UnexpectedAssaultRevealedEvent>(game).Single().Receipt is
            { EffectiveUseSuit: Suit.Heart, EffectiveRevealedSuit: Suit.Spade, CanCauseDamage: true } &&
            View(game, 1).Hp == 3 && Hand(game, 1).SequenceEqual(target),
            "The suited original deals one damage and leaves the revealed hand card in place.");

        var menu = OpenShixi(game);
        Require(menu.Choices.Select(c => c.Targets.Single()).Order().SequenceEqual([1, 2, 3]) &&
            menu.Choices.All(c => c.Parameters["kind"] == nameof(CardKind.UnexpectedAssault) &&
                c.Cards.SequenceEqual([own[1]])),
            "The recorded name permits one other character with cards, paid by the remaining heart.");
        Choose(game, "shixi-use", c => c.Targets.SequenceEqual([1]));
        Require(Next(game) is { Kind: DecisionKind.SelectTargetCard, IsPrivate: true, PlayerSeat: 0,
                TargetSeat: 1, ValidCardIds.Count: 0 } reveal &&
            reveal.Choices.Count == target.Length && reveal.Choices.All(c => c.Cards.Count == 0 &&
                c.Parameters.GetValueOrDefault("action") == "target-card-slot") &&
            Enumerable.Range(1, 3).All(seat => game.CreateSnapshot(seat).PendingDecision is null) &&
            Facts<UnexpectedAssaultRevealedEvent>(game).Count() == 1 && Hand(game, 0).Length == 0,
            "The paid use opens a fresh private slot selection before revealing any card.");
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single(u => u.CardKind == CardKind.UnexpectedAssault);
        Require(use is { CardId: 0, PhysicalCardIds.Count: 0, HistoricalTrickResponseReturn.Source.SkillId: Shixi },
            "The paid heart supplies no entity to the recorded trick.");
        game = Cold(game, registry);
        Answer(game, c => c.Parameters.GetValueOrDefault("slot-index") == "0");
        AtPlay(game, 0);
        var receipt = Facts<UnexpectedAssaultRevealedEvent>(game).Single(e => e.Receipt.CardUseFrameId == use.Id).Receipt;
        Require(receipt is { EffectiveUseSuit: Suit.None, EffectiveRevealedSuit: Suit.Spade, CanCauseDamage: false } &&
            receipt.RevealedCardId == target[0] && Hand(game, 1).SequenceEqual(target) && View(game, 1).Hp == 3 &&
            Facts<CardUseFinishedEvent>(game).Count(f => f.ResolutionId == use.Id) == 1,
            "The colorless copy reveals the same spade without dealing damage, then returns to Play once.");
        ReplayAll(game, registry);
    }
}
