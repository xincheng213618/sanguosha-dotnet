using CardGame.Core;
using CardGame.Core.Campaigns;
using CardGame.Modes.Standard;
using Catalog = CardGame.Content.Standard.StandardShanheCampaignCatalog;

namespace CardGame.Lan.Shanhe;

public sealed partial class ShanhePlayer
{
    private readonly Dictionary<(string Edition, string Id, string Skills, bool Starting), object> _companionFaces = new();

    private object Companion(ShanheCampaignSession session, ShanheCombatantDefinition companion, bool starting)
    {
        // The free and elite recruit can share a portrait but have different skills.
        var extra = companion.ExtraSkillIds ?? [];
        var key = (session.ContentHash, companion.GeneralId, string.Join('\0', extra), starting);
        if (_companionFaces.TryGetValue(key, out var found)) return found;
        var registry = Catalog.PlayerRosterRegistry;
        if (!registry.Generals.ContainsKey(companion.GeneralId) || !extra.All(registry.Skills.ContainsKey))
        {
            // Dependency discovery needs two non-empty rosters. Use only the player
            // and this recruit. No match is started and no other general is loaded.
            registry = Catalog.CreateBattleRegistry(new ShanheBattleSetup(1, 1, "companion-display",
                session.Snapshot.PlayerGeneralId, 1, 0, 0, 0, 0, [], [], [], [companion], [], session.ContentHash));
        }
        var general = LanActions.DescribeGeneral(registry, companion.GeneralId);
        var skills = general.Skills.Concat(extra.Select(id =>
        {
            var skill = registry.GetSkill(id);
            return new LanSkill(id, skill.Name, skill.Description);
        })).DistinctBy(s => s.Id).ToArray();
        // A recruited companion carries its build, not the originating event ID.
        // Show only metadata unambiguous for that build across all possible routes.
        var offers = starting ? [] : session.Definition.Nodes
            .SelectMany(n => (n.StoryEvents ?? []).Concat(n.SupplementalStoryEvents ?? []))
            .SelectMany(story => story.Choices)
            .Where(c => c.Companion is { } member && member.GeneralId == general.Id &&
                (member.ExtraSkillIds ?? []).SequenceEqual(extra))
            .Select(c => (Elite: c.GoldCost > 0, c.Description)).Distinct().ToArray();
        return _companionFaces[key] = new
        {
            general.Id, general.Name, general.CharacterId, general.Variant, general.FactionId, general.PortraitKey,
            general.BaseHp, Skills = skills, Story = offers.Length == 1 ? offers[0].Description : null,
            Source = starting ? "开局队友" : offers.Length > 0 && offers.All(o => o.Elite) ? "奇遇队友 · 精英" : "奇遇队友"
        };
    }

    private static int RemainingBossSlots(ShanheCampaignDefinition definition, ShanheCampaignSnapshot state)
    {
        // Only promise slots shared by all routes through a chapter. Victory credits
        // the slots before reward selection, when the node itself is still open.
        var victories = state.CompletedBattles.Where(b => b.Won).Select(b => b.NodeId).ToHashSet(StringComparer.Ordinal);
        return definition.Nodes.Where(n => n.Kind == ShanheNodeKind.BossBattle && !n.IsStoryBattle)
            .GroupBy(n => n.ChapterNumber)
            .Where(chapter => !chapter.Any(n => victories.Contains(n.Id)))
            .Sum(chapter => chapter.Min(n => n.BossRewards?.SkillSlots ?? n.AddSkillSlotsOnVictory));
    }

    private static string GeneralName(string id) =>
        Catalog.PlayerRosterRegistry.Generals.TryGetValue(id, out var general) ? general.Name : id;

    public object View() => Project(_battle is { IsFaulted: false } game ? game.CreateSnapshot(0) : null);

