using System.Collections.ObjectModel;
using System.Reflection;

namespace CardGame.Core;

// Fixed insertion points in shared engine pipelines. Each phase replaces a
// hand-maintained per-general call chain: modules register next to their own
// implementation and the engine dispatches in explicit order, so adding a
// general never edits the central pipeline again.
internal enum ProgramPipelinePhase
{
    IncludeTriggerCandidate,
    CollectIssuedCardTrigger,
    CaptureVirtualDuelLegacy,
    ReturnCompletedProgramBinding,
    PreparePlayPhaseDecision,
    ForcedPlayHandSelection,
    FilterPlayPhaseActions,
    ContinueDetachedProgramBinding,
    UnissuedTurnStartObligation,
    ObservesResponseUseCompletion,
    CardEntitySkillLabel,
    CardSkillMarkProjection,
    SelectDiscardBatchIndexes,
    HealthChangeSubject,
    CaptureHealthChange,
    IncludeHealthChangeCandidates,
    IncludeNativeDrawCandidates,
    SlashTargetDuelSource,
    IssuedTriggerCandidate,
    RumoEntry,
    RumoOrigin,
    VirtualEquipment,
    ActualPhaseSkipped,
    LifecycleWindowCompleted,
    AppendTurnEndingItems,
    ResumeScheduledPhase,
    CancelScheduledPhase,
    ParticipantPrompt,
    ParticipantHostState,
    CollectMovementCandidates,
    BeforeNullificationFinished,
    ExcludeOrdinaryMovementCandidate,
    CreateMovementContext,
    IsProgramMovementSettlement,
    SelectLegacyMovementIndexes,
    SelectLegacyDiscardIndexes,
    BeginMovementBatch,
    ObserveCommittedMovement,
    CaptureMovementBatchFacts,
    CompleteMovementBatch,
    HasMovementFollowUp,
    AdvanceMovementFollowUp,
    HandCardProjection,
    AppendNumericRuleContributions,
    ReturnBaguaResponse,
    RequiresVirtualSlashAction,
    TryBeginProgramInvocation,
    FieldEquipmentRepresentation,
    BeforeTurnPreludeWork,
    BeforeTurnPreludeOpened,
    IncludeDamageTriggerCandidates,
    BindSlashAllowanceToPlayPhase,
    ProhibitCounterspellResponse,
    CanOpenNativeCardUseCompletedTrigger,
    OpenNativeCardUseCompletedTrigger,
    CanOpenNativeCardTargetsFinalizedTrigger,
    OpenNativeCardTargetsFinalizedTrigger
}

// Register next to the owning implementation with an explicit order; orders are
// unique per phase and reproduce the previous central call sequence.
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
internal sealed class ProgramPipelineHookAttribute(ProgramPipelinePhase phase, int order) : Attribute
{
    internal ProgramPipelinePhase Phase { get; } = phase;
    internal int Order { get; } = order;
}

internal delegate IReadOnlyList<ProgramTriggerCandidate> ProgramTriggerCandidateIncluder(
    CharacterState owner, SkillProgramTriggerWindow window, IReadOnlyList<ProgramTriggerCandidate> candidates);
internal delegate void ProgramDamageTriggerCandidateIncluder(
    GameEngine.IDamageAttempt attack, SkillProgramTriggerWindow window, List<DamageTriggerCandidate> candidates);
internal delegate void ProgramIssuedCardTriggerCollector(
    CardActionContext action, SkillProgramTriggerWindow window, List<ProgramCardTriggerCandidate> result);
internal delegate void ProgramMovementCandidateCollector(
    CardMovementBatchContext batch, List<ProgramTriggerCandidate> result);
internal delegate void ProgramVirtualDuelLegacyCapture(ProgramSkillFrame frame, int sourceSeat, int targetSeat);
internal delegate bool ProgramCompletedBindingReturn(ProgramSkillFrame frame, bool completed);
internal delegate void ProgramPlayPhaseDecisionPreparation(CharacterState actor);
internal delegate ForcedHandSelectionSnapshot? ProgramForcedHandSelectionProvider(int seat);
internal delegate IReadOnlyList<LegalAction> ProgramPlayPhaseActionFilter(CharacterState actor, IReadOnlyList<LegalAction> actions);
internal delegate bool ProgramDetachedBindingContinuation(ProgramSkillFrame frame);
internal delegate bool ProgramTurnStartObligationProbe(int seat);
internal delegate void ProgramBeforeTurnPreludeOpened(int upcomingOwnerSeat, long preludeId);
internal delegate bool ProgramResponseUseCompletionObservation(CardActionContext action);
internal delegate string? ProgramCardEntitySkillLabelProvider(int cardId);
internal delegate void ProgramCardSkillMarkProjection(int cardId, ref CardSkillMarkProjection projection);
internal delegate int[]? ProgramDiscardBatchIndexSelector(
    CardMovementBatchContext batch, ProgramTriggerCandidate candidate, ProgramInstructionFeatures features);

internal delegate bool ProgramHealthChangeSubject(int targetSeat);
internal delegate void ProgramHealthChangeCapture(HpChangeContext change);
internal delegate IReadOnlyList<ProgramTriggerCandidate> ProgramHealthCandidateIncluder(HpChangeContext change, IReadOnlyList<ProgramTriggerCandidate> candidates);
internal delegate IReadOnlyList<ProgramTriggerCandidate> ProgramNativeDrawCandidateIncluder(int recipientSeat, IReadOnlyList<ProgramTriggerCandidate> candidates);
internal delegate CardUseEffectSource? ProgramSlashTargetDuelSource(CardUseFrame use, int targetSeat);
internal delegate bool ProgramIssuedTriggerCandidate(ProgramTriggerCandidate candidate, ProgramSkillWindowContext context);
internal delegate bool ProgramRumoEntryClaim(ProgramSkillFrame frame);
internal delegate bool ProgramRumoOriginClaim(long id, CardConversionSource source, string hash);
internal delegate CardKind? ProgramVirtualEquipmentProvider(int seat, EquipmentSlot slot);
internal delegate PendingDecision? ProgramParticipantPromptProvider(PendingDecision issued, int actorSeat);
internal delegate ParticipantPromptHostState? ProgramParticipantHostStateProvider();

