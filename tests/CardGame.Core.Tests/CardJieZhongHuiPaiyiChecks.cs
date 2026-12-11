using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardJieZhongHuiPaiyiChecks
{
    private const string Skill = CardJiePaiyiPhaseLimit.SkillId;
    private const string Activation = CardJiePaiyiPhaseLimit.ActivationId;
    private const string SeedSkill = "fixture:jie-paiyi-seed";
    private const string DamageChild = "fixture:jie-paiyi-hand-loss";
    private const string Mode = "identity:classic-card-jie-paiyi";
    private const string Deck = "fixture:jie-paiyi-deck";
    private const int Owner = 0, Rival = 1, Peer = 2;
    private static readonly string[] Generals = ["fixture:jie-paiyi-holder", "fixture:jie-paiyi-rival",
        "fixture:jie-paiyi-peer", "fixture:jie-paiyi-bystander"];

    public static void RandomPaymentAndFrozenFollowUpReplayCold()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 31, PlayerCount = 4, HumanSeat = Owner,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } setup)
        {
            Accept(game, new SelectGeneralCommand(setup.PlayerSeat, Generals[setup.PlayerSeat], game.Revision, setup.PromptId));
            Reach(game, _ => true);
        }
        Settle(game);
        Require(!Offered(game), "Paiyi is absent with no authority cards to remove.");
        var seedIds = game.CreateSnapshot(Owner).Players[Owner].Hand.Take(5).Select(card => card.Id).ToArray();
        Accept(game, new UseProgramSkillCommand(Owner, SeedSkill, "seed-authority", seedIds, [], game.Revision, P(game)!.PromptId));
        Settle(game);
        Require(Offered(game) && Authority(game).ToHashSet().SetEquals(seedIds),
            "The original five hand entities now comprise the public authority pile.");

        // The self damage option produces a same-size comparison and cannot earn a second use.
        var unqualified = Cold(game, registry);
        StartPaiyi(unqualified);
        ChooseTarget(unqualified, Owner);
        ChooseBranch(unqualified, "damage");
        Settle(unqualified);
        Require(Authority(unqualified).Length == 2 && !Offered(unqualified) &&
            !Facts<CardsDrawnEvent>(unqualified).Any(), "An unqualified first activation retains the one-use cap while paid authority remains.");

        StartPaiyi(game);
        var paid = Paid(game);
        Require(paid.Length == 3 && paid.Distinct().Count() == 3 && paid.All(seedIds.Contains) && Authority(game).Length == 2,
            "The sampled cost discards ceil(5/2) distinct original entities before the target prompt.");
        game = Cold(game, registry);
        Require(Paid(game).SequenceEqual(paid), "A cold target prompt keeps the same random payment.");

        ChooseTarget(game, Rival);
        ChooseBranch(game, "draw");
        Settle(game);
        Require(Facts<CardsDrawnEvent>(game).Single() is { PlayerSeat: Rival, Count: 2 } &&
            Facts<DamageAppliedEvent>(game).Single() is { SourceSeat: Owner, TargetSeat: Rival, Amount: 1 } &&
            game.CreateSnapshot(Rival).Players[Rival].Hand.Count == 0 && Offered(game),
            "The first draw qualifies the complementary damage. Its hand-discard child cannot undo the frozen second-use entitlement.");

        StartPaiyi(game);
        ChooseTarget(game, Peer);
        ChooseBranch(game, "damage");
        Settle(game);
        Require(Facts<CardsDrawnEvent>(game).Select(item => item.PlayerSeat).SequenceEqual([Rival, Peer]) &&
            Facts<DamageAppliedEvent>(game).Select(item => item.TargetSeat).SequenceEqual([Rival, Peer]) &&
            Authority(game).Length == 1 && !Offered(game), "A damage-first second use returns to the complementary draw and exhausts the phase cap.");
        Cold(game, registry);
    }

    private static bool Offered(GameEngine game) => game.GetLegalActions(Owner).Any(action => action.ProgramSkillId == Skill);
    private static int[] Authority(GameEngine game) => game.CreateCardZoneDiagnostics()
        .Where(card => card.Location == CardLocation.Authority(Owner)).Select(card => card.CardId).ToArray();
    private static int[] Paid(GameEngine game) => game.CardMovements.Where(movement =>
        movement.From == CardLocation.Authority(Owner) && movement.To == CardLocation.DiscardPile)
        .Select(movement => movement.CardId).ToArray();

    private static void StartPaiyi(GameEngine game)
    {
        Accept(game, new UseProgramSkillCommand(Owner, Skill, Activation, [], [], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "select-target"));
    }

    private static void ChooseTarget(GameEngine game, int seat) => Answer(game,
        choice => choice.Parameters.GetValueOrDefault("program-action") == "select-target" && choice.Targets.SequenceEqual([seat]));

    private static void ChooseBranch(GameEngine game, string branch)
    {
        Reach(game, prompt => prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option-id") == branch));
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == branch);
    }

    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var replay = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(game.CardMovements.SequenceEqual(replay.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(replay.CreateSnapshot(seat))),
            "Cold replay preserves settled payments, pending checks and every seat view.");
        return replay;
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-card-jie-paiyi", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var shipped = CharacterFixtureContent.EmbeddedProgramBundle("card-zhong-hui-jie-paiyi");
            builder.AddSkill(new(Skill, "排异", "随机移去权并执行选定效果")
                { Program = shipped.Programs[Skill], ProgramPresentation = shipped.Presentations[Skill] });
            var helper = SkillProgramCatalog.Load($$"""
                {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[
                  {"id":"{{SeedSkill}}","revision":1,"activations":[{"id":"seed-authority","minCards":5,"maxCards":5,
                    "sourceZones":["hand"],"minTargets":0,"maxTargets":0,"targetKind":"anyLiving","usesPerTurn":1,
                    "effects":[{"op":"captureSelectedCards","target":"owner","resultBind":"seed"},
                      {"op":"moveBoundCards","target":"owner","sourceBind":"seed","destination":"ownerPersistentZone","destinationZone":"authority","awaitMovementTriggers":true}]}]},
                  {"id":"{{DamageChild}}","revision":1,"triggers":[{"id":"discard-after-harm","window":"afterDamageApplied",
                    "subject":"owner","damageOccurrence":"perDamage","optional":false,
                    "effects":[{"op":"discardOwnedZoneCards","target":"owner","zones":["hand"]}]}]}]}
                """, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new[] { SeedSkill, DamageChild }.ToDictionary(id => id, id => new { name = id, description = "排异测试辅助规则" }) }));
            foreach (var (id, program) in helper.Programs)
                builder.AddSkill(new(id, id, "排异测试辅助规则") { Program = program, ProgramPresentation = helper.Presentations[id] });
            builder.AddGeneral(new(Generals[Owner], "排异持有者", "", Skill, "wei", 4, [SeedSkill]));
            builder.AddGeneral(new(Generals[Rival], "弃牌目标", "", DamageChild, "shu", 4));
            foreach (var id in Generals.Skip(2))
                builder.AddGeneral(new(id, id, "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "排异测试牌堆", 6, 0, []) { PhysicalCards = Enumerable.Range(0, 36)
                .Select(index => new ContentDeckPhysicalCard("standard:peach", Suit.Diamond, index % 13 + 1)).ToArray() });
            builder.AddMode(new(Mode, "排异回放场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
