using CardGame.Core.EngineStates.Contracts;

namespace CardGame.Core;

internal interface IActualTurnDamageRecipients : IProgramSelectionQuery
{
    bool HasReceivedDamage(int seat);
    bool HasReceivedSlashDamageFromTurnOwner(int seat);
}

internal interface IActualTurnSlashDamageRecorder : IProgramRuntimeOperations
{
    void RecordAppliedSlashDamage(int sourceSeat, int targetSeat);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class ActualTurnDamageRecipientsRuntime(
    ICoreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess turns,
    IMatchParticipantStateAccess participants, INativeFactDemand demand)
    : IActualTurnDamageRecipients, IActualTurnSlashDamageRecorder
{
    public bool HasReceivedDamage(int seat)
    {
        var turn = turns._turnProgression;
        return IsCurrent(turn) && turn.DamageRecipientSeats?.Contains(seat) == true;
    }

    public bool HasReceivedSlashDamageFromTurnOwner(int seat)
    {
        var turn = turns._turnProgression;
        return IsCurrent(turn) && turn.OwnerSlashDamageRecipientSeats?.Contains(seat) == true;
    }

    public void RecordAppliedSlashDamage(int sourceSeat, int targetSeat)
    {
        if (!demand.RequiresFact(ProgramTrackedFact.ActualTurnOwnerSlashDamage))
            return;
        var turn = turns._turnProgression;
        if (!IsCurrent(turn) || sourceSeat != turn.OwnerSeat ||
            turn.OwnerSlashDamageRecipientSeats?.Contains(targetSeat) == true)
            return;
        turns._turnProgression = turn with
        {
            OwnerSlashDamageRecipientSeats = Array.AsReadOnly<int>([.. turn.OwnerSlashDamageRecipientSeats ?? [], targetSeat])
        };
    }

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, 4)]
    internal void RecordRecipient(DamageAppliedEvent damage)
    {
        var turn = turns._turnProgression;
        if (damage.Amount <= 0 || (uint)damage.TargetSeat >= (uint)participants.Players.Count ||
            !IsCurrent(turn) || turn.DamageRecipientSeats?.Contains(damage.TargetSeat) == true)
            return;

        turns._turnProgression = turn with
        {
            DamageRecipientSeats = Array.AsReadOnly<int>([.. turn.DamageRecipientSeats ?? [], damage.TargetSeat])
        };
    }

    private bool IsCurrent(ActualTurnProgression turn) => turn.TurnNumber > 0 &&
        turn.TurnNumber == turns._turnNumber && turn.OwnerSeat == turns._currentSeat &&
        turns._phase is not (TurnPhase.NotStarted or TurnPhase.Finished);
}