internal delegate bool ProgramOrdinaryMovementExclusion(ProgramTriggerCandidate candidate, SkillProgramTrigger trigger);
internal delegate ProgramSkillWindowContext? ProgramMovementContextProvider(CardsMovedTriggerWindowFrame frame, ProgramTriggerCandidate candidate);
internal delegate bool ProgramMovementSettlementProbe(ProgramSkillFrame frame, CardMovementBatchContext batch);
internal delegate int[]? ProgramLegacyMovementIndexSelector(CardMovementBatchContext batch, ProgramTriggerCandidate candidate, SkillProgramTrigger trigger, CardLocation location);
internal delegate int[]? ProgramLegacyDiscardIndexSelector(CardMovementBatchContext batch, ProgramTriggerCandidate candidate, SkillProgramTrigger trigger);
internal delegate void ProgramMovementBatchStart(CardMovementBatchBuilder batch);
internal delegate void ProgramCommittedMovementObservation(CardMovementBatchBuilder batch, CardMovementRecord movement);
internal delegate void ProgramMovementBatchFactCapture(CardMovementBatchBuilder batch, IReadOnlyList<CardMovementRecord> movements);
internal delegate CardMovementBatchContext ProgramMovementBatchCompletion(CardMovementBatchBuilder batch, CardMovementBatchContext completed);
internal delegate CardSnapshot ProgramHandCardProjection(CharacterState owner, Card card, CardSnapshot snapshot);

// Static metadata only; delegates are bound once per engine and never shared.
internal sealed class ProgramPipelineHookCatalog
{
    internal sealed record Registration(MethodInfo Method, Type DelegateType, int Order);

