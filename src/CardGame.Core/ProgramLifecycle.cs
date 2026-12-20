namespace CardGame.Core;

/// <summary>Frozen public facts and parent identity for one configured lifecycle binding.</summary>
public sealed partial record ProgramSkillWindowContext(
    SkillProgramTriggerWindow Window,
    long ParentFrameId,
    int OwnerSeat,
    int? SourceSeat = null,
    int? TargetSeat = null,
    long? DamageFrameId = null,
    int Amount = 0,
    int OccurrenceIndex = 0,
    SkillProgramTriggerFacts? Facts = null,
    CardMovementBatchContext? MovementBatch = null,
    int? MovementIndex = null,
    int? ResumeCandidateIndex = null,
    ProgramCardUseContext? CardUse = null,
    JudgmentFinalizedContext? Judgment = null,
    ProgramJudgmentReplacementContext? JudgmentReplacement = null,
    HpChangeContext? HpChange = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ProgramTargetCommitContext? ProgramTarget { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? OptionalChooserSeat { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ActualUseTargetIdentity? ActualUseTarget { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public EarnedActualEndingBenefit? EarnedBenefit { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public PrepDiscardEndingPromise? PrepDiscardPromise { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ActualEndedTurnEquipmentContext? ActualEndedEquipment { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SlashTargetBenefitReceipt? SlashTargetBenefit { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SlashTargetPenaltyIdentity? SlashTargetPenalty { get; init; }
}

public sealed record ProgramSkillNumberBinding(string Name, int Value);
public sealed record ProgramTopReorder(
    IReadOnlyList<int> ViewedCardIds,
    IReadOnlyList<int> TopCardIds,
    IReadOnlyList<int> BottomCardIds,
    bool ChoosingBottom)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? RequiredTopCount { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ProgramPopulationTopReorder? Population { get; init; }
}
public sealed record ProgramRepeatedJudgment(
    string Reason, string ResultBind, IReadOnlyList<Suit> SuccessSuits, int CompletedCount,
    bool? LastMatched = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool CollectDistinctSuits { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int PreviousSuitMask { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SkillProgramClaimHandLimitExemption? ClaimHandLimitExemption { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ProgramRepeatedJudgmentClaimTurn? ClaimTurn { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ProgramRepeatedJudgmentFinalOutcome? FinalOutcome { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ProgramRepeatedJudgmentClaimReceipt? LastClaimReceipt { get; init; }
}
public sealed record ProgramAttackRangeCoverageBinding(string Name, int SubjectSeat, int BeforeCount, int AfterCount);
public sealed record ProgramMovementContinuation(int SubjectSeat, int BeforeCount, string? CoverageResultBind)
{
    internal RandomDeckEquipmentMovementReturn? RandomDeckEquipmentReturn { get; init; }
}

/// <summary>Private draft: no cards move until selection completes and a later node consumes the binding.</summary>
public sealed record ProgramOwnedCardSelection(
    int CardOwnerSeat,
    string ResultBind,
    int RequiredCount,
    IReadOnlyList<int> CandidateCardIds,
    IReadOnlyList<CardLocation> CandidateLocations,
    IReadOnlyList<int> SelectedCardIds,
    int MinimumCount = 0,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool AllowEarlyFinish = false);

/// <summary>
/// Private draft for holding another character's cards on their own general card.
/// The skill owner chooses among opaque hand slots and visible equipment; no card
/// moves until the hold completes, then all selected cards transfer together.
/// </summary>
public sealed record ProgramHoldCardSelection(
    int HolderSeat,
    int ChooserSeat,
    string ResultBind,
    int RequiredCount,
    IReadOnlyList<int> CandidateCardIds,
    IReadOnlyList<CardLocation> CandidateLocations,
    IReadOnlyList<int> SelectedCardIds,
    int MinimumCount = 0,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool AllowEarlyFinish = false)
{
    internal const string ChoicePrefix = "program-hold.frame-";

    internal IEnumerable<ProgramHoldCandidate> RemainingCandidates()
    {
        if (SelectedCardIds.Count >= RequiredCount)
            yield break;

        var selected = SelectedCardIds.ToHashSet();
        var handSlot = 0;
        for (var index = 0; index < CandidateCardIds.Count; index++)
        {
            var cardId = CandidateCardIds[index];
            if (selected.Contains(cardId))
                continue;

            var location = CandidateLocations[index];
            var inHand = location.Zone == CardZoneKind.Hand;
            yield return new(cardId, location, inHand ? ++handSlot : 0, inHand && ChooserSeat != HolderSeat);
        }
    }
}

internal readonly record struct ProgramHoldCandidate(int CardId, CardLocation Location, int HandSlot, bool Hidden)
{
    internal ChoiceId ChoiceId(long frameId, int picked) => Hidden
        ? new(FormattableString.Invariant($"{ProgramHoldCardSelection.ChoicePrefix}{frameId}.pick-{picked}.hand-slot-{HandSlot}"))
        : RecordedCardChoiceId(frameId, picked);

    internal ChoiceId RecordedCardChoiceId(long frameId, int picked) =>
        new(FormattableString.Invariant($"{ProgramHoldCardSelection.ChoicePrefix}{frameId}.pick-{picked}.card-{CardId}"));
}

/// <summary>
/// Private draft for revealing one of another character's hand cards after the
/// chooser has viewed the whole hand. Unlike the hold draft, choices carry the
/// real card identities because the viewing is the skill's own effect. An
/// optional suit filter and decline let 攻心-style reveals pick among eligible
/// cards or walk away without revealing anything.
/// </summary>
public sealed record ProgramRevealCardSelection(
    int HolderSeat,
    int ChooserSeat,
    string ResultBind,
    IReadOnlyList<int> CandidateCardIds,
    IReadOnlyList<int> EligibleCardIds,
    bool AllowDecline);

/// <summary>
/// Private, committed distribution progress. A decline is legal only before the first transfer;
/// after that, the frozen required count is an all-or-nothing continuation.
/// </summary>
public sealed record ProgramOwnedCardDistribution(
    int CardOwnerSeat,
    string SourceBind,
    int RequiredCount,
    IReadOnlyList<CardZoneKind> Zones,
    SkillProgramTargetKind TargetKind,
    bool AllowDeclineBeforeFirst,
    IReadOnlyList<int> GivenCardIds,
    IReadOnlyList<int> TargetSeats)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? ResultBind { get; init; }
}

/// <summary>Frozen sequential responders for one attack-range aid instruction.</summary>
public sealed partial record ProgramAttackRangeAid(
    int TargetSeat,
    IReadOnlyList<int> ResponderSeats,
    int ResponderIndex);

public sealed record ProgramChoiceResultBinding(string Name, string OptionId, int ChooserSeat)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? Number { get; init; }
}

public sealed record ProgramOptionChosenEvent(
    long FrameId, string SkillId, string BindingId, int OwnerSeat,
    string ResultBind, string OptionId, int ChooserSeat, string OptionLabel = "") : IGameEvent;

public sealed record ProgramPindianResultBinding(
    string Name,
    int SourceSeat,
    int OpponentSeat,
    int SourceRank,
    int OpponentRank,
    bool SourceWon,
    SkillProgramCardSetVisibility Visibility)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public long? NativePindianFrameId { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ForeignTurnPindianOrigin? ForeignTurnOrigin { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public PindianDiscardEntry? SourceDiscard { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public PindianDiscardEntry? OpponentDiscard { get; init; }
}

public sealed record ProgramSkillCardSetBinding(
    string Name,
    IReadOnlyList<int> CardIds,
    SkillProgramCardSetVisibility Visibility,
    IReadOnlyList<CardLocation> SourceLocations)
{
    /// <summary>Observes frozen entities without owning their Processing cleanup.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsReadOnlySnapshot { get; init; }
    /// <summary>The native judgment that supplied a result without handing off its physical card.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public long? ObservedJudgmentId { get; init; }
    internal bool IsEmptyJudgmentResult => ObservedJudgmentId is not null && IsReadOnlySnapshot &&
        CardIds.Count == 0 && SourceLocations.Count == 0 && FrozenRevealedSuit is null;
    private readonly IReadOnlyList<long?>? _sourceEntrySequences;
    /// <summary>The original physical residency, aligned with the bound source locations.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<long?>? SourceEntrySequences
    {
        get => _sourceEntrySequences;
        init => _sourceEntrySequences = value is null ? null : Array.AsReadOnly(value.ToArray());
    }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ProgramAcceptedCardMovement? AcceptedMovement { get; init; }
    /// <summary>Public suit frozen before a single-card transfer; remains readable if the card moves again.</summary>
    public Suit? FrozenRevealedSuit { get; init; }
    private IReadOnlyList<Suit>? _frozenSelectedSuits;
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<Suit>? FrozenSelectedSuits
    {
        get => _frozenSelectedSuits;
        init => _frozenSelectedSuits = value is null ? null : Array.AsReadOnly(value.ToArray());
    }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? SelectionActorSeat { get; init; }
}

public sealed record ProgramBoundCardGivenEvent(
    long FrameId,
    string SkillId,
    string BindingId,
    int OwnerSeat,
    int TargetSeat,
    int CardId) : IGameEvent;

public sealed record ProgramOwnedCardDistributedEvent(
    long FrameId,
    string SkillId,
    string BindingId,
    int OwnerSeat,
    int TargetSeat,
    int CardId,
    int DistributionIndex,
    int RequiredCount) : IGameEvent;

public sealed record ProgramAttackRangeAidStartedEvent(
    long FrameId,
    string SkillId,
    string BindingId,
    int OwnerSeat,
    int TargetSeat,
    IReadOnlyList<int> ResponderSeats) : IGameEvent;

public sealed record ProgramAttackRangeAidChoiceResolvedEvent(
    long FrameId,
    string SkillId,
    string BindingId,
    int OwnerSeat,
    int ResponderSeat,
    int TargetSeat,
    int? DiscardedWeaponCardId,
    IReadOnlyList<int> DrawnCardIds) : IGameEvent;

public sealed record ProgramDamageCardsClaimedEvent(
    long FrameId,
    string SkillId,
    string BindingId,
    int OwnerSeat,
    IReadOnlyList<int> CardIds) : IGameEvent;

public sealed record ProgramMovedCardsClaimedEvent(
    long FrameId,
    string SkillId,
    string BindingId,
    int OwnerSeat,
    int SourceSeat,
    int CardId) : IGameEvent;

public sealed record ProgramRandomHandCardsTakenEvent(
    long FrameId,
    string SkillId,
    string BindingId,
    int OwnerSeat,
    IReadOnlyList<int> TargetSeats,
    int CardCount) : IGameEvent;

/// <summary>
/// Public, desensitized result of taking one random card from every other living
/// character's declared areas. Only the participating seats and the total count are
/// published; hand cards stay opaque and public-area cards were already visible.
/// </summary>
public sealed record ProgramRandomCardsTakenFromCharactersEvent(
    long FrameId,
    string SkillId,
    string BindingId,
    int OwnerSeat,
    IReadOnlyList<int> SourceSeats,
    IReadOnlyList<CardZoneKind> Zones,
    int CardCount) : IGameEvent;

public sealed record ProgramOwnedZoneCardsDiscardedEvent(
    long FrameId,
    string SkillId,
    string BindingId,
    int OwnerSeat,
    IReadOnlyList<CardZoneKind> Zones,
    int CardCount) : IGameEvent;

public sealed record ProgramChainedStateSetEvent(
    long FrameId,
    string SkillId,
    string BindingId,
    int OwnerSeat,
    bool IsChained,
    int? TargetSeat = null) : IGameEvent;

/// <summary>A configured trigger opportunity frozen independently of reflection and legacy enums.</summary>
public sealed record ProgramTriggerCandidate(
    int OwnerSeat,
    string SkillId,
    string BindingId,
    string SkillInstanceId,
    string GameplayHash,
    int Priority,
    int OccurrenceIndex = 0);

public sealed record BeforeDamageProgramCandidate(
    ProgramTriggerCandidate Candidate,
    SkillProgramTriggerFacts Facts);

public enum BeforeDamageProgramContinuation
{
    Attack
}

/// <summary>
/// Frozen, ordered program opportunities before one pending damage application.
/// The continuation names engine mechanisms rather than any character or skill.
/// </summary>
public sealed partial record BeforeDamageProgramWindowFrame(
    long Id,
    long ParentFrameId,
    int SourceSeat,
    int TargetSeat,
    int Amount,
    DamageNature Nature,
    BeforeDamageProgramContinuation Continuation,
    IReadOnlyList<BeforeDamageProgramCandidate> Candidates,
    int CandidateIndex = 0,
    bool Prevented = false,
    int? RedirectedTargetSeat = null,
    ResolutionFrameStep Step = ResolutionFrameStep.ResolvingEffect)
    : ResolutionFrame(Id, ResolutionFrameKind.BeforeDamageProgramWindow, Step)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public long? ContinuationAttackResolutionId { get; init; }
}

public sealed record ProgramDamagePreventedEvent(
    long FrameId,
    string SkillId,
    string BindingId,
    int OwnerSeat,
    int? SourceSeat,
    int TargetSeat,
    int Amount) : IGameEvent;

/// <summary>
/// A detached program continuation while a freely interactive phase runs.
/// Keeping it outside ResolutionStack preserves the existing clean phase boundary.
/// </summary>
public sealed record ProgramPhaseSchedule(
    ProgramSkillFrame Frame,
    ProgramLifecycleTriggerWindowFrame? ParentFrame,
    TurnPhase Phase,
    SkillProgramPhaseContinuation Continuation)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ActualDiscardRecoveryPhaseKey? DiscardRecoveryReturnPhase { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DeferredTurnEndFrame? AfterTurnEndedReturn { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ProgramEndingPhaseReturn? EndingReturn { get; init; }
    // Only the existing Ending return is part of the public diagnostic shape.
    // A Play-ending insertion can suspend any active Play on this same link.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ProgramPhaseSchedule? SuspendedEndingReplay
    {
        get => SuspendedSchedule is { IsPartOfEndingPhaseInsertion: true } ? SuspendedSchedule : null;
        init => SuspendedSchedule = value;
    }

    internal ProgramPhaseSchedule? SuspendedSchedule { get; init; }
    internal ProgramAdditionalEndingPhaseReturn? AdditionalEndingReturn { get; init; }
    internal ActualDiscardRecoveryPhaseKey? StartedOwnTurnPlayPhase { get; init; }

    internal bool IsPartOfEndingReplay => EndingReturn is not null || SuspendedEndingReplay is not null;

    internal bool IsPartOfEndingPhaseInsertion => AdditionalEndingReturn is not null || IsPartOfEndingReplay;
}

public sealed record ProgramEndingPhaseReturn(TurnEndingBoundaryFrame Parent, TurnPhase PreviousPhase,
    ActualDiscardRecoveryPhaseKind PhaseKind, int DelayedEffects);

internal sealed record ProgramAdditionalEndingPhase(ProgramSkillFrame Source, TurnPhase Phase);
internal sealed record ProgramAdditionalEndingPhaseReturn(ActualDiscardRecoveryPhaseKey Ending,
    IReadOnlyList<ProgramAdditionalEndingPhase> Phases, int Index, long OccurrenceId,
    TurnPhase PreviousPhase, int DelayedEffects);

public enum ProgramLifecycleContinuation
{
    HappyPlanSettled = 42180,
    HappyGuardRemoved = 41980,
    CompleteActualSkippedPhase = 34200,
    MouGuoHuaiActualStart = 32000,
    ResumeHellAppearance = 40110,
    ResumeNativeDrawAttempt = 27570,
    ResumePindianCommitment = 924400,
    ResumeMitigatedDamageEnding = 923440,
    CompleteRoundEndingBoundary = 27545,
    ResumeActualPhaseEnd = 27269,
    ResumeAfterDeferredPrivateOffers = 7700,
    NormalTurnStart = 0, CompleteDrawPhase, CompletePlayPhase, CompleteAfterNormalDraw,
    CompleteDiscardPhase, EndTurnAfterDiscardPhase, CompleteGameStarting,
    ResumeCardDeclaration = 1600,
    ResumeParentProgram = 500, ResumeDyingEntry = 660,
    CompleteJudgmentPhaseStarting = 800, ResumeCharacterStateChange = 820, CompleteDrawPhaseEnded = 1140, ResumeDrawPhaseObligation = 3800, CompletePhaseHandDebtForcedEnd = 8007,
    RoundProgramsTurnStart = 8040,
    ResumeIdentityAppearance = 22203,
    BeiMiHuPreludeRound = 23200,
    BeiMiHuPreludeOwn = 23201,
    CompleteWeiluForcedPlayEnd = 24900,
    ResumeYanPuDyingExit = 26410
}

public enum TurnEndingBoundaryItemKind { Program, GiftRetention = 1460 }

/// <summary>One frozen, ordered item in the end-of-turn coordinator.</summary>
public sealed record TurnEndingBoundaryItem(
    TurnEndingBoundaryItemKind Kind,
    int Priority,
    string StableIdentity,
    ProgramTriggerCandidate? Candidate = null,
    SkillProgramTriggerFacts? Facts = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] long? RetentionId = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] int? RetentionOwnerSeat = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public EarnedActualEndingBenefit? EarnedBenefit { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public PrepDiscardEndingPromise? PrepDiscardPromise { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public FixedDistanceOneTurnGrant? FixedDistanceDebt { get; init; }
}

/// <summary>
/// Serializable end-of-turn cursor. Program bindings resume this one frame
/// without replaying earlier boundaries.
/// </summary>
public sealed record TurnEndingBoundaryFrame(
    long Id,
    int OwnerSeat,
    int TurnNumber,
    IReadOnlyList<TurnEndingBoundaryItem> Items,
    SkillProgramTriggerFacts Facts,
    int ItemIndex = 0,
    ResolutionFrameStep Step = ResolutionFrameStep.ResolvingEffect)
    : ResolutionFrame(Id, ResolutionFrameKind.TurnEndingBoundary, Step)
{
    internal IReadOnlyList<ProgramAdditionalEndingPhase>? AdditionalPhases { get; init; }
}

/// <summary>
/// Serializable play-phase-start cursor over frozen ordered program
/// opportunities from both the turn owner (own-scope triggers) and observers
/// (other-living-scope triggers).
/// </summary>
public sealed partial record PlayPhaseStartingBoundaryFrame(
    long Id,
    int OwnerSeat,
    IReadOnlyList<TurnEndingBoundaryItem> Items,
    SkillProgramTriggerFacts Facts,
    int ItemIndex = 0,
    ResolutionFrameStep Step = ResolutionFrameStep.ResolvingEffect)
    : ResolutionFrame(Id, ResolutionFrameKind.PlayPhaseStartingBoundary, Step)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ActualDiscardRecoveryPhaseKey? ScopedPlayPhase { get; init; }
}

public sealed partial record ProgramLifecycleTriggerWindowFrame(
    long Id,
    int OwnerSeat,
    SkillProgramTriggerWindow Window,
    IReadOnlyList<ProgramTriggerCandidate> Candidates,
    ProgramLifecycleContinuation Continuation,
    SkillProgramTriggerFacts Facts,
    bool SkipPlayPhaseAfterDraw = false,
    bool NormalDrawReplaced = false,
    int NormalDrawAdjustment = 0,
    int CandidateIndex = 0,
    ResolutionFrameStep Step = ResolutionFrameStep.ResolvingEffect)
    : ResolutionFrame(Id, ResolutionFrameKind.ProgramLifecycleTriggerWindow, Step)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public PhaseNamePredictionPhaseKey? PhaseNamePredictionPhase { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public long? IdentityAppearanceFrameId { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ZhuijiPlayPhaseKey? ZhuijiEndingPhase { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DeferredPrivateOfferDue? DeferredPrivateOffers { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? FrozenBaseDrawCount { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ProgramActualPhaseSubstitution? ActualPhaseSubstitution { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public long? ResumeDrawPhaseObligationFrameId { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? DrawPhaseEndedDelayedEffects { get; init; }
    public long? ResumeProgramFrameId { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ProgramTargetCommitContext? ProgramTarget { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public long? ResumeDyingFrameId { get; init; }

    public IReadOnlyDictionary<int, SkillProgramTriggerFacts>? ParticipantFacts { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, int>? FrozenFactionPopulation { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<ProgramPopulationMarkerGrant>? PopulationMarkerGrants { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public CharacterStateContinuation? CharacterStateContinuation { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? ResumeCardId { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public CardKind? ResumeCardKind { get; init; }
}

/// <summary>
/// Frozen ordered program opportunities owned by a character who has just died.
/// The killer is retained only as public event context so target policies can
/// exclude that seat without naming any concrete skill.
/// </summary>
public sealed record ProgramDeathTriggerWindowFrame(
    long Id,
    long DeathFrameId,
    int OwnerSeat,
    int? KillerSeat,
    IReadOnlyList<ProgramTriggerCandidate> Candidates,
    SkillProgramTriggerFacts Facts,
    int CandidateIndex = 0,
    ResolutionFrameStep Step = ResolutionFrameStep.ResolvingEffect)
    : ResolutionFrame(Id, ResolutionFrameKind.ProgramDeathTriggerWindow, Step);

/// <summary>Frozen killer-side death programs observed by living characters.</summary>
public sealed record ProgramKillTriggerWindowFrame(
    long Id,
    long DeathFrameId,
    int VictimSeat,
    int? KillerSeat,
    IReadOnlyList<ProgramTriggerCandidate> Candidates,
    IReadOnlyList<ProgramSkillWindowContext> Contexts,
    int CandidateIndex = 0,
    ResolutionFrameStep Step = ResolutionFrameStep.ResolvingEffect)
    : ResolutionFrame(Id, ResolutionFrameKind.ProgramDeathTriggerWindow, Step)
{
    public bool BeforeDeathCleanup { get; init; }
}

public sealed record ProgramBindingStartedEvent(
    long FrameId,
    string SkillId,
    string BindingId,
    string SkillInstanceId,
    int OwnerSeat,
    SkillProgramTriggerWindow Window) : IGameEvent;

public sealed record ProgramBindingResolvedEvent(
    long FrameId,
    string SkillId,
    string BindingId,
    string SkillInstanceId,
    int OwnerSeat,
    SkillProgramTriggerWindow Window,
    bool Activated,
    bool Completed) : IGameEvent;

public sealed record ProgramCardsRevealedEvent(
    long FrameId,
    string SkillId,
    string BindingId,
    int OwnerSeat,
    string Bind,
    IReadOnlyList<CardSnapshot> Cards) : IGameEvent;

public sealed record ProgramCategoryDiscardResolvedEvent(
    long FrameId,
    string SkillId,
    string BindingId,
    int OwnerSeat,
    int ChooserSeat,
    string SourceBind,
    string ResultBind,
    int? DiscardedCardId) : IGameEvent;

public sealed record ProgramTurnSkillsGrantedEvent(
    long FrameId,
    string SkillId,
    string BindingId,
    int OwnerSeat,
    IReadOnlyList<string> GrantedSkillIds) : IGameEvent
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? RecipientSeat { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? GrantSourceId { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SkillGrantTurnExpiry? TurnExpiry { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SkillGrantNextActualTurnStartExpiry? NextActualTurnStartExpiry { get; init; }
}

public sealed record ProgramTurnSkillGrantExpiredEvent(int RecipientSeat, string GrantId, string SkillId,
    string SkillInstanceId, string SourceId, SkillGrantTurnExpiry TurnExpiry) : IGameEvent;

public sealed record ProgramCardEffectNullifiedEvent(
    long FrameId,
    string SkillId,
    string BindingId,
    int OwnerSeat,
    int SourceSeat,
    long CardUseFrameId,
    CardKind CardKind) : IGameEvent;

public sealed record ProgramSelectedCardEffectsNullifiedEvent(
    long FrameId, string SkillId, string BindingId, int OwnerSeat, int SourceSeat,
    long CardUseFrameId, CardKind CardKind, IReadOnlyList<int> TargetSeats) : IGameEvent;

public sealed record ProgramCardSubsetSelectedEvent(
    long FrameId,
    string SkillId,
    string BindingId,
    string SourceBind,
    string ResultBind,
    IReadOnlyList<int> CardIds,
    int RankSum) : IGameEvent;

public sealed record ProgramPhaseScheduledEvent(
    long FrameId,
    string SkillId,
    string BindingId,
    int OwnerSeat,
    TurnPhase Phase,
    bool Started) : IGameEvent
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ActualDiscardRecoveryPhaseKind? RepeatedPhase { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool AdditionalEndingPhase { get; init; }
}

public sealed record ProgramNormalDrawAdjustedEvent(
    long FrameId,
    string SkillId,
    string BindingId,
    int OwnerSeat,
    int Adjustment,
    int TotalAdjustment) : IGameEvent;
