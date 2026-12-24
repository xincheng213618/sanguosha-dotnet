using System.IO;
using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using CardGame.Lan.Shanhe;

internal static class ShanheCodexSettlementChecks
{
    private const string Player = "fixture:shanhe-settlement-player";
    private const string Enemy = "fixture:shanhe-settlement-enemy";
    private const string Force = "fixture:shanhe-settlement-force";
    private static readonly Lazy<ContentRegistry> Registry = new(() => ContentRegistry.Build(new StandardContentPackage(), new StandardTeamModePackage(), new SettlementBattlePackage()));

    public static void ActualCompletedVictoryCreditsOnceAndRejectsOtherOutcomes()
    {
        var expeditionId = Guid.ParseExact("5fcd86829f1d44149baedee006708289", "N");
        var options = new ShanheCampaignOptions(71, Player) { UseCodexRewardPool = true, ExpeditionId = expeditionId.ToString("N") };
        var definition = new ShanheCampaignDefinition("fixture:shanhe-settlement", "归来", [Player], ["battle"],
            [new("battle", "渡口守军", ShanheNodeKind.Battle, [], [new("guard", "守军", [new(Enemy)])])], []);
        var session = ShanheCampaignSession.Create(definition, options, _ => Registry.Value);
        var profile = new ShanheCodexProfile
        {
            Books = 7, ClaimedRewards = ["earlier-claim"], UnlockedRewardIds = ["known"],
            EquippedTacticIds = ["known", null, null, null, null, null]
        };
        Refuse(profile, session, 1);
        Accept(session, new MoveShanheNodeCommand("battle", session.Revision));
        Refuse(profile, session, 1);
        CompleteBattle(session, "victory");
        LanShanheChecks.Require(session.Snapshot.Phase == ShanheCampaignPhase.Won &&
            ShanheCodexSettlement.EligibleBookAmount(profile, session, 1) == 10,
            "Only a fully resolved real expedition victory may prepare the verified ten-book sample award.");
        LanShanheChecks.Require(ShanheCodexSettlement.TryPrepare(profile, session, 1, out var earned), "The unchanged source profile must be eligible before persistence.");
        var plansProfile = ShanheCodexLoadouts.EnsurePlans(profile);
        LanShanheChecks.Require(ShanheCodexSettlement.TryPrepare(plansProfile, session, 1, out var plansEarned) &&
            plansEarned.FormatVersion == FileShanheCodexStore.CurrentFormatVersion && plansEarned.Books == earned.Books &&
            plansEarned.SelectedLoadoutPlanId == plansProfile.SelectedLoadoutPlanId &&
            plansEarned.EquippedTacticIds.SequenceEqual(plansProfile.EquippedTacticIds) &&
            plansEarned.LoadoutPlans!.Single().EquippedTacticIds.SequenceEqual(plansProfile.LoadoutPlans!.Single().EquippedTacticIds) &&
            !ReferenceEquals(plansEarned.LoadoutPlans, plansProfile.LoadoutPlans) &&
            !ReferenceEquals(plansEarned.LoadoutPlans!.Single().EquippedTacticIds, plansProfile.LoadoutPlans!.Single().EquippedTacticIds),
            "A current-format account earns the same real victory reward and retains independently copied plans and slot positions.");
        var plansStore = new LanShanheChecks.MemoryStore();
        plansStore.Write(plansEarned);
        Refuse(plansStore.Read(), session, 1);
        LanShanheChecks.Require(earned.Books == 17 && earned.ClaimedRewards.SequenceEqual(["earlier-claim", "expedition:" + expeditionId.ToString("N")]) &&
            profile.Books == 7 && profile.ClaimedRewards.SequenceEqual(["earlier-claim"]) &&
            earned.UnlockedRewardIds.SequenceEqual(profile.UnlockedRewardIds) && earned.EquippedTacticIds.SequenceEqual(profile.EquippedTacticIds) &&
            !ReferenceEquals(earned.UnlockedRewardIds, profile.UnlockedRewardIds) && !ReferenceEquals(earned.EquippedTacticIds, profile.EquippedTacticIds),
            "Preparation must detach the new profile, preserve unrelated research/loadout/claims and leave the original balance untouched.");
        LanShanheChecks.Require(earned.RunRecords is [{ Won: true, Difficulty: 1, BooksEarned: 10, Battles: 1 }] &&
            earned.RunRecords[0].ExpeditionKey == "expedition:" + expeditionId.ToString("N") &&
            earned.RunRecords[0].CampaignId == definition.Id && earned.RunRecords[0].PlayerGeneralId == Player &&
            profile.RunRecords.Length == 0,
            "The same settled victory stores its actual campaign, general, difficulty, battle count and ten-book receipt independently of the next campaign save.");
        var store = new LanShanheChecks.MemoryStore();
        store.Write(earned);
        var coldSession = ShanheCampaignSession.Restore(ShanheCampaignJson.Deserialize(ShanheCampaignJson.Serialize(session.CreateCheckpoint())), definition, _ => Registry.Value);
        Refuse(store.Read(), coldSession, 1);
        LanShanheChecks.Require(ShanheCodexSettlement.ConfirmedBookAmount(coldSession, 1) == 10 && ShanheCodexSettlement.HasClaimed(store.Read(), coldSession) &&
            ShanheCodexSettlement.GetSettlementKey(coldSession) == "expedition:" + expeditionId.ToString("N"),
            "The completion view must retain the confirmed award and claimed status after persistence without offering a second credit.");
        var sameIdentityDifferentFormat = ShanheCampaignSession.Replay(definition, options with { ExpeditionId = expeditionId.ToString("D").ToUpperInvariant() }, session.AcceptedCommands, _ => Registry.Value);
        Refuse(store.Read(), sameIdentityDifferentFormat, 1);
        foreach (var difficulty in new[] { 2, 3 })
        {
            LanShanheChecks.Require(ShanheCodexSettlement.TryPrepare(profile, session, difficulty, out var localTier) &&
                localTier.Books == 17 && localTier.RunRecords is [{ Won: true, BooksEarned: 10 }] &&
                localTier.RunRecords[0].Difficulty == difficulty,
                "Every current local difficulty awards its explicitly local ten-book completion floor and records the selected tier.");
            var localStore = new LanShanheChecks.MemoryStore(); localStore.Write(localTier);
            LanShanheChecks.Require(localStore.Read().RunRecords.Single().Difficulty == difficulty,
                "The higher-tier receipt is written and read with its actual difficulty.");
        }
        foreach (var difficulty in new[] { 0, 4 }) Refuse(profile, session, difficulty);
        foreach (var invalid in new[]
        {
            options with { UseCodexRewardPool = false }, options with { ExpeditionId = null },
            options with { ExpeditionId = "not-an-expedition-id" }, options with { ExpeditionId = Guid.Empty.ToString("N") }
        }) Refuse(profile, ShanheCampaignSession.Replay(definition, invalid, session.AcceptedCommands, _ => Registry.Value), 1);
        Refuse(profile with { Books = int.MaxValue }, session, 1);

        var loss = ShanheCampaignSession.Create(definition, options with { ExpeditionId = Guid.NewGuid().ToString("N") }, _ => Registry.Value);
        Accept(loss, new MoveShanheNodeCommand("battle", loss.Revision));
        CompleteBattle(loss, "surrender");
        LanShanheChecks.Require(loss.Snapshot.Phase == ShanheCampaignPhase.Lost, "The rejected loss case must also come from a genuine completed battle.");
        var preparedLoss = ShanheCodexSettlement.TryPrepare(profile, loss, 1, out var lost);
        LanShanheChecks.Require(ShanheCodexSettlement.EligibleBookAmount(profile, loss, 1) == 0 &&
            preparedLoss && lost.Books == profile.Books &&
            lost.RunRecords is [{ Won: false, BooksEarned: 0 }],
            "A genuine loss grants no books but retains a durable expedition record instead of disappearing.");
        Refuse(lost, loss, 1);
        var retried = ShanheCampaignSession.Create(definition, loss.CreateCheckpoint().Options, _ => Registry.Value);
        Accept(retried, new MoveShanheNodeCommand("battle", retried.Revision));
        CompleteBattle(retried, "victory");
        Refuse(lost, retried, 1);
        LanShanheChecks.Require(lost.RunRecords is [{ Won: false, BooksEarned: 0 }],
            "A settled expedition identity is not upgraded or paid again by a reconstructed run.");
        var both = new LanShanheChecks.MemoryStore(); both.Write(lost);
        LanShanheChecks.Require(ShanheCodexSettlement.TryPrepare(both.Read(), session, 1, out var afterLoss) &&
            afterLoss.RunRecords.Length == 2 && afterLoss.RunRecords[0].Won && !afterLoss.RunRecords[1].Won,
            "A later complete expedition appends its own settlement without replacing the previous outcome.");
        both.Write(afterLoss);
        var plans = ShanheCodexLoadouts.Rename(both.Read(), "default", "通关构筑");
        LanShanheChecks.Require(plans.RunRecords.SequenceEqual(afterLoss.RunRecords) && !ReferenceEquals(plans.RunRecords, afterLoss.RunRecords),
            "Editing a later loadout keeps detached completed-run records intact.");
        var older = Enumerable.Range(0, ShanheCodexSettlement.MaximumRunRecords)
            .Select(index => earned.RunRecords[0] with { ExpeditionKey = "expedition:" + index.ToString("x32") }).ToArray();
        var fullHistory = profile with { RunRecords = older, ClaimedRewards = older.Select(record => record.ExpeditionKey).ToArray() };
        LanShanheChecks.Require(ShanheCodexSettlement.TryPrepare(fullHistory, session, 1, out var trimmed) &&
            trimmed.RunRecords.Length == ShanheCodexSettlement.MaximumRunRecords &&
            trimmed.RunRecords[0].ExpeditionKey == ShanheCodexSettlement.GetSettlementKey(session) &&
            !trimmed.RunRecords.Any(record => record.ExpeditionKey == older[^1].ExpeditionKey) &&
            trimmed.ClaimedRewards.Contains(older[^1].ExpeditionKey, StringComparer.Ordinal) && fullHistory.RunRecords.Length == older.Length,
            "The recent history is bounded without evicting its durable duplicate-settlement receipts or mutating the source history.");
        both.Write(trimmed);
    }