    private static readonly Dictionary<ProgramPipelinePhase, (Type DelegateType, Type[] Parameters, Type ReturnType)> Contracts =
        new()
        {
            [ProgramPipelinePhase.HandCardProjection] = (typeof(ProgramHandCardProjection),
                [typeof(CharacterState), typeof(Card), typeof(CardSnapshot)], typeof(CardSnapshot)),
            [ProgramPipelinePhase.BeginMovementBatch] = (typeof(ProgramMovementBatchStart), [typeof(CardMovementBatchBuilder)], typeof(void)),
            [ProgramPipelinePhase.ObserveCommittedMovement] = (typeof(ProgramCommittedMovementObservation), [typeof(CardMovementBatchBuilder), typeof(CardMovementRecord)], typeof(void)),
            [ProgramPipelinePhase.CaptureMovementBatchFacts] = (typeof(ProgramMovementBatchFactCapture), [typeof(CardMovementBatchBuilder), typeof(IReadOnlyList<CardMovementRecord>)], typeof(void)),
            [ProgramPipelinePhase.CompleteMovementBatch] = (typeof(ProgramMovementBatchCompletion), [typeof(CardMovementBatchBuilder), typeof(CardMovementBatchContext)], typeof(CardMovementBatchContext)),
            [ProgramPipelinePhase.HasMovementFollowUp] = (typeof(Func<CardMovementBatchContext, bool>), [typeof(CardMovementBatchContext)], typeof(bool)),
            [ProgramPipelinePhase.AdvanceMovementFollowUp] = (typeof(Func<CardsMovedTriggerWindowFrame, bool>), [typeof(CardsMovedTriggerWindowFrame)], typeof(bool)),
            [ProgramPipelinePhase.ExcludeOrdinaryMovementCandidate] = (typeof(ProgramOrdinaryMovementExclusion), [typeof(ProgramTriggerCandidate), typeof(SkillProgramTrigger)], typeof(bool)),
            [ProgramPipelinePhase.CreateMovementContext] = (typeof(ProgramMovementContextProvider), [typeof(CardsMovedTriggerWindowFrame), typeof(ProgramTriggerCandidate)], typeof(ProgramSkillWindowContext)),
            [ProgramPipelinePhase.IsProgramMovementSettlement] = (typeof(ProgramMovementSettlementProbe), [typeof(ProgramSkillFrame), typeof(CardMovementBatchContext)], typeof(bool)),
            [ProgramPipelinePhase.SelectLegacyMovementIndexes] = (typeof(ProgramLegacyMovementIndexSelector), [typeof(CardMovementBatchContext), typeof(ProgramTriggerCandidate), typeof(SkillProgramTrigger), typeof(CardLocation)], typeof(int[])),
            [ProgramPipelinePhase.SelectLegacyDiscardIndexes] = (typeof(ProgramLegacyDiscardIndexSelector), [typeof(CardMovementBatchContext), typeof(ProgramTriggerCandidate), typeof(SkillProgramTrigger)], typeof(int[])),
            [ProgramPipelinePhase.IncludeTriggerCandidate] = (typeof(ProgramTriggerCandidateIncluder),
                [typeof(CharacterState), typeof(SkillProgramTriggerWindow), typeof(IReadOnlyList<ProgramTriggerCandidate>)],
                typeof(IReadOnlyList<ProgramTriggerCandidate>)),
            [ProgramPipelinePhase.IncludeDamageTriggerCandidates] = (typeof(ProgramDamageTriggerCandidateIncluder),
                [typeof(GameEngine.IDamageAttempt), typeof(SkillProgramTriggerWindow), typeof(List<DamageTriggerCandidate>)],
                typeof(void)),
            [ProgramPipelinePhase.BindSlashAllowanceToPlayPhase] = (typeof(Func<ProgramSkillFrame, bool>),
                [typeof(ProgramSkillFrame)], typeof(bool)),
            [ProgramPipelinePhase.ProhibitCounterspellResponse] = (typeof(Func<NativeResponseQuery, bool>),
                [typeof(NativeResponseQuery)], typeof(bool)),
            [ProgramPipelinePhase.CollectIssuedCardTrigger] = (typeof(ProgramIssuedCardTriggerCollector),
                [typeof(CardActionContext), typeof(SkillProgramTriggerWindow), typeof(List<ProgramCardTriggerCandidate>)],
                typeof(void)),
            [ProgramPipelinePhase.CanOpenNativeCardUseCompletedTrigger] = (typeof(Func<CardActionContext, bool>),
                [typeof(CardActionContext)], typeof(bool)),
            [ProgramPipelinePhase.OpenNativeCardUseCompletedTrigger] = (typeof(Action<ProgramCardTriggerWindowFrame>),
                [typeof(ProgramCardTriggerWindowFrame)], typeof(void)),
            [ProgramPipelinePhase.CanOpenNativeCardTargetsFinalizedTrigger] = (typeof(Func<CardActionContext, bool>),
                [typeof(CardActionContext)], typeof(bool)),
            [ProgramPipelinePhase.OpenNativeCardTargetsFinalizedTrigger] = (typeof(Action<ProgramCardTriggerWindowFrame>),
                [typeof(ProgramCardTriggerWindowFrame)], typeof(void)),
            [ProgramPipelinePhase.CollectMovementCandidates] = (typeof(ProgramMovementCandidateCollector),
                [typeof(CardMovementBatchContext), typeof(List<ProgramTriggerCandidate>)], typeof(void)),
            [ProgramPipelinePhase.CaptureVirtualDuelLegacy] = (typeof(ProgramVirtualDuelLegacyCapture),
                [typeof(ProgramSkillFrame), typeof(int), typeof(int)], typeof(void)),
            [ProgramPipelinePhase.ReturnCompletedProgramBinding] = (typeof(ProgramCompletedBindingReturn),
                [typeof(ProgramSkillFrame), typeof(bool)], typeof(bool)),
            [ProgramPipelinePhase.PreparePlayPhaseDecision] = (typeof(ProgramPlayPhaseDecisionPreparation),
                [typeof(CharacterState)], typeof(void)),
            [ProgramPipelinePhase.ForcedPlayHandSelection] = (typeof(ProgramForcedHandSelectionProvider),
                [typeof(int)], typeof(ForcedHandSelectionSnapshot)),
            [ProgramPipelinePhase.FilterPlayPhaseActions] = (typeof(ProgramPlayPhaseActionFilter),
                [typeof(CharacterState), typeof(IReadOnlyList<LegalAction>)], typeof(IReadOnlyList<LegalAction>)),
            [ProgramPipelinePhase.ContinueDetachedProgramBinding] = (typeof(ProgramDetachedBindingContinuation),
                [typeof(ProgramSkillFrame)], typeof(bool)),
            [ProgramPipelinePhase.UnissuedTurnStartObligation] = (typeof(ProgramTurnStartObligationProbe),
                [typeof(int)], typeof(bool)),
            [ProgramPipelinePhase.BeforeTurnPreludeWork] = (typeof(ProgramTurnStartObligationProbe),
                [typeof(int)], typeof(bool)),
            [ProgramPipelinePhase.BeforeTurnPreludeOpened] = (typeof(ProgramBeforeTurnPreludeOpened),
                [typeof(int), typeof(long)], typeof(void)),
            [ProgramPipelinePhase.ObservesResponseUseCompletion] = (typeof(ProgramResponseUseCompletionObservation),
                [typeof(CardActionContext)], typeof(bool)),
            [ProgramPipelinePhase.RequiresVirtualSlashAction] = (typeof(Func<int, bool>), [typeof(int)], typeof(bool)),
            [ProgramPipelinePhase.CardEntitySkillLabel] = (typeof(ProgramCardEntitySkillLabelProvider),
                [typeof(int)], typeof(string)),
            [ProgramPipelinePhase.CardSkillMarkProjection] = (typeof(ProgramCardSkillMarkProjection),
                [typeof(int), typeof(CardSkillMarkProjection).MakeByRefType()], typeof(void)),
            [ProgramPipelinePhase.SelectDiscardBatchIndexes] = (typeof(ProgramDiscardBatchIndexSelector),
                [typeof(CardMovementBatchContext), typeof(ProgramTriggerCandidate), typeof(ProgramInstructionFeatures)],
                typeof(int[])),
            [ProgramPipelinePhase.HealthChangeSubject] = (typeof(ProgramHealthChangeSubject),
                [typeof(int)], typeof(bool)),
            [ProgramPipelinePhase.CaptureHealthChange] = (typeof(ProgramHealthChangeCapture),
                [typeof(HpChangeContext)], typeof(void)),
            [ProgramPipelinePhase.IncludeHealthChangeCandidates] = (typeof(ProgramHealthCandidateIncluder),
                [typeof(HpChangeContext), typeof(IReadOnlyList<ProgramTriggerCandidate>)], typeof(IReadOnlyList<ProgramTriggerCandidate>)),
            [ProgramPipelinePhase.IncludeNativeDrawCandidates] = (typeof(ProgramNativeDrawCandidateIncluder),
                [typeof(int), typeof(IReadOnlyList<ProgramTriggerCandidate>)], typeof(IReadOnlyList<ProgramTriggerCandidate>)),
            [ProgramPipelinePhase.SlashTargetDuelSource] = (typeof(ProgramSlashTargetDuelSource),
                [typeof(CardUseFrame), typeof(int)], typeof(CardUseEffectSource)),
            [ProgramPipelinePhase.IssuedTriggerCandidate] = (typeof(ProgramIssuedTriggerCandidate),
                [typeof(ProgramTriggerCandidate), typeof(ProgramSkillWindowContext)], typeof(bool)),
            [ProgramPipelinePhase.ActualPhaseSkipped] = (typeof(Func<ProgramActualPhaseSkipContext, bool>),
                [typeof(ProgramActualPhaseSkipContext)], typeof(bool)),
            [ProgramPipelinePhase.LifecycleWindowCompleted] = (typeof(Func<ProgramLifecycleTriggerWindowFrame, bool>),
                [typeof(ProgramLifecycleTriggerWindowFrame)], typeof(bool)),
            [ProgramPipelinePhase.BeforeNullificationFinished] = (typeof(Func<NullificationWindowFrame, bool>),
                [typeof(NullificationWindowFrame)], typeof(bool)),
            [ProgramPipelinePhase.ReturnBaguaResponse] = (typeof(Func<NativeOwners.CardAttackHandle, bool, bool>),
                [typeof(NativeOwners.CardAttackHandle), typeof(bool)], typeof(bool)),
            [ProgramPipelinePhase.TryBeginProgramInvocation] = (typeof(Func<long, bool>), [typeof(long)], typeof(bool)),
            [ProgramPipelinePhase.AppendTurnEndingItems] = (typeof(Action<List<TurnEndingBoundaryItem>>),
                [typeof(List<TurnEndingBoundaryItem>)], typeof(void)),
            [ProgramPipelinePhase.AppendNumericRuleContributions] = (typeof(Action<int, SkillRuleQuery, List<RuleQueryContribution>>),
                [typeof(int), typeof(SkillRuleQuery), typeof(List<RuleQueryContribution>)], typeof(void)),
            [ProgramPipelinePhase.ResumeScheduledPhase] = (typeof(Func<bool>), [], typeof(bool)),
            [ProgramPipelinePhase.CancelScheduledPhase] = (typeof(Func<bool>), [], typeof(bool)),
            [ProgramPipelinePhase.RumoEntry] = (typeof(ProgramRumoEntryClaim),
                [typeof(ProgramSkillFrame)], typeof(bool)),
            [ProgramPipelinePhase.RumoOrigin] = (typeof(ProgramRumoOriginClaim),
                [typeof(long), typeof(CardConversionSource), typeof(string)], typeof(bool)),
            [ProgramPipelinePhase.VirtualEquipment] = (typeof(ProgramVirtualEquipmentProvider),
                [typeof(int), typeof(EquipmentSlot)], typeof(CardKind?)),
            [ProgramPipelinePhase.FieldEquipmentRepresentation] = (typeof(Func<int, FieldEquipmentRepresentation?>),
                [typeof(int)], typeof(FieldEquipmentRepresentation?)),
            [ProgramPipelinePhase.ParticipantPrompt] = (typeof(ProgramParticipantPromptProvider),
                [typeof(PendingDecision), typeof(int)], typeof(PendingDecision)),
            [ProgramPipelinePhase.ParticipantHostState] = (typeof(ProgramParticipantHostStateProvider),
                [], typeof(ParticipantPromptHostState))
        };

