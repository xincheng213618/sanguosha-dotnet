using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using static BoundaryLiDianChecks;

internal static class SpringAutumnSiziPaidDurationChecks
{
    private const string Hero = "card:spring-autumn-shi-zhong-hui";
    private const string Sizi = "card:spring-autumn-shi-sizi";
    private const string Driver = "fixture:spring-autumn-sizi-duration";
    private const string Peer = "fixture:spring-autumn-sizi-peer", Deck = "fixture:spring-autumn-sizi-deck";
    private const string EndingDraw = "skill-program.card:spring-autumn-shi-sizi.ending-draw";
    private const int Owner = 0, Other = 1;

    internal static void PaidSiziSurvivesSourceLossAndRetiresOnDeathCold()
    {
        var (game, content, activation) = StartPaid();
        Use(game, Driver, "retire-sizi");
        Settle(game);
        Require(!game.CreateSnapshot(Owner).Players[Owner].Skills!.Any(skill => skill.ContentId == Sizi),
            "The source has really left the paid player's skill set.");

        var slash = game.CreateSnapshot(Owner).Players[Owner].Hand.Single(card => card.Kind == CardKind.Slash);
        Accept(game, new PlayCardCommand(Owner, slash.Id, [Other], game.Revision, P(game)!.PromptId, CardKind.Slash));
        Settle(game);
        Require(Facts<DamageAppliedEvent>(game).Single(damage => damage.TargetSeat == Other).Amount == 2,
            "A real Slash still receives its issued damage contribution after Sizi is lost.");

        game = Cold(game, content);
        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == Driver &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option-id") == "continue"));
        Require(game.CreateSnapshot(Owner).Players[Owner].Hp == 4 &&
            game.CardMovements.Count(move => move.To == CardLocation.Hand(Owner) && move.Reason.Value == EndingDraw) == 2,
            "The first earned draw's child runs before the original Slash user's HP loss.");
        game = Cold(game, content);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        AdvanceThrough(game, () => Facts<TurnEndedEvent>(game).Any(ended => ended.TurnNumber == 2));
        var elapsed = Facts<ShiZhHuiSiziElapsedEvent>(game).Where(item => item.ActivationOrdinal == activation.Ordinal);
        Require(elapsed.Select(item => item.Elapsed).SequenceEqual([1, 2]) &&
            Facts<ShiZhHuiSiziExpiredEvent>(game).Single(item => item.ActivationOrdinal == activation.Ordinal).Cause == "turn-count" &&
            Facts<ProgramBindingStartedEvent>(game).Count(start => start.SkillId == Sizi &&
                start.SkillInstanceId == activation.Source.SkillInstanceId &&
                start.Window == SkillProgramTriggerWindow.TurnEnding) == 2 &&
            game.CardMovements.Count(move => move.To == CardLocation.Hand(Owner) && move.Reason.Value == EndingDraw) == 4,
            "The same paid source settles once at each native ending and retires after two draws of two cards.");
        _ = Cold(game, content);

        var (death, deathContent, deathActivation) = StartPaid();
        Use(death, Driver, "kill-owner");
        AdvanceThrough(death, () => Facts<PlayerDiedEvent>(death).Any(item => item.VictimSeat == Owner));
        Require(Facts<ShiZhHuiSiziExpiredEvent>(death).Single(item => item.ActivationOrdinal == deathActivation.Ordinal)
                    .Cause == "owner-death" &&
            !Facts<ShiZhHuiSiziElapsedEvent>(death).Any() &&
            death.CardMovements.All(move => move.Reason.Value != EndingDraw),
            "Owner death retires the remaining paid duration without starting a new ending draw.");
        _ = Cold(death, deathContent);
    }

