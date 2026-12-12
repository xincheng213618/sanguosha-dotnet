using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlJieCaoJieChecks
{
    private static (GameEngine Game, ContentRegistry Registry) Attack(string card = "slash", bool canPay = true,
        bool rescue = false)
    {
        var stock = Stock();
        int hp = rescue ? 1 : 3;
        var (probe, _) = Opening(stock, hp);
        var own = Hand(probe, 0);
        var attacker = Hand(probe, 1);
        if (canPay) stock[own[0] - 1] = new("standard:duel", Suit.Spade, 1);
        stock[attacker[0] - 1] = new("standard:" + card, Suit.Spade, 7);
        stock[attacker[1] - 1] = new("standard:duel", Suit.Club, 1);
        if (rescue) stock[attacker[2] - 1] = new("standard:peach", Suit.Heart, 4);
        var (game, registry) = Opening(stock, hp);
        Pass(game, 0);
        AtPlay(game, 1);
        Play(game, 1, attacker[0], card == "arrow_barrage" ? null : 0);
        return (game, registry);
    }

    private static void Choose(GameEngine game, int card)
    {
        Require(Next(game) is { IsPrivate: true, PlayerSeat: 0, SkillPrompt.SkillId: Shouxi } &&
            Enumerable.Range(1, 3).All(seat => game.CreateSnapshot(seat).PendingDecision is null),
            "The owner's tentative payment is private.");
        Answer(game, c => c.Cards.SequenceEqual([card]));
    }

    private static void Pay(GameEngine game)
    {
        Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: Shouxi }, "The target can retaliate.");
        Activate(game);
        Choose(game, Hand(game, 0)[0]);
        Answer(game, c => c.Cards.Count == 0);
    }

    internal static void Miss()
    {
        var (game, registry) = Attack();
        var own = Hand(game, 0);
        var owner = game.CreateSnapshot(0).Players[0];
        Require(Next(game).SkillPrompt?.SkillId == Shouxi, "A Slash can be countered before Dodge.");
        Activate(game);
        Choose(game, own[1]);
        var payment = Next(game);
        Require(payment.Choices.All(c => c.Cards.Count == 1) && own.SequenceEqual(Hand(game, 0)),
            "An ordinary card alone cannot complete the discard. Nothing is paid before confirmation.");
        var revision = game.Revision;
        Require(!game.Submit(new AnswerPromptCommand(0, payment.PromptId,
                new($"ol-jie-shouxi-confirm.{Frame(game).Id}.1."), revision)).Accepted &&
            game.Revision == revision && own.SequenceEqual(Hand(game, 0)),
            "A forged confirmation cannot pay with a non-damage card alone.");
        game = Cold(game, registry);
        Choose(game, own[0]);
        Answer(game, c => c.Cards.Count == 0);
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 0 } &&
            Hand(game, 0).SequenceEqual([own[2]]) && game.CreateSnapshot(0).Players[1].Hp == 2,
            "Mixed payment and retaliation finish before Dodge. The hand has not refilled yet.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([own[2]]));
        AtPlay(game, 1);
        Require(game.CreateSnapshot(0).Players[0].Hp == owner.Hp && Hand(game, 0).Length == (owner.HandLimit ?? owner.Hp),
            "Only a completed miss refills the hand up to the current limit.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void Hit()
    {
        var (game, registry) = Attack();
        var hp = game.CreateSnapshot(0).Players[0].Hp;
        Pay(game);
        Require(Next(game).Kind == DecisionKind.RespondDodge, "Retaliation does not cancel the Slash.");
        Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, 1);
        Require(Hand(game, 0).Length == 2 && game.CreateSnapshot(0).Players[0].Hp == hp - 1 &&
            game.CreateSnapshot(0).Players[1].Hp == 2, "The hit consumes this target's refill and preserves retaliation.");
        Cold(game, registry);
    }

    internal static void Eligibility()
    {
        var (empty, _) = Attack(canPay: false);
        Require(Next(empty).Kind == DecisionKind.RespondDodge,
            "A hand without a damage card cannot pay and should not offer Shouxi.");
        var (game, registry) = Attack();
        Require(Next(game).SkillPrompt?.SkillId == Shouxi, "First offer.");
        Skip(game);
        Require(Next(game).Kind == DecisionKind.RespondDodge, "Skipping leaves the original attack intact.");
        Answer(game, c => c.Cards.Count == 1);
        AtPlay(game, 1);
        Play(game, 1, Hand(game, 1)[0], 0);
        Pay(game);
        if (Next(game).Kind == DecisionKind.RespondSlash) Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, 1);
        Require(game.CreateSnapshot(0).Players[1].Hp == 2 && Hand(game, 0).Length == 1,
            "Skipping a Slash leaves the same turn's use available against a Duel.");
        Cold(game, registry);
    }

    internal static void AreaDamage()
    {
        var (game, registry) = Attack("arrow_barrage");
        Pay(game);
        for (var i = 0; i < 3; i++)
        {
            var pending = Next(game);
            Require(pending.Kind == DecisionKind.RespondDodge, "Barrage still asks each target.");
            Answer(game, c => c.Cards.Count == (pending.PlayerSeat == 0 ? 1 : 0));
        }
        AtPlay(game, 1);
        var view = game.CreateSnapshot(0).Players;
        Require(view[2].Hp == 1 && view[3].Hp == 4 && view[0].HandCount == view[0].Hp,
            "Barrage hurt other targets, but Cao Jie's own Dodge still earns the refill.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void Quota()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock);
        var hand = Hand(probe, 0);
        var attacker = Hand(probe, 1);
        foreach (var id in new[] { hand[0], hand[1], attacker[1] })
            stock[id - 1] = new("standard:duel", Suit.Club, 1);
        stock[attacker[0] - 1] = new("standard:slash", Suit.Spade, 9);
        var (game, registry) = Opening(stock);
        Pass(game, 0);
        AtPlay(game, 1);
        Play(game, 1, attacker[0], 0);
        Pay(game);
        Require(Next(game).Kind == DecisionKind.RespondDodge, "The first Slash can be dodged.");
        Answer(game, c => c.Cards.Count == 1);
        AtPlay(game, 1);
        Require(Hand(game, 0).Contains(hand[1]), "A second damage card is still available to pay.");
        Play(game, 1, attacker[1], 0);
        if (Next(game).Kind == DecisionKind.RespondSlash) Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, 1);
        Require(game.CreateSnapshot(0).Players[1].Hp == 2, "Only one retaliation per turn.");
        Cold(game, registry);
    }

    internal static void RaisedLimit()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock);
        var material = Hand(probe, 0)[0];
        var attacker = Hand(probe, 1);
        stock[material - 1] = new("standard:duel", Suit.Spade, 1);
        stock[attacker[0] - 1] = new("standard:iron_chain", Suit.Club, 12);
        stock[attacker[1] - 1] = new("standard:slash", Suit.Spade, 7);
        var (game, registry) = Opening(stock);
        Accept(game, Share(game, 1, 3));
        AtPlay(game, 0);
        var limit = game.CreateSnapshot(0).Players[0].HandLimit;
        Pass(game, 0);
        AtPlay(game, 1);
        Play(game, 1, attacker[0], 0);
        AtPlay(game, 1);
        Require(Hand(game, 0).Contains(material), "A non-damage trick used on Cao Jie does not open Shouxi.");
        Play(game, 1, attacker[1], 0);
        Pay(game);
        Require(Next(game).Kind == DecisionKind.RespondDodge, "The ordinary Slash resumes.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.Count == 1);
        AtPlay(game, 1);
        Require(Hand(game, 0).Length == limit && limit == game.CreateSnapshot(0).Players[0].Hp + 2,
            "The off-turn refill uses Huimin's real hand bonus even when the limit is hidden in the snapshot.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void Rescue()
    {
        var (game, registry) = Attack(rescue: true);
        var peach = Hand(game, 1).Last();
        Pay(game);
        Require(Next(game) is { Kind: DecisionKind.RescueDying, PlayerSeat: 1 },
            "The source enters dying before the original Slash asks for Dodge.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([peach]));
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 0 }, "Saving the attacker resumes the Slash.");
        Answer(game, c => c.Cards.Count == 1);
        AtPlay(game, 1);
        var owner = game.CreateSnapshot(0).Players[0];
        Require(owner.HandCount == (owner.HandLimit ?? owner.Hp) && game.CreateSnapshot(0).Players[1].Hp == 1,
            "Rescue neither repeats the counterattack nor loses the miss reward.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }
}