    internal IReadOnlyDictionary<ProgramPipelinePhase, IReadOnlyList<Registration>> Phases { get; }

    private ProgramPipelineHookCatalog(
        Dictionary<ProgramPipelinePhase, SortedDictionary<int, Registration>> phases)
    {
        Phases = new ReadOnlyDictionary<ProgramPipelinePhase, IReadOnlyList<Registration>>(
            phases.ToDictionary(pair => pair.Key,
                pair => (IReadOnlyList<Registration>)Array.AsReadOnly(pair.Value.Values.ToArray())));
    }

    internal static ProgramPipelineHookCatalog Discover(IEnumerable<MethodInfo> methods)
    {
        var phases = Enum.GetValues<ProgramPipelinePhase>().ToDictionary(phase => phase,
            _ => new SortedDictionary<int, Registration>());
        foreach (var method in methods.Where(method => method is null ||
                     method.IsDefined(typeof(ProgramPipelineHookAttribute), inherit: true))
                     .OrderBy(method => method.DeclaringType?.FullName, StringComparer.Ordinal)
                     .ThenBy(method => method.Name, StringComparer.Ordinal))
        {
            foreach (var attribute in method.GetCustomAttributes<ProgramPipelineHookAttribute>())
            {
                var contract = Contracts[attribute.Phase];
                ValidateSignature(method, contract);
                if (!Enum.IsDefined(attribute.Phase) || attribute.Order <= 0)
                    throw new InvalidOperationException(
                        $"Pipeline hook '{method.Name}' requires a valid phase and positive explicit order.");
                if (!phases[attribute.Phase].TryAdd(attribute.Order, new Registration(method, contract.DelegateType, attribute.Order)))
                    throw new InvalidOperationException($"Duplicate pipeline hook order '{attribute.Phase}:{attribute.Order}'.");
            }
        }
        foreach (var (phase, registrations) in phases)
            if (registrations.Count == 0 && phase is not
                (ProgramPipelinePhase.VirtualEquipment or ProgramPipelinePhase.ParticipantPrompt or ProgramPipelinePhase.ParticipantHostState or
                 ProgramPipelinePhase.CanOpenNativeCardUseCompletedTrigger or ProgramPipelinePhase.OpenNativeCardUseCompletedTrigger or
                 ProgramPipelinePhase.CanOpenNativeCardTargetsFinalizedTrigger or ProgramPipelinePhase.OpenNativeCardTargetsFinalizedTrigger))
                throw new InvalidOperationException($"Pipeline hook phase '{phase}' has no registrations.");
        ValidateNativeCardWindow(ProgramPipelinePhase.CanOpenNativeCardUseCompletedTrigger, ProgramPipelinePhase.OpenNativeCardUseCompletedTrigger);
        ValidateNativeCardWindow(ProgramPipelinePhase.CanOpenNativeCardTargetsFinalizedTrigger, ProgramPipelinePhase.OpenNativeCardTargetsFinalizedTrigger);
        return new(phases);

        void ValidateNativeCardWindow(ProgramPipelinePhase qualificationPhase, ProgramPipelinePhase openingPhase)
        {
            var qualifications = phases[qualificationPhase];
            var openings = phases[openingPhase];
            if (!qualifications.Keys.SequenceEqual(openings.Keys) || qualifications.Any(pair =>
                    pair.Value.Method.DeclaringType != openings[pair.Key].Method.DeclaringType))
                throw new InvalidOperationException("A native card window trigger needs a qualification and an opening in the same module and order.");
        }
    }

    private static void ValidateSignature(MethodInfo method, (Type DelegateType, Type[] Parameters, Type ReturnType) contract)
    {
        if (method.IsStatic && !ProgramRuntimeModuleCatalog.IsDeclaredStaticHandler(method) || method.IsGenericMethod || method.ContainsGenericParameters ||
            method.ReturnType != contract.ReturnType)
            throw InvalidSignature(method);
        var parameters = method.GetParameters();
        if (parameters.Length != contract.Parameters.Length)
            throw InvalidSignature(method);
        for (var index = 0; index < parameters.Length; index++)
            if (parameters[index].ParameterType != contract.Parameters[index] ||
                parameters[index].IsOptional || parameters[index].IsIn || parameters[index].IsOut ||
                parameters[index].GetCustomAttribute<ParamArrayAttribute>() is not null)
                throw InvalidSignature(method);
    }

    private static InvalidOperationException InvalidSignature(MethodInfo method) =>
        new($"Pipeline hook '{method.DeclaringType?.Name}.{method.Name}' does not match its phase contract signature.");
}

