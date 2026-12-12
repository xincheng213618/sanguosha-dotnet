using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlLiuYeChecks
{
    internal static void LiaoyiFirstTarget()
    {
        const int target = 1;
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: 5, owner: target);
        var source = Hand(probe, 0);
        var secondUser = Hand(probe, 2)[0];
        stock[source[0] - 1] = new("standard:crossbow", Suit.Club, 1);
        foreach (var id in source.Skip(1).Append(secondUser))
            stock[id - 1] = new("standard:slash", Suit.Spade, 7);
        var (game, registry) = Opening(stock, hand: 5, owner: target);

        Play(game, 0, source[0]);
        AtPlay(game, 0);
        Play(game, 0, source[1], target);
        LiaoyiOffer(game, target);
        Skip(game);
        DodgeLiaoyiAttack(game, target);
        AtPlay(game, 0);
        game = Cold(game, registry);
        Play(game, 0, source[2], target);
        DodgeLiaoyiAttack(game, target);
        AtPlay(game, 0);
        Require(Hand(game, target).Length == 3 && !game.Events.Any(e => e.Payload is
            SkillUsageConsumedEvent { SkillId: LiaoyiSkill }), "Declining spends only the first opportunity in this turn.");

        PassLiaoyiTurns(game, 0, 1);
        Play(game, 2, secondUser, target);
        ChooseLiaoyi(game, target, "nullify");
        AtPlay(game, 2);
        Require(Hand(game, target).Length == 3 && game.Events.Any(e => e.Payload is ProgramCardEffectNullifiedEvent
            { SkillId: LiaoyiSkill, SourceSeat: 2, OwnerSeat: target, CardKind: CardKind.Slash }),
            "A different turn owner has an independent opportunity and the ineffective Slash needs no Dodge.");

        PassLiaoyiTurns(game, 2, 3);
        Play(game, 0, source[3], target);
        LiaoyiOffer(game, target);
        Activate(game);
        Next(game);
        game = Cold(game, registry);
        Answer(game, c => c.Parameters.GetValueOrDefault("option-id") == "draw");
        Require(Next(game).Kind == DecisionKind.RespondDodge && Hand(game, target).Length == 4,
            "The previously declined actor is eligible in a later turn. Drawing precedes the ordinary response.");
        DodgeLiaoyiAttack(game, target);
        PassLiaoyiTurns(game, 0, 1, 2, 3);
        game = Cold(game, registry);
        Play(game, 0, source[4], target);
        DodgeLiaoyiAttack(game, target);
        AtPlay(game, 0);
        Require(Hand(game, target).Length == 2 && game.Events.Count(e => e.Payload is
            SkillUsageConsumedEvent { SkillId: LiaoyiSkill, Scope: SkillUsageScope.Game }) == 2,
            "Each user consumes exactly one game-scoped choice, even after cold restoration.");
        ReplayAll(game, registry);
    }

    internal static void LiaoyiGroup()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, owner: 2);
        var barrage = Hand(probe, 0)[0];
        stock[barrage - 1] = new("standard:arrow_barrage", Suit.Heart, 1);
        var (game, registry) = Opening(stock, owner: 2);
        Play(game, 0, barrage);
        LiaoyiOffer(game, 2);
        game = Cold(game, registry);
        ChooseLiaoyi(game, 2, "nullify");
        DodgeLiaoyiAttack(game, 1);
        DodgeLiaoyiAttack(game, 3);
        AtPlay(game, 0);
        Require(Hand(game, 1).Length == 3 && Hand(game, 2).Length == 4 && Hand(game, 3).Length == 3 &&
            game.Events.Count(e => e.Payload is ProgramCardEffectNullifiedEvent
                { SkillId: LiaoyiSkill, SourceSeat: 0, OwnerSeat: 2, CardKind: CardKind.ArrowBarrage }) == 1,
            "Only Liu Ye skips the group effect. Both neighbors still answer in order.");
        ReplayAll(game, registry);
    }

    internal static void LiaoyiSelf()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock);
        var hand = Hand(probe, Owner);
        stock[hand[0] - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[hand[1] - 1] = new("standard:draw_two", Suit.Heart, 7);
        var (game, registry) = Opening(stock);
        var other = Cold(game, registry);
        Play(game, Owner, hand[0]);
        ChooseLiaoyi(game, Owner, "nullify");
        AtPlay(game, Owner);
        Require(View(game, Owner).Equipment.Count == 0 && game.CardMovements.Any(move =>
            move.CardId == hand[0] && move.From == CardLocation.Processing && move.To == CardLocation.DiscardPile),
            "An implicit self equipment target may decline the placement after paying the card.");
        Play(game, Owner, hand[1]);
        AtPlay(game, Owner);
        Require(Hand(game, Owner).Length == hand.Length, "The next self-use resolves normally without another offer.");
        ReplayAll(game, registry);

        Play(other, Owner, hand[1]);
        ChooseLiaoyi(other, Owner, "draw");
        AtPlay(other, Owner);
        Require(Hand(other, Owner).Length == hand.Length + 2,
            "The first self-targeted Draw Two can draw one through Liaoyi and still draw both effect cards.");
        ReplayAll(other, registry);
    }

    private static void LiaoyiOffer(GameEngine game, int seat) => Require(Next(game) is
        { SkillPrompt.SkillId: LiaoyiSkill } offer && offer.PlayerSeat == seat &&
        offer.Choices.Any(c => c.Parameters.GetValueOrDefault("program-action") == "skip"),
        "Liu Ye may decline the first card aimed at him by the current turn owner.");

    private static void ChooseLiaoyi(GameEngine game, int seat, string choice)
    {
        LiaoyiOffer(game, seat);
        Activate(game);
        Require(Next(game) is { SkillPrompt.SkillId: LiaoyiSkill, Choices.Count: 2 } prompt &&
            prompt.PlayerSeat == seat, "The same target chooses a draw or own-target nullification.");
        Answer(game, c => c.Parameters.GetValueOrDefault("option-id") == choice);
    }

    private static void DodgeLiaoyiAttack(GameEngine game, int seat)
    {
        Require(Next(game) is { Kind: DecisionKind.RespondDodge } prompt && prompt.PlayerSeat == seat,
            $"Seat {seat} must respond normally, without a fresh Liaoyi offer.");
        Answer(game, c => c.Cards.Count == 1);
    }

    private static void PassLiaoyiTurns(GameEngine game, params int[] seats)
    {
        foreach (var seat in seats)
        {
            AtPlay(game, seat);
            End(game, seat);
            SkipPingyuan(game);
        }
        AtPlay(game, (seats[^1] + 1) % 4);
    }
}