    private static void Refuse(ShanheCodexProfile profile, ShanheCampaignSession session, int difficulty) =>
        LanShanheChecks.Require(ShanheCodexSettlement.EligibleBookAmount(profile, session, difficulty) == 0 &&
            !ShanheCodexSettlement.TryPrepare(profile, session, difficulty, out var next) && ReferenceEquals(profile, next),
            "An ineligible or already claimed expedition must leave the complete source profile untouched.");

    private static void CompleteBattle(ShanheCampaignSession session, string action)
    {
        var battle = CreateCompletedBattle(session, action);
        LanShanheChecks.Require(session.CompleteBattle(battle, session.Revision).Accepted,
            "Settlement fixture outcomes must pass ordinary battle finalization and independent campaign replay validation.");
    }

    private static GameEngine CreateCompletedBattle(ShanheCampaignSession session, string action)
    {
        var setup = session.PendingBattleSetup!;
        var battle = GameEngine.CreateStandard(new()
        {
            Seed = setup.BattleSeed, PlayerCount = 2, HumanSeat = 0, HumanRole = null,
            HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId,
            ShanheBattle = setup, AdvanceAfterHumanCommands = false, UseInteractiveDiscard = false,
            AiPolicyVersion = AiDecisionPolicy.CurrentVersion, MaxTurns = 8
        }, Registry.Value);
        Accept(battle, new StartGameCommand());
        for (var step = 0; step < 40 && battle.PendingDecision is not { Kind: DecisionKind.PlayCard, PlayerSeat: 0 }; step++)
            Accept(battle, new AdvanceOneStepCommand(battle.Revision));
        LanShanheChecks.Require(battle.PendingDecision is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 }, "The bounded settlement fixture must reach a real play prompt.");
        Accept(battle, new UseProgramSkillCommand(0, Force, action, [], action == "victory" ? [1] : [], battle.Revision, battle.PendingDecision!.PromptId));
        for (var step = 0; step < 40 && battle.State.Status != EngineStatus.Completed; step++)
            Accept(battle, new AdvanceOneStepCommand(battle.Revision));
        LanShanheChecks.Require(battle.State.Status == EngineStatus.Completed, "The bounded settlement fixture must reach its native battle outcome.");
        return battle;
    }
    private static void Accept(ShanheCampaignSession session, ShanheCampaignCommand command)
    {
        var result = session.Submit(command); LanShanheChecks.Require(result.Accepted, result.Error ?? "Campaign fixture command rejected.");
    }
    private static void Accept(GameEngine battle, GameCommand command)
    {
        var result = battle.Submit(command); LanShanheChecks.Require(result.Accepted, result.Error?.ToString() ?? "Battle fixture command rejected.");
    }

    private sealed class SettlementBattlePackage : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-shanhe-settlement", new Version(1, 0, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            var catalog = SkillProgramCatalog.Load(JsonSerializer.Serialize(new
            {
                schemaVersion = SkillProgramCatalog.RulesSchemaVersion,
                skills = new[] { new { id = Force, revision = 1, activations = new[]
                {
                    new { id = "victory", minCards = 0, maxCards = 0, minTargets = 1, maxTargets = 1, targetKind = "otherLiving", usesPerTurn = (int?)null,
                        effects = new[] { new { op = "loseHp", target = "selectedTarget", amount = 20 } } },
                    new { id = "surrender", minCards = 0, maxCards = 0, minTargets = 0, maxTargets = 0, targetKind = "anyLiving", usesPerTurn = (int?)null,
                        effects = new[] { new { op = "loseHp", target = "owner", amount = 20 } } }
                } } }
            }), JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                skills = new Dictionary<string, object> { [Force] = new { name = "破阵", description = "Bounded native settlement fixture" } } }));
            builder.AddSkill(new(Force, "破阵", "fixture") { Program = catalog.Programs[Force] });
            builder.AddGeneral(new(Player, "义军先锋", "", Force, "shu"));
            builder.AddGeneral(new(Enemy, "守军", "", Force, "qun"));
            builder.AddDeck(new("fixture:shanhe-settlement-dodge", "闪牌堆", 4, 2, [new("standard:dodge", 40)]));
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "山河结算", 2, 2, new Dictionary<string, int>(),
                "fixture:shanhe-settlement-dodge", GeneralPoolIds: [Player, Enemy], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 1, [ShanheBattleSetup.EnemyTeamId] = 1 }));
        }
    }
}
