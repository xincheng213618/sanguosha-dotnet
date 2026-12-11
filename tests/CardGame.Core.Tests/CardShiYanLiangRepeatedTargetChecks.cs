using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardShiYanLiangRepeatedTargetChecks
{
    private const string General = "card:shi-yan-liang";
    private const string Skill = "card:shi-jizhan";
    private const string Binding = "repeated-target-draw";
    private const string Insert = "fixture:card-shi-yan-liang-insert";
    private const string Mode = "identity:classic-card-shi-yan-liang";
    private const string Deck = "fixture:card-shi-yan-liang-deck";
    private const int Owner = 0, FirstPeer = 1, SecondPeer = 2;
    private static readonly string[] Generals = [General, "fixture:shi-yan-liang-first-peer", "fixture:shi-yan-liang-second-peer",
        "fixture:shi-yan-liang-third-peer"];

    public static void ConsecutiveUsesDrawOnceAndDoNotCrossActualPlayPhases()
    {
        var standard = StandardContentRegistry.CreateWithClassicGenerals();
        Require(standard.Generals[General] is { BaseHp: 3, FactionId: "qun" } general && general.SkillIds.Contains(Skill) &&
            standard.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(General),
            "The classic draft includes the Card Yan Liang edition and its real Jizhan program.");
        var draft = GameEngine.CreateStandard(new GameOptions { Seed = 31, PlayerCount = 8, HumanSeat = Owner,
            HumanRole = Role.Lord, ModeId = "identity:classic-8", UseInteractiveSetup = true,
            AdvanceAfterHumanCommands = false }, standard);
        Accept(draft, new StartGameCommand());
        Reach(draft, prompt => prompt is { Kind: DecisionKind.SelectGeneral, PlayerSeat: Owner });
        Accept(draft, new RequestGeneralRosterCommand(Owner, true, draft.Revision, P(draft)!.PromptId));
        Require(P(draft)!.ValidContentIds.Contains(General), "The public full roster offers the distinct Yan Liang selection.");
        Accept(draft, new SelectGeneralCommand(Owner, General, draft.Revision, P(draft)!.PromptId));
        Require(Facts<GeneralSelectedEvent>(draft).Any(item => item is { ActorSeat: Owner, GeneralId: General }),
            "The public selection command records the exact Card general.");

        var stock = Enumerable.Range(0, 40).Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, index % 13 + 1)).ToArray();
        var (probe, _) = Start(stock);
        var uses = probe.CreateSnapshot(Owner).Players[Owner].Hand.Select(card => card.Id).Take(5).ToArray();
        Require(uses.Length == 5, "The deterministic fixture has all five original use entities.");
        foreach (var id in uses)
            stock[id - 1] = new("standard:duel", Suit.Spade, 1);

        var (game, registry) = Start(stock);
        PlayDuel(game, uses[0], FirstPeer);
        Reach(game, IsOwnerPlay);
        Require(!Facts<CardsDrawnEvent>(game).Any(), "One use in the inserted Play phase has no matching predecessor.");
        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, P(game)!.PromptId));
        Reach(game, IsOwnerPlay);

        PlayDuel(game, uses[1], FirstPeer);
        Reach(game, IsOwnerPlay);
        var firstTwo = Facts<ActualCardActionRecordedEvent>(game).Where(fact => fact.Action.ActorSeat == Owner &&
            fact.Action.PhysicalCards.Any(card => uses.Take(2).Contains(card.CardId))).ToArray();
        Require(firstTwo.Length == 2 && firstTwo.All(fact => fact.ActualTurn == 1) &&
            firstTwo.Select(fact => fact.PlayPhaseInstanceId).Distinct().Count() == 2 && !Facts<CardsDrawnEvent>(game).Any(),
            "Two adjacent uses against the same target do not pair across two actual Play phases of the same turn.");

        PlayDuel(game, uses[2], SecondPeer);
        Reach(game, IsOwnerPlay);
        PlayDuel(game, uses[3], SecondPeer);
        Reach(game, IsJizhanOffer);
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single(item => item.CardId == uses[3]);
        Require(use.Action is { } action && Facts<ActualCardUseTargetsCompletedEvent>(game).Any(fact =>
            fact.Action.ActionId == action.ActionId && fact.PrimaryTargets.SequenceEqual([SecondPeer])) && !Facts<CardsDrawnEvent>(game).Any(),
            "Jizhan offers after the second matched real use completes and before any optional reward.");
        var expectedDraw = game.CreateCardZoneDiagnostics().Where(card => card.Location == CardLocation.DrawPile)
            .OrderByDescending(card => card.ZoneIndex).First().CardId;
        var before = game.CardMovements.Count;
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, restored);
        game = restored;
        Activate(game);
        Reach(game, IsOwnerPlay);
        var rewards = game.CardMovements.Skip(before).Where(move => move.From == CardLocation.DrawPile).ToArray();
        Require(rewards.Length == 1 && rewards[0].CardId == expectedDraw && rewards[0].To == CardLocation.Hand(Owner) &&
            Facts<CardsDrawnEvent>(game).SequenceEqual([new(Owner, 1)]) &&
            Facts<ProgramBindingResolvedEvent>(game).Count(fact => fact.SkillId == Skill && fact.BindingId == Binding && fact.Completed) == 1,
            "The accepted pair draws the exact next card just once and returns the original Duel to Play.");

        PlayDuel(game, uses[4], SecondPeer);
        Reach(game, IsJizhanOffer);
        Skip(game);
        Reach(game, IsOwnerPlay);
        Require(Facts<CardsDrawnEvent>(game).SequenceEqual([new(Owner, 1)]) &&
            Facts<CardUseFinishedEvent>(game).Count(fact => uses.Contains(fact.CardId)) == uses.Length,
            "A later overlapping pair can offer again, and declining gives no extra reward or duplicated use.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static bool IsOwnerPlay(PendingDecision prompt) => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner };
    private static bool IsJizhanOffer(PendingDecision prompt) => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Skill } &&
        prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private static void PlayDuel(GameEngine game, int card, int target)
    {
        var action = game.GetLegalActions(Owner).Single(item => item.Kind == LegalActionKind.Duel && item.CardId == card &&
            item.ConversionSource is null && item.TargetSeats.SequenceEqual([target]));
        Accept(game, new PlayCardCommand(Owner, card, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
    }

    private static void AssertSame(GameEngine game, GameEngine replay) => Require(game.CardMovements.SequenceEqual(replay.CardMovements) &&
        Enumerable.Range(0, game.PlayerCount).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(replay.CreateSnapshot(seat))),
        "Cold replay preserves the selection and completion, exact movements, and every seat's view.");

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = Owner,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        for (var seat = 0; seat < Generals.Length; seat++)
        {
            var actor = seat;
            Reach(game, prompt => prompt is { Kind: DecisionKind.SelectGeneral } && prompt.PlayerSeat == actor);
            Accept(game, new SelectGeneralCommand(seat, Generals[seat], game.Revision, P(game)!.PromptId));
        }
        Reach(game, IsOwnerPlay);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-card-shi-yan-liang", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            const string rules = """
                {"schemaVersion":__RULES_SCHEMA__,"skills":[{"id":"fixture:card-shi-yan-liang-insert","revision":1,
                  "triggers":[{"id":"extra-play","window":"turnStartBeforeNormalFlow","subject":"owner","optional":false,
                    "usageScope":"game","usageLimit":1,"effects":[{"op":"insertPhase","target":"owner",
                    "phase":"play","phaseContinuation":"beforeNormalPreparation"}]}]}]}
                """;
            const string presentation = """
                {"schemaVersion":3,"skills":{"fixture:card-shi-yan-liang-insert":{"name":"测试插入出牌","description":"插入同一实际回合内的出牌阶段。"}}}
                """;
            var catalog = SkillProgramCatalog.Load(SkillProgramTestJson.CurrentSchema(rules), presentation);
            builder.AddSkill(new(Insert, "测试插入出牌", "插入同一实际回合内的出牌阶段。") { Program = catalog.Programs[Insert] });
            CharacterFixtureContent.Register(new AdditionalPhaseBuilder(builder), General);
            foreach (var id in Generals.Skip(1))
                builder.AddGeneral(new(id, id, "", "standard:none", "qun", 6));
            builder.AddDeck(new(Deck, "势颜良连续目标测试牌堆", 5, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "势颜良连续目标回归", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class AdditionalPhaseBuilder(IContentRegistryBuilder builder) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => builder.AddGeneral(general.Id == General
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Insert] }
            : general);
        public void AddSkill(ContentSkillDefinition skill) => builder.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => builder.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => builder.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => builder.AddMode(mode);
    }
}