    private object Project(GameSnapshot? battle) => new
    {
        Version = _version, HasSave = _saves.Exists, HasCodex = _books.Exists, SavedAt = _savedAt,
        SaveIssue = _saveIssue, CodexIssue = _codexIssue, SettlementPending = _settlementPending,
        BattleWarning = _battleWarning,
        Profile = new
        {
            _profile.Books, _profile.UnlockedRewardIds, _profile.EquippedTacticIds,
            _profile.LoadoutPlans, _profile.SelectedLoadoutPlanId, _profile.RunRecords,
            Tasks = ShanheGuideTaskCatalog.Tasks.Select(t => new
            {
                t.SourceId,
                Completed = (_profile.GuideTaskProgress ?? ShanheGuideTaskProgressState.Empty).Count(t.SourceId),
                Claimed = ShanheGuideTaskSettlement.HasClaimed(_profile, t.SourceId)
            }).ToArray()
        },
        Run = _journey is { } session ? Expedition(session, battle) : null,
        Battle = BattleView(battle)
    };

    // Never serialize a pending battle setup, encounter pools or an expedition checkpoint:
    // they include seeds and candidates which the viewer has not yet seen.
    private object Expedition(ShanheCampaignSession session, GameSnapshot? battle)
    {
        var state = session.Snapshot;
        var live = _battle is { IsFaulted: false } game && battle is { Status: not EngineStatus.Completed }
            ? game.CreateShanheMarketSnapshot(0) : null;
        var build = live ?? state;
        var region = ShanheMapArt.Region(session.ActiveChapterRouteId);
        var nodes = session.VisibleMapNodes.Where(n => !n.IsStoryBattle).ToArray();
        var openings = nodes.Where(n => n.ChapterRole == ShanheChapterNodeRole.OpeningBattle).ToArray();
        var first = state.CompletedNodeIds.FirstOrDefault(id => openings.Any(n => n.Id == id));
        var completed = Math.Max(0, Array.FindIndex(openings, n => n.Id == first));
        ShanheNativeMapLandmark? Location(ShanheNodeDefinition node)
        {
            if (region is null) return null;
            if (node.ChapterRole == ShanheChapterNodeRole.Arena) return region.Arena;
            var city = ShanheChapterSceneLocation.NativeCityId(node, Array.IndexOf(openings, node), completed);
            return region.Cities.FirstOrDefault(c => c.CityId == city);
        }
        var current = state.CurrentBattleNode ?? session.Definition.Nodes.FirstOrDefault(n => n.Id == state.CurrentNodeId);
        ShanheRewardDefinition? Reward(string? id) => id is null ? null :
            session.Definition.Rewards.FirstOrDefault(r => r.Id == id);
        return new
        {
            state.CampaignId, state.CampaignName, state.Phase, state.CurrentNodeId, state.PlayerGeneralId,
            Edition = Catalog.EditionIdForCampaign(state.CampaignId, _difficulty),
            PlayerName = GeneralName(state.PlayerGeneralId), CurrentName = current?.Name, CurrentKind = current?.Kind,
            Difficulty = _difficulty, session.Definition.SourceDifficultyId, state.PlayerRank,
            RebirthUsed = state.RebirthUsed || _battle?.Events.Any(e => e.Payload is SkillUsageConsumedEvent
                { SkillOwnerSeat: 0, SkillId: ShanheGeneralRanks.RebirthSkillId, Scope: SkillUsageScope.Game, Count: > 0 }) == true,
            CompletionBooks = ShanheCodexSettlement.ConfirmedBookAmount(session, _difficulty),
            state.CompletedNodeIds, Battles = state.CompletedBattles.Count, state.ChapterNumber, state.ChapterTitle,
            session.ChapterProgress, session.ChapterProgressTarget, session.ActiveChapterRouteId,
            state.StoryText, state.EndingText, state.CurrentStoryEventName, Background = region?.Background,
            Nodes = nodes.Select(n => new
            {
                n.Id, n.Name, n.Description, n.Kind, n.NextNodeIds, n.ChapterRole, n.ChapterNumber,
                n.RequiredChapterProgress, n.ChapterProgressStep, n.ExtraChapterBattleIndex, Landmark = Location(n),
                Mainline = session.IsChapterNodeMainline(n.Id),
                Available = state.AvailableNodes.Any(a => a.Id == n.Id)
            }).ToArray(),
            state.RewardCategories, state.RewardOffers, state.OpeningSkillOffers, state.BossRewardSummary,
            state.RewardSkipGold, state.CanSkipReward,
            NodeChoices = state.NodeChoices.Select(n => new
            {
                n.Id, n.Name, n.Description, n.GoldCost, n.HpCost, n.RewardId, n.LeavesNode, n.BattleNodeId,
                Companion = n.Companion?.GeneralId, Reward = Reward(n.RewardId),
                CompanionInfo = n.Companion is null ? null : Companion(session, n.Companion, starting: false)
            }).ToArray(),
            Pending = _battle is null && state.PendingBattleSetup is { } setup
                ? Formation(setup, session, state.CurrentBattleNode, session.PendingEncounter, pending: true) : null,
            Companions = state.StartingCompanions.Select(c => Companion(session, c, starting: true))
                .Concat(state.RecruitedCompanions.Select(c => Companion(session, c, starting: false))).ToArray(),
            LockedSkillSlots = RemainingBossSlots(session.Definition, state),
            build.Hp, build.MaxHp, build.Gold, build.Bonuses, build.ExtraSkillSlots, build.StartingCards, build.StartingEquipment,
            ExtraSkills = build.ExtraSkillIds.Select(id => new
            {
                Id = id, Name = Catalog.PlayerRosterRegistry.Skills.GetValueOrDefault(id)?.Name ?? id,
                Description = Catalog.PlayerRosterRegistry.Skills.GetValueOrDefault(id)?.Description ?? ""
            }).ToArray(),
            Tactics = build.TacticIds.Select(Reward).OfType<ShanheRewardDefinition>().Where(ShanheCatalog.IsTactic).ToArray(),
            build.Schools, LiveSchools = live is not null,
            session.HasPersistentMarket, session.IsChapterMarketUnlocked,
            LiveMarket = live is not null, Buying = _battle is { IsFaulted: false, HasPendingShanheMarketPurchase: true },
            build.ShopItems, build.ShopRefreshCost, build.ShopPaidRefreshRemaining, build.ShopFreeRefreshRemaining,
            build.ShopPaidRefreshUnlimited, build.ShopRestockOnPurchase
        };
    }

