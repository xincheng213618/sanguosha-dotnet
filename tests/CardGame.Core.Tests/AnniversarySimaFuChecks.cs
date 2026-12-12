using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class AnniversarySimaFuChecks
{
    private const string Hero = "anniversary:sima-fu", Original = "card:sima-fu";
    private const string Beiyu = "anniversary:beiyu", Duchi = "anniversary:duchi";
    private const string Mode = "identity:classic-anniversary-sima-fu";
    private static readonly string[] Seats = [Hero, "fixture:beiyu-next", "fixture:beiyu-peer", "fixture:beiyu-last"];

    internal static void BeiyuDuchi()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: 2);
        var initial = Hand(probe, 0);
        var source = Hand(probe, 1);
        var duel = Hand(probe, 2)[0];
        var top = Pile(probe).Take(View(probe).MaxHp - initial.Length).ToArray();
        stock[initial[1] - 1] = new("standard:dodge", Suit.Diamond, 5);
        foreach (var id in top.SkipLast(1))
            stock[id - 1] = new("standard:dodge", Suit.Diamond, 6);
        stock[source[0] - 1] = new("standard:arrow_barrage", Suit.Heart, 1);
        stock[source[1] - 1] = new("standard:slash", Suit.Spade, 7);
        stock[duel - 1] = new("standard:duel", Suit.Club, 1);
        var (game, registry) = Opening(stock, hand: 2);
        Require(registry.Generals[Hero] is { BaseHp: 3, Gender: GeneralGender.Male, FactionId: "wei" } hero &&
            hero.SkillIds.SequenceEqual([Beiyu, Duchi]) && registry.Generals[Original].CharacterId == hero.CharacterId &&
            registry.Generals[Original].SkillIds.SequenceEqual(["card:panxiang", "card:chenjie"]),
            "The anniversary skill pair coexists with the historical Panxiang and Chenjie version.");

        var pile = Pile(game);
        var revision = game.Revision;
        Require(!game.Submit(UseBeiyu(game, [initial[0]], [])).Accepted &&
            !game.Submit(UseBeiyu(game, [], [1])).Accepted && game.Revision == revision,
            "Beiyu cannot preselect the cards to put back or name another player.");
        Accept(game, UseBeiyu(game));
        var prompt = SuitOffer(game);
        Require(Hand(game, 0).SequenceEqual(initial.Concat(top)) && Hand(game, 0).Length == View(game).MaxHp,
            "The top draw reaches maximum HP before the private suit selection.");
        revision = game.Revision;
        Require(!game.Submit(new AnswerPromptCommand(1, prompt.PromptId, prompt.Choices[0].Id, revision)).Accepted &&
            !game.Submit(new AnswerPromptCommand(0, prompt.PromptId, new ChoiceId("beiyu.invalid"), revision)).Accepted &&
            game.Revision == revision, "A peer and an unissued choice cannot move the owner's cards.");
        game = Cold(game, registry);
        Answer(game, c => c.Parameters.GetValueOrDefault("suit") == Suit.Heart.ToString());
        var buried = new[] { initial[0], top[^1] };
        var order = Next(game);
        Require(order is { IsPrivate: true, PlayerSeat: 0, SkillPrompt.SkillId: Beiyu } &&
            order.Choices.Where(c => ProgramAction(c) == "beiyu-order").Select(c => c.Cards.Single()).Order()
                .SequenceEqual(buried.Order()) && order.Choices.Count(c => ProgramAction(c) == "beiyu-finish") == 1 &&
            Enumerable.Range(1, 3).All(seat => game.CreateSnapshot(seat).PendingDecision is null) &&
            Hand(game, 0).SequenceEqual(initial.Concat(top)) && Pile(game).SequenceEqual(pile.Skip(top.Length)),
            "The owner privately orders only the chosen suit before moving any of its cards.");
        var automatic = Cold(game, registry);
        Answer(automatic, c => ProgramAction(c) == "beiyu-finish");
        AtPlay(automatic, 0);
        Require(Pile(automatic).SequenceEqual(pile.Skip(top.Length).Concat(buried.Reverse())),
            "Finishing in hand order places the first Heart at the very bottom.");
        Replay(automatic, registry);
        game = Cold(game, registry);
        Answer(game, c => ProgramAction(c) == "beiyu-order" && c.Cards.SequenceEqual([buried[1]]));
        AtPlay(game, 0);
        Require(Hand(game, 0).SequenceEqual(initial.Concat(top).Except(buried)) &&
            Pile(game).SequenceEqual(pile.Skip(top.Length).Concat(buried)) &&
            game.CardMovements.Where(m => m.From == CardLocation.Hand(0) && m.To == CardLocation.DrawPile)
                .Select(m => m.CardId).Order().SequenceEqual(buried.Order()) &&
            !game.GetLegalActions(0).Any(a => a.ProgramSkillId == Beiyu) && !game.Submit(UseBeiyu(game)).Accepted,
            "The selected fresh Heart becomes the bottom card, followed by the only remaining Heart.");

        End(game, 0);
        Play(game, 1, source[0]);
        OfferDuchi(game);
        game = Cold(game, registry);
        DrawAndShow(game, buried[1]);
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 2 },
            "Other group targets still need a Dodge.");
        Answer(game, c => c.Cards.Count == 1 && !c.Cards.Contains(duel));
        Dodge(game, 3);
        AtPlay(game, 1);
        Require(Nullified(game, CardKind.ArrowBarrage, 1) && Hand(game, 2).SequenceEqual([duel]) &&
            Hand(game, 3).Length == 1 && View(game).Hp == View(game).MaxHp,
            "The two red suits are one color. Only Sima Fu skips the Arrow Barrage effect.");
        Play(game, 1, source[1], 0);
        Dodge(game, 0);
        AtPlay(game, 1);
        Require(Reveals(game).Count() == 1 && Pile(game)[^1] == buried[0],
            "A second card in the same turn cannot spend Duchi again.");
        End(game, 1);
        Play(game, 2, duel, 0);
        DrawAndShow(game, buried[0]);
        AtPlay(game, 2);
        Require(Nullified(game, CardKind.Duel, 2) && Reveals(game).Count() == 2 &&
            Pile(game).SequenceEqual(pile.Skip(top.Length)), "Duchi resets on the next actual turn and takes the other buried card.");
        Replay(game, registry);
    }

    internal static void DuchiTurns()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: 4);
        var own = Hand(probe, 0);
        var source = Hand(probe, 1);
        var bottom = Pile(probe)[^1];
        stock[bottom - 1] = new("standard:dodge", Suit.Spade, 9);
        stock[own[0] - 1] = new("standard:draw_two", Suit.Heart, 7);
        stock[own[1] - 1] = new("standard:dodge", Suit.Diamond, 4);
        stock[source[0] - 1] = new("standard:crossbow", Suit.Club, 1);
        foreach (var id in source.Skip(1))
            stock[id - 1] = new("standard:slash", Suit.Spade, 7);
        var (game, registry) = Opening(stock, hand: 4);
        Play(game, 0, own[0]);
        AtPlay(game, 0);
        Require(Hand(game, 0).Length == own.Length + 1 && Reveals(game).Count() == 0,
            "The owner's implicit self-use never offers Duchi.");

        Require(Hand(game, 0).Length > View(game).MaxHp, "This branch starts above maximum HP.");
        BuryWithoutDrawing(Cold(game, registry), registry, own[1]);

        var fullStock = Stock();
        var (fullProbe, _) = Opening(fullStock, hand: View(game).MaxHp);
        var diamond = Hand(fullProbe, 0)[0];
        fullStock[diamond - 1] = new("standard:dodge", Suit.Diamond, 4);
        var (full, fullRegistry) = Opening(fullStock, hand: View(game).MaxHp);
        Require(Hand(full, 0).Length == View(full).MaxHp, "This branch starts exactly at maximum HP.");
        BuryWithoutDrawing(full, fullRegistry, diamond);

        End(game, 0);
        Play(game, 1, source[0]);
        AtPlay(game, 1);
        Play(game, 1, source[1], 0);
        OfferDuchi(game);
        Skip(game);
        Dodge(game, 0);
        AtPlay(game, 1);
        Require(Pile(game)[^1] == bottom && !Reveals(game).Any(), "Skipping Duchi leaves the pile and the opportunity intact.");
        Play(game, 1, source[2], 0);
        OfferDuchi(game);
        game = Cold(game, registry);
        DrawAndShow(game, bottom);
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 0 } &&
            !Nullified(game, CardKind.Slash, 1), "The black bottom card breaks a red hand's color match.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([bottom]));
        AtPlay(game, 1);
        Play(game, 1, source[3], 0);
        Dodge(game, 0);
        AtPlay(game, 1);
        Require(Reveals(game).Count() == 1 && View(game).Hp == View(game).MaxHp,
            "A mixed-color reveal spends the turn's use even though it did not nullify the Slash.");
        Replay(game, registry);
    }

    internal static void WholeHand()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: 6);
        var source = Hand(probe, 1);
        stock[source[0] - 1] = new("standard:slash", Suit.Spade, 7);
        stock[source[1] - 1] = new("standard:draw_two", Suit.Heart, 7);
        var (game, registry) = Opening(stock, hand: 6);
        var hand = Hand(game, 0);
        var original = Pile(game);
        Accept(game, UseBeiyu(game));
        Require(Next(game).Choices is [var suit] && suit.Parameters["suit"] == "Heart",
            "Only the one suit actually held can be placed on the bottom.");
        Answer(game, c => ProgramAction(c) == "beiyu-suit");
        Answer(game, c => c.Cards.SequenceEqual([hand[4]]));
        var pending = Next(game);
        Require(pending.Choices.Count == 6 && pending.Choices.All(c => !c.Cards.Contains(hand[4])) &&
            Hand(game, 0).SequenceEqual(hand) && Pile(game).SequenceEqual(original),
            "An unfinished order excludes previously placed cards and keeps all six materials in hand.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([hand[2]]));
        Answer(game, c => ProgramAction(c) == "beiyu-finish");
        AtPlay(game, 0);
        var order = new[] { hand[4], hand[2], hand[0], hand[1], hand[3], hand[5] };
        var moves = game.CardMovements.Where(m => m.From == CardLocation.Hand(0) && m.To == CardLocation.DrawPile).ToArray();
        Require(Hand(game, 0).Length == 0 && Pile(game).SequenceEqual(original.Concat(order.Reverse())) &&
            moves.Select(m => m.CardId).SequenceEqual(order) && moves.Select(m => m.BatchId).Distinct().Count() == 1 &&
            !Reveals(game).Any(), "A whole hand of more than four cards returns in one private bottom-first batch.");

        End(game, 0);
        Play(game, 1, source[0], 0);
        DrawAndShow(game, hand[4]);
        AtPlay(game, 1);
        Require(Hand(game, 0).SequenceEqual([hand[4]]) && Nullified(game, CardKind.Slash, 1),
            "Drawing the first card into an empty hand yields a one-color reveal.");
        Play(game, 1, source[1]);
        AtPlay(game, 1);
        Require(Hand(game, 1).TakeLast(2).SequenceEqual(original.Take(2)) && Pile(game)[^1] == hand[2],
            "The next ordinary draw still comes from the top and leaves the second ordered bottom card in place.");
        Replay(game, registry);
    }

    internal static void Ai()
    {
        var stock = Enumerable.Range(0, 80).Select(i => new ContentDeckPhysicalCard("standard:slash",
            i % 2 == 0 ? Suit.Heart : Suit.Spade, i % 13 + 1)).ToArray();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, 1, 1));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = -1, HumanRole = null, ModeId = Mode,
            AiPolicyVersion = AiDecisionPolicy.CurrentVersion, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
        }, registry);
        var result = game.Submit(new StartGameCommand(game.Revision));
        Require(result.Accepted && result.Status == EngineStatus.Completed && game.State.Winner != Winner.None &&
            game.Events.Any(e => e.Payload is ProgramSkillResolvedEvent { SkillId: Beiyu, Completed: true }) &&
            Reveals(game).Any(), "All AI players complete a match including Beiyu and a Duchi hand reveal.");
        var replay = GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry);
        Require(game.State.Winner == replay.State.Winner, "The same command record produces the same winner.");
        Same(game, replay);
    }

    private static void BuryWithoutDrawing(GameEngine game, ContentRegistry registry, int diamond)
    {
        var before = Pile(game);
        var hand = Hand(game, 0);
        Accept(game, UseBeiyu(game));
        SuitOffer(game);
        Answer(game, c => c.Parameters.GetValueOrDefault("suit") == Suit.Diamond.ToString());
        AtPlay(game, 0);
        Require(Pile(game).SequenceEqual(before.Append(diamond)) && Hand(game, 0).SequenceEqual(hand.Except([diamond])),
            "At or above maximum HP, Beiyu buries a lone Diamond without another draw or ordering prompt.");
        Replay(game, registry);
    }

    private static string? ProgramAction(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action");

    private static UseProgramSkillCommand UseBeiyu(GameEngine game, int[]? cards = null, int[]? targets = null) =>
        new(0, Beiyu, "beiyu", cards ?? [], targets ?? [], game.Revision, P(game)!.PromptId);

    private static PendingDecision SuitOffer(GameEngine game)
    {
        var prompt = Next(game);
        var hand = Hand(game, 0);
        Require(prompt is { Kind: DecisionKind.ProgramTrigger, PlayerSeat: 0, IsPrivate: true, SkillPrompt.SkillId: Beiyu } &&
            prompt.Choices.All(c => c.Parameters.GetValueOrDefault("program-action") == "beiyu-suit") &&
            prompt.Choices.Select(c => c.Parameters["suit"]).Order().SequenceEqual(["Diamond", "Heart"]) &&
            Enumerable.Range(1, 3).Select(seat => game.CreateSnapshot(seat)).All(view =>
                view.PendingDecision is null && view.Players[0].Hand.Count == 0 &&
                !view.PublicRevealedCards.Any(c => hand.Contains(c.Id)) &&
                !(view.PrivateRevealedCards ?? []).Any(c => hand.Contains(c.Id))),
            "Only the owner sees the two suits actually in hand and no peer sees the cards or prompt.");
        return prompt;
    }

    private static void OfferDuchi(GameEngine game) =>
        Require(Next(game) is { SkillPrompt.SkillId: Duchi, PlayerSeat: 0 } prompt &&
            prompt.Choices.Any(c => c.Parameters.GetValueOrDefault("program-action") == "skip"),
            "Duchi is optional when another user targets Sima Fu.");

    private static IEnumerable<ProgramCardsRevealedEvent> Reveals(GameEngine game) =>
        game.Events.Select(e => e.Payload).OfType<ProgramCardsRevealedEvent>().Where(e => e.SkillId == Duchi);

    private static bool Nullified(GameEngine game, CardKind kind, int actor) => game.Events.Any(e =>
        e.Payload is ProgramCardEffectNullifiedEvent { SkillId: Duchi, OwnerSeat: 0 } fact &&
        fact.CardKind == kind && fact.SourceSeat == actor);

    private static void DrawAndShow(GameEngine game, int bottom)
    {
        OfferDuchi(game);
        var count = game.CardMovements.Count;
        var hand = Hand(game, 0);
        Activate(game);
        Next(game);
        Require(game.CardMovements.Skip(count).Where(m => m.From == CardLocation.DrawPile && m.To == CardLocation.Hand(0))
                .Select(m => m.CardId).SequenceEqual([bottom]) &&
            Reveals(game).Last() is { Bind: "shown-hand", OwnerSeat: 0 } shown &&
            shown.Cards.Select(c => c.Id).Order().SequenceEqual(hand.Append(bottom).Order()),
            "The public reveal contains exactly the entire hand after one actual bottom draw.");
    }

    private static void Dodge(GameEngine game, int seat)
    {
        Require(Next(game) is { Kind: DecisionKind.RespondDodge } prompt && prompt.PlayerSeat == seat,
            $"Seat {seat} receives the normal Dodge request.");
        Answer(game, c => c.Cards.Count == 1);
    }

    private static void End(GameEngine game, int seat)
    {
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
        AtPlay(game, seat + 1);
    }

    private static PlayerSnapshot View(GameEngine game) => game.CreateSnapshot(0).Players[0];
    private static void Replay(GameEngine game, ContentRegistry registry) =>
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    private static ContentDeckPhysicalCard[] Stock() =>
        Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 80).ToArray();

    private static (GameEngine Game, ContentRegistry Registry) Opening(ContentDeckPhysicalCard[] stock, int hand)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, hand, 0));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Seats[selection.PlayerSeat], game.Revision, selection.PromptId));
        AtPlay(game, 0);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, int hand, int draw) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-sima-fu", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero, Original);
            foreach (var peer in Seats.Skip(1))
                builder.AddGeneral(new(peer, peer, "", "standard:none", "qun", 4));
            const string deck = "fixture:anniversary-sima-fu-deck";
            builder.AddDeck(new(deck, "司马孚实牌", hand, draw, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "司马孚", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Seats));
        }
    }
}
