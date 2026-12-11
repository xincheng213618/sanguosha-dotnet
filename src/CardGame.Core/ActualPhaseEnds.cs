using System.Text.Json.Serialization;

namespace CardGame.Core;

public sealed record ActualPhaseEndItem(ProgramTriggerCandidate Candidate, long EntitlementId)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool RetainAfterSkillLoss { get; init; }
}
public sealed record ActualPhaseEndContext(ActualDiscardRecoveryPhaseKey Phase, long EntitlementId, long BoundaryFrameId);
public enum ActualPhaseEndContinuation
{
    Preparation, Judgment, Draw, Play, Discard, Ending, OwnedDraw
}
public sealed record ActualPhaseEndFrame(long Id, ActualDiscardRecoveryPhaseKey Phase,
    ActualPhaseEndContinuation Continuation, IReadOnlyList<ActualPhaseEndItem> Items,
    IReadOnlyList<long> InheritedMovementBatchIds, int ItemIndex = 0, bool ItemsCaptured = false,
    int DelayedEffects = 0, bool AfterNormalDrawProgramsCompleted = false,
    bool DrawPhaseEndedProgramsCompleted = false, bool ActualDrawCompletionCompleted = false,
    long? ParentFrameId = null, long? ActiveWindowFrameId = null)
    : ResolutionFrame(Id, ResolutionFrameKind.ActualPhaseEnd, ResolutionFrameStep.ResolvingEffect)
{
    internal bool PendingDiscardPhaseEndedWindow { get; init; }
    internal IReadOnlyList<ProgramAdditionalEndingPhase>? AdditionalEndingPhases { get; init; }
}

public sealed record ActualPhaseEndingEvent(long BoundaryFrameId, ActualDiscardRecoveryPhaseKey Phase) : IGameEvent;
public sealed record ActualPhaseEndedEvent(long BoundaryFrameId, ActualDiscardRecoveryPhaseKey Phase) : IGameEvent;
public sealed record ActualTurnCursorReturnedEvent(int ActualTurn, int OwnerSeat) : IGameEvent
{
    internal bool SkippedTurn { get; init; }

    public bool Equals(ActualTurnCursorReturnedEvent? other) =>
        other is not null && ActualTurn == other.ActualTurn && OwnerSeat == other.OwnerSeat;

    public override int GetHashCode() => HashCode.Combine(ActualTurn, OwnerSeat);
}
public sealed record ActualPhaseEndItemResolvedEvent(long BoundaryFrameId, ActualDiscardRecoveryPhaseKey Phase,
    long EntitlementId, int OwnerSeat) : IGameEvent;
public sealed record ActualDiscardPhaseExecutionConfirmedEvent(ActualDiscardRecoveryPhaseKey Phase) : IGameEvent;

public sealed partial record ProgramSkillWindowContext
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ActualPhaseEndContext? ActualPhaseEnd { get; init; }
}
public sealed partial record ProgramLifecycleTriggerWindowFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ActualPhaseEndContext? ActualPhaseEnd { get; init; }
    internal long? ResumeDiscardActualPhaseEndFrameId { get; init; }
}
public sealed partial record CardsMovedTriggerWindowFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? ResumeActualPhaseEndFrameId { get; init; }
}

public sealed partial class SkillProgramEffect
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PhaseEndIfNoDamage { get; internal init; }
}