    private static (GameEngine Game, ContentRegistry Content, ShiZhHuiSiziActivatedEvent Activation) StartPaid()
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var setup = new ShanheBattleSetup(813, 1, "sizi-paid-duration", Hero, 4, 0, 0, 0, 0,
            [Driver], [new(CardKind.Slash, Suit.Club, 5)], [], [new(Peer, Hp: 10) { StartingHand = [] }],
            [], new string('a', 64));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 2, HumanSeat = Owner, HumanRole = null, HumanTeamId = ShanheBattleSetup.PlayerTeamId,
            ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup, UseInteractiveSetup = false,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 4
        }, content);
        Accept(game, new StartGameCommand());
        Settle(game);
        Use(game, Sizi, "burn-charge");
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == Sizi);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("count") == "2");
        Settle(game);
        var activation = Facts<ShiZhHuiSiziActivatedEvent>(game).Single();
        Require(activation is { ActualTurn: 1, Consumed: 2, Source: { SkillId: Sizi, OwnerSeat: Owner } },
            "The original first-Play command paid two real opening charges.");
        return (game, content, activation);
    }

    private static void Use(GameEngine game, string skill, string activation) =>
        Accept(game, new UseProgramSkillCommand(Owner, skill, activation, [], [], game.Revision, P(game)!.PromptId));

    private static void AdvanceThrough(GameEngine game, Func<bool> predicate)
    {
        for (var step = 0; step < 100 && !predicate(); step++)
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        Require(predicate(), "The bounded fixture completed the requested native boundary.");
    }

    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(game.CardMovements.SequenceEqual(restored.CardMovements) &&
            Facts<ShiZhHuiSiziElapsedEvent>(game).SequenceEqual(Facts<ShiZhHuiSiziElapsedEvent>(restored)) &&
            Facts<ShiZhHuiSiziExpiredEvent>(game).SequenceEqual(Facts<ShiZhHuiSiziExpiredEvent>(restored)) &&
            Enumerable.Range(0, game.PlayerCount).All(seat =>
                SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(restored.CreateSnapshot(seat))),
            "Cold restoration keeps the original card movements and issued Sizi lifetime for each viewer.");
        return restored;
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-spring-autumn-sizi-duration", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            var rules = $$"""
                {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[{"id":"{{Driver}}","revision":1,
                  "activations":[{"id":"retire-sizi","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,
                    "targetKind":"anyLiving","usesPerTurn":1,"effects":[
                      {"op":"loseOwnerSkillsAndGrant","target":"owner","skillIds":["{{Sizi}}"],"sourceBind":"standard:none"}]},
                  {"id":"kill-owner","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,
                    "targetKind":"anyLiving","usesPerTurn":1,"effects":[{"op":"loseHp","target":"owner","amount":4}]}],
                  "triggers":[{"id":"ending-observer","window":"cardsGained","subject":"owner","destinationZones":["hand"],
                    "movementOccurrence":"perBatch","movementReasons":["{{EndingDraw}}"],"optional":false,
                    "usageScope":"game","usageLimit":1,
                    "effects":[{"op":"chooseOption","target":"owner","resultBind":"draw-ready","options":[{"id":"continue"}]}]}]}]}
                """;
            var presentation = JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                skills = new Dictionary<string, object> { [Driver] = new { name = "持续效果回归", description = "令本局中的肆恣失去来源或结束。",
                    optionLabels = new Dictionary<string, string> { ["continue"] = "继续" } } } });
            var catalog = SkillProgramCatalog.Load(rules, presentation);
            builder.AddSkill(new(Driver, "持续效果回归", "令本局中的肆恣失去来源或结束。") { Program = catalog.Programs[Driver] });
            builder.AddGeneral(new(Peer, "同桌角色", "", "standard:none", "qun", 10));
            builder.AddDeck(new(Deck, "肆恣时长回归牌堆", 0, 2, [])
                { PhysicalCards = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 8), 32).ToArray() });
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "肆恣时长", 2, 2, new Dictionary<string, int>(),
                Deck, GeneralPoolIds: [Hero, Peer], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int>
                { [ShanheBattleSetup.PlayerTeamId] = 1, [ShanheBattleSetup.EnemyTeamId] = 1 }));
        }
    }
}
