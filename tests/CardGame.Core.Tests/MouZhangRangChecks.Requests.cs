using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MouZhangRangChecks
{
    internal static void LucunBorrowed()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: 3);
        var crossbow = Hand(probe, 0)[0];
        var borrowed = Hand(probe, 1)[0];
        var again = Hand(probe, 1)[1];
        stock[crossbow - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[borrowed - 1] = stock[again - 1] = new("fixture:borrowed-sword", Suit.Club, 12);
        var (game, registry) = Opening(stock, hand: 3);
        Play(game, 0, crossbow);
        AtPlay(game, 0);
        EndToNext(game, 0);
        AtPlay(game, 1);
        var action = game.GetLegalActions(1).Single(a => a.CardId == borrowed && a.TargetSeats.SequenceEqual([0, 3]));
        Accept(game, new PlayCardCommand(1, borrowed, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
        Require(Next(game) is { Kind: DecisionKind.RespondSlash, PlayerSeat: 0, TargetSeat: 3 },
            "Borrowed Sword asks Zhang Rang to attack the designated victim even when he holds only Dodges.");
        var outer = game.ResolutionStack.OfType<CardUseFrame>().Single(f => f.CardId == borrowed);
        var child = AnswerSlashRequest(ref game, registry, "response", 0, 3, CardKind.ThunderSlash);
        Require(child.Action!.ParentActionId == outer.Action!.ActionId,
            "The virtual Thunder Slash belongs to the original Borrowed Sword.");
        CollectAfterRequest(ref game, registry, child, 1, dodge: false);
        Require(Facts<BorrowedSwordResolvedEvent>(game).Single(e => e.ResolutionId == outer.Id) is
                { SourceSeat: 1, WeaponOwnerSeat: 0, SlashTargetSeat: 3, UsedSlash: true, SlashCardId: 0,
                    EffectiveSlashKind: CardKind.ThunderSlash, TransferredWeaponCardId: null } &&
            View(game, 0).Equipment.Single().Id == crossbow && Hand(game, 0).Length == 2 &&
            Facts<CardUseFinishedEvent>(game).Count(f => f.ResolutionId == outer.Id) == 1,
            "Borrowed Sword finishes once without a transfer after the virtual attack and collection.");
        Accept(game, new PlayCardCommand(1, again, action.TargetSeats, game.Revision, P(game)!.PromptId));
        AtPlay(game, 1);
        Require(Facts<BorrowedSwordResolvedEvent>(game).Last() is { UsedSlash: false } second &&
            second.TransferredWeaponCardId == crossbow && Hand(game, 1).Contains(crossbow) &&
            Facts<CardUseDeclaredEvent>(game).Count(e => e.CardId == 0) == 1,
            "A second request in the same round cannot use Lucun again, so the equipment transfers.");
        ReplayAll(game, registry);
    }

    internal static void LucunQinglong()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: 3);
        var own = Hand(probe, 0);
        stock[own[0] - 1] = new("fixture:qinglong", Suit.Spade, 5);
        stock[own[1] - 1] = new("standard:slash", Suit.Club, 7);
        var (game, registry) = Opening(stock, hand: 3);
        Play(game, 0, own[0]);
        AtPlay(game, 0);
        Play(game, 0, own[1], 1);
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 1 }, "The first real Slash asks for Dodge.");
        Answer(game, c => c.Cards.Count == 1);
        Require(Next(game) is { Kind: DecisionKind.QinglongCrescentBlade, PlayerSeat: 0, TargetSeat: 1 },
            "Qinglong permits a Lucun follow-up without a second physical Slash.");
        var outer = game.ResolutionStack.OfType<CardUseFrame>().Single(f => f.CardId == own[1]);
        var child = AnswerSlashRequest(ref game, registry, "action", 0, 1, CardKind.FireSlash);
        Require(outer.Id != child.Id && !Facts<CardUseFinishedEvent>(game).Any(e => e.ResolutionId == outer.Id) &&
            Facts<QinglongCrescentBladeResolvedEvent>(game).Single(e => e.ResolutionId == outer.Id) is
                { SourceSeat: 0, TargetSeat: 1, Used: true, SlashCardIds.Count: 0, EffectiveSlashKind: CardKind.FireSlash },
            "The first Slash waits for a separate Fire Slash against the original target.");
        CollectAfterRequest(ref game, registry, child, 0, dodge: false);
        Require(Facts<CardUseFinishedEvent>(game).Count(e => e.ResolutionId == outer.Id) == 1 &&
            Hand(game, 0).SequenceEqual([own[2]]) && View(game, 0).Equipment.Single().Id == own[0] &&
            !OpenLucun(game).Choices.Any(c => LucunName(c, CardKind.Alcohol)),
            "The original Slash returns once and the follow-up consumes the basic allowance.");
        ReplayAll(game, registry);
    }

    internal static void LucunTiaoxin()
    {
        const string taunt = "boundary:tiaoxin-mobile";
        // Jiang Wei's awakening grants Guanxing, whose general also refers to classic Kongcheng.
        string[] seats = ["boundary:jiang-wei-mobile", Hero, "boundary:zhuge-liang", "classic:zhuge-liang"];
        var (game, registry) = Opening(Stock(), hand: 3, seats: seats);
        var own = Hand(game, 1);
        Accept(game, new UseProgramSkillCommand(0, taunt, "taunt", [], [1], game.Revision, P(game)!.PromptId));
        Require(Next(game) is { PlayerSeat: 1, IsPrivate: true } &&
            Frame(game).SlashRequest is { Identity.ActorSeat: 1, Identity.Spec.CandidateSeats: [0], Acceptance: null },
            "Jiang Wei's taunt opens a real request against the taunting character.");
        var original = Frame(game).Id;
        var child = AnswerSlashRequest(ref game, registry, "program-action", 1, 0, CardKind.Slash);
        Require(child.ProgramSlashRequestExecution is { Acceptance: { Identity.ActorSeat: 1, TargetSeat: 0 } } execution &&
            execution.ProgramFrameId == original && execution.UseFrameId == child.Id,
            "The Slash binds to the exact request and actor without paying a physical card.");
        CollectAfterRequest(ref game, registry, child, 0, dodge: true);
        Require(Hand(game, 1).SequenceEqual(own) && !game.GetLegalActions(0).Any(a => a.ProgramSkillId == taunt) &&
            Facts<ProgramOptionChosenEvent>(game).Count(e => e.FrameId == original && e.ChooserSeat == 1 &&
                e.ResultBind == "tiaoxin-answer" && e.OptionId == "used-slash") == 1,
            "A dodged Lucun Slash answers Tiaoxin and prevents its fallback discard.");
        ReplayAll(game, registry);
    }

    private static CardUseFrame AnswerSlashRequest(ref GameEngine game, ContentRegistry registry, string parameter,
        int actor, int target, CardKind kind)
    {
        var action = parameter == "program-action" ? "cardless-requested-slash" : "cardless-forced-slash";
        var choices = Next(game).Choices.Where(c => c.Parameters.GetValueOrDefault(parameter) == action).ToArray();
        Require(choices.Select(c => c.Parameters["output-kind"]).Order().SequenceEqual(["FireSlash", "Slash", "ThunderSlash"]) &&
            choices.All(c => c.Cards.Count == 0 && c.Targets.SequenceEqual([target])),
            "A fixed target can receive any of the three registered Slashes with no material.");
        game = Cold(game, registry);
        Answer(game, c => c.Parameters.GetValueOrDefault(parameter) == action && c.Parameters["output-kind"] == kind.ToString());
        Require(Next(game) is { Kind: DecisionKind.RespondDodge } response && response.PlayerSeat == target,
            "The designated victim gets a normal Dodge response before collection.");
        var child = game.ResolutionStack.OfType<CardUseFrame>().Single(u => u.CardId == 0 && u.CardKind == kind);
        Require(child.SourceSeat == actor && child.TargetSeats.SequenceEqual([target]) &&
            child.Action is { Type: CardActionType.Use, PhysicalCards.Count: 0 } use && use.ActorSeat == actor,
            "Lucun produces one native zero-material Slash by the requested actor.");
        return child;
    }

    private static void CollectAfterRequest(ref GameEngine game, ContentRegistry registry, CardUseFrame child, int resumeSeat, bool dodge)
    {
        var target = child.TargetSeats.Single();
        var hp = View(game, target).Hp;
        var hand = Hand(game, target);
        game = Cold(game, registry);
        Answer(game, c => dodge ? c.Cards.SequenceEqual([hand[0]]) : c.Cards.Count == 0);
        Require(Next(game) is { IsPrivate: true, SkillPrompt.SkillId: Lucun } prompt && prompt.PlayerSeat == target &&
            View(game, target).Hp == hp - (dodge ? 0 : 1),
            "The target receives the private Lucun payment only after the Slash's response and damage.");
        game = Cold(game, registry);
        Choose(game, "lucun-offer", c => c.Cards.SequenceEqual([hand[^1]]));
        AtPlay(game, resumeSeat);
        Require(Hand(game, target).SequenceEqual(hand.Skip(dodge ? 1 : 0).SkipLast(1)) &&
            Facts<CardUseFinishedEvent>(game).Count(e => e.ResolutionId == child.Id) == 1 &&
            !game.ResolutionStack.OfType<CardUseFrame>().Any() && !game.CardMovements.Any(m => m.CardId == 0),
            "The target pays once and the completed request leaves no pending card use or phantom material.");
    }
}
