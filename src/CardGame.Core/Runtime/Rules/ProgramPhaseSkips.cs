using CardGame.Core.EngineStates.Contracts;
using Effects = CardGame.Core.GameEngine.DelayedTurnEffects;

namespace CardGame.Core;

internal interface IProgramPhaseSkips : IProgramRuntimeOperations
{
    void Schedule(ProgramSkillFrame frame, int targetSeat, int count);
}

public sealed partial class CharacterState
{
    // Unlike a next-Draw obligation this expires with the recipient's very
    // next turn, even when that entire turn is skipped.
    internal Effects NextTurnPhaseSkips { get; set; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class ProgramPhaseSkips(IProgramRuntimeFrames frames, IMatchParticipantStateAccess participants,
    IActualDiscardRecoveryPhaseQueries phases, ICoreDelayedTurnEffectsPendingTurnDelayedEffectsAccess turn)
    : IProgramPhaseSkips
{
    private static ReadOnlySpan<Effects> Slots =>
    [
        Effects.SkipPreparationPhase, Effects.SkipJudgmentPhase, Effects.SkipDrawPhase,
        Effects.SkipPlayPhase, Effects.SkipDiscardPhase, Effects.SkipEndingPhase
    ];

    // Issue once on the original preparation frame. Both owners keep only
    // the agreed natural slots, independent of later HP or source changes.
    public void Schedule(ProgramSkillFrame frame, int targetSeat, int count)
    {
        if (frames.Top is not ProgramSkillFrame active || active.Id != frame.Id ||
            active.InstructionIndex != frame.InstructionIndex || active.OwnerSeat != frame.OwnerSeat ||
            phases.Current() is not { Kind: ActualDiscardRecoveryPhaseKind.Preparation } phase ||
            phase.ActorSeat != active.OwnerSeat || phase.ActualTurnOwnerSeat != active.OwnerSeat ||
            (uint)targetSeat >= (uint)participants.Players.Count || targetSeat == active.OwnerSeat)
            throw new InvalidOperationException("Ordered phase skips require the original preparation and a different recipient.");
        if (count <= 0) return;

        // Preparation is in progress. Only the remaining slots of this turn
        // can be skipped; the recipient counts from Preparation as slot one.
        for (var slot = 1; slot < Slots.Length && slot <= count; slot++)
            turn._pendingTurnDelayedEffects |= Slots[slot];
        var target = participants.At(targetSeat);
        if (target.IsAlive && count <= Slots.Length)
            target.NextTurnPhaseSkips |= Slots[count - 1];
    }

    internal static Effects TakeNextTurn(CharacterState owner)
    {
        var issued = owner.NextTurnPhaseSkips;
        owner.NextTurnPhaseSkips = Effects.None;
        return issued;
    }
}