// Bound once per engine; every dispatcher keeps the semantics of the pipeline
// position it replaced (fold, first-hit, or ordered fan-out).
internal sealed class ProgramPipelineHooks
{
    private readonly ProgramMovementBatchStart[] _beginMovementBatch;
    private readonly ProgramCommittedMovementObservation[] _observeCommittedMovement;
    private readonly ProgramMovementBatchFactCapture[] _captureMovementBatchFacts;
    private readonly ProgramMovementBatchCompletion[] _completeMovementBatch;
    private readonly Func<CardMovementBatchContext, bool>[] _hasMovementFollowUp;
    private readonly Func<CardsMovedTriggerWindowFrame, bool>[] _advanceMovementFollowUp;
    private readonly ProgramOrdinaryMovementExclusion[] _excludeOrdinaryMovementCandidate;
    private readonly ProgramMovementContextProvider[] _createMovementContext;
    private readonly ProgramMovementSettlementProbe[] _isProgramMovementSettlement;
    private readonly ProgramLegacyMovementIndexSelector[] _selectLegacyMovementIndexes;
    private readonly ProgramLegacyDiscardIndexSelector[] _selectLegacyDiscardIndexes;
    private readonly ProgramTriggerCandidateIncluder[] _includeTriggerCandidate;
    private readonly ProgramIssuedCardTriggerCollector[] _collectIssuedCardTrigger;
    private readonly Dictionary<int, (Func<CardActionContext, bool> Qualifies, Action<ProgramCardTriggerWindowFrame> Open)>
        _nativeCardUseCompletedTriggers, _nativeCardTargetsFinalizedTriggers;
    private readonly ProgramMovementCandidateCollector[] _collectMovementCandidates;
    private readonly ProgramVirtualDuelLegacyCapture[] _captureVirtualDuelLegacy;
    private readonly ProgramCompletedBindingReturn[] _returnCompletedProgramBinding;
    private readonly ProgramPlayPhaseDecisionPreparation[] _preparePlayPhaseDecision;
    private readonly ProgramForcedHandSelectionProvider[] _forcedPlayHandSelection;
    private readonly ProgramPlayPhaseActionFilter[] _filterPlayPhaseActions;
    private readonly ProgramDetachedBindingContinuation[] _continueDetachedProgramBinding;
    private readonly ProgramTurnStartObligationProbe[] _unissuedTurnStartObligation;
    private readonly ProgramTurnStartObligationProbe[] _beforeTurnPreludeWork;
    private readonly ProgramBeforeTurnPreludeOpened[] _beforeTurnPreludeOpened;
    private readonly ProgramResponseUseCompletionObservation[] _observesResponseUseCompletion;
    private readonly Func<int, bool>[] _requiresVirtualSlashAction;
    private readonly ProgramCardEntitySkillLabelProvider[] _cardEntitySkillLabel;
    private readonly ProgramCardSkillMarkProjection[] _cardSkillMarkProjection;
    private readonly ProgramHandCardProjection[] _handCardProjection;
    private readonly ProgramDiscardBatchIndexSelector[] _selectDiscardBatchIndexes;

    private readonly ProgramHealthChangeSubject[] _healthChangeSubject;
    private readonly ProgramHealthChangeCapture[] _captureHealthChange;
    private readonly ProgramHealthCandidateIncluder[] _includeHealthChangeCandidates;
    private readonly ProgramNativeDrawCandidateIncluder[] _includeNativeDrawCandidates;
    private readonly ProgramDamageTriggerCandidateIncluder[] _includeDamageTriggerCandidates;
    private readonly Func<ProgramSkillFrame, bool>[] _bindSlashAllowanceToPlayPhase;
    private readonly Func<NativeResponseQuery, bool>[] _prohibitCounterspellResponse;
    private readonly ProgramSlashTargetDuelSource[] _slashTargetDuelSource;
    private readonly ProgramIssuedTriggerCandidate[] _issuedTriggerCandidate;
    private readonly ProgramRumoEntryClaim[] _rumoEntry;
    private readonly ProgramRumoOriginClaim[] _rumoOrigin;
    private readonly Func<ProgramActualPhaseSkipContext, bool>[] _actualPhaseSkipped;
    private readonly Func<ProgramLifecycleTriggerWindowFrame, bool>[] _lifecycleWindowCompleted;
    private readonly Func<NullificationWindowFrame, bool>[] _beforeNullificationFinished;
    private readonly Func<NativeOwners.CardAttackHandle, bool, bool>[] _returnBaguaResponse;
    private readonly Func<long, bool>[] _tryBeginProgramInvocation;
    private readonly Action<List<TurnEndingBoundaryItem>>[] _appendTurnEndingItems;
    private readonly Action<int, SkillRuleQuery, List<RuleQueryContribution>>[] _appendNumericRuleContributions;
    private readonly Func<bool>[] _resumeScheduledPhase,_cancelScheduledPhase;
    private readonly ProgramVirtualEquipmentProvider[] _virtualEquipment;
    private readonly Func<int, FieldEquipmentRepresentation?>[] _fieldEquipmentRepresentations;
    private readonly ProgramParticipantPromptProvider[] _participantPrompt;
    private readonly ProgramParticipantHostStateProvider[] _participantHostState;

