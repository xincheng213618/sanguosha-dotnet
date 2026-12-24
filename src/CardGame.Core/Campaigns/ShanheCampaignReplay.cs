using System.Text.Json;
using System.Text.Json.Serialization;

namespace CardGame.Core.Campaigns;

public sealed record ShanheCampaignOptions(int Seed, string PlayerGeneralId)
{
    public const int MaximumEquippedTactics = 6;
    private readonly IReadOnlyList<string>? _unlockedRewardIds;
    private readonly IReadOnlyList<string> _equippedTacticIds = Array.Empty<string>();

    /// <summary>Optional host identity for settling a completed expedition once.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ExpeditionId { get; init; }

    /// <summary>Null preserves the first-rank recipe and JSON of older expeditions.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? PlayerRank { get; init; }

    /// <summary>Only an authored source-difficulty recipe may bind this identity; local tiers leave it null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? SourceDifficultyId { get; init; }

    /// <summary>New source ordinary battles prefer supported original encounters; false preserves historical mixed-pool selection.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool PreferSourceOrdinaryEncounters { get; init; }

    /// <summary>New source journeys use the original encounter pool at each chapter scene's displayed city; false preserves saved route pools.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseSourceSceneCityBindings { get; init; }

    /// <summary>Uses varied story categories and the current tactic reward and market quality rules.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseBalancedJourneyRewards { get; init; }

    /// <summary>Opts new expeditions into the verified codex skill and equipment reward pool.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseCodexRewardPool { get; init; }

    /// <summary>New expeditions share one market shelf throughout each chapter.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool PersistentMarket { get; init; }

    /// <summary>Null preserves unrestricted reward access for expeditions saved before the codex.</summary>
    public IReadOnlyList<string>? UnlockedRewardIds
    {
        get => _unlockedRewardIds;
        init => _unlockedRewardIds = value is null ? null : ShanheCampaignContent.Freeze(value);
    }

    /// <summary>Reward ids for the tactic programs carried into this expedition.</summary>
    public IReadOnlyList<string> EquippedTacticIds
    {
        get => _equippedTacticIds;
        init => _equippedTacticIds = ShanheCampaignContent.Freeze(value ?? throw new ArgumentNullException(nameof(value)));
    }
}

[JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
[JsonDerivedType(typeof(MoveShanheNodeCommand), "move-node")]
[JsonDerivedType(typeof(ChooseShanheRewardCommand), "choose-reward")]
[JsonDerivedType(typeof(ChooseShanheRewardCategoryCommand), "choose-reward-category")]
[JsonDerivedType(typeof(ChooseShanheOpeningSkillCommand), "choose-opening-skill")]
[JsonDerivedType(typeof(ChooseShanheBossRewardCommand), "choose-boss-reward")]
[JsonDerivedType(typeof(ConfirmShanheBossRewardCommand), "confirm-boss-reward")]
[JsonDerivedType(typeof(SkipShanheRewardCommand), "skip-reward")]
[JsonDerivedType(typeof(RefreshShanheShopCommand), "refresh-shop")]
[JsonDerivedType(typeof(BuyShanheMarketItemCommand), "buy-market-item")]
[JsonDerivedType(typeof(ChooseShanheNodeOptionCommand), "choose-option")]
[JsonDerivedType(typeof(CompleteShanheBattleCommand), "complete-battle")]
[JsonDerivedType(typeof(BeginShanheBattleAttemptCommand), "begin-battle-attempt")]
[JsonDerivedType(typeof(EndShanheExpeditionCommand), "end-expedition")]
[JsonDerivedType(typeof(EnableShanheBalancedRewardsCommand), "enable-balanced-rewards")]
public abstract record ShanheCampaignCommand(long ExpectedRevision);

public sealed record EnableShanheBalancedRewardsCommand(long ExpectedRevision) : ShanheCampaignCommand(ExpectedRevision);
public sealed record EndShanheExpeditionCommand(long ExpectedRevision) : ShanheCampaignCommand(ExpectedRevision);
public sealed record BeginShanheBattleAttemptCommand(long ExpectedRevision) : ShanheCampaignCommand(ExpectedRevision);

public sealed record MoveShanheNodeCommand(string NodeId, long ExpectedRevision) : ShanheCampaignCommand(ExpectedRevision);
public sealed record ChooseShanheRewardCommand(string RewardId, string? ReplaceSkillId, long ExpectedRevision) : ShanheCampaignCommand(ExpectedRevision);
public sealed record ChooseShanheRewardCategoryCommand(ShanheRewardCategory Category, long ExpectedRevision) : ShanheCampaignCommand(ExpectedRevision);
public sealed record ChooseShanheOpeningSkillCommand(string RewardId, long ExpectedRevision) : ShanheCampaignCommand(ExpectedRevision);
public sealed record ChooseShanheBossRewardCommand(string GroupId, string RewardId, string? ReplaceSkillId, long ExpectedRevision) : ShanheCampaignCommand(ExpectedRevision);
public sealed record ConfirmShanheBossRewardCommand(long ExpectedRevision) : ShanheCampaignCommand(ExpectedRevision);
public sealed record SkipShanheRewardCommand(long ExpectedRevision) : ShanheCampaignCommand(ExpectedRevision)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? GroupId { get; init; }
}
public sealed record RefreshShanheShopCommand(long ExpectedRevision) : ShanheCampaignCommand(ExpectedRevision);
public sealed record BuyShanheMarketItemCommand(string ChoiceId, string? ReplaceSkillId, long ExpectedRevision) : ShanheCampaignCommand(ExpectedRevision);
public sealed record ChooseShanheNodeOptionCommand(string ChoiceId, string? ReplaceSkillId, long ExpectedRevision) : ShanheCampaignCommand(ExpectedRevision);

