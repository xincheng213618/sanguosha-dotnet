namespace CardGame.Core;
public sealed record CardUseDebitRecordedEvent(CardUseDebitIdentity Debit) : IGameEvent
{
    // Link a debit to its declaration within the committed presentation batch.
    [System.Text.Json.Serialization.JsonIgnore]
    public long? CardUseFrameId { get; init; }
}
public sealed record CardUseDebitRefundedEvent(CardUseDebitIdentity Debit) : IGameEvent;
