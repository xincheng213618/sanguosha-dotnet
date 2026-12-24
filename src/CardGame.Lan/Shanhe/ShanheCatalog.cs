using CardGame.Content.Standard;
using CardGame.Core.Campaigns;
using Catalog = CardGame.Content.Standard.StandardShanheCampaignCatalog;

namespace CardGame.Lan.Shanhe;

/// <summary>One browser-owned expedition. Battle inputs use exactly the ordinary actor-bound handles.</summary>
public sealed record ShanheInput(Guid Version, string Operation, string? Id = null, string? Group = null,
    string? Replace = null, string? Edition = null, int Difficulty = 1, int Rank = 1, int Slot = -1,
    string? Name = null, bool Copy = false, bool Overwrite = false, RoomInput? Input = null);

public static class ShanheCatalog
{
    internal static readonly int[] SlotRarities = [1, 1, 2, 2, 3, 4];
    internal static readonly int[] Tiers = StandardShanheSourceDifficultyCatalog.Season5.Entries.Select(row => row.SourceId).ToArray();
    private static readonly Lazy<LanGeneral[]> Generals = new(() =>
    {
        var registry = Catalog.PlayerRosterRegistry;
        // Some older generals have no CharacterId. Use the existing identity
        // roster's explicit version groups for the draft, never a name match.
        var families = registry.Modes["identity:classic-8"].GeneralVariantGroups?
            .SelectMany(group => group.Value.Select(id => (Id: id, Family: group.Key)))
            .ToDictionary(pair => pair.Id, pair => pair.Family, StringComparer.Ordinal);
        return Catalog.GetPlayerGeneralIds().Select(id =>
        {
            var general = LanActions.DescribeGeneral(registry, id);
            return families?.TryGetValue(id, out var family) == true ? general with { CharacterId = family } : general;
        }).ToArray();
    });

    internal static ShanheCampaignDefinition Definition(string? edition, int difficulty)
    {
        if (!Catalog.Editions.Any(row => row.Id == edition) ||
            !(edition == Catalog.Source2026EditionId ? Tiers.Contains(difficulty) : difficulty is >= 1 and <= 3))
            throw new RoomException("篇章或难度不支持。");
        return Catalog.CreateCodexDefinition(difficulty, edition!);
    }

    public static object Setup(IReadOnlySet<int> icons) => new
    {
        Editions = Catalog.Editions.Select(e => new { e.Id, e.Name, e.Description, Source = e.Id == Catalog.Source2026EditionId }),
        Tiers = StandardShanheSourceDifficultyCatalog.Season5.Entries.Select(row =>
            new { row.SourceId, row.GroupName, row.Name, row.Description }),
        Generals = Generals.Value,
        CompletionBooks = ShanheCodexSettlement.NormalOneCompletionBooks,
        ShanheCodexSettlement.MaximumRunRecords,
        Icons = Catalog.ShopMetadataByRewardId.Where(p => icons.Contains(p.Value.SourceRewardId))
            .ToDictionary(p => p.Key, p => p.Value.SourceRewardId),
        SlotRarities,
        Tasks = ShanheGuideTaskCatalog.Tasks.Select(t => new
        {
            t.Stage, t.SourceId, t.Name, t.Description, t.RequiredCount, t.BookReward, t.MinimumSourceDifficultyId, t.RequiresScore
        }),
        Codex = ShanheCodexTree.Entries.Select(e => new
        {
            e.Id, e.Layer, e.Lane, e.Cost, e.Parents, e.Conditions, e.RewardId, e.Name, e.Description, e.Rarity, e.RewardType,
            Key = ShanheCodexTree.Key(e.Id), RuntimeId = ShanheCodexTree.RuntimeRewardId(e.Id),
            CardKind = ShanheCodexTree.EquipmentKind(e.Id),
            Icon = icons.Contains(e.RewardId) ? e.RewardId : (int?)null
        })
    };

    public static object Available(string edition, int difficulty)
    {
        var definition = Definition(edition, difficulty);
        var known = definition.Rewards.Select(reward => reward.Id).ToHashSet(StringComparer.Ordinal);
        return new
        {
            definition.StartingGold, definition.ExtraSkillSlots, definition.IntroText,
            Cards = ShanheCards.Catalog(definition),
            Tactics = definition.Rewards.Where(IsTactic).Select(reward =>
            {
                Catalog.ShopMetadataByRewardId.TryGetValue(reward.Id, out var shop);
                var codex = ShanheCodexTree.Entries.FirstOrDefault(e => ShanheCodexTree.RuntimeRewardId(e.Id) == reward.Id);
                var rule = reward.TacticSkillId is { } id && Catalog.PlayerRosterRegistry.Skills.TryGetValue(id, out var skill)
                    ? skill.Description : null;
                return new
                {
                    reward.Id, reward.Name,
                    Description = string.IsNullOrWhiteSpace(rule) ? Describe(reward) : rule,
                    Rarity = reward.Rarity > 0 ? reward.Rarity : shop?.Rarity ?? codex?.Rarity ?? 1
                };
            }).ToArray(),
            Nodes = ShanheCodexTree.Entries.Where(entry => ShanheCodexTree.RuntimeRewardId(entry.Id) is { } id && known.Contains(id))
                .Select(entry => entry.Id).ToArray()
        };
    }

    private static string Describe(ShanheRewardDefinition reward)
    {
        if (!string.IsNullOrWhiteSpace(reward.Description) || reward.Bonuses is not { } bonus) return reward.Description;
        var values = new (string Name, int Value)[]
        {
            ("体力上限", bonus.MaxHp), ("起手牌数", bonus.InitialHand), ("摸牌数", bonus.Draw), ("出杀次数", bonus.Slash)
        };
        return string.Join("，", values.Where(value => value.Value != 0)
            .Select(value => $"{value.Name}{value.Value:+0;-0}")) + "。";
    }

    // Ownership comes from the definition. Names, tags and skill namespaces do
    // not tell us whether an acquisition occupies a tactic slot.
    internal static bool IsTactic(ShanheRewardDefinition reward) =>
        reward.CampaignEconomy is not null || reward.OpeningSkillRewardIds is not null ||
        reward.OpeningCompanionPool is not null || reward.TacticSkillId is not null ||
        reward.Bonuses is { } bonus && (bonus.MaxHp != 0 || bonus.InitialHand != 0 || bonus.Draw != 0 || bonus.Slash != 0);

    internal static bool CanEquip(ShanheCodexEntry entry, int slot) =>
        slot is >= 0 and < 6 && entry.RewardType is "战法" or "随机战法" && entry.Rarity <= SlotRarities[slot];
}