/// <summary>A trusted-host battle journal, rather than a caller-supplied success flag.</summary>
public sealed record CompleteShanheBattleCommand(string CheckpointJson, long ExpectedRevision) : ShanheCampaignCommand(ExpectedRevision);

public sealed record ShanheCampaignCheckpoint(
    int SchemaVersion, ShanheCampaignOptions Options, IReadOnlyList<ShanheCampaignCommand> Commands,
    long Revision, string CampaignId, string CampaignHash)
{
    public const int CurrentSchemaVersion = 1;
    private readonly IReadOnlyList<string>? _playerGeneralIds;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TacticAcquisitionHash { get; init; }

    /// <summary>The exact selectable roster fingerprinted when this expedition began. Null identifies legacy fixed-roster saves.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? PlayerGeneralIds
    {
        get => _playerGeneralIds;
        init => _playerGeneralIds = value is null ? null : ShanheCampaignContent.Freeze(value);
    }
}

public sealed record ShanheCampaignSnapshot(
    string CampaignId, string CampaignName, ShanheCampaignPhase Phase, long Revision,
    string? CurrentNodeId, int Hp, int MaxHp, int Gold, int ExtraSkillSlots,
    ShanheTacticBonuses Bonuses, IReadOnlyList<string> ExtraSkillIds,
    IReadOnlyList<ShanheNodeDefinition> AvailableNodes, IReadOnlyList<ShanheRewardDefinition> RewardOffers,
    IReadOnlyList<ShanheNodeChoiceDefinition> NodeChoices, IReadOnlyList<string> CompletedNodeIds,
    ShanheBattleSetup? PendingBattleSetup, string StoryText, string EndingText)
{
    public string PlayerGeneralId { get; init; } = "";
    /// <summary>The immutable encounter and reward profile fixed when this battle was entered.</summary>
    public ShanheNodeDefinition? CurrentBattleNode { get; init; }
    public string PlayerCharacterId { get; init; } = "";
    private readonly IReadOnlyList<ShanheGuideBattleCompletion> _completedBattles = Array.Empty<ShanheGuideBattleCompletion>();
    public IReadOnlyList<ShanheGuideBattleCompletion> CompletedBattles
    {
        get => _completedBattles;
        init => _completedBattles = ShanheCampaignContent.Freeze(value);
    }
    public string? CurrentStoryEventName { get; init; }
    public IReadOnlyList<ShanheCombatantDefinition> RecruitedCompanions { get; init; } = Array.Empty<ShanheCombatantDefinition>();
    public int PlayerRank { get; init; } = 1;
    public bool RebirthUsed { get; init; }
    private readonly IReadOnlyList<ShanheCombatantDefinition> _startingCompanions = Array.Empty<ShanheCombatantDefinition>();
    public IReadOnlyList<ShanheCombatantDefinition> StartingCompanions
    {
        get => _startingCompanions;
        init => _startingCompanions = ShanheCampaignContent.Freeze(value.Select(ShanheCampaignContent.FreezeCombatant));
    }
    public IReadOnlyList<ShanheStartingCard> StartingCards { get; init; } = Array.Empty<ShanheStartingCard>();
    public IReadOnlyList<ShanheStartingCard> StartingEquipment { get; init; } = Array.Empty<ShanheStartingCard>();
    public int EncounterOrdinal { get; init; }
    public int ChapterNumber { get; init; }
    public string? ChapterTitle { get; init; }
    public ShanheBossRewardSummary? BossRewardSummary { get; init; }
    private readonly IReadOnlyList<ShanheRewardCategory> _rewardCategories = Array.Empty<ShanheRewardCategory>();
    /// <summary>Available categories before the run commits to one frozen candidate group.</summary>
    public IReadOnlyList<ShanheRewardCategory> RewardCategories
    {
        get => _rewardCategories;
        init => _rewardCategories = ShanheCampaignContent.Freeze(value);
    }
    private readonly IReadOnlyList<ShanheRewardDefinition> _openingSkillOffers = Array.Empty<ShanheRewardDefinition>();
    public IReadOnlyList<ShanheRewardDefinition> OpeningSkillOffers
    {
        get => _openingSkillOffers;
        init => _openingSkillOffers = ShanheCampaignContent.Freeze(value);
    }
    /// <summary>Finite free and paid refreshes left; check ShopPaidRefreshUnlimited for an uncapped paid allowance.</summary>
    public int ShopRefreshRemaining { get; init; }
    /// <summary>Additional free refreshes left, independent from the ordinary or membership paid allowance.</summary>
    public int ShopFreeRefreshRemaining { get; init; }
    public int ShopPaidRefreshRemaining { get; init; }
    /// <summary>Paid refreshes have no shop quota; every use still requires the published copper cost.</summary>
    public bool ShopPaidRefreshUnlimited { get; init; }
    public int ShopRefreshCost { get; init; }
    public int MarketChapterNumber { get; init; }
    /// <summary>A held tactic replaces purchased products in this active random shop.</summary>
    public bool ShopRestockOnPurchase { get; init; }
    /// <summary>Exact compensation for the currently published reward offer; zero outside it.</summary>
    public int RewardSkipGold { get; init; }
    public bool CanSkipReward => Phase == ShanheCampaignPhase.Reward && RewardSkipGold > 0;
    /// <summary>Acquired reward ids, retaining tactic names and their content provenance.</summary>
    public IReadOnlyList<string> TacticIds { get; init; } = Array.Empty<string>();
    /// <summary>Derived from this build, including purchases in an ongoing battle.</summary>
    [JsonIgnore]
    public IReadOnlyList<ShanheSchoolProgress> Schools { get; internal init; } = [];
    private readonly IReadOnlyList<ShanheShopItemSnapshot> _shopItems = Array.Empty<ShanheShopItemSnapshot>();
    /// <summary>All products at the current shop, including purchased and unavailable stock.</summary>
    public IReadOnlyList<ShanheShopItemSnapshot> ShopItems
    {
        get => _shopItems;
        init => _shopItems = Array.AsReadOnly(value.ToArray());
    }
}

