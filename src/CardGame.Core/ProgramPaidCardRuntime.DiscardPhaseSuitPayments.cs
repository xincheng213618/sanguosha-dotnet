namespace CardGame.Core;

internal sealed partial class ProgramPaidCardRuntime
{
    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.AfterInitialPayments, 87468, SkillProgramEffectOp.SelectAndMoveOwnedCard)]
    internal bool HasAbsentSuitPayment(ProgramTriggerLegalityContext gate)
    {
        if (gate.Features.FirstNonTargetSelection is not { ExcludeDiscardPhaseSuits: true } payment)
            return true;
        return OwnedCardPaymentCandidates(gate.OwnerSeat, gate.SkillId, gate.Candidate.SkillInstanceId,
            gate.OwnerSeat, gate.OwnerSeat, payment.Zones, OwnedCardMoveIntent.Discard, payment.CardCategories,
            payment.CardKinds, payment.Suits, (zone, card) => CanPayAbsentSuit(gate.Context, gate.OwnerSeat, zone, card)).Any();
    }

    // Native discard entry clears this ledger on every actual phase, including
    // an empty one. It retains the effective suit even if a card later moves.
    private bool CanPayAbsentSuit(ProgramSkillWindowContext? context, int owner, CardZoneKind zone, Card card)
    {
        if (context is not { Window: SkillProgramTriggerWindow.DiscardPhaseEnded } ||
            context.SourceSeat != _turn.CurrentSeat || context.OwnerSeat != owner ||
            _facts.SelfDiscardForbidden(owner, card, new CardLocation(zone, owner), OwnedCardMoveIntent.Discard))
            return false;
        var suit = _facts.EffectiveSuit(owner, card);
        return suit != Suit.None && (_discardSuits._fullDiscardPhaseSuitTurn != _turn.TurnNumber ||
            !_discardSuits._fullDiscardPhaseSuits.Contains(suit));
    }
}
