using System.Text.Json.Serialization;

namespace CardGame.Core;

/// <summary>One completed rule instruction to discard its primary materials, independent of movement batching.</summary>
public sealed record NativeLogicalDiscardInvocationRecordedEvent(long InvocationId, int TurnNumber,
    int ActualTurnOwnerSeat, int InitiatorSeat, int ExecutorSeat, int? SubjectSeat,
    int ActualCount, int HandCount, int SequenceBefore, int SequenceAfter,
    long? ParentFrameId, CardMoveReason Reason) : IGameEvent
{
    // Transient rule fact, reconstructed from the original primary material completions on replay.
    internal long LastBatchId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ActualDiscardRecoveryPhaseKey? Phase { get; init; }
}

public sealed record NativeLogicalDiscardMaterial(int CardId, CardLocation From)
{
    internal int? ExecutorSeat { get; init; }
    internal Suit? EffectiveSuitAtPayment { get; init; }
}

internal sealed record NativeProgramDiscardPreparation(long FrameId, int SequenceBefore, CardMoveReason Reason,
    IReadOnlyList<NativeLogicalDiscardMaterial> Materials);

public sealed partial record CardMovementRecord
{
    internal NativeLogicalDiscardMaterial? NativeDiscard { get; init; }
}

public sealed record NativeLogicalDiscardMaterialCompletedEvent(long InvocationId, int CardId,
    CardLocation From, CardLocation To, long CompletionSequence) : IGameEvent;

public sealed record NativeLogicalDiscardInvocationDraft
{
    public long InvocationId { get; init; }
    public int TurnNumber { get; init; }
    public int ActualTurnOwnerSeat { get; init; }
    public int InitiatorSeat { get; init; }
    public int ExecutorSeat { get; init; }
    public int SequenceBefore { get; init; }
    public int InstructionIndex { get; init; }
    public long? ParentFrameId { get; init; }
    public CardMoveReason Reason { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ActualDiscardRecoveryPhaseKey? Phase { get; init; }
    private IReadOnlyList<NativeLogicalDiscardMaterial> _materials = Array.AsReadOnly(Array.Empty<NativeLogicalDiscardMaterial>());
    public IReadOnlyList<NativeLogicalDiscardMaterial> Materials
    { get => _materials; init => _materials = Array.AsReadOnly(value.ToArray()); }
}

public sealed partial record ProgramSkillFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public NativeLogicalDiscardInvocationDraft? LogicalDiscardInvocation { get; init; }
}
