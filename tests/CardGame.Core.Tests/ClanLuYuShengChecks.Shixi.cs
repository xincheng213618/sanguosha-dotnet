using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class ClanLuYuShengChecks
{
    private static PendingDecision OpenShixi(GameEngine game)
    {
        var action = game.GetLegalActions(0).Single(a => a.ProgramSkillId == Shixi);
        var revision = game.Revision;
        var prompt = P(game)!.PromptId;
        Require(!game.Submit(new UseProgramSkillCommand(0, Shixi, action.ProgramActivationId!,
            [Hand(game, 0)[0]], [], revision, prompt)).Accepted && game.Revision == revision,
            "An activation cannot submit a hand-picked subset of the suit.");
        Accept(game, new UseProgramSkillCommand(0, Shixi, action.ProgramActivationId!, [], [], revision, prompt));
        var offered = Next(game);
        Require(offered is { IsPrivate: true, PlayerSeat: 0, SkillPrompt.SkillId: Shixi } &&
            Enumerable.Range(1, 3).All(seat => game.CreateSnapshot(seat).PendingDecision is null),
            "The payment and available targets are visible only to the caster.");
        return offered;
    }

    internal static void ShixiDuel()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: 2);
        var own = Hand(probe, 0);
        stock[own[0] - 1] = new("standard:duel", Suit.Heart, 4);
        stock[Hand(probe, 1)[0] - 1] = new("standard:slash", Suit.Spade, 9);
        var (game, registry) = Opening(stock, hand: 2);
        Require(!game.GetLegalActions(0).Any(a => a.ProgramSkillId == Shixi),
            "A name must first be recorded by an actual suited trick.");
        Play(game, 0, own[0], 1);
        Require(Next(game) is { Kind: DecisionKind.RespondSlash, PlayerSeat: 1 }, "The original Duel asks for Slash.");
        Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, 0);
        game = Cold(game, registry);
        var menu = OpenShixi(game);
        Require(menu.Choices.All(c => c.Cards.SequenceEqual([own[1]]) &&
            c.Parameters["suit"] == "Heart" && c.Parameters["kind"] == "Duel") &&
            menu.Choices.Select(c => c.Targets.Single()).Order().SequenceEqual([1, 2, 3]),
            "The recorded red Duel presents exactly the legal targets and all hearts.");
        game = Cold(game, registry);
        Choose(game, "shixi-use", c => c.Targets.SequenceEqual([1]));
        Require(Next(game) is { Kind: DecisionKind.RespondSlash, PlayerSeat: 1 } && Hand(game, 0).Length == 0,
            "Shixi pays before declaring a fresh, answerable Duel.");
        var copy = game.ResolutionStack.OfType<CardUseFrame>().Single(f => f.CardKind == CardKind.Duel);
        Require(copy.CardId == 0 && copy.PhysicalCardIds is { Count: 0 } &&
            copy.HistoricalTrickResponseReturn is { Source.SkillId: Shixi, Source.OwnerSeat: 0 } receipt &&
            copy.Action is { ActorSeat: 0, PhysicalCards.Count: 0 } action && action.ActionId == receipt.ActionId &&
            game.CardMovements.Count(m => m.CardId == own[1] && m.From == CardLocation.Hand(0) &&
                m.To == CardLocation.DiscardPile) == 1, "The deposited card is not a second use material.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, 0);
        Require(View(game, 1).Hp == 2 && Facts<CardUseFinishedEvent>(game).Count(f => f.ResolutionId == copy.Id) == 1 &&
            !game.GetLegalActions(0).Any(a => a.ProgramSkillId == Shixi),
            "The second Duel hits once and cannot be repeated with an empty payment.");
        ReplayAll(game, registry);
    }

    internal static void ShixiTargets()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock);
        var hand = Hand(probe, 0);
        stock[hand[0] - 1] = new("standard:offensive_horse", Suit.Heart, 5);
        stock[hand[1] - 1] = new("standard:snatch", Suit.Heart, 3);
        var (game, registry) = Opening(stock);
        Play(game, 0, hand[0]);
        AtPlay(game, 0);
        Require(game.GetLegalActions(0).Any(a => a.CardId == hand[1] && a.TargetSeats.SequenceEqual([2])),
            "The equipped mount initially puts the opposite seat in range.");
        Play(game, 0, hand[1], 1);
        if (Next(game).Kind == DecisionKind.SelectTargetCard) Answer(game, _ => true);
        AtPlay(game, 0);
        Require(OpenShixi(game).Choices.Select(c => c.Targets.Single()).Order().SequenceEqual([1, 3]),
            "The mount to be deposited cannot supply range to the recorded Snatch.");
        game = Cold(game, registry);
        Choose(game, "shixi-use", c => c.Targets.SequenceEqual([3]));
        Require(Next(game).SkillPrompt?.SkillId == Zelie, "Paying the mount opens the real field-loss window.");
        Skip(game);
        if (Next(game).Kind == DecisionKind.SelectTargetCard) Answer(game, _ => true);
        AtPlay(game, 0);
        Require(Hand(game, 0).Length == 1 && Hand(game, 3).Length == 3 && View(game, 0).Equipment.Count == 0,
            "The new Snatch gains one actual hand card after its original cost.");
        ReplayAll(game, registry);

        stock = Stock();
        stock[hand[0] - 1] = new("standard:fire_attack", Suit.Heart, 2);
        (game, registry) = Opening(stock);
        Play(game, 0, hand[0], 1);
        Answer(game, c => c.Parameters.GetValueOrDefault("response") == "fire-attack-reveal");
        Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, 0);
        Require(OpenShixi(game).Choices.Select(c => c.Targets.Single()).Order().SequenceEqual([1, 2, 3]),
            "The caster will have no cards left to reveal after paying every heart.");
        Choose(game, "shixi-use", c => c.Targets.SequenceEqual([2]));
        Require(Next(game) is { Kind: DecisionKind.FireAttackReveal, PlayerSeat: 2 },
            "A target with a hand can still be chosen.");
        Answer(game, c => c.Parameters.GetValueOrDefault("response") == "fire-attack-reveal");
        if (Next(game).Kind == DecisionKind.FireAttackDiscard) Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, 0);
        Require(Hand(game, 0).Length == 0 && View(game, 2).Hp == 4,
            "A paid Fire Attack without another matching card causes no damage.");
        ReplayAll(game, registry);
    }

    internal static void ShixiDistinct()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock);
        var own = Hand(probe, 0);
        stock[own[0] - 1] = new("standard:draw_two", Suit.Heart, 7);
        stock[own[1] - 1] = new("standard:duel", Suit.Spade, 1);
        stock[own[2] - 1] = stock[own[3] - 1] = new("standard:dodge", Suit.Spade, 2);
        stock[Hand(probe, 1)[0] - 1] = new("standard:slash", Suit.Club, 5);
        var (game, registry) = Opening(stock);
        var hearts = Pile(game).Take(2).ToArray();
        Play(game, 0, own[0]);
        AtPlay(game, 0);
        Play(game, 0, own[1], 1);
        Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, 0);
        game = Cold(game, registry);
        var options = OpenShixi(game).Choices;
        Require(options.Count == 4 && options.Single(c => c.Parameters["kind"] == "DrawTwo")
                .Cards.Order().SequenceEqual(hearts.Order()) &&
            options.Where(c => c.Parameters["kind"] == "Duel").All(c => c.Cards.Order().SequenceEqual(own.Skip(2).Order())),
            "Two records in the same trick category keep independent costs, including newly drawn cards.");
        Choose(game, "shixi-use", c => c.Parameters["kind"] == "Duel" && c.Targets.SequenceEqual([1]));
        Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, 0);
        Require(Hand(game, 0).Order().SequenceEqual(hearts.Order()) &&
            OpenShixi(game).Choices is [var only] && only.Parameters["kind"] == "DrawTwo",
            "Paying spades leaves the heart record available without a second spade use.");
        Choose(game, "shixi-use");
        AtPlay(game, 0);
        ReplayAll(game, registry);
    }

    internal static void ShixiSuits()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock);
        var own = Hand(probe, 0);
        stock[own[0] - 1] = new("standard:crossbow", Suit.Heart, 1);
        stock[own[1] - 1] = new("standard:draw_two", Suit.Heart, 5);
        stock[own[2] - 1] = new("standard:duel", Suit.Heart, 3);
        var (game, registry) = Opening(stock);
        Play(game, 0, own[0]);
        AtPlay(game, 0);
        Play(game, 0, own[1]);
        AtPlay(game, 0);
        Play(game, 0, own[2], 1);
        if (Next(game).Kind == DecisionKind.RespondSlash) Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, 0);
        var payment = Hand(game, 0).Append(own[0]).Order().ToArray();
        var pile = Pile(game);
        var menu = OpenShixi(game);
        Require(menu.Choices is [var choice] && choice.Parameters["kind"] == "DrawTwo" &&
            choice.Cards.Order().SequenceEqual(payment) && payment.Length == 4,
            "The first name wins per suit. Payment includes the matching equipped Crossbow.");
        Choose(game, "shixi-use");
        Require(Next(game) is { SkillPrompt.SkillId: Zelie, PlayerSeat: 0 } &&
            game.ResolutionStack.OfType<ProgramSkillFrame>().Any(f => f.SkillId == Shixi) &&
            !Facts<CardUseDeclaredEvent>(game).Any(e => e.CardId == 0),
            "Losing the last field card interrupts Shixi before the paid use is declared.");
        game = Cold(game, registry);
        Skip(game);
        AtPlay(game, 0);
        Require(View(game, 0).Equipment.Count == 0 && Hand(game, 0).Order().SequenceEqual(pile.Take(2).Order()) &&
            payment.All(id => game.CardMovements.Any(m => m.CardId == id && m.To == CardLocation.DiscardPile)) &&
            Facts<CardUseFinishedEvent>(game).Count(f => f is { CardId: 0, CardKind: CardKind.DrawTwo }) == 1,
            "The native zero-card Draw Two follows the complete equipment and hand deposit.");
        Require(OpenShixi(game).Choices.Single().Cards.Order().SequenceEqual(pile.Take(2).Order()),
            "The record persists. A later use must pay all of the newly gained matching cards.");
        Choose(game, "shixi-use");
        AtPlay(game, 0);
        Require(Hand(game, 0).Order().SequenceEqual(pile.Skip(2).Take(2).Order()), "A second use consumes a fresh payment.");
        ReplayAll(game, registry);
    }
}
