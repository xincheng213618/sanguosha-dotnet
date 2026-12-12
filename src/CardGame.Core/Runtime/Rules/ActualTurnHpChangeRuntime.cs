using CardGame.Core.EngineStates.Contracts;

namespace CardGame.Core;

public sealed partial record ActualTurnProgression
{
    internal IReadOnlyList<int>? HpReducedSeats { get; init; }
}

internal interface IActualTurnHpChangeQueries : IProgramSelectionQuery
{
    bool Reduced(int seat);
}

internal interface IActualTurnHpChangeCapture : IProgramRuntimeOperations
{
    bool Tracks { get; }
    bool Record(int seat, int before, int after);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class ActualTurnHpChangeRuntime(INativeFactDemand demand,
    ICoreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess turns)
    : IActualTurnHpChangeCapture, IActualTurnHpChangeQueries
{
    public bool Tracks => demand.RequiresFact(ProgramTrackedFact.FirstActualTurnHpChange);

    public bool Reduced(int seat) => turns._turnProgression.TurnNumber == turns._turnNumber &&
        turns._turnProgression.HpReducedSeats?.Contains(seat) == true;

    public bool Record(int seat, int before, int after)
    {
        if (before == after || !Tracks || turns._phase is TurnPhase.NotStarted or TurnPhase.Finished)
            return false;

        var turn = turns._turnProgression;
        if (turn.TurnNumber <= 0 || turn.TurnNumber != turns._turnNumber)
            return false;

        // An earlier recovery can consume the first change without consuming the first decrease.
        var first = turn.HpChangedSeats?.Contains(seat) != true;
        var reduced = before > after && turn.HpReducedSeats?.Contains(seat) != true;
        if (first || reduced)
            turns._turnProgression = turn with
            {
                HpChangedSeats = first ? Array.AsReadOnly<int>([.. turn.HpChangedSeats ?? [], seat]) : turn.HpChangedSeats,
                HpReducedSeats = reduced ? Array.AsReadOnly<int>([.. turn.HpReducedSeats ?? [], seat]) : turn.HpReducedSeats
            };
        return first;
    }
}
