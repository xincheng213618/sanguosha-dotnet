using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal interface IIncomingDamageEffects : IProgramRuntimeOperations
{
    GameEngine.IDamageAttempt Current(ProgramSkillFrame frame);
    void BlockRecovery(ProgramSkillFrame frame);
    void DeferMaxHpLoss(ProgramSkillFrame frame, int amount);
    bool TryDischarge(GameEngine.IDamageAttempt attack);
    void Resume(HpChangedTriggerWindowFrame child);
}

internal sealed record DamageRecoveryBlock(CardUseEffectSource Source, int? SourceSeat, int TargetSeat);
internal sealed record DamageMaxHpLoss(CardUseEffectSource Source, int RecipientSeat, int Amount);

public sealed partial record ActualTurnProgression
{
    internal IReadOnlyList<DamageRecoveryBlock>? RecoveryBlocks { get; init; }
    internal bool BlocksRecovery(int seat) =>
        RecoveryBlocks?.Any(block => block.SourceSeat == seat || block.TargetSeat == seat) == true;
}

public sealed partial record CardAttackState
{
    internal IReadOnlyList<DamageMaxHpLoss>? DeferredMaxHpLosses { get; init; }
}

public sealed partial record AttackAttemptState
{
    internal IReadOnlyList<DamageMaxHpLoss>? DeferredMaxHpLosses { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class IncomingDamageEffects(IProgramRuntimeFrames frames, IMatchParticipantStateAccess participants,
    ICoreActualTurnProgressTurnProgressionAccess turns, CoreGameEngineProgramAttackAttemptEntries attacks,
    CoreGameEngineCardAttackStateEntries cards, DeferredRuntime<ProgramHealthStateRuntime> health,
    CoreGameEngineHpChangeProgramsEntries changes, CoreNativeDamageCompletionEntries completion)
    : IIncomingDamageEffects
{
    public GameEngine.IDamageAttempt Current(ProgramSkillFrame frame)
    {
        if (frames.Top is not ProgramSkillFrame active || active.Id != frame.Id || active.TriggerId is null ||
            active.WindowContext is not { Window: SkillProgramTriggerWindow.BeforeDamageApplied } context ||
            frames.ParentOf(frame.Id) is not BeforeDamageProgramWindowFrame
                { Prevented: false, RedirectedTargetSeat: null, Amount: > 0 } window ||
            context.ParentFrameId != window.Id || context.Amount != window.Amount ||
            attacks.CurrentDamageAttempt is not { } attack ||
            (window.ContinuationAttackResolutionId ?? window.ParentFrameId) != attack.ResolutionId ||
            window.SourceSeat != attack.SourceSeat || window.TargetSeat != attack.TargetSeat ||
            context.SourceSeat != (attack.IsSourceLess ? (int?)null : attack.SourceSeat) ||
            context.TargetSeat != attack.TargetSeat)
            throw new InvalidOperationException("The incoming effect lost its current damage and recipient.");
        return attack;
    }

    public void BlockRecovery(ProgramSkillFrame frame)
    {
        var attack = Current(frame);
        var turn = turns._turnProgression;
        if (turn.TurnNumber <= 0) return;
        var block = new DamageRecoveryBlock(RuntimeSkills.RuntimeRules_Core_CardUseModules.CreateProgramTurnEffectSource(frame),
            attack.IsSourceLess ? null : attack.SourceSeat, attack.TargetSeat);
        if (turn.RecoveryBlocks?.Contains(block) == true) return;
        turns._turnProgression = turn with
        {
            RecoveryBlocks = Array.AsReadOnly<DamageRecoveryBlock>([.. turn.RecoveryBlocks ?? [], block])
        };
    }

    private IReadOnlyList<DamageMaxHpLoss>? Pending(GameEngine.IDamageAttempt attack) =>
        attack is NativeOwners.ProgramAttackHandle
            ? attacks.GetProgramAttackState(attack.ResolutionId).DeferredMaxHpLosses
            : cards.GetCardAttackState(attack.ResolutionId).DeferredMaxHpLosses;

    private void Set(GameEngine.IDamageAttempt attack, IReadOnlyList<DamageMaxHpLoss>? losses)
    {
        if (attack is NativeOwners.ProgramAttackHandle)
            attacks.UpdateProgramAttackState(attack.ResolutionId, state => state with { DeferredMaxHpLosses = losses });
        else
            cards.UpdateCardAttackState(attack.ResolutionId, state => state! with { DeferredMaxHpLosses = losses });
    }

    public void DeferMaxHpLoss(ProgramSkillFrame frame, int amount)
    {
        var attack = Current(frame);
        if (amount is < 1 or > 20)
            throw new InvalidOperationException("A deferred maximum HP loss requires a positive bounded amount.");
        var loss = new DamageMaxHpLoss(RuntimeSkills.RuntimeRules_Core_CardUseModules.CreateProgramTurnEffectSource(frame),
            attack.TargetSeat, amount);
        Set(attack, Array.AsReadOnly<DamageMaxHpLoss>([.. Pending(attack) ?? [], loss]));
    }

    // Drain each issued cost before the attack advances to another recipient.
    // Remove it before dispatching health observers, which can suspend this owner.
    public bool TryDischarge(GameEngine.IDamageAttempt attack)
    {
        while (Pending(attack) is { Count: > 0 } pending)
        {
            var loss = pending[0];
            Set(attack, pending.Count == 1 ? null : Array.AsReadOnly(pending.Skip(1).ToArray()));
            var target = participants.At(loss.RecipientSeat);
            if (!attack.DamageSegmentWasApplied || attack.TargetSeat != target.Seat || !target.IsAlive) continue;
            if (frames.Top?.Id != attack.ResolutionId)
                throw new InvalidOperationException("Maximum HP loss must settle on its original attack.");
            health.Value.ApplyMaximumHp(attack.ResolutionId, target, -loss.Amount, loss.Source.SkillId);
            if (changes.TryBeginHpChangedProgramWindow(attack.ResolutionId, PostEventContinuation.DamageTargetMaxHpLoss))
                return true;
        }
        return false;
    }

    public void Resume(HpChangedTriggerWindowFrame child)
    {
        if (child.Continuation != PostEventContinuation.DamageTargetMaxHpLoss ||
            attacks.CurrentDamageAttempt is not { DamageSegmentWasApplied: true } attack ||
            frames.Top?.Id != attack.ResolutionId || child.Change.ParentFrameId != attack.ResolutionId ||
            child.ResumeFrameId != attack.ResolutionId || child.Change.TargetSeat != attack.TargetSeat)
            throw new InvalidOperationException("Maximum HP observers lost their damage return.");
        completion.CompleteDamageAttack(attack);
    }
}