    public object Preview(Guid version, string node)
    {
        Verify(version);
        if (_journey is not { } journey ||
            !journey.Snapshot.AvailableNodes.Any(n => n.Id == node &&
                n.Kind is ShanheNodeKind.Battle or ShanheNodeKind.EliteBattle or ShanheNodeKind.BossBattle))
            throw new RoomException("当前无法查看这处战场。");
        var state = journey.Snapshot;
        var scene = journey.PreviewBattleNode(node);
        var encounter = journey.PreviewEncounter(node);
        var setup = new ShanheBattleSetup(1, state.EncounterOrdinal + 1, scene.Id, state.PlayerGeneralId,
            state.Hp, state.Bonuses.MaxHp, state.Bonuses.InitialHand, state.Bonuses.Draw, state.Bonuses.Slash,
            state.ExtraSkillIds, state.StartingCards, state.StartingEquipment, encounter.Enemies,
            encounter.Allies ?? [], journey.ContentHash)
        {
            DefaultGodFactionId = journey.Definition.DefaultGodFactionId,
            TerrainSkillId = encounter.TerrainSkillId, BossTransition = encounter.BossTransition
        };
        return new
        {
            encounter.Name, VictoryGold = scene.BossRewards?.FixedGold ?? encounter.VictoryGold,
            HealAfterVictory = journey.Definition.SourceDifficultyId is >= 6 ? 0 : encounter.HealAfterVictory,
            RewardHints = PreviewRewards(journey, scene),
            Story = encounter.StoryText ?? scene.StoryText,
            Formation = Formation(setup, journey, scene, encounter)
        };
    }

