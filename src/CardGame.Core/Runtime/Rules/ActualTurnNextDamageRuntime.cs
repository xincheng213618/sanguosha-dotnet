using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal interface IActualTurnNextDamage : IProgramRuntimeOperations
{
    void Grant(ProgramSkillFrame frame, int targetSeat, int amount);
}

internal sealed record NextDamageGrant(long FrameId, int InstructionIndex, CardUseEffectSource Source,
    int TargetSeat, int Amount);

internal sealed record NextDamageReservation(int TargetSeat, int IncomingAmount,
    IReadOnlyList<NextDamageGrant> Grants);

public sealed partial record ActualTurnProgression
{
    internal IReadOnlyList<NextDamageGrant>? NextDamageGrants { get; init; }
}

public sealed partial record CardAttackState
{
    internal NextDamageReservation? NextDamage { get; init; }
}

public sealed partial record AttackAttemptState
{
    internal NextDamageReservation? NextDamage { get; init; }
}

// The turn owns issued grants. Only the native attack that used a grant can
// consume it, and only after its recipient actually takes positive damage.
[ProgramRuntimeModule, ProgramCapability]
internal sealed class ActualTurnNextDamageRuntime(
    ICoreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess turns,
    IProgramRuntimeFrames frames, IProgramRuntimeEvents events, ISelectionParticipantQueries seats,
    CoreGameEngineProgramAttackAttemptEntries attacks, CoreGameEngineCardAttackStateEntries cards)
    : IActualTurnNextDamage
{
    private bool IsCurrent(ActualTurnProgression turn) => turn.TurnNumber > 0 &&
        turn.TurnNumber == turns._turnNumber && turn.OwnerSeat == turns._currentSeat &&
        turns._phase is not (TurnPhase.NotStarted or TurnPhase.Finished);

    public void Grant(ProgramSkillFrame frame, int targetSeat, int amount)
    {
        var turn = turns._turnProgression;
        var current = frames.ActiveProgram(frame.Id);
        if (!IsCurrent(turn) || amount <= 0 || !seats.IsValidSeat(targetSeat) ||
            !seats.IsValidSeat(current.OwnerSeat) || current.InstructionIndex != frame.InstructionIndex ||
            current.TriggerId is null && string.IsNullOrWhiteSpace(current.ActivationId) ||
            turn.NextDamageGrants?.Any(g => g.FrameId == current.Id &&
                g.InstructionIndex == current.InstructionIndex && g.TargetSeat == targetSeat) == true)
            throw new InvalidOperationException("Next damage requires a distinct active instruction, recipient and positive amount.");

        var source = RuntimeSkills.RuntimeRules_Core_CardUseModules.CreateProgramTurnEffectSource(current);
        var grant = new NextDamageGrant(current.Id, current.InstructionIndex, source, targetSeat, amount);
        turns._turnProgression = turn with
        {
            NextDamageGrants = Array.AsReadOnly<NextDamageGrant>([.. turn.NextDamageGrants ?? [], grant])
        };
    }

    [ProgramDamageHook(ProgramDamagePhase.FactModifiers, 923424)]
    internal IEnumerable<(CardUseEffectSource Source, int Amount)> Reserve(GameEngine.IDamageAttempt attack)
    {
        var turn = turns._turnProgression;
        if (turn.NextDamageGrants is not { Count: > 0 } issued || !IsCurrent(turn) || attack.DamageAmount <= 0)
            return [];

        var grants = issued.Where(g => g.TargetSeat == attack.TargetSeat &&
            !ReservedByParent(attack.ResolutionId, g)).ToArray();
        if (grants.Length == 0) return [];
        var reservation = new NextDamageReservation(attack.TargetSeat, attack.DamageAmount, Array.AsReadOnly(grants));
        Update(attack, reservation, attack.DamageAmount);
        return grants.Select(g => (g.Source, g.Amount));
    }

    // A nested hit cannot reuse an outer hit's pending modifiers. Prevention
    // discards the attack receipt without removing any grants from the turn.
    private bool ReservedByParent(long id, NextDamageGrant grant)
    {
        while (frames.ParentOf(id) is { } parent)
        {
            var reservation = parent switch
            {
                CardUseFrame use => use.CardAttack?.NextDamage,
                JudgmentFrame judgment => judgment.CardAttack?.NextDamage,
                ProgramSkillFrame program => program.AttackAttempt?.NextDamage ?? program.CardAttack?.NextDamage,
                _ => null
            };
            if (reservation?.Grants.Contains(grant) == true) return true;
            id = parent.Id;
        }
        return false;
    }

    private NextDamageReservation? Receipt(GameEngine.IDamageAttempt attack) =>
        attack is NativeOwners.ProgramAttackHandle
            ? attacks.GetProgramAttackState(attack.ResolutionId).NextDamage
            : cards.GetCardAttackState(attack.ResolutionId).NextDamage;

    private void Update(GameEngine.IDamageAttempt attack, NextDamageReservation? reservation, int amount)
    {
        if (attack is NativeOwners.ProgramAttackHandle)
            attacks.UpdateProgramAttackState(attack.ResolutionId, state =>
                state with { NextDamage = reservation, DamageAmount = amount });
        else
            cards.UpdateCardAttackState(attack.ResolutionId, state =>
                state! with { NextDamage = reservation, DamageAmount = amount });
    }

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, 923424)]
    internal void Consume(DamageAppliedEvent applied)
    {
        var turn = turns._turnProgression;
        if (turn.NextDamageGrants is not { Count: > 0 } issued || !IsCurrent(turn) || applied.Amount <= 0 ||
            frames.Top is not DamageFrame { IsVirtual: false, AppliedHpAfter: not null } damage ||
            damage.Amount != applied.Amount || damage.TargetSeat != applied.TargetSeat || damage.SourceSeat != applied.SourceSeat ||
            attacks.CurrentDamageAttempt is not { } attack || attack.ResolutionId != damage.ParentFrameId ||
            Receipt(attack) is not { } receipt || receipt.TargetSeat != applied.TargetSeat)
            return;
        // Discards in this damage window can issue further grants for a later hit.
        var remaining = issued.Where(g => !receipt.Grants.Contains(g)).ToArray();
        if (remaining.Length + receipt.Grants.Count != issued.Count)
            throw new InvalidOperationException("A damage recipient lost its original turn grants.");
        turns._turnProgression = turn with { NextDamageGrants = Array.AsReadOnly(remaining) };
    }

    [ProgramDamageHook(ProgramDamagePhase.BeforeChainAdvance, 923424)]
    internal void LeaveRecipient(GameEngine.IDamageAttempt attack)
    {
        if (turns._turnProgression.NextDamageGrants is null || Receipt(attack) is not { } receipt) return;
        // The first elemental hit establishes the propagation base. A modifier
        // applied only to a later recipient must not pass on to the next one.
        var amount = attack.IsChainPropagation
            ? Math.Min(attack.DamageAmount, receipt.IncomingAmount)
            : attack.DamageAmount;
        Update(attack, null, amount);
    }

    [ProgramRuleObserver(ProgramRulePhase.AfterEvent, 923424)]
    internal void Redirect(ProgramDamageTransferredEvent transfer)
    {
        if (turns._turnProgression.NextDamageGrants is not { Count: > 0 } ||
            attacks.CurrentDamageAttempt is not { DamageRedirected: true } attack ||
            attack.ResolutionId != transfer.ResolutionId || attack.TargetSeat != transfer.TargetSeat) return;
        // The transfer already carries a frozen amount. The former target
        // did not take damage, so its grants are available for a later hit.
        if (Receipt(attack) is not null) Update(attack, null, attack.DamageAmount);
        EnterRecipient(attack);
    }

    [ProgramDamageHook(ProgramDamagePhase.AfterChainAdvance, 923424)]
    internal void EnterRecipient(GameEngine.IDamageAttempt attack)
    {
        // Some chains carry an already finalized amount. Apply only this
        // recipient's grants without replaying unrelated source modifiers.
        if (!attack.DamageAmountFinalized) return;
        foreach (var (source, amount) in Reserve(attack))
        {
            var before = attack.DamageAmount;
            var after = checked(before + amount);
            Update(attack, Receipt(attack), after);
            events.AdvanceFact(new ProgramCardDamageModifiedEvent(attack.ResolutionId, source,
                attack.TargetSeat, attack.EffectiveCardKind, before, after));
        }
    }
}
