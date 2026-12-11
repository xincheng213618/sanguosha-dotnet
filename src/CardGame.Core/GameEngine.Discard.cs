namespace CardGame.Core;

public sealed record ManualDiscardFrame(long Id, int OwnerSeat, int ActualTurnNumber,
    int InitialRequiredCount, int RemainingCount)
    : ResolutionFrame(Id, ResolutionFrameKind.ManualDiscard, ResolutionFrameStep.ResolvingEffect)
{
    public int QuotaMultiplier { get; init; } = 1;
    public int PaidCount { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<long>? InheritedAutomaticMovementBatchIds { get; init; }

    internal bool OwnsMovementBatch(CardMovementBatchContext batch) =>
        batch.TurnNumber == ActualTurnNumber && batch.AwaitingProgramFrameId is null &&
        (batch.ParentFrameId == Id || batch.ParentFrameId is null &&
            InheritedAutomaticMovementBatchIds?.Contains(batch.Id) == true);
}
