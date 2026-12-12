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
}

internal interface IActualTurnCardLossQueries : IProgramSelectionQuery
{
    int Count(int seat);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class ActualTurnCardLossRuntime(
    ICoreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess turns,
    IMatchParticipantStateAccess participants, INativeFactDemand demand) : IActualTurnCardLossQueries
{
    public int Count(int seat) => turns._turnProgression.TurnNumber == turns._turnNumber
        ? turns._turnProgression.CardLossCounts?[seat] ?? 0 : 0;

    [ProgramPipelineHook(ProgramPipelinePhase.CompleteMovementBatch, 924268)]
    internal CardMovementBatchContext RecordLosses(CardMovementBatchBuilder batch, CardMovementBatchContext completed)
    {
        var turn = turns._turnProgression;
        if (!demand.RequiresFact(ProgramTrackedFact.ActualTurnCardLoss) || turn.TurnNumber <= 0 ||
            turn.TurnNumber != completed.TurnNumber || turn.TurnNumber != turns._turnNumber ||
            turns._phase is TurnPhase.NotStarted or TurnPhase.Finished)
            return completed;

        // Account once per former holder in the atomic batch. A subsequent exit
        // from Processing, or a transfer between one's own hand and field, is not another loss.
        List<CardLossGroup>? groups = null;
        for (var i = 0; i < completed.Movements.Count; i++)
        {
            var move = completed.Movements[i];
            if (move.From is not { Zone: CardZoneKind.Hand or CardZoneKind.Equipment, OwnerSeat: { } seat } ||
                move.To is { Zone: CardZoneKind.Hand or CardZoneKind.Equipment } && move.To.OwnerSeat == seat ||
                !participants.At(seat).IsAlive)
                continue;
            groups ??= [];
            var index = groups.FindIndex(g => g.Seat == seat);
            if (index < 0) groups.Add(new(seat, i, 1));
            else groups[index] = groups[index] with { Count = groups[index].Count + 1 };
        }
        if (groups is null) return completed;
        var counts = turn.CardLossCounts?.ToArray() ?? new int[participants.Players.Count];
        foreach (var group in groups) counts[group.Seat]++;
        turns._turnProgression = turn with { CardLossCounts = Array.AsReadOnly(counts) };
        return completed with { CardLossGroups = groups.AsReadOnly() };
    }
}