public enum ShanheShopItemState { Available, Purchased, AlreadyOwned, InsufficientResources, NoSkillSlot, RewardLimitReached }

public sealed record ShanheShopItemSnapshot(
    string ChoiceId, string Name, string Description, int GoldCost, int HpCost,
    ShanheRewardDefinition? Reward, ShanheShopItemState State, bool CanAfford,
    bool RequiresSkillReplacement, long Revision)
{
    private readonly IReadOnlyList<string> _replaceableSkillIds = Array.Empty<string>();
    public bool CanPurchase => State == ShanheShopItemState.Available;
    public bool IsPurchased => State == ShanheShopItemState.Purchased;
    public bool IsAlreadyOwned => State == ShanheShopItemState.AlreadyOwned;
    public IReadOnlyList<string> ReplaceableSkillIds
    {
        get => _replaceableSkillIds;
        init => _replaceableSkillIds = Array.AsReadOnly(value.ToArray());
    }
}

public sealed record ShanheCampaignResult(bool Accepted, string? Error, long Revision, ShanheCampaignSnapshot State);

/// <summary>The campaign's own journal format. Individual battles retain their existing checkpoint format.</summary>
public static class ShanheCampaignJson
{
    internal const int MaximumJsonCharacters = 128 * 1024 * 1024;
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string Serialize(ShanheCampaignCheckpoint checkpoint)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);
        return SerializeValue(checkpoint);
    }

    public static ShanheCampaignCheckpoint Deserialize(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        if (json.Length > MaximumJsonCharacters) throw new ArgumentException("Campaign checkpoint is too large.", nameof(json));
        return JsonSerializer.Deserialize<ShanheCampaignCheckpoint>(json, Options) ?? throw new ArgumentException("Campaign checkpoint is empty.", nameof(json));
    }

    internal static string SerializeValue<T>(T value) => JsonSerializer.Serialize(value, Options);
}
