using CardGame.Core.EngineStates.Contracts;

namespace CardGame.Core;

public sealed partial record ActualTurnProgression
{
    internal bool HasRecovery { get; init; }
}

internal interface IActualTurnRecoveryQueries : IProgramSelectionQuery
{
    bool HasRecovery { get; }
}

// The turn owns this fact, including recoveries before a listener acquired its skill.
[ProgramRuntimeModule, ProgramCapability]
internal sealed class ActualTurnRecoveryRuntime(
    ICoreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess turns,
    IProgramRuntimeFrames frames, IProgramContentQueries content) : IActualTurnRecoveryQueries
{
    public bool HasRecovery => turns._turnProgression.HasRecovery &&
        turns._turnProgression.TurnNumber == turns._turnNumber;

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, 923423)]
    internal void RecordRecovery(RecoveryAppliedEvent applied)
    {
        var turn = turns._turnProgression;
        if (turn.HasRecovery || turn.TurnNumber <= 0 || turn.TurnNumber != turns._turnNumber ||
            turns._phase is TurnPhase.NotStarted or TurnPhase.Finished ||
            applied.Amount <= 0 || frames.Top is not RecoveryFrame recovery ||
            recovery.TargetSeat != applied.TargetSeat || applied.RemainingHp <= recovery.HpBefore ||
            !content.UsesTriggerCondition(SkillProgramTriggerConditionKind.AnyRecoveryThisTurn))
            return;
        turns._turnProgression = turn with { HasRecovery = true };
    }
}
