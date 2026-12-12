namespace CardGame.Core;

internal interface IOlThunderChariot : IProgramRuntimeOperations
{
    Card Create(ProgramSkillFrame frame);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class OlThunderChariot(IProgramEquipmentCreation equipment, ISelectionParticipantQueries participants,
    ICardZoneQueries cards, IOwnedCardMoveQueries moves) : IOlThunderChariot
{
    public Card Create(ProgramSkillFrame frame)
    {
        if (frame.SkillId != "ol:pingyuan")
            throw new InvalidOperationException("The OL Thunder Chariot requires the active Pingyuan frame.");
        return equipment.Create(frame, new(CardKind.OlThunderChariot, Suit.Diamond, 9),
            BuiltInEquipmentContent.OlThunderChariotSource);
    }

    [ProgramCatalogValidation(924352)]
    private static void Validate(string path, SkillProgram program)
    {
        if (program.Id != BuiltInEquipmentContent.OlThunderChariotSource) return;
        if (program.Activations.Count != 0 || program.ViewAs.Count != 0 || program.Modifiers.Count != 0 ||
            program.Triggers is not [{
                Id: "discard-after-damage", Window: SkillProgramTriggerWindow.AfterDamageApplied,
                Subject: SkillProgramTriggerSubject.DamageSource, DamageOccurrence: SkillProgramDamageOccurrence.PerDamage,
                Optional: true, IsSkillInvocation: true, UsageScope: null, MarkerCost: null,
                Condition.Kind: SkillProgramTriggerConditionKind.DamageTargetIsOther,
                Effects: [{
                    Op: SkillProgramEffectOp.SelectAndMoveOwnedCard, Amount: 1, Target: SkillProgramEffectTarget.Owner,
                    ChooserRef.Kind: ProgramParticipantRef.Owner, CardOwnerRef.Kind: ProgramParticipantRef.EventTarget,
                    Zones: [CardZoneKind.Hand, CardZoneKind.Equipment, CardZoneKind.Judgment],
                    CardKinds.Count: 0, Suits.Count: 0, CardCategories.Count: 0,
                    Destination: SkillProgramCardDestination.DiscardPile, Condition.Kind: SkillProgramConditionKind.Always,
                    SkipIfNoCards: true, AwaitMovementTriggers: true, RevealBeforeMove: false
                }]
            }])
            throw new InvalidOperationException(path + ": OL Thunder Chariot requires one optional discard from another damaged character.");
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, 924352, SkillProgramEffectOp.SelectAndMoveOwnedCard)]
    internal bool HasDiscardTarget(ProgramTriggerLegalityContext gate)
    {
        if (gate.SkillId != BuiltInEquipmentContent.OlThunderChariotSource) return true;
        if (gate.Context.TargetSeat is not { } target || target == gate.OwnerSeat ||
            !participants.IsValidSeat(target) || !participants.IsAlive(target)) return false;
        foreach (var zone in gate.Trigger.Effects.Single().Zones)
        {
            var from = new CardLocation(zone, target);
            if (cards.CardsAt(from).Any(card => !moves.IsForeignEquipmentDiscardPrevented(
                    gate.OwnerSeat, card, from, OwnedCardMoveIntent.Discard)))
                return true;
        }
        return false;
    }
}
