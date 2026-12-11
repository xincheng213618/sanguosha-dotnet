using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardJieZhongHuiAwakeningChecks
{
    private const string General = "card:jie-zhong-hui";
    private const string Awakening = "card:jie-zili";
    private const string Exile = "card:jie-paiyi";
    private const string Seeder = "fixture:jie-zhong-hui-seeder";
    private const string CompletePile = "complete-pile";
    private const string Mode = "identity:classic-card-jie-zhong-hui";
    private const string Deck = "fixture:jie-zhong-hui-deck";
    private const int Owner = 0;
    private const int NextPlayer = 1;
    private static readonly string[] Generals = [General, "fixture:jie-zhong-hui-peer-a",
        "fixture:jie-zhong-hui-peer-b", "fixture:jie-zhong-hui-peer-c"];

    public static void ThreeAuthorityAwakensOnceAtActualPreparationCold()
    {
        var standard = StandardContentRegistry.CreateWithClassicGenerals();
        var card = standard.Generals[General];
        Require(card is { Name: "界钟会", BaseHp: 3, FactionId: "wei" } && card.SkillIds.Contains(Awakening) &&
            !card.SkillIds.Contains(Exile) && standard.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(General),
            "The shipped general enters the classic eight-player pool with Zili and must acquire Paiyi through play.");

        var draft = GameEngine.CreateStandard(new GameOptions { Seed = 31, PlayerCount = 8, HumanSeat = Owner,
            HumanRole = Role.Lord, ModeId = "identity:classic-8", UseInteractiveSetup = true,
            AdvanceAfterHumanCommands = false }, standard);
        Accept(draft, new StartGameCommand());
        Accept(draft, new RequestGeneralRosterCommand(Owner, true, draft.Revision, P(draft)!.PromptId));
        Require(P(draft)!.ValidContentIds.Contains(General), "The public full roster offers the exact Card boundary edition.");
        Accept(draft, new SelectGeneralCommand(Owner, General, draft.Revision, P(draft)!.PromptId));
        Require(Facts<GeneralSelectedEvent>(draft).Any(item => item is { ActorSeat: Owner, GeneralId: General }),
            "The classic identity roster accepts the exact Card general ID.");

        Verify(wounded: false);
        Verify(wounded: true);
    }

    private static void Verify(bool wounded)
    {
        var (game, registry) = Start(wounded);
        var preparationOwner = wounded ? Owner : NextPlayer;
        if (!wounded)
        {
            Reach(game, prompt => IsPlay(prompt, Owner));
            Require(Authority(game).Length == 2 && !Facts<SkillAwakenedEvent>(game).Any(item => item.SkillId == Awakening),
                "A real own preparation at two authority passes without awakening.");
            Accept(game, new UseProgramSkillCommand(Owner, Seeder, CompletePile, [], [], game.Revision, P(game)!.PromptId));
            Reach(game, prompt => IsPlay(prompt, Owner));
            EndPlay(game, Owner);
        }

        Reach(game, IsAwakeningChoice);
        var parent = game.ResolutionStack.OfType<ProgramLifecycleTriggerWindowFrame>().Single();
        var binding = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Awakening);
        var authority = Authority(game);
        Require(parent is { Window: SkillProgramTriggerWindow.TurnStartBeforeNormalFlow } && parent.OwnerSeat == preparationOwner &&
            binding is { OwnerSeat: Owner, TriggerId: "authority-awakening" } && binding.WindowContext?.ParentFrameId == parent.Id &&
            Facts<TurnStartedEvent>(game).Last().ActorSeat == preparationOwner && authority.Length == 3 &&
            game.CreateSnapshot(NextPlayer).Players[Owner].AuthorityCards!.Select(card => card.Id).ToHashSet().SetEquals(authority),
            "The real preparation offers the skill owner a choice with three public authority entities on the original turn frame.");
        var options = P(game)!.Choices.Select(Option).Order().ToArray();
        Require(options.SequenceEqual(wounded ? ["draw", "recover"] : ["draw"]),
            "Only a wounded skill owner can choose recovery; drawing remains available in both windows.");

        var before = game.CreateSnapshot(Owner).Players[Owner];
        var expectedDraw = game.CreateCardZoneDiagnostics().Where(item => item.Location == CardLocation.DrawPile)
            .OrderByDescending(item => item.ZoneIndex).Take(2).Select(item => item.CardId).ToArray();
        var pastMovements = game.CardMovements.Count;
        game = Cold(game, registry);
        Answer(game, choice => Option(choice) == (wounded ? "recover" : "draw"));
        Reach(game, prompt => IsPlay(prompt, preparationOwner));

        var after = game.CreateSnapshot(Owner).Players[Owner];
        var gained = game.CardMovements.Skip(pastMovements).Where(move => move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(Owner))
            .Select(move => move.CardId);
        Require(after.MaxHp == before.MaxHp && after.Hp == before.Hp + (wounded ? 1 : 0) &&
            after.HandCount == before.HandCount + (wounded ? 0 : 2) && gained.SequenceEqual(wounded ? [] : expectedDraw) &&
            Authority(game).SequenceEqual(authority),
            "The chosen benefit recovers one or draws the exact next two entities, preserving maximum HP and all three authority cards.");
        Require(after.Skills!.Any(skill => skill.ContentId == Exile) &&
            Facts<SkillAwakenedEvent>(game).Single(item => item.SkillId == Awakening) is { PlayerSeat: Owner } awakened &&
            awakened.MaximumHp == before.MaxHp && awakened.AcquiredSkillIds.SequenceEqual([Exile]),
            "The actual awakening grants the exact Paiyi skill once at the unchanged maximum HP.");

        EndPlay(game, preparationOwner);
        Reach(game, prompt => IsPlay(prompt, preparationOwner + 1));
        Require(Authority(game).SequenceEqual(authority) && Facts<SkillAwakenedEvent>(game).Count(item => item.SkillId == Awakening) == 1 &&
            Facts<ProgramOptionChosenEvent>(game).Count(item => item.SkillId == Awakening) == 1,
            "The next real preparation still qualifies on authority count, but the same game-limited awakening cannot repeat.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static int[] Authority(GameEngine game) => game.CreateCardZoneDiagnostics().Where(item => item.Location == CardLocation.Authority(Owner))
        .OrderBy(item => item.ZoneIndex).Select(item => item.CardId).ToArray();
    private static string? Option(PromptChoice choice) => choice.Parameters.GetValueOrDefault("option-id");
    private static bool IsAwakeningChoice(PendingDecision prompt) => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Awakening } &&
        prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("result-bind") == "awakening-benefit");
    private static bool IsPlay(PendingDecision prompt, int seat) => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat;
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();
    private static void EndPlay(GameEngine game, int seat) => Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var copy = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, copy);
        return copy;
    }

    private static void AssertSame(GameEngine game, GameEngine copy) => Require(game.CardMovements.SequenceEqual(copy.CardMovements) &&
        Enumerable.Range(0, game.PlayerCount).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(copy.CreateSnapshot(seat))),
        "Cold replay preserves the same private pending options, original movements and every viewer snapshot.");

    private static (GameEngine Game, ContentRegistry Registry) Start(bool wounded)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(wounded));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = Owner,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        for (var seat = 0; seat < Generals.Length; seat++)
        {
            var actorSeat = seat;
            Reach(game, prompt => prompt is { Kind: DecisionKind.SelectGeneral } && prompt.PlayerSeat == actorSeat);
            Accept(game, new SelectGeneralCommand(seat, Generals[seat], game.Revision, P(game)!.PromptId));
        }
        return (game, registry);
    }

    private sealed class Fixture(bool wounded) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-card-jie-zhong-hui", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(new SeededOwnerBuilder(builder, wounded), General);
            var rules = SkillProgramTestJson.CurrentSchema($$"""
                {"schemaVersion":__RULES_SCHEMA__,"skills":[{"id":"{{Seeder}}","revision":1,
                "triggers":[{"id":"opening-authority","window":"gameStarting","subject":"owner","optional":false,
                    "effects":{{Deposit(wounded ? 3 : 2)}}}],
                "activations":[{"id":"{{CompletePile}}","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,
                    "targetKind":"anyLiving","usesPerTurn":null,"usesPerPhase":1,"effects":{{Deposit(1)}}}]}]}
                """);
            const string presentation = """
                {"schemaVersion":3,"skills":{"fixture:jie-zhong-hui-seeder":{"name":"测试置权","description":"公开存入固定的权。"}}}
                """;
            var program = SkillProgramCatalog.Load(rules, presentation).Programs[Seeder];
            builder.AddSkill(new(Seeder, "测试置权", "公开存入固定的权。") { Program = program, ActionForms = SkillActionForm.Active });
            foreach (var id in Generals.Skip(1))
                builder.AddGeneral(new(id, id, "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "界钟会觉醒测试牌堆", 3, 0, [])
            {
                PhysicalCards = Enumerable.Range(0, 32).Select(index =>
                    new ContentDeckPhysicalCard("standard:peach", Suit.Diamond, index % 13 + 1)).ToArray()
            });
            builder.AddMode(new(Mode, "界钟会觉醒回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }

        private static string Deposit(int amount) => $$"""
            [{"op":"draw","target":"owner","amount":{{amount}},"resultBind":"fixture-drawn","awaitMovementTriggers":true},
             {"op":"moveBoundCards","target":"owner","sourceBind":"fixture-drawn","destination":"ownerPersistentZone",
              "destinationZone":"authority","awaitMovementTriggers":true}]
            """;
    }

    private sealed class SeededOwnerBuilder(IContentRegistryBuilder builder, bool wounded) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => builder.AddGeneral(general.Id == General
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Seeder], InitialHp = wounded ? 2 : null }
            : general);
        public void AddSkill(ContentSkillDefinition skill) => builder.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => builder.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => builder.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => builder.AddMode(mode);
    }
}