    internal ProgramPipelineHooks(ProgramPipelineHookCatalog catalog, GameEngine engine)
    {
        T[] Bind<T>(ProgramPipelinePhase phase) where T : class => catalog.Phases[phase]
            .Select(registration => engine.BindRuntimeHandler(registration.Method, registration.DelegateType))
            .Select(bound => (T)(object)bound)
            .ToArray();
        _beginMovementBatch = Bind<ProgramMovementBatchStart>(ProgramPipelinePhase.BeginMovementBatch);
        _observeCommittedMovement = Bind<ProgramCommittedMovementObservation>(ProgramPipelinePhase.ObserveCommittedMovement);
        _captureMovementBatchFacts = Bind<ProgramMovementBatchFactCapture>(ProgramPipelinePhase.CaptureMovementBatchFacts);
        _completeMovementBatch = Bind<ProgramMovementBatchCompletion>(ProgramPipelinePhase.CompleteMovementBatch);
        _hasMovementFollowUp = Bind<Func<CardMovementBatchContext, bool>>(ProgramPipelinePhase.HasMovementFollowUp);
        _advanceMovementFollowUp = Bind<Func<CardsMovedTriggerWindowFrame, bool>>(ProgramPipelinePhase.AdvanceMovementFollowUp);
        _excludeOrdinaryMovementCandidate = Bind<ProgramOrdinaryMovementExclusion>(ProgramPipelinePhase.ExcludeOrdinaryMovementCandidate);
        _createMovementContext = Bind<ProgramMovementContextProvider>(ProgramPipelinePhase.CreateMovementContext);
        _isProgramMovementSettlement = Bind<ProgramMovementSettlementProbe>(ProgramPipelinePhase.IsProgramMovementSettlement);
        _selectLegacyMovementIndexes = Bind<ProgramLegacyMovementIndexSelector>(ProgramPipelinePhase.SelectLegacyMovementIndexes);
        _selectLegacyDiscardIndexes = Bind<ProgramLegacyDiscardIndexSelector>(ProgramPipelinePhase.SelectLegacyDiscardIndexes);
        _includeTriggerCandidate = Bind<ProgramTriggerCandidateIncluder>(ProgramPipelinePhase.IncludeTriggerCandidate);
        _includeDamageTriggerCandidates = Bind<ProgramDamageTriggerCandidateIncluder>(ProgramPipelinePhase.IncludeDamageTriggerCandidates);
        _bindSlashAllowanceToPlayPhase = Bind<Func<ProgramSkillFrame, bool>>(ProgramPipelinePhase.BindSlashAllowanceToPlayPhase);
        _prohibitCounterspellResponse = Bind<Func<NativeResponseQuery, bool>>(ProgramPipelinePhase.ProhibitCounterspellResponse);
        _collectIssuedCardTrigger = Bind<ProgramIssuedCardTriggerCollector>(ProgramPipelinePhase.CollectIssuedCardTrigger);
        _nativeCardUseCompletedTriggers = BindNativeCardWindow(ProgramPipelinePhase.CanOpenNativeCardUseCompletedTrigger, ProgramPipelinePhase.OpenNativeCardUseCompletedTrigger);
        _nativeCardTargetsFinalizedTriggers = BindNativeCardWindow(ProgramPipelinePhase.CanOpenNativeCardTargetsFinalizedTrigger, ProgramPipelinePhase.OpenNativeCardTargetsFinalizedTrigger);
        _collectMovementCandidates = Bind<ProgramMovementCandidateCollector>(ProgramPipelinePhase.CollectMovementCandidates);
        _captureVirtualDuelLegacy = Bind<ProgramVirtualDuelLegacyCapture>(ProgramPipelinePhase.CaptureVirtualDuelLegacy);
        _returnCompletedProgramBinding = Bind<ProgramCompletedBindingReturn>(ProgramPipelinePhase.ReturnCompletedProgramBinding);
        _preparePlayPhaseDecision = Bind<ProgramPlayPhaseDecisionPreparation>(ProgramPipelinePhase.PreparePlayPhaseDecision);
        _forcedPlayHandSelection = Bind<ProgramForcedHandSelectionProvider>(ProgramPipelinePhase.ForcedPlayHandSelection);
        _filterPlayPhaseActions = Bind<ProgramPlayPhaseActionFilter>(ProgramPipelinePhase.FilterPlayPhaseActions);
        _continueDetachedProgramBinding = Bind<ProgramDetachedBindingContinuation>(ProgramPipelinePhase.ContinueDetachedProgramBinding);
        _unissuedTurnStartObligation = Bind<ProgramTurnStartObligationProbe>(ProgramPipelinePhase.UnissuedTurnStartObligation);
        _beforeTurnPreludeWork = Bind<ProgramTurnStartObligationProbe>(ProgramPipelinePhase.BeforeTurnPreludeWork);
        _beforeTurnPreludeOpened = Bind<ProgramBeforeTurnPreludeOpened>(ProgramPipelinePhase.BeforeTurnPreludeOpened);
        _observesResponseUseCompletion = Bind<ProgramResponseUseCompletionObservation>(ProgramPipelinePhase.ObservesResponseUseCompletion);
        _requiresVirtualSlashAction = Bind<Func<int, bool>>(ProgramPipelinePhase.RequiresVirtualSlashAction);
        _cardEntitySkillLabel = Bind<ProgramCardEntitySkillLabelProvider>(ProgramPipelinePhase.CardEntitySkillLabel);
        _cardSkillMarkProjection = Bind<ProgramCardSkillMarkProjection>(ProgramPipelinePhase.CardSkillMarkProjection);
        _handCardProjection = Bind<ProgramHandCardProjection>(ProgramPipelinePhase.HandCardProjection);
        _selectDiscardBatchIndexes = Bind<ProgramDiscardBatchIndexSelector>(ProgramPipelinePhase.SelectDiscardBatchIndexes);
        _healthChangeSubject = Bind<ProgramHealthChangeSubject>(ProgramPipelinePhase.HealthChangeSubject);
        _captureHealthChange = Bind<ProgramHealthChangeCapture>(ProgramPipelinePhase.CaptureHealthChange);
        _includeHealthChangeCandidates = Bind<ProgramHealthCandidateIncluder>(ProgramPipelinePhase.IncludeHealthChangeCandidates);
        _includeNativeDrawCandidates = Bind<ProgramNativeDrawCandidateIncluder>(ProgramPipelinePhase.IncludeNativeDrawCandidates);
        _slashTargetDuelSource = Bind<ProgramSlashTargetDuelSource>(ProgramPipelinePhase.SlashTargetDuelSource);
        _issuedTriggerCandidate = Bind<ProgramIssuedTriggerCandidate>(ProgramPipelinePhase.IssuedTriggerCandidate);
        _rumoEntry = Bind<ProgramRumoEntryClaim>(ProgramPipelinePhase.RumoEntry);
        _rumoOrigin = Bind<ProgramRumoOriginClaim>(ProgramPipelinePhase.RumoOrigin);
        _actualPhaseSkipped = Bind<Func<ProgramActualPhaseSkipContext, bool>>(ProgramPipelinePhase.ActualPhaseSkipped);
        _lifecycleWindowCompleted = Bind<Func<ProgramLifecycleTriggerWindowFrame, bool>>(ProgramPipelinePhase.LifecycleWindowCompleted);
        _beforeNullificationFinished = Bind<Func<NullificationWindowFrame, bool>>(ProgramPipelinePhase.BeforeNullificationFinished);
        _returnBaguaResponse = Bind<Func<NativeOwners.CardAttackHandle, bool, bool>>(ProgramPipelinePhase.ReturnBaguaResponse);
        _tryBeginProgramInvocation = Bind<Func<long, bool>>(ProgramPipelinePhase.TryBeginProgramInvocation);
        _appendTurnEndingItems = Bind<Action<List<TurnEndingBoundaryItem>>>(ProgramPipelinePhase.AppendTurnEndingItems);
        _appendNumericRuleContributions = Bind<Action<int, SkillRuleQuery, List<RuleQueryContribution>>>(ProgramPipelinePhase.AppendNumericRuleContributions);
        _resumeScheduledPhase = Bind<Func<bool>>(ProgramPipelinePhase.ResumeScheduledPhase);
        _cancelScheduledPhase = Bind<Func<bool>>(ProgramPipelinePhase.CancelScheduledPhase);
        _virtualEquipment = Bind<ProgramVirtualEquipmentProvider>(ProgramPipelinePhase.VirtualEquipment);
        _fieldEquipmentRepresentations = Bind<Func<int, FieldEquipmentRepresentation?>>(ProgramPipelinePhase.FieldEquipmentRepresentation);
        _participantPrompt = Bind<ProgramParticipantPromptProvider>(ProgramPipelinePhase.ParticipantPrompt);
        _participantHostState = Bind<ProgramParticipantHostStateProvider>(ProgramPipelinePhase.ParticipantHostState);

        Dictionary<int, (Func<CardActionContext, bool>, Action<ProgramCardTriggerWindowFrame>)> BindNativeCardWindow(
            ProgramPipelinePhase qualification, ProgramPipelinePhase opening) => catalog.Phases[qualification]
            .Zip(catalog.Phases[opening]).ToDictionary(pair => pair.First.Order, pair => (
                (Func<CardActionContext, bool>)engine.BindRuntimeHandler(pair.First.Method, pair.First.DelegateType),
                (Action<ProgramCardTriggerWindowFrame>)engine.BindRuntimeHandler(pair.Second.Method, pair.Second.DelegateType)));
    }

