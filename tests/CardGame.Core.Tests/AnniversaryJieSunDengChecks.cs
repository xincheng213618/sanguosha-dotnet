using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class AnniversaryJieSunDengChecks
{
    private const string Hero = "card:anniversary-jie-sun-deng", Kuangbi = "card:anniversary-jie-kuangbi";
    private const string Mode = "identity:classic-anniversary-kuangbi", Insert = "fixture:kuangbi-extra-play";
    private const int Owner = 0, Provider = 1;

    internal static void ResolvesSuitDrawsAndClearsPileEachPlayCold()
    {
        // Real equipment uses have no draw of their own. Change only the faces in the fixed deal.
        var stock = Stock();
        var (probe, _) = Start(Hero, stock);
        var owner = Hand(probe, Owner);
        var offered = Hand(probe, Provider).Take(3).ToArray();
        stock[offered[0] - 1] = new("standard:crossbow", Suit.Spade, 7);
        stock[offered[2] - 1] = new("standard:crossbow", Suit.Diamond, 7);
        stock[owner[1] - 1] = new("standard:crossbow", Suit.Heart, 7);
        var (game, registry) = Start(Hero, stock);
        var turn = game.State.TurnNumber;
        ChooseProvider(game);
        Pick(game, offered[0]);
        Reach(game, Selecting);
        Require(Hand(game, Provider).Length == 4 && !P(game)!.ValidCardIds.Contains(offered[0]),
            "Drafting a card removes it from the choices without moving it yet.");
        game = Cold(game, registry);
        Pick(game, offered[1]);
        Pick(game, offered[2]);
        Settle(game);
        Require(Hand(game, Provider).Length == 1 && !game.GetLegalActions(Owner).Any(a => a.ProgramSkillId == Kuangbi),
            "Three deposits close the private choice even with a fourth card available. Kuangbi is not an active action.");
        CheckPile(game, offered);

        Equip(game, owner[0], Owner, Provider);
        CheckPile(game, [offered[0], offered[2]]);
        Require(Discarded(game, offered[1]), "The only club leaves the pile on the club use, regardless of its position.");
        game = Cold(game, registry);
        Equip(game, owner[1], Owner);
        var remaining = offered.Single(id => !Discarded(game, id));
        CheckPile(game, [remaining]);
        Require(remaining != offered[1], "An unmatched heart removes exactly one of the two remaining cards.");
        game = Cold(game, registry);

        var before = game.CardMovements.Count;
        EndPlay(game, Owner);
        Reach(game, Offered);
        Require(game.State.TurnNumber == turn && offered.All(id => Discarded(game, id)) &&
            !game.CardMovements.Skip(before).Any(move => move.From == CardLocation.DrawPile),
            "The old pile expires without draws before the next Play phase of the very same turn.");
        CheckPile(game, []);
        Skip(game);
        Settle(game);
        Equip(game, owner[2]);
        ReplayAll(game, registry);
    }

    internal static void ChoosesOnlyMatchingCardsBeforeEquipmentPlacementCold()
    {
        var stock = Stock();
        var (probe, _) = Start(Hero, stock);
        var offered = Hand(probe, Provider).Take(3).ToArray();
        stock[offered[1] - 1] = new("standard:crossbow", Suit.Diamond, 9);
        var (game, registry) = Start(Hero, stock);
        ChooseProvider(game);
        foreach (var id in offered) Pick(game, id);
        Settle(game);
        var card = Hand(game, Owner)[0];
        var start = game.CardMovements.Count;
        Accept(game, new PlayCardCommand(Owner, card, [], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == Kuangbi);
        Require(P(game) is { PlayerSeat: Owner, IsPrivate: true } pending && pending.Choices.Count == 2 &&
            pending.Choices.Select(choice => choice.Cards.Single()).Order().SequenceEqual([offered[0], offered[2]]) &&
            !game.CreateSnapshot(Owner).Players[Owner].Equipment.Any(item => item.Id == card),
            "The owner chooses exactly one of the two matching cards before the equipment enters its slot.");
        CheckPile(game, offered);
        game = Cold(game, registry);
        Answer(game, choice => choice.Cards.SequenceEqual([offered[2]]));
        Settle(game);
        CheckPile(game, [offered[0], offered[1]]);
        var moves = game.CardMovements.Skip(start).ToArray();
        var paid = moves.Single(move => move.CardId == offered[2] && move.To == CardLocation.DiscardPile);
        var installed = moves.Single(move => move.CardId == card && move.To == CardLocation.Equipment(Owner));
        var draws = moves.Where(move => move.From == CardLocation.DrawPile).ToArray();
        Require(draws.Select(move => move.To.OwnerSeat).SequenceEqual(new int?[] { Owner, Provider }) &&
            draws.All(move => move.Sequence > paid.Sequence && move.Sequence < installed.Sequence),
            "Both draws follow payment and precede the one equipment placement.");
        ReplayAll(game, registry);
    }

    internal static void GroupUseAndNativeCounterspellEachSpendOnceCold()
    {
        var stock = Stock();
        var (probe, _) = Start(Hero, stock);
        var owner = Hand(probe, Owner);
        var offered = Hand(probe, Provider).Take(3).ToArray();
        stock[owner[0] - 1] = new("standard:arrow_barrage", Suit.Heart, 1);
        stock[owner[1] - 1] = new("standard:nullification", Suit.Spade, 12);
        stock[offered[0] - 1] = new("standard:crossbow", Suit.Heart, 7);
        stock[offered[1] - 1] = new("standard:crossbow", Suit.Spade, 7);
        var (game, registry) = Start(Hero, stock);
        ChooseProvider(game);
        foreach (var id in offered) Pick(game, id);
        Settle(game);
        var start = game.CardMovements.Count;
        var arrow = game.GetLegalActions(Owner).Single(action => action.CardId == owner[0]);
        Accept(game, new PlayCardCommand(Owner, owner[0], arrow.TargetSeats, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt.PlayerSeat == Owner && prompt.Kind == DecisionKind.Nullification);
        CheckPile(game, [offered[1], offered[2]]);
        game = Cold(game, registry);
        Answer(game, choice => choice.Cards.SequenceEqual([owner[1]]));
        for (var i = 0; i < 4; i++)
        {
            Reach(game, _ => true);
            if (P(game)!.Kind == DecisionKind.PlayCard) break;
            Require(P(game)!.Kind == DecisionKind.RespondDodge, "Only uncancelled targets may still answer the group use.");
            Answer(game, choice => choice.Cards.Count == 0);
        }
        Settle(game);
        CheckPile(game, [offered[2]]);
        var drawn = game.CardMovements.Skip(start).Where(move => move.From == CardLocation.DrawPile)
            .Select(move => move.To.OwnerSeat);
        Require(drawn.SequenceEqual(new int?[] { Owner, Provider, Owner, Provider }) &&
            Discarded(game, offered[0]) && Discarded(game, offered[1]),
            "The three-target attack and its user's targetless counterspell each spend and reward once.");
        ReplayAll(game, registry);
    }

    internal static void MovementWindowsBelongToUseAndPhaseEndCold()
    {
        var stock = Stock();
        var (probe, _) = Start(Hero, stock);
        var offered = Hand(probe, Provider).Take(2).ToArray();
        stock[offered[1] - 1] = new("standard:crossbow", Suit.Diamond, 6);
        var (game, registry) = Start(Hero, stock, observeDiscard: true);
        ChooseProvider(game);
        foreach (var id in offered) Pick(game, id);
        Finish(game);
        Settle(game);
        var card = Hand(game, Owner)[0];
        var before = game.CardMovements.Count;
        Accept(game, new PlayCardCommand(Owner, card, [], game.Revision, P(game)!.PromptId));
        Reach(game, Watch);
        Require(Discarded(game, offered[0]) && !game.CardMovements.Skip(before).Any(move => move.From == CardLocation.DrawPile),
            "The removal observer must return before either suit reward.");
        var lost = Cold(game, registry);
        Activate(lost);
        Settle(lost);
        Require(lost.Events.Select(entry => entry.Payload).OfType<ProgramOwnerSkillsReplacedEvent>()
            .Any(loss => loss.OwnerSeat == Owner && loss.LostSkillIds.Contains(Kuangbi)), "The paid movement child removes Kuangbi.");
        Require(lost.CardMovements.Skip(before).Count(move => move.From == CardLocation.DrawPile) == 2,
            "Losing the skill in the removal window cannot undo either draw already earned by this payment.");
        Equip(lost, Hand(lost, Owner)[0]);
        ReplayAll(lost, registry);

        game = Cold(game, registry);
        Skip(game);
        Settle(game);
        Require(game.CardMovements.Skip(before).Count(move => move.From == CardLocation.DrawPile) == 2,
            "Returning from the paid removal grants both draws exactly once.");
        EndPlay(game, Owner);
        Reach(game, Watch);
        CheckPile(game, []);
        var original = game.Events.Select(entry => entry.Payload).OfType<DeferredPublicPileDepositedEvent>().Single().Deposit.PlayPhase;
        Require(Discarded(game, offered[1]) &&
            game.ResolutionStack.OfType<ActualPhaseEndFrame>().SingleOrDefault() is { } ending && ending.Phase == original &&
            game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Any(window =>
                window.ResumeActualPhaseEndFrameId == ending.Id && ending.InheritedMovementBatchIds.Contains(window.Batch.Id)),
            "The original phase boundary owns the pending removal and cannot return before its movement observer.");
        game = Cold(game, registry);
        Activate(game);
        Reach(game, Offered);
        Require(game.CardMovements.Skip(before).Count(move => move.From == CardLocation.DrawPile) == 3,
            "Only the cleanup observer draws on phase end.");
        ReplayAll(game, registry);

        static bool Watch(PendingDecision prompt) => prompt.SkillPrompt?.SkillId == Insert &&
            prompt.Choices.Any(choice => Action(choice) == "activate");
    }

    internal static void AllowsSkippingAndDecliningWithoutChangingClassicKuangbi()
    {
        var (game, registry) = Start(Hero, Stock());
        Skip(game);
        Settle(game);
        Equip(game, Hand(game, Owner)[0]);
        EndPlay(game, Owner);
        Reach(game, Offered);
        ChooseProvider(game);
        game = Cold(game, registry);
        Finish(game);
        Settle(game);
        CheckPile(game, []);
        Require(Hand(game, Provider).Length == 4 && !game.CardMovements.Any(move => move.From == CardLocation.Hand(Provider)),
            "The provider can decline the optional deposit without paying anything.");
        Equip(game, Hand(game, Owner)[0]);
        ReplayAll(game, registry);

        (game, registry) = Start("classic:sun-deng", Stock());
        var card = Hand(game, Provider)[0];
        Accept(game, new UseProgramSkillCommand(Owner, "classic:kuangbi", "deferred-provider-pile", [], [Provider],
            game.Revision, P(game)!.PromptId));
        Pick(game, card);
        Finish(game);
        Settle(game);
        Equip(game, Hand(game, Owner)[0]);
        CheckPile(game, [card]);
        for (var seat = 0; seat < 4; seat++)
        {
            EndPlay(game, seat);
            Reach(game, prompt => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == (seat + 1) % 4);
            if (seat == 0)
                CheckPile(game, [card]);
        }
        CheckPile(game, []);
        Require(Hand(game, Owner).Contains(card) && Hand(game, Provider).Length == 4 && !Discarded(game, card),
            "Classic Kuangbi still transfers the deposit to Sun Deng and rewards the provider next turn.");
        ReplayAll(game, registry);
    }

    private static int[] Hand(GameEngine game, int seat) =>
        game.CreateSnapshot(seat).Players[seat].Hand.Select(card => card.Id).Order().ToArray();
    private static string? Action(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action");
    private static bool Offered(PendingDecision prompt) => prompt.PlayerSeat == Owner && prompt.SkillPrompt?.SkillId == Kuangbi &&
        prompt.Choices.Any(choice => Action(choice) == "activate") && prompt.Choices.Any(choice => Action(choice) == "skip");
    private static bool Selecting(PendingDecision prompt) => prompt is { PlayerSeat: Provider, IsPrivate: true } &&
        prompt.Choices.Any(choice => Action(choice) == "select-owned-cards");

    private static void ChooseProvider(GameEngine game)
    {
        Activate(game);
        Reach(game, prompt => prompt.Choices.Any(choice => Action(choice) == "select-target"));
        Require(P(game)!.Choices.Where(choice => Action(choice) == "select-target").SelectMany(choice => choice.Targets)
            .Order().SequenceEqual([1, 2, 3]), "Only other players with cards can be chosen.");
        Answer(game, choice => Action(choice) == "select-target" && choice.Targets.SequenceEqual([Provider]));
        Reach(game, Selecting);
        Require(P(game)!.ValidCardIds.Order().SequenceEqual(Hand(game, Provider)) &&
            Enumerable.Range(0, 4).All(seat => (game.CreateSnapshot(seat).PendingDecision != null) == (seat == Provider)),
            "Only the provider sees the choice of their own hand cards.");
    }

    private static void Pick(GameEngine game, int card)
    {
        Reach(game, Selecting);
        Answer(game, choice => Action(choice) == "select-owned-cards" && choice.Cards.SequenceEqual([card]));
    }

    private static void Finish(GameEngine game)
    {
        Reach(game, Selecting);
        Answer(game, choice => Action(choice) == "finish-owned-cards");
    }

    private static void Equip(GameEngine game, int card, params int[] draws)
    {
        var start = game.CardMovements.Count;
        var action = game.GetLegalActions(Owner).Single(a => a.CardId == card && a.Kind == LegalActionKind.Equip);
        Accept(game, new PlayCardCommand(Owner, card, action.TargetSeats, game.Revision, P(game)!.PromptId));
        Settle(game);
        Require(game.CreateSnapshot(Owner).Players[Owner].Equipment.Any(item => item.Id == card) &&
            game.CardMovements.Skip(start).Where(move => move.From == CardLocation.DrawPile && move.To.Zone == CardZoneKind.Hand)
                .Select(move => move.To.OwnerSeat).Order().SequenceEqual(draws.Select(seat => (int?)seat).Order()),
            $"Equipment use should draw exactly once for each expected seat [{string.Join(",", draws)}].");
    }

    private static void EndPlay(GameEngine game, int seat) =>
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));

    private static void CheckPile(GameEngine game, int[] cards) =>
        Require(Enumerable.Range(0, 4).All(seat => (game.CreateSnapshot(seat).Players[Owner].PublicDeferredPileCards ?? [])
            .Select(card => card.Id).Order().SequenceEqual(cards.Order())), "All four players see the exact public Kuangbi pile.");

    private static bool Discarded(GameEngine game, int card) =>
        game.CardMovements.Count(move => move.CardId == card && move.From == new CardLocation(CardZoneKind.PublicDeferredPile, Owner)
            && move.To == CardLocation.DiscardPile) == 1;

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, restored);
        return restored;
    }

    private static void ReplayAll(GameEngine game, ContentRegistry registry) =>
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

    private static void AssertSame(GameEngine game, GameEngine copy) => Require(game.CardMovements.SequenceEqual(copy.CardMovements) &&
        Enumerable.Range(0, 4).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(copy.CreateSnapshot(seat))),
        "Cold recovery and replay reproduce the random removal, private prompts and all four views.");

    private static ContentDeckPhysicalCard[] Stock() =>
        Enumerable.Repeat(new ContentDeckPhysicalCard("standard:crossbow", Suit.Club, 7), 36).ToArray();

    private static (GameEngine, ContentRegistry) Start(string hero, ContentDeckPhysicalCard[] stock, bool observeDiscard = false)
    {
        string[] generals = [hero, "fixture:kuangbi-provider", "fixture:kuangbi-next", "fixture:kuangbi-last"];
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(generals, stock, observeDiscard));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        for (var seat = 0; seat < 4; seat++)
        {
            Reach(game, prompt => prompt.Kind == DecisionKind.SelectGeneral && prompt.PlayerSeat == seat);
            Accept(game, new SelectGeneralCommand(seat, generals[seat], game.Revision, P(game)!.PromptId));
        }
        if (hero == Hero)
            Reach(game, Offered);
        else
            Settle(game);
        return (game, registry);
    }

    private sealed class Fixture(string[] generals, ContentDeckPhysicalCard[] stock, bool observeDiscard) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-kuangbi", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            if (generals[Owner] == Hero)
            {
                var observer = observeDiscard ? """
                    ,{"id":"observe-removal","window":"discardPileReceived","discardOwnerScope":"own","subject":"owner",
                      "movementReasons":["skill-program.deferred-pile.use-suit"],
                      "movementOccurrence":"perBatch","optional":true,
                      "effects":[{"op":"loseHp","target":"owner","amount":5}]},
                    {"id":"lose-skill","window":"dyingEntering","subject":"owner","usageScope":"game","usageLimit":1,"optional":false,
                      "effects":[{"op":"recoverTo","target":"owner","numberExpression":"integerConstant","minimumValue":4,"clampToMaxHp":true},
                        {"op":"loseOwnerSkillsAndGrant","target":"owner","skillIds":["card:anniversary-jie-kuangbi"],"sourceBind":"standard:none"}]},
                    {"id":"observe-cleanup","window":"discardPileReceived","discardOwnerScope":"own","subject":"owner",
                      "movementReasons":["skill-program.deferred-pile.play-end"],
                      "movementOccurrence":"perBatch","optional":true,
                      "effects":[{"op":"draw","target":"owner","amount":1}]}
                    """ : "";
                var rules = $$$"""
                    {"schemaVersion":__RULES_SCHEMA__,"skills":[{"id":"fixture:kuangbi-extra-play","revision":1,
                      "triggers":[{"id":"extra-play","window":"turnStartBeforeNormalFlow","subject":"owner","optional":false,
                        "usageScope":"game","usageLimit":1,"effects":[{"op":"insertPhase","target":"owner",
                        "phase":"play","phaseContinuation":"beforeNormalPreparation"}]}{{{observer}}}]}]}
                    """;
                const string presentation = """
                    {"schemaVersion":3,"skills":{"fixture:kuangbi-extra-play":{"name":"插入出牌","description":"在准备阶段前插入出牌阶段。"}}}
                    """;
                var catalog = SkillProgramCatalog.Load(SkillProgramTestJson.CurrentSchema(rules), presentation);
                builder.AddSkill(new(Insert, "插入出牌", "在准备阶段前插入出牌阶段。") { Program = catalog.Programs[Insert] });
                CharacterFixtureContent.Register(new ExtraPlay(builder), Hero);
            }
            else
                CharacterFixtureContent.Register(builder, generals[Owner]);
            foreach (var peer in generals.Skip(1))
                builder.AddGeneral(new(peer, peer, "", "standard:none", "qun", 4));
            const string deck = "fixture:anniversary-kuangbi-deck";
            builder.AddDeck(new(deck, "匡弼实牌", 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "匡弼阶段与花色", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }

    private sealed class ExtraPlay(IContentRegistryBuilder builder) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) =>
            builder.AddGeneral(general.Id == Hero ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Insert] } : general);
        public void AddSkill(ContentSkillDefinition skill) => builder.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => builder.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => builder.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => builder.AddMode(mode);
    }
}
