using System.Text.Json.Serialization;

namespace CardGame.Core;

internal sealed record NativeResponseDelivery(long ActionId, int CardId, int MovementSequence);

internal sealed record NativeDodgeDiscardEntry(int CardId, int Sequence);

internal sealed record NativeDodgeResponseSettlement(CardActionContext Action, IReadOnlyList<NativeDodgeDiscardEntry> Entries);

public sealed partial record CardUseFrame
{
    [JsonInclude, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    internal IReadOnlyList<NativeDodgeResponseSettlement>? NativeDodgeResponses { get; init; }

    [JsonInclude, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    internal IReadOnlyList<NativeResponseDelivery>? ResponseDeliveries { get; init; }

    internal CardUseFrame WithResponseDelivery(CardActionContext response, IReadOnlyList<CardMovementRecord> records)
    {
        if (response.Type != CardActionType.Response || response.ParentActionId != Action?.ActionId ||
            response.PhysicalCards.Count == 0 || records.Count != response.PhysicalCards.Count ||
            records.Any(move => move.From != CardLocation.Processing || move.To == CardLocation.Processing) ||
            !records.Select(move => move.CardId).Order().SequenceEqual(response.PhysicalCards.Select(c => c.CardId).Order()) ||
            ResponseDeliveries?.Any(delivery => delivery.ActionId == response.ActionId) == true)
            throw new InvalidOperationException("A response delivery requires the incoming use and the full response payment.");
        var delivered = records.Select(move => new NativeResponseDelivery(response.ActionId, move.CardId, move.Sequence));
        return this with { ResponseDeliveries = Array.AsReadOnly<NativeResponseDelivery>([.. ResponseDeliveries ?? [], .. delivered]) };
    }
}
