using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MouZhangRangChecks
{
    internal static void LucunPlay()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: 3);
        stock[Hand(probe, 2)[0] - 1] = new("standard:slash", Suit.Spade, 7);
        var (game, registry) = Opening(stock, hand: 3);
        var own = Hand(game, 0);
        var revision = game.Revision;
        var prompt = P(game)!.PromptId;
        Require(!game.Submit(new UseProgramSkillCommand(0, Lucun, "use", [own[0]], [], revision, prompt)).Accepted &&
            !game.Submit(new UseProgramSkillCommand(0, Lucun, "use", [], [1], revision, prompt)).Accepted &&
            game.Revision == revision && P(game)!.PromptId == prompt,
            "Lucun refuses supplied materials or preselected targets without consuming a declaration.");

        var menu = OpenLucun(game);
        Require(menu.Choices.All(c => c.Cards.Count == 0 && c.Targets.Count > 0 &&
                !LucunName(c, CardKind.Dodge) && !LucunName(c, CardKind.Nullification) && !LucunName(c, CardKind.Peach)) &&
            menu.Choices.Where(c => LucunName(c, CardKind.FireSlash)).Select(c => c.Targets.Single()).Order().SequenceEqual([1, 3]) &&
            menu.Choices.Where(c => LucunName(c, CardKind.Duel)).Select(c => c.Targets.Single()).Order().SequenceEqual([1, 2, 3]) &&
            menu.Choices.Single(c => LucunName(c, CardKind.DrawTwo)).Targets.SequenceEqual([0]),
            "Only legal targeted uses are offered. Slash respects range, Duel reaches any other seat and Draw Two targets self.");
        game = Cold(game, registry);
        Answer(game, c => LucunName(c, CardKind.FireSlash) && c.Targets.SequenceEqual([1]));
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 1 } && Hand(game, 0).SequenceEqual(own),
            "The virtual Fire Slash asks for a real Dodge without taking a card from its issuer.");
        var slash = game.ResolutionStack.OfType<CardUseFrame>().Single(f => f.CardKind == CardKind.FireSlash);
        Require(slash is { CardId: 0, SourceSeat: 0, Action.PhysicalCards.Count: 0 } && slash.TargetSeats.SequenceEqual([1]),
            "The selected Fire Slash owns a native action with no materials.");
        game = Cold(game, registry);
        var dodge = Hand(game, 1)[0];
        Answer(game, c => c.Cards.SequenceEqual([dodge]));
        Choose(game, "lucun-offer");
        AtPlay(game, 0);
        Require(View(game, 1).Hp == 4 && Facts<CardUseFinishedEvent>(game).Count(e => e.ResolutionId == slash.Id) == 1 &&
            game.CardMovements.Count(m => m.CardId == dodge && m.Reason == CardMoveReasons.Respond) == 1,
            "The response prevents damage and the original Slash returns exactly once.");

        var tricks = OpenLucun(game);
        Require(tricks.Choices.All(c => !LucunName(c, CardKind.Alcohol) && !LucunName(c, CardKind.Slash)),
            "After a basic declaration the remaining slot is for ordinary tricks.");
        Answer(game, c => LucunName(c, CardKind.Duel) && c.Targets.SequenceEqual([2]));
        Require(Next(game) is { Kind: DecisionKind.RespondSlash, PlayerSeat: 2 },
            "A virtual Duel retains the native Slash response.");
        var duel = game.ResolutionStack.OfType<CardUseFrame>().Single(f => f.CardKind == CardKind.Duel);
        Require(duel is { CardId: 0, SourceSeat: 0, Action.PhysicalCards.Count: 0 } && duel.TargetSeats.SequenceEqual([2]),
            "Duel has its own material-free declaration.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.Count == 0);
        Choose(game, "lucun-offer");
        AtPlay(game, 0);
        Require(View(game, 2).Hp == 3 && Hand(game, 0).SequenceEqual(own) &&
            Facts<CardUseFinishedEvent>(game).Count(e => e.ResolutionId == duel.Id) == 1 &&
            !game.GetLegalActions(0).Any(a => a.ProgramSkillId == Lucun) && !game.CardMovements.Any(m => m.CardId == 0),
            "Duel deals one damage, both round allowances are spent and neither virtual use moved a phantom card.");
        ReplayAll(game, registry);
    }

    internal static void LucunOrdered()
    {
        var (game, registry) = Opening(Stock(), hand: 3);
        OpenLucun(game);
        Answer(game, c => LucunName(c, CardKind.WumiaoFlood) && c.Targets.SequenceEqual([2, 1]));
        Require(Next(game).PlayerSeat == 2 && View(game, 2).Hp == 3 && View(game, 1).Hp == 4,
            "The first named target takes damage and discards before the second target resolves.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.Count == 1);
        Require(Next(game) is { PlayerSeat: 1, SkillPrompt.SkillId: Lucun } && View(game, 1).Hp == 3 &&
            Hand(game, 2).Length == 2 && Hand(game, 1).Length == 4, "Lucun compares hands after both effects.");
        Choose(game, "lucun-offer");
        AtPlay(game, 0);
        Require(Hand(game, 1).Length == 3 && Facts<CardUseFinishedEvent>(game).Count(c =>
            c.CardId == 0 && c.CardKind == CardKind.WumiaoFlood) == 1, "The ordered trick only collects once.");
        ReplayAll(game, registry);
    }

    internal static void LucunReveal()
    {
        var (game, registry) = Opening(Stock(), hand: 3);
        UseLucun(game, CardKind.UnexpectedAssault, 1);
        Require(Next(game) is { Kind: DecisionKind.SelectTargetCard, PlayerSeat: 0, IsPrivate: true, ValidCardIds.Count: 0 },
            "A declared Unexpected Assault only reveals a slot chosen in the private native window.");
        game = Cold(game, registry);
        Answer(game, c => c.Parameters.GetValueOrDefault("slot-index") == "0");
        Choose(game, "lucun-offer");
        AtPlay(game, 0);
        Require(View(game, 1).Hp == 4 && Hand(game, 1).Length == 2 &&
            Facts<UnexpectedAssaultRevealedEvent>(game).Single().Receipt is { EffectiveUseSuit: Suit.None, CanCauseDamage: false },
            "Colorless Unexpected Assault collects once after the reveal without causing damage.");
        ReplayAll(game, registry);
    }

    internal static void LucunAmbush()
    {
        var (game, registry) = Opening(Stock(), hand: 3);
        UseLucun(game, CardKind.QizhengXiangsheng, 1);
        Answer(game, c => c.Parameters.GetValueOrDefault("value") == "ambush");
        Require(Next(game) is { IsPrivate: true, PlayerSeat: 1, IncomingCard: CardKind.QizhengXiangsheng } &&
            game.CreateSnapshot(0).PendingDecision is null, "Only the target can answer the secret designation.");
        game = Cold(game, registry);
        Answer(game, c => c.Parameters.GetValueOrDefault("branch") == "pass");
        Require(Next(game).PlayerSeat == 1 && View(game, 1).Hp == 3,
            "The virtual ambush deals its damage before the target pays.");
        Choose(game, "lucun-offer");
        AtPlay(game, 0);
        Require(Facts<CardUseFinishedEvent>(game).Count(c => c.CardId == 0 && c.CardKind == CardKind.QizhengXiangsheng) == 1 &&
            Hand(game, 1).Length == 2, "One virtual ambush finishes before its single collection.");
        ReplayAll(game, registry);
    }

    internal static void LucunRounds()
    {
        var (game, registry) = Opening(Stock(), hand: 3);
        UseLucun(game, CardKind.DrawTwo, 0);
        Choose(game, "lucun-offer");
        var basics = OpenLucun(game);
        Require(!basics.Choices.Any(c => LucunName(c, CardKind.Duel)),
            "Using Draw Two blocks a second trick even when the second name is new.");
        Answer(game, c => LucunName(c, CardKind.Slash) && c.Targets.SequenceEqual([1]));
        Require(Next(game).Kind == DecisionKind.RespondDodge, "The next name uses the independent basic allowance.");
        Answer(game, c => c.Cards.Count == 0);
        Choose(game, "lucun-offer");
        AtPlay(game, 0);
        Require(!game.GetLegalActions(0).Any(a => a.ProgramSkillId == Lucun),
            "Using the trick first and the basic second exhausts both allowances.");
        for (var seat = 0; seat < 4; seat++)
        {
            AtPlay(game, seat);
            EndToNext(game, seat);
        }
        if (Next(game).SkillPrompt?.SkillId == Tuisheng) Skip(game);
        AtPlay(game, 0);
        game = Cold(game, registry);
        var menu = OpenLucun(game);
        Require(Facts<RoundStartedEvent>(game).Select(r => r.RoundNumber).SequenceEqual([1, 2]) &&
            menu.Choices.Any(c => LucunName(c, CardKind.Alcohol)) && menu.Choices.Any(c => LucunName(c, CardKind.Duel)) &&
            !menu.Choices.Any(c => LucunName(c, CardKind.DrawTwo) || LucunName(c, CardKind.Slash) ||
                LucunName(c, CardKind.FireSlash) || LucunName(c, CardKind.ThunderSlash) || LucunName(c, CardKind.ColdSlash)),
            "A new round restores both categories while Draw Two and every form of Slash remain spent for this game.");
        Answer(game, c => LucunName(c, CardKind.Alcohol));
        Choose(game, "lucun-offer");
        AtPlay(game, 0);
        Require(Facts<CardUseFinishedEvent>(game).Count(f => f is { CardId: 0, CardKind: CardKind.Alcohol }) == 1,
            "A previously unused basic name resolves normally in round two.");
        ReplayAll(game, registry);
    }
}