    // The preview may disclose baseline quality and counts. The actual candidate
    // draw, owned rewards and promotions are resolved only after victory.
    private static string[] PreviewRewards(ShanheCampaignSession session, ShanheNodeDefinition node)
    {
        if (node.ChapterNumber >= 3 && node.NextNodeIds.Count == 0) return ["通关后进入最终结算"];
        if (node.BossRewards is { } boss)
        {
            var labels = boss.Groups.Select(g => $"{g.Name} · 基础 {g.ChoiceCount} 选一").ToList();
            if (boss.SkillSlots > 0) labels.Insert(0, $"额外技能栏 +{boss.SkillSlots}");
            return labels.ToArray();
        }
        if (node.RewardIds is not { Count: > 0 } ids) return [];
        var selected = session.PreviewRewardCategory(node.Id);
        if (node.AutomaticRewardCategory && selected is null) return ["战利品以战后结算为准"];
        var pool = session.Definition.Rewards.Where(reward => ids.Contains(reward.Id) &&
                reward.OpeningCompanionPool is null && reward.CampaignEconomy?.StartingGold is not > 0)
            .GroupBy(reward => ShanheCatalog.IsTactic(reward) ? ShanheRewardCategory.Tactic :
                reward.SkillId is not null ? ShanheRewardCategory.Skill :
                reward.StartingCards?.Count > 0 || reward.StartingEquipment?.Count > 0
                    ? ShanheRewardCategory.Card : ShanheRewardCategory.Supply)
            .Where(group => selected is null || group.Key == selected);
        var categories = new List<(string Title, int Count)>();
        foreach (var group in pool)
        {
            var (name, grade) = group.Key switch
            {
                ShanheRewardCategory.Tactic => ("战法", node.PrimaryTacticRarity),
                ShanheRewardCategory.Skill => ("技能", node.PrimarySkillRarity),
                ShanheRewardCategory.Card => ("卡牌", node.PrimaryCardRarity),
                _ => ("补给", 0)
            };
            var quality = grade switch { 1 => "普通", 2 => "稀有", 3 => "史诗", 4 => "传说", _ => "" };
            var count = group.Count(reward => grade == 0 || reward.Rarity == grade);
            if (count > 0) categories.Add((quality + name, count));
        }
        if (categories.Count == 0) return ["战利品以战后结算为准"];
        if (categories.Count > 1 && !node.CategorizedRewards)
            return [$"混合奖池 · 基础 {Math.Min(node.RewardChoiceCount, categories.Sum(c => c.Count))} 选一"];
        var hints = categories.Select(c => $"{c.Title} · 基础 {Math.Min(node.RewardChoiceCount, c.Count)} 选一").ToList();
        if (categories.Count > 1) hints.Insert(0, "先选一个奖励类别");
        return hints.ToArray();
    }