    internal void BeginMovementBatch(CardMovementBatchBuilder batch)
    {
        foreach (var begin in _beginMovementBatch) begin(batch);
    }

    internal void ObserveCommittedMovement(CardMovementBatchBuilder batch, CardMovementRecord movement)
    {
        foreach (var observe in _observeCommittedMovement) observe(batch, movement);
    }

    internal void CaptureMovementBatchFacts(CardMovementBatchBuilder batch, IReadOnlyList<CardMovementRecord> movements)
    {
        foreach (var capture in _captureMovementBatchFacts) capture(batch, movements);
    }

    internal CardMovementBatchContext CompleteMovementBatch(CardMovementBatchBuilder batch, CardMovementBatchContext completed)
    {
        foreach (var complete in _completeMovementBatch) completed = complete(batch, completed);
        return completed;
    }

    internal bool ExcludeOrdinaryMovementCandidate(ProgramTriggerCandidate candidate, SkillProgramTrigger trigger)
    {
        foreach (var handler in _excludeOrdinaryMovementCandidate)
            if (handler(candidate, trigger)) return true;
        return false;
    }

    internal bool HasMovementFollowUp(CardMovementBatchContext batch)
    {
        foreach (var handler in _hasMovementFollowUp)
            if (handler(batch)) return true;
        return false;
    }

    internal bool AdvanceMovementFollowUp(CardsMovedTriggerWindowFrame frame)
    {
        foreach (var handler in _advanceMovementFollowUp)
            if (handler(frame)) return true;
        return false;
    }

    internal ProgramSkillWindowContext? CreateMovementContext(CardsMovedTriggerWindowFrame frame, ProgramTriggerCandidate candidate)
    {
        foreach (var handler in _createMovementContext)
            if (handler(frame, candidate) is { } result) return result;
        return null;
    }

    internal bool IsProgramMovementSettlement(ProgramSkillFrame frame, CardMovementBatchContext batch)
    {
        foreach (var handler in _isProgramMovementSettlement)
            if (handler(frame, batch)) return true;
        return false;
    }

    internal int[]? SelectLegacyMovementIndexes(CardMovementBatchContext batch, ProgramTriggerCandidate candidate, SkillProgramTrigger trigger, CardLocation location)
    {
        foreach (var handler in _selectLegacyMovementIndexes)
            if (handler(batch, candidate, trigger, location) is { } result) return result;
        return null;
    }

    internal int[]? SelectLegacyDiscardIndexes(CardMovementBatchContext batch, ProgramTriggerCandidate candidate, SkillProgramTrigger trigger)
    {
        foreach (var handler in _selectLegacyDiscardIndexes)
            if (handler(batch, candidate, trigger) is { } result) return result;
        return null;
    }

    internal IReadOnlyList<ProgramTriggerCandidate> IncludeTriggerCandidate(
        CharacterState owner, SkillProgramTriggerWindow window, IReadOnlyList<ProgramTriggerCandidate> candidates)
    {
        foreach (var include in _includeTriggerCandidate) candidates = include(owner, window, candidates);
        return candidates;
    }

    internal void CollectIssuedCardTrigger(
        CardActionContext action, SkillProgramTriggerWindow window, List<ProgramCardTriggerCandidate> result)
    {
        foreach (var collect in _collectIssuedCardTrigger) collect(action, window, result);
    }

    private Dictionary<int, (Func<CardActionContext, bool> Qualifies, Action<ProgramCardTriggerWindowFrame> Open)>?
        NativeCardWindowTriggers(SkillProgramTriggerWindow window) => window switch
        {
            SkillProgramTriggerWindow.CardUseCompleted => _nativeCardUseCompletedTriggers,
            SkillProgramTriggerWindow.CardUseTargetsFinalized => _nativeCardTargetsFinalizedTriggers,
            _ => null
        };

    internal int[] CollectNativeCardWindowTriggers(SkillProgramTriggerWindow window, CardActionContext action) =>
        NativeCardWindowTriggers(window)?.Where(pair => pair.Value.Qualifies(action)).Select(pair => pair.Key).Order().ToArray() ?? [];

    internal Action<ProgramCardTriggerWindowFrame>? FindNativeCardWindowOpening(SkillProgramTriggerWindow window, int order, CardActionContext action)
    {
        if (NativeCardWindowTriggers(window) is not { } triggers || !triggers.TryGetValue(order, out var trigger))
            throw new InvalidOperationException($"Unknown native card window trigger order '{window}:{order}'.");
        return trigger.Qualifies(action) ? trigger.Open : null;
    }

    internal void IncludeDamageTriggerCandidates(
        GameEngine.IDamageAttempt attack, SkillProgramTriggerWindow window, List<DamageTriggerCandidate> candidates)
    {
        foreach (var include in _includeDamageTriggerCandidates) include(attack, window, candidates);
    }

    internal bool BindsSlashAllowanceToPlayPhase(ProgramSkillFrame frame)
    {
        foreach (var bind in _bindSlashAllowanceToPlayPhase)
            if (bind(frame)) return true;
        return false;
    }

    internal bool ProhibitsCounterspellResponse(NativeResponseQuery query)
    {
        foreach (var prohibit in _prohibitCounterspellResponse)
            if (prohibit(query)) return true;
        return false;
    }

    internal void CollectMovementCandidates(CardMovementBatchContext batch, List<ProgramTriggerCandidate> result)
    {
        foreach (var collect in _collectMovementCandidates) collect(batch, result);
    }

    internal void CaptureVirtualDuelLegacy(ProgramSkillFrame frame, int sourceSeat, int targetSeat)
    {
        foreach (var capture in _captureVirtualDuelLegacy) capture(frame, sourceSeat, targetSeat);
    }

    internal bool ReturnCompletedProgramBinding(ProgramSkillFrame frame, bool completed)
    {
        foreach (var bindingReturn in _returnCompletedProgramBinding)
            if (bindingReturn(frame, completed)) return true;
        return false;
    }

    internal void PreparePlayPhaseDecision(CharacterState actor)
    {
        foreach (var prepare in _preparePlayPhaseDecision) prepare(actor);
    }

    internal ForcedHandSelectionSnapshot? ForcedPlayHandSelection(int seat)
    {
        foreach (var provider in _forcedPlayHandSelection)
            if (provider(seat) is { } snapshot) return snapshot;
        return null;
    }

    internal IReadOnlyList<LegalAction> FilterPlayPhaseActions(CharacterState actor, IReadOnlyList<LegalAction> actions)
    {
        foreach (var filter in _filterPlayPhaseActions) actions = filter(actor, actions);
        return actions;
    }

