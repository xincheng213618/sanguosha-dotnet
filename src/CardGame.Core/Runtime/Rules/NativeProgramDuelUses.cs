using System.Text.Json.Serialization;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

public sealed record NativeProgramDuelUse(long OwnerFrameId, int SourceSeat, long? LastHandLossBatchId = null);

public sealed record NativeProgramDuelResult(long UseId, int SourceSeat, bool LostLastHand);

public sealed record NativeProgramDuelChild(long UseId, long SuspendedUseId, int SourceSeat,
    NativeProgramDuelResult? Result = null, bool AwaitingAttackCleanup = false);

public abstract partial record ResolutionFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public NativeProgramDuelChild? NativeProgramDuelChild { get; init; }
}

public sealed partial record CardUseFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public NativeProgramDuelUse? NativeProgramDuel { get; init; }
}

internal interface INativeProgramDuelUses : IProgramRuntimeOperations
{
    bool CanIssue(int sourceSeat, IReadOnlyList<int> targets);
    void Begin(ResolutionFrame owner, long suspendedUseId, int sourceSeat, IReadOnlyList<int> targets);
    void Begin(ProgramSkillFrame owner, CardConversionSource source, IReadOnlyList<int> targets);
    CardUseFrame? FindLastHandLoss(CardMovementBatchContext batch);
    NativeProgramDuelResult? TakeResult(ResolutionFrame owner);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class NativeProgramDuelUses(IProgramRuntimeFrames frames, IMatchParticipantStateAccess participants,
    INativeCursorSuspensions cursors, CoreGameEngineDamageColorDuelProgramsEntries duelLegality,
    CoreGameEngineProgramOrdinaryTrickUsesEntries ordinaryTricks, CoreNativeCardUseEntries uses,
    CoreNativeNullificationEntries nullification) : INativeProgramDuelUses
{
    public bool CanIssue(int sourceSeat, IReadOnlyList<int> targets)
    {
        if (targets.Count == 0 || targets.Distinct().Count() != targets.Count ||
            targets.Any(seat => !duelLegality.CanIssueSelectedActorDuel(seat, sourceSeat)))
            return false;

        // Every designated seat must be individually legal. The producer defines the
        // number of targets independently of the limit for ordinary Duel choices.
        var options = ordinaryTricks.BuildProgramOrdinaryTrickUseOptions(participants.At(sourceSeat), CardKind.Duel,
            Suit.None, enforceUsePermission: true, actualEffectiveColor: null, hasActualColor: true, physicalCardIds: []);
        var legalSeats = options.SelectMany(option => option.TargetSeats).ToHashSet();
        return targets.All(legalSeats.Contains);
    }

    public void Begin(ResolutionFrame owner, long suspendedUseId, int sourceSeat, IReadOnlyList<int> targets)
    {
        if (!ReferenceEquals(frames.Top, owner) || owner.NativeProgramDuelChild is not null ||
            frames.Find(suspendedUseId) is not CardUseFrame { Step: ResolutionFrameStep.Completed } ||
            !CanIssue(sourceSeat, targets))
            throw new InvalidOperationException("A virtual Duel requires its live producer, completed ancestor use and legal designated targets.");

        cursors.Suspend(suspendedUseId, owner.Id, NativeCursorScope.AttackAndContinuations);
        Issue(owner, suspendedUseId, sourceSeat, targets, source: null);
    }

    public void Begin(ProgramSkillFrame owner, CardConversionSource source, IReadOnlyList<int> targets)
    {
        if (!ReferenceEquals(frames.Top, owner) || owner.NativeProgramDuelChild is not null ||
            !MatchesSource(owner, source) || !owner.SelectedTargetSeats.SequenceEqual(targets) ||
            frames.OfType<CardUseFrame>().Any() || !CanIssue(owner.OwnerSeat, targets))
            throw new InvalidOperationException("A standalone virtual Duel requires its active program and exact selected targets.");

        Issue(owner, 0, owner.OwnerSeat, targets, source);
    }

    private void Issue(ResolutionFrame owner, long suspendedUseId, int sourceSeat,
        IReadOnlyList<int> targets, CardConversionSource? source)
    {
        var card = new Card(0, CardKind.Duel, Suit.None, 0);
        var id = uses.BeginCardUse(card, sourceSeat, targets, CardKind.Duel, physicalCardIds: [], conversionSource: source,
            designatedTargetSeats: targets, standardZeroEntityAttackCompletion: true);
        if (frames.Top is not CardUseFrame { Action: { } action } use || use.Id != id ||
            frames.ParentOf(id) is not { NativeProgramDuelChild: null } producer || producer.Id != owner.Id ||
            !action.EffectiveDesignatedTargetSeats.SequenceEqual(targets))
            throw new InvalidOperationException("The native Duel lost its producer or originally designated targets.");

        frames.Replace(producer.Id, producer with { NativeProgramDuelChild = new(id, suspendedUseId, sourceSeat) });
        frames.ReplaceTop(use with { NativeProgramDuel = new(owner.Id, sourceSeat) });
        nullification.BeginJizhiOrNullificationWindow(id, card, sourceSeat, use.TargetSeats,
            LegalActionKind.Duel, playedCardKind: CardKind.Duel);
    }

    [ProgramPipelineHook(ProgramPipelinePhase.CompleteMovementBatch, 82000)]
    internal CardMovementBatchContext RecordLastHandLoss(CardMovementBatchBuilder batch, CardMovementBatchContext completed)
    {
        if (FindDuelForHandLoss(completed) is { NativeProgramDuel: { } origin } use)
            frames.Replace(use.Id, use with { NativeProgramDuel = origin with { LastHandLossBatchId = completed.Id } });
        return completed;
    }

    public CardUseFrame? FindLastHandLoss(CardMovementBatchContext batch) =>
        FindDuelForHandLoss(batch) is { NativeProgramDuel.LastHandLossBatchId: { } batchId } use && batchId == batch.Id
            ? use : null;

    private CardUseFrame? FindDuelForHandLoss(CardMovementBatchContext batch)
    {
        for (var frame = batch.ParentFrameId is { } parentId ? frames.Find(parentId) : null;
             frame is not null; frame = frames.ParentOf(frame.Id))
        {
            if (frame is CardUseFrame { NativeProgramDuel: { } origin, Step: not ResolutionFrameStep.Completed } use &&
                HasLiveProducer(use, origin) &&
                batch.SourceCounts.Any(count => count.Location == CardLocation.Hand(origin.SourceSeat) &&
                    count.CountBefore > 0 && count.CountAfter == 0))
                return use;
        }

        return null;
    }

    [NativeUseValidation(82000)]
    internal void ValidateReturn(CardUseFrame use)
    {
        if (use.NativeProgramDuel is not { } origin)
            return;
        if (use.Step != ResolutionFrameStep.Completed || use.CardKind != CardKind.Duel || use.CardId != 0 ||
            use.PhysicalCardIds is not { Count: 0 } || use.Action is not { Type: CardActionType.Use } ||
            !HasLiveProducer(use, origin))
            throw new InvalidOperationException("A virtual Duel must return to its exact producer after native completion.");
    }

    private bool HasLiveProducer(CardUseFrame use, NativeProgramDuelUse origin) =>
        frames.ParentOf(use.Id) is { NativeProgramDuelChild: { Result: null } child } owner &&
        owner.Id == origin.OwnerFrameId && child.UseId == use.Id && child.SourceSeat == origin.SourceSeat &&
        (child.SuspendedUseId > 0
            ? cursors.OwnsSuspension(child.SuspendedUseId, owner.Id, NativeCursorScope.AttackAndContinuations)
            : child.SuspendedUseId == 0 && owner is ProgramSkillFrame program &&
                use.Action?.ConversionChain is [var source] && MatchesSource(program, source));

    private static bool MatchesSource(ProgramSkillFrame owner, CardConversionSource source) =>
        (owner.TriggerId is null || owner.TriggerId == owner.ActivationId) &&
        owner.ActivationId == source.BindingId && owner.OwnerSeat == source.OwnerSeat &&
        owner.SkillId == source.SkillId && owner.SkillInstanceId == source.SkillInstanceId;

    [NativeUseReturn(82000)]
    internal bool ReturnUse(CardUseFrame use)
    {
        if (use.NativeProgramDuel is not { } origin)
            return false;
        if (frames.Top is not { NativeProgramDuelChild: { Result: null } child } owner ||
            owner.Id != origin.OwnerFrameId || child.UseId != use.Id)
            throw new InvalidOperationException("The completed virtual Duel lost its original producer.");

        var awaitingAttack = use.CardAttack is { Active: true };
        var result = new NativeProgramDuelResult(use.Id, origin.SourceSeat, origin.LastHandLossBatchId is not null);
        frames.ReplaceTop(owner with
        {
            NativeProgramDuelChild = child with { Result = result, AwaitingAttackCleanup = awaitingAttack }
        });
        if (!awaitingAttack)
            Resume(owner.Id, child.SuspendedUseId);
        return true;
    }

    [NativeAttackReturn(NativeAttackReturnPhase.AfterCleanup, 82000)]
    internal bool ReturnAttack(GameEngine.AttackCompletionReceipt completion)
    {
        if (frames.Top is not { NativeProgramDuelChild: { AwaitingAttackCleanup: true, Result: not null } child } owner ||
            child.UseId != completion.ResolutionId)
            return false;

        frames.ReplaceTop(owner with { NativeProgramDuelChild = child with { AwaitingAttackCleanup = false } });
        Resume(owner.Id, child.SuspendedUseId);
        return true;
    }

    private void Resume(long ownerId, long suspendedUseId)
    {
        if (suspendedUseId > 0)
            cursors.Release(ownerId, NativeCursorScope.AttackAndContinuations);
        frames.Advance(ownerId);
    }

    public NativeProgramDuelResult? TakeResult(ResolutionFrame owner)
    {
        if (owner.NativeProgramDuelChild is not { AwaitingAttackCleanup: false, Result: { } result } child)
            return null;
        if (!ReferenceEquals(frames.Top, owner) || result.UseId != child.UseId || result.SourceSeat != child.SourceSeat ||
            frames.Find(child.UseId) is not null ||
            child.SuspendedUseId > 0 && cursors.OwnsSuspension(child.SuspendedUseId, owner.Id, NativeCursorScope.AttackAndContinuations))
            throw new InvalidOperationException("A virtual Duel result can only be consumed by its resumed producer.");

        frames.ReplaceTop(owner with { NativeProgramDuelChild = null });
        return result;
    }
}
