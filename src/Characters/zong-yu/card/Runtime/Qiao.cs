namespace CardGame.Core;

[ProgramRuntimeModule]
internal sealed class Qiao(IProgramBoundCardFacts cards, IMatchParticipantStateAccess players)
{
    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.AfterInitialPayments, 927501, SkillProgramEffectOp.SelectAndMoveOwnedCard)]
    internal bool CanDiscardFromUser(ProgramTriggerLegalityContext gate)
    {
        if (gate.SkillId != "card:qiao") return true;
        if (gate.WindowContext is not { Window: SkillProgramTriggerWindow.CardUseTargetsFinalized,
                CardUse: { ActorSeat: var actor } } || actor == gate.OwnerSeat || !players.At(actor).IsAlive)
            return false;
        return gate.Trigger.Effects[0].Zones.Any(zone => cards.CardsAt(new(zone, actor))
            .Any(card => !cards.ForeignDiscardPrevented(gate.OwnerSeat, card, new(zone, actor), OwnedCardMoveIntent.Discard)));
    }
}
