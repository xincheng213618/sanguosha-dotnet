using CardGame.Core.EngineStates.Contracts;

namespace CardGame.Core;

public sealed partial record ActualTurnProgression
{
    internal IReadOnlyList<int>? DamageAmountsBySeat { get; init; }
    internal bool HasElementalDamage { get; init; }
}

internal interface IActualTurnDamageRecipients : IProgramSelectionQuery
{
    bool HasReceivedDamage(int seat);
    int? DamageReceivedAtTurnEnd(int seat, int actualTurn, int turnOwner);
    bool HasElementalDamageAtTurnEnd(int actualTurn, int turnOwner);
    bool HasReceivedSlashDamageFromTurnOwner(int seat);
    bool IsFirstDamageDealtByTurnOwner(long damageFrameId);
}

internal interface IActualTurnDamageRecorder : IProgramRuntimeOperations
{
    void RecordAppliedDamage(DamageFrame damage, bool isSlash);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class ActualTurnDamageRecipientsRuntime(
    ICoreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess turns,
    IMatchParticipantStateAccess participants, INativeFactDemand demand)
    : IActualTurnDamageRecipients, IActualTurnDamageRecorder
{
    public bool HasReceivedDamage(int seat)
    {
        var turn = turns._turnProgression;
        return IsCurrent(turn) && turn.DamageRecipientSeats?.Contains(seat) == true;
    }

    private ActualTurnProgression? Completed(int actualTurn, int turnOwner)
    {
        var turn = turns._turnProgression;
        if (!demand.RequiresFact(ProgramTrackedFact.ActualTurnDamageAmounts) ||
            turns._phase != TurnPhase.Finished || actualTurn != turns._turnNumber || turn.TurnNumber != actualTurn ||
            turn.OwnerSeat != turnOwner || turns._currentSeat != turnOwner)
            return null;
        return turn;
    }

    public bool HasElementalDamageAtTurnEnd(int actualTurn, int turnOwner) =>
        Completed(actualTurn, turnOwner)?.HasElementalDamage == true;

    public int? DamageReceivedAtTurnEnd(int seat, int actualTurn, int turnOwner)
    {
        if ((uint)seat >= (uint)participants.Players.Count || Completed(actualTurn, turnOwner) is not { } turn) return null;
        return turn.DamageAmountsBySeat?[seat] ?? 0;
    }

    public bool HasReceivedSlashDamageFromTurnOwner(int seat)
    {
        var turn = turns._turnProgression;
        return IsCurrent(turn) && turn.OwnerSlashDamageRecipientSeats?.Contains(seat) == true;
    }

    public bool IsFirstDamageDealtByTurnOwner(long damageFrameId)
    {
        var turn = turns._turnProgression;
        return IsCurrent(turn) && turn.OwnerFirstDamageFrameId == damageFrameId;
    }

    public void RecordAppliedDamage(DamageFrame damage, bool isSlash)
    {
        var turn = turns._turnProgression;
        if (!IsCurrent(turn) || damage.SourceSeat != turn.OwnerSeat || damage.Amount <= 0)
            return;
        // Reserve the original applied segment before nested damage or a dying window can finish first.
        if (turn.OwnerFirstDamageFrameId is null && demand.RequiresFact(ProgramTrackedFact.FirstActualTurnOwnerDamage))
        {
            turn = turn with { OwnerFirstDamageFrameId = damage.Id };
            turns._turnProgression = turn;
        }
        if (!isSlash || !demand.RequiresFact(ProgramTrackedFact.ActualTurnOwnerSlashDamage) ||
            turn.OwnerSlashDamageRecipientSeats?.Contains(damage.TargetSeat) == true)
            return;
        turns._turnProgression = turn with
        {
            OwnerSlashDamageRecipientSeats = Array.AsReadOnly<int>([.. turn.OwnerSlashDamageRecipientSeats ?? [], damage.TargetSeat])
        };
    }

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, 4)]
    internal void RecordRecipient(DamageAppliedEvent damage)
    {
        var turn = turns._turnProgression;
        if (damage.Amount <= 0 || (uint)damage.TargetSeat >= (uint)participants.Players.Count || !IsCurrent(turn))
            return;

        // Keep every applied point on this actual turn. Damage during the subsequent
        // after-turn window belongs outside the completed turn's cutoff.
        if (demand.RequiresFact(ProgramTrackedFact.ActualTurnDamageAmounts))
        {
            var amounts = turn.DamageAmountsBySeat?.ToArray() ?? new int[participants.Players.Count];
            amounts[damage.TargetSeat] = checked(amounts[damage.TargetSeat] + damage.Amount);
            turn = turn with
            {
                DamageAmountsBySeat = Array.AsReadOnly(amounts),
                HasElementalDamage = turn.HasElementalDamage || damage.Nature != DamageNature.Normal
            };
        }
        if (turn.DamageRecipientSeats?.Contains(damage.TargetSeat) != true)
            turn = turn with
            {
                DamageRecipientSeats = Array.AsReadOnly<int>([.. turn.DamageRecipientSeats ?? [], damage.TargetSeat])
            };
        turns._turnProgression = turn;
    }

    private bool IsCurrent(ActualTurnProgression turn) => turn.TurnNumber > 0 &&
        turn.TurnNumber == turns._turnNumber && turn.OwnerSeat == turns._currentSeat &&
        turns._phase is not (TurnPhase.NotStarted or TurnPhase.Finished);
}