    // Only the selected public lineup is rendered. On a retry the campaign
    // supplies the same frozen setup, including growth and recruited allies.
    private static object Formation(ShanheBattleSetup setup, ShanheCampaignSession session,
        ShanheNodeDefinition? scene, ShanheEncounterDefinition? encounter, bool pending = false)
    {
        var registry = Catalog.CreateBattleRegistry(setup);
        var mode = registry.Modes[ShanheBattleSetup.BattleModeId];
        var baseHand = registry.Decks[mode.DeckId!].InitialHandSize;
        IReadOnlyList<bool> bosses = scene is not null && encounter is not null
            ? ShanheEncounterArt.Match(session.Definition, scene, encounter with { Enemies = setup.EnemyRoster }) : [];
        static string[]? Cards(IReadOnlyList<ShanheStartingCard>? cards) =>
            cards?.Select(c => CardCatalog.Get(c.Kind).DisplayName).ToArray();
        object Member(ShanheCombatantDefinition row, bool boss) => new
        {
            General = LanActions.DescribeGeneral(registry, row.GeneralId), Boss = boss,
            row.MaxHpBonus, Hp = row.Hp ?? registry.Generals[row.GeneralId].InitialHp,
            row.InitialHandBonus, row.DrawBonus, row.SlashBonus, row.InitialArmor, row.ExtraDamage,
            row.ArmorRecoveryPerRound, row.ArmorRecoveryCap,
            OpeningHandSize = (row.StartingHand?.Count ?? baseHand) + row.InitialHandBonus,
            StartingHand = Cards(row.StartingHand), StartingCards = Cards(row.StartingCards), Equipment = Cards(row.StartingEquipment),
            Skills = (row.ExtraSkillIds ?? []).Except(registry.Generals[row.GeneralId].SkillIds, StringComparer.Ordinal)
                .Select(id => registry.Skills.GetValueOrDefault(id)).OfType<ContentSkillDefinition>()
                .Select(s => new { s.Name, s.Description }).ToArray()
        };
        return new
        {
            setup.AttemptNumber,
            VerifiedRoles = bosses.Count == setup.EnemyRoster.Count,
            Initiative = Initiative(setup, registry),
            EncounterName = pending ? encounter?.Name : null,
            VictoryGold = pending ? scene?.BossRewards?.FixedGold ?? encounter?.VictoryGold : null,
            HealAfterVictory = pending && encounter is not null
                ? session.Definition.SourceDifficultyId is >= 6 ? 0 : encounter.HealAfterVictory : (int?)null,
            RewardHints = pending && scene is not null ? PreviewRewards(session, scene) : null,
            Enemies = setup.EnemyRoster.Select((row, index) => Member(row, bosses.ElementAtOrDefault(index))).ToArray(),
            Allies = setup.AllyRoster.Select(row => Member(row, false)).ToArray(),
            Terrain = setup.TerrainSkillId is { } id ? registry.Skills.GetValueOrDefault(id)?.Name : null,
            TerrainRule = setup.TerrainSkillId is { } terrain ? registry.Skills.GetValueOrDefault(terrain)?.Description : null,
            Transition = setup.BossTransition is { } stage ? new
            {
                General = LanActions.DescribeGeneral(registry, stage.GeneralId),
                stage.MaxHp, stage.Hp, stage.DrawCards, stage.EnemyIndex,
                Equipment = Cards(stage.StartingEquipment),
                Combatant = stage.Combatant is { } second ? Member(second, false) : null
            } : null
        };
    }

    // Ask the mode opening rule without consuming the campaign's random stream.
    private static string Initiative(ShanheBattleSetup setup, ContentRegistry registry)
    {
        var options = new GameOptions
        {
            ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup, HumanRole = null,
            PlayerCount = 1 + setup.EnemyRoster.Count + setup.AllyRoster.Count
        };
        var opening = StandardModeRuleProfiles.Create(registry.Modes[options.ModeId], options).Opening;
        var seats = Enumerable.Range(0, options.PlayerCount).Select(seat =>
            new ModePlayerLife(seat, Role.Loyalist, true, seat <= setup.AllyRoster.Count
                ? ShanheBattleSetup.PlayerTeamId : ShanheBattleSetup.EnemyTeamId, null)).ToArray();
        var random = false;
        var first = opening.GetStartingSeat(seats, _ => { random = true; return 0; });
        if (random) return "开战时确定";
        if (first == 0) return "玩家";
        var member = first <= setup.AllyRoster.Count ? setup.AllyRoster[first - 1]
            : setup.EnemyRoster[first - setup.AllyRoster.Count - 1];
        return registry.Generals[member.GeneralId].Name;
    }
}