    internal bool ContinueDetachedProgramBinding(ProgramSkillFrame frame)
    {
        foreach (var continuation in _continueDetachedProgramBinding)
            if (continuation(frame)) return true;
        return false;
    }

    internal bool HasUnissuedTurnStartObligation(int seat)
    {
        foreach (var probe in _unissuedTurnStartObligation)
            if (probe(seat)) return true;
        return false;
    }

    internal bool HasBeforeTurnPreludeWork(int seat)
    {
        foreach (var probe in _beforeTurnPreludeWork)
            if (probe(seat)) return true;
        return false;
    }

    internal void OnBeforeTurnPreludeOpened(int upcomingOwnerSeat, long preludeId)
    {
        foreach (var handler in _beforeTurnPreludeOpened)
            handler(upcomingOwnerSeat, preludeId);
    }

    internal bool ObservesResponseUseCompletion(CardActionContext action)
    {
        foreach (var observation in _observesResponseUseCompletion)
            if (observation(action)) return true;
        return false;
    }

    internal bool RequiresVirtualSlashAction(int actorSeat)
    {
        foreach (var observer in _requiresVirtualSlashAction)
            if (observer(actorSeat)) return true;
        return false;
    }

    internal IReadOnlyList<string> CardEntitySkillLabels(int cardId)
    {
        List<string>? labels = null;
        foreach (var provider in _cardEntitySkillLabel)
            if (provider(cardId) is { } label)
                (labels ??= []).Add(label);
        return (IReadOnlyList<string>?)labels ?? [];
    }

    internal void ProjectCardSkillMarks(int cardId, ref CardSkillMarkProjection projection)
    {
        foreach (var provider in _cardSkillMarkProjection) provider(cardId, ref projection);
    }

    internal CardSnapshot ProjectHandCard(CharacterState owner, Card card, CardSnapshot snapshot)
    {
        foreach (var provider in _handCardProjection) snapshot = provider(owner, card, snapshot);
        return snapshot;
    }

    internal int[]? SelectDiscardBatchIndexes(
        CardMovementBatchContext batch, ProgramTriggerCandidate candidate, ProgramInstructionFeatures features)
    {
        foreach (var selector in _selectDiscardBatchIndexes)
            if (selector(batch, candidate, features) is { } indexes) return indexes;
        return null;
    }

    internal bool HealthChangeSubject(int targetSeat)
    {
        foreach (var hook in _healthChangeSubject)
            if (hook(targetSeat)) return true;
        return false;
    }

    internal void CaptureHealthChange(HpChangeContext change)
    {
        foreach (var hook in _captureHealthChange) hook(change);
    }

    internal IReadOnlyList<ProgramTriggerCandidate> IncludeHealthChangeCandidates(HpChangeContext change, IReadOnlyList<ProgramTriggerCandidate> candidates)
    {
        foreach (var hook in _includeHealthChangeCandidates) candidates = hook(change, candidates);
        return candidates;
    }

    internal IReadOnlyList<ProgramTriggerCandidate> IncludeNativeDrawCandidates(int recipientSeat, IReadOnlyList<ProgramTriggerCandidate> candidates)
    {
        foreach (var hook in _includeNativeDrawCandidates) candidates = hook(recipientSeat, candidates);
        return candidates;
    }

    internal CardUseEffectSource? SlashTargetDuelSource(CardUseFrame use, int targetSeat)
    {
        foreach (var hook in _slashTargetDuelSource)
            if (hook(use, targetSeat) is { } source) return source;
        return null;
    }

    internal bool IssuedTriggerCandidate(ProgramTriggerCandidate candidate, ProgramSkillWindowContext context)
    {
        foreach (var hook in _issuedTriggerCandidate)
            if (hook(candidate, context)) return true;
        return false;
    }

    internal bool TryBeginPhaseSkipped(ProgramActualPhaseSkipContext context)
    {
        foreach (var hook in _actualPhaseSkipped) if (hook(context)) return true;
        return false;
    }
    internal bool LifecycleWindowCompleted(ProgramLifecycleTriggerWindowFrame frame)
    {
        foreach (var hook in _lifecycleWindowCompleted) if (hook(frame)) return true;
        return false;
    }
    internal void AppendTurnEndingItems(List<TurnEndingBoundaryItem> items)
    {
        foreach (var hook in _appendTurnEndingItems) hook(items);
    }
    internal void AppendNumericRuleContributions(int seat, SkillRuleQuery query, List<RuleQueryContribution> contributions)
    {
        foreach (var hook in _appendNumericRuleContributions) hook(seat, query, contributions);
    }
    internal bool ResumeScheduledPhase()
    {
        foreach (var hook in _resumeScheduledPhase) if (hook()) return true;
        return false;
    }
    internal bool CancelScheduledPhase()
    {
        foreach (var hook in _cancelScheduledPhase) if (hook()) return true;
        return false;
    }

    internal bool BeforeNullificationFinished(NullificationWindowFrame frame)
    {
        foreach (var hook in _beforeNullificationFinished) if (hook(frame)) return true;
        return false;
    }

    internal bool TryReturnBaguaResponse(NativeOwners.CardAttackHandle attack, bool succeeded)
    {
        foreach (var hook in _returnBaguaResponse)
            if (hook(attack, succeeded)) return true;
        return false;
    }

    internal bool TryBeginProgramInvocation(long frameId)
    {
        foreach (var hook in _tryBeginProgramInvocation)
            if (hook(frameId)) return true;
        return false;
    }

    internal bool RumoEntry(ProgramSkillFrame frame)
    {
        foreach (var hook in _rumoEntry)
            if (hook(frame)) return true;
        return false;
    }

    internal bool RumoOrigin(long id, CardConversionSource source, string hash)
    {
        foreach (var hook in _rumoOrigin)
            if (hook(id, source, hash)) return true;
        return false;
    }

    internal ParticipantPromptHostState? ParticipantHostState()
    {
        foreach (var provider in _participantHostState)
            if (provider() is { } state) return state;
        return null;
    }

    internal PendingDecision? ParticipantPrompt(PendingDecision issued, int actorSeat)
    {
        foreach (var provider in _participantPrompt)
            if (provider(issued, actorSeat) is { } decision) return decision;
        return null;
    }

    internal CardKind? VirtualEquipment(int seat, EquipmentSlot slot)
    {
        foreach (var provider in _virtualEquipment)
            if (provider(seat, slot) is { } kind) return kind;
        return null;
    }

    internal FieldEquipmentRepresentation? GetFieldEquipmentRepresentation(int cardId)
    {
        foreach (var provider in _fieldEquipmentRepresentations)
            if (provider(cardId) is { } representation) return representation;
        return null;
    }
}
