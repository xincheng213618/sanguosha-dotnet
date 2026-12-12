using CardGame.Core.EngineStates.Contracts;

namespace CardGame.Core;

internal readonly record struct CardLossGroup(int Seat, int FirstIndex, int Count);

public sealed partial record CardMovementBatchContext
{
    internal IReadOnlyList<CardLossGroup>? CardLossGroups { get; init; }
}

public sealed partial record ActualTurnProgression
{
    internal IReadOnlyList<int>? CardLossCounts { get; init; }
    internal IReadOnlyList<int>? HandLossSeats { get; init; }
}

internal interface IActualTurnCardLossQueries : IProgramSelectionQuery
{
    int Count(int seat);
    bool LostHandCard(int seat);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class ActualTurnCardLossRuntime(
    ICoreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess turns,
    IMatchParticipantStateAccess participants, INativeFactDemand demand) : IActualTurnCardLossQueries
{
    public int Count(int seat) => turns._turnProgression.TurnNumber == turns._turnNumber
        ? turns._turnProgression.CardLossCounts?[seat] ?? 0 : 0;

    public bool LostHandCard(int seat) => turns._turnProgression.TurnNumber == turns._turnNumber &&
        turns._turnProgression.HandLossSeats?.Contains(seat) == true;

    [ProgramPipelineHook(ProgramPipelinePhase.CompleteMovementBatch, 924268)]
    internal CardMovementBatchContext RecordLosses(CardMovementBatchBuilder batch, CardMovementBatchContext completed)
    {
        var turn = turns._turnProgression;
        if (!demand.RequiresFact(ProgramTrackedFact.ActualTurnCardLoss) || turn.TurnNumber <= 0 ||
            turn.TurnNumber != completed.TurnNumber || turn.TurnNumber != turns._turnNumber ||
            turns._phase is TurnPhase.NotStarted or TurnPhase.Finished)
            return completed;

        List<int>? handLosses = null;
        List<CardLossGroup>? groups = null;
        for (var i = 0; i < completed.Movements.Count; i++)
        {
            var move = completed.Movements[i];
            // Leaving one's hand counts even when equipping or receiving another card in the same exchange.
            if (move.From is { Zone: CardZoneKind.Hand, OwnerSeat: { } holder } &&
                (move.To.Zone != CardZoneKind.Hand || move.To.OwnerSeat != holder) &&
                (handLosses ?? turn.HandLossSeats)?.Contains(holder) != true)
                (handLosses ??= [.. turn.HandLossSeats ?? []]).Add(holder);

            // Count losses of possession once per former holder, excluding transfers within one's own zones.
            if (move.From is not { Zone: CardZoneKind.Hand or CardZoneKind.Equipment, OwnerSeat: { } seat } ||
                move.To is { Zone: CardZoneKind.Hand or CardZoneKind.Equipment } && move.To.OwnerSeat == seat ||
                !participants.At(seat).IsAlive)
                continue;
            groups ??= [];
            var index = groups.FindIndex(g => g.Seat == seat);
            if (index < 0) groups.Add(new(seat, i, 1));
            else groups[index] = groups[index] with { Count = groups[index].Count + 1 };
        }
        if (handLosses is null && groups is null) return completed;
        var totals = turn.CardLossCounts;
        if (groups is not null)
        {
            var counts = totals?.ToArray() ?? new int[participants.Players.Count];
            foreach (var group in groups) counts[group.Seat]++;
            totals = Array.AsReadOnly(counts);
            completed = completed with { CardLossGroups = groups.AsReadOnly() };
        }
        turns._turnProgression = turn with
        {
            HandLossSeats = handLosses?.AsReadOnly() ?? turn.HandLossSeats,
            CardLossCounts = totals
        };
        return completed;
    }
}
