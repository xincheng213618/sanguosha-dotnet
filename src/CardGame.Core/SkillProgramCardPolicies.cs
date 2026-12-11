namespace CardGame.Core;

/// <summary>Card and turn rules supplied by an enabled program instance.</summary>
public enum SkillProgramCardPolicyKind
{
    MinimumHandLimit = 5410,
    MaximumOwnPlayCardUses = 5411,
    ShanheFenchaiJudgment = 5771,
    OwnRecoveryAmountBonus = 27920,
    OwnTurnFirstLostHpUses = 29050,
    OutgoingDistanceOne = 43000,
    ReverseDelayedJudgment = 43001,
    FirstRoundCardDamageBecomesMaximumHpLoss = 43002,
    BattleSlashCountMinimumResponses = 43003,
    BypassOtherParticipantArmor = 43004,
    DoubleArmorDamage = 43005,
    ReserveNextDamageAfterOffTurnHit = 43006,
    HellUnarmoredRemen = 40000, HellSlashIgnoreArmor = 40001, HellShiyouIntercept = 40050,
    ShenwuArmedSourceDamageBonus = 27700,
    ShenwuPoisonOnPeachWine = 27720,
    ShenwuPreviousEndHealthSlashTarget = 27721,
    ShenwuFirstTwoPlayCardsProhibitOthers = 27723,
    OtherParticipantDamageBecomesHpLoss = 20560,
    RoundGainedOtherSourceUse = 9085,
    BypassSlashLimitAgainstOutsideAttackRange = 7308,
    PrivateTopBasicRequest = 7600,
    DistanceOneToNotHigherHp = 7340, SlashExtraTargetsByLostHp = 7341,
    EquipmentSuitHandLimitAtMaxHp = 5900,
    AlcoholKingIdentityRank = 4902, ForeignTurnAlcoholUseProhibition = 4903,
    ClaimedEntitiesFaceDownUse = 4500,
    RandomRevealColorFireAttack = 4400, UnrespondableNullification = 4401,
    RevealFireAttackPayment = 4402,
    AlliedHarvestOnly = 4403,
    AlliedPeachGardenDoubleRecovery = 4404,
    VisibleTargetHandDuringTrick = 4405,
    DismantlementSelectionLimit = 4406,
    ClaimNullifiedTrick = 4407,
    CannotNullifyOwnOrdinaryTrick = 8102,
    // Value 0 prohibits all others; value 1 limits this policy to distance one.
    ProhibitOthersResponse = 5724,
    SlashMustTargetOverHpHandOwner = 5744,
    IgnoreUseDistanceBeforeDealingDamage = 3800,
    UnlimitedAlcoholUse = 3900,
    AdditionalAlcoholUses = 3901,
    AdditionalDrawTwoCards = 3902,
    HandLimitCardKindExemption = 3903,
    RoundFirstSlashAdditionalTargets = 3904,
    ProhibitEnemyDamageTrickResponse = 3905,
    ProhibitTargetOrdinaryTrickResponse = 3906,
    ExclusiveTurnPeachUse = 4001, ProhibitBlackTrickTarget = 4002,
    PindianOpponentRandomHand = 3100,
    PindianMaximumSlashClaim = 3101,
    PindianDiscardForMaximumDeck = 29700,
    RedirectOwnTurnFactionRecovery = 2700,
    SlashRangeFromEffectiveRank = 2100,
    PreventForeignEquipmentDiscard = 1980,
    IgnoreSlashUseDistanceBySuit = 1860,
    PreventEnteringChain = 1400,
    ProhibitPindianTarget = 1401,
    ProhibitDelayedTrickTarget = 1402,
    DrawFromBottom = 1420,
    FirstActualPlayUseDistanceUnlimited = 1340,
    PindianTopCardChoice = 1180,
    PindianRankBySuit = 1181,
    PindianRankBonus = 1182,
    ProhibitTarget = 0,
    IgnoreUseDistance,
    MinimumResponseCount,
    OfferSkipDiscard,
    ExcludeGlobalTarget,
    AttributeGlobalDamage,
    ClaimResolvedGlobalCard,
    RewriteSuit,
    VirtualEquipment,
    FactionResponseRequest,
    RescueRecoveryBonus,
    FactionHandLimitBonus,
    PreventTrickDamage,
    NullifyBlackSlashWithoutArmor,
    ProhibitNearbyTargetResponse,
    ProhibitTargetSlashResponseBySuit,
    PreventIncomingTrickDamage,
    MinimumResponseCountAsTarget = 17,
    MinimumSlashResponseAtDistanceOne = 8600,
    ProhibitTargetBySuit = 18,
    ExclusiveDyingPeachRescue = 550,
    BypassSlashLimitBySuit = 551,
    NextCardUnlimitedAfterNonLockedSkill = 500,
    ForceChained = 450,
    ChainedHandLimitAura = 451,
    MarkerTurnBonuses = 452,
    WoundedPopulationBonuses = 453,
    WoundedInRangeHandLimitPenalty = 454,
    DamageBecomesHpLoss = 600,
    ForeignPublicPileSlash = 781,
    OwnPublicPileSlashAboveHp = 782,
    PindianClaim = 784,
    PindianClaimAllWhenSourceWins = 785,
    ConvertedSlashSameColorResponseOnly = 786,
    IgnoreTurnObtainedHandCardsForDiscard = 1000,
    NullifyBlackSlashByCurrentHp = 6602, ProhibitBlackSlashResponseByCurrentHand = 6603,
    DyingSelfRescueOnly = 6604,
    DyingPeachRescueMaximumDistance = 6605,
    StopUsingAfterTrickOrHpCount = 20600,
    XiaHuiBlackHandAndGainedEntityRestrictions = 22400,
    OtherWuTreatedWoundedDuringOwnTurn = 27330,
    EmptyHandDamageTakenBonus = 27332,
    BlackSlashIgnoresArmorBothDirections = 27350,
    EmptyWeaponStoneAxe = 27482,
    OtherWuTreatedWoundedForCanshi = 80400
}

public enum SkillProgramPeachRecoveryScope { NativePeach = 0 }

public sealed partial record SkillProgramCardPolicy(
    string Id,
    SkillProgramCardPolicyKind Kind,
    IReadOnlyList<CardKind> CardKinds,
    IReadOnlyList<CardKind> RequiredCardKinds,
    int Value,
    Suit? InputSuit,
    Suit? OutputSuit,
    SkillProgramCondition Condition,
    string? FactionId = null,
    Role? OwnerRole = null)
{
    public int DiscardCost { get; init; }
    public int ProviderDrawCount { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? MaximumRecoveryOrdinal { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public bool? UseIncomingResponseDistance { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public bool? IncludeNonTargetResponders { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SkillProgramPeachRecoveryScope? PeachRecoveryScope { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public bool? BeforePhaseEntry { get; init; }
}
