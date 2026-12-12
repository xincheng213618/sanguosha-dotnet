using System.Text.Json.Serialization;

namespace CardGame.Core;

internal static class OwnerAcquisitionOccurrences
{
    internal static bool IsOwnerAcquisition(this SkillProgramMovementOccurrence? occurrence) =>
        occurrence is SkillProgramMovementOccurrence.PerOwnerCardsObtained or SkillProgramMovementOccurrence.PerOwnerCardsReceived;
}

public sealed partial record ProgramSkillWindowContext
{
    // Only the original recipient's actual deliveries in this occurrence.
    internal IReadOnlyList<CardMovementRecord>? ReceivedCards { get; init; }
}

internal sealed record OwnedCardAcquisition(int CardId, CardLocation Source, int RecipientSeat, CardMoveReason Reason)
{
    internal bool Matches(CardMovementRecord movement) => movement.CardId == CardId &&
        movement.From == CardLocation.Processing && movement.To == CardLocation.Hand(RecipientSeat) &&
        movement.Reason == Reason;
}

public abstract partial record ResolutionFrame
{
    [JsonIgnore]
    internal OwnedCardAcquisition? PendingOwnedAcquisition { get; init; }
}

public sealed partial record CardMovementBatchContext
{
    [JsonIgnore]
    internal OwnedCardAcquisition? OwnedAcquisition { get; init; }

    internal CardLocation OwnedAcquisitionSource(CardMovementRecord movement) =>
        OwnedAcquisition is { } acquisition && acquisition.Matches(movement)
            ? acquisition.Source : movement.From;
}

internal interface IOwnedCardAcquisitions : IProgramRuntimeOperations
{
    void Deliver(long producerId, Card card, CardLocation source, int recipient,
        CardMoveReason reason, Action deliver);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class OwnedCardAcquisitionRuntime(INativeFactDemand demand, IProgramRuntimeFrames frames)
    : IOwnedCardAcquisitions
{
    public void Deliver(long producerId, Card card, CardLocation source, int recipient,
        CardMoveReason reason, Action deliver)
    {
        if (!demand.RequiresFact(ProgramTrackedFact.OwnedCardAcquisition) ||
            source.Zone is not (CardZoneKind.Hand or CardZoneKind.Equipment))
        {
            deliver();
            return;
        }

        if (source.OwnerSeat is null || source.OwnerSeat == recipient ||
            frames.Top is not { } parent || parent.Id != producerId ||
            parent.PendingOwnedAcquisition is not null)
            throw new InvalidOperationException("An owned acquisition requires its original active transfer frame.");

        var acquisition = new OwnedCardAcquisition(card.Id, source, recipient, reason);
        var armed = parent with { PendingOwnedAcquisition = acquisition };
        frames.ReplaceTop(armed);
        try
        {
            deliver();
        }
        finally
        {
            if (frames.Find(producerId) is { PendingOwnedAcquisition: { } pending } active && pending == acquisition)
                frames.Replace(producerId, ReferenceEquals(active, armed)
                    ? parent : active with { PendingOwnedAcquisition = null });
        }
    }
}
