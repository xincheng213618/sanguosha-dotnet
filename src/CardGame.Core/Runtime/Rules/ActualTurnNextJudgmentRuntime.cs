using CardGame.Core.EngineStates.Contracts;

namespace CardGame.Core;

internal interface IActualTurnNextJudgment : IProgramRuntimeOperations
{
    void Grant(ProgramSkillFrame frame, int cardId);
    (Card Card, CardConversionSource Source)? Consume();
}

internal sealed record NextJudgmentHandCard(int CardId, CardConversionSource Source);

public sealed partial record ActualTurnProgression
{
    internal NextJudgmentHandCard? NextJudgmentCard { get; init; }
}

public sealed partial record JudgmentFrame
{
    // Only the first hand departure belongs to this settlement. A later
    // replacement or disposition retains its usual movement owner.
    internal CardConversionSource? PendingHandReveal { get; init; }
    internal override bool OwnsNativeMovementSettlement => PendingHandReveal is not null;
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class ActualTurnNextJudgmentRuntime(
    ICoreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess turns,
    IProgramRuntimeFrames frames, ICardZoneQueries cards) : IActualTurnNextJudgment
{
    // An inserted phase can temporarily change the acting seat within the same actual turn.
    private bool IsCurrent(ActualTurnProgression turn) => turn.TurnNumber > 0 &&
        turn.TurnNumber == turns._turnNumber &&
        turns._phase is not (TurnPhase.NotStarted or TurnPhase.Finished);

    public void Grant(ProgramSkillFrame frame, int cardId)
    {
        var turn = turns._turnProgression;
        var current = frames.ActiveProgram(frame.Id);
        if (!IsCurrent(turn) || current.InstructionIndex != frame.InstructionIndex ||
            !cards.TryGetLocation(cardId, out var location) || location != CardLocation.Hand(current.OwnerSeat))
            throw new InvalidOperationException("The next judgment requires a current turn and the issuer's revealed hand card.");

        var source = new CardConversionSource(current.SkillId,
            RuntimeSkills.RuntimeRules_Core_ProgramLifecycle.GetProgramBindingId(current),
            current.OwnerSeat, current.SkillInstanceId);
        turns._turnProgression = turn with { NextJudgmentCard = new(cardId, source) };
    }

    public (Card Card, CardConversionSource Source)? Consume()
    {
        var turn = turns._turnProgression;
        if (turn.NextJudgmentCard is not { } grant) return null;
        // The next real judgment consumes the permission even when another
        // initial source wins or the physical card is no longer in this hand.
        turns._turnProgression = turn with { NextJudgmentCard = null };
        if (!IsCurrent(turn) || !cards.TryGetLocation(grant.CardId, out var location) ||
            location != CardLocation.Hand(grant.Source.OwnerSeat)) return null;
        return (cards.CardsAt(location).Single(card => card.Id == grant.CardId), grant.Source);
    }
}
