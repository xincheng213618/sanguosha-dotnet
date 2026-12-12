namespace CardGame.Core;

// Both discards use ordinary owned-card bindings. The judgment area is sampled
// only after the first discard and its movement observers have finished.
[ProgramRuntimeModule]
internal sealed class Feiyang(ICardZoneQueries cards, IOwnedCardMoveQueries legality,
    IProgramRuntimeFrames frames, IProgramCompletionFacts facts)
{
    private const int Order = 925130;
    private const string Skill = "shan:feiyang";

    [ProgramCatalogValidation(Order)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill) return;
        if (program.Activations.Count != 0 || program.Triggers is not
            [{ Id: "clear", Window: SkillProgramTriggerWindow.JudgmentPhaseStarting, Optional: true,
                Subject: SkillProgramTriggerSubject.Owner, TurnOwnerScope: SkillProgramTurnOwnerScope.Own,
                Effects: [
                    { Op: SkillProgramEffectOp.SelectOwnedCards, MinimumCards: 2, MaximumCards: 2,
                        Zones: [CardZoneKind.Hand, CardZoneKind.Equipment], ResultBind: "cost" },
                    { Op: SkillProgramEffectOp.MoveBoundCards, SourceBind: "cost", ResultBind: "paid",
                        Destination: SkillProgramCardDestination.DiscardPile, AwaitMovementTriggers: true, ExceptBind: null },
                    { Op: SkillProgramEffectOp.SelectOwnedCards, NumberExpression: SkillProgramNumberExpression.AllOwnedZoneCards,
                        Zones: [CardZoneKind.Judgment], ResultBind: "delays" },
                    { Op: SkillProgramEffectOp.MoveBoundCards, SourceBind: "delays",
                        Destination: SkillProgramCardDestination.DiscardPile, AwaitMovementTriggers: true, ExceptBind: null }
                ] } trigger] ||
            trigger.Effects.Any(e => e.Target != SkillProgramEffectTarget.Owner || e.TargetReference is not null ||
                e.Condition.Kind != SkillProgramConditionKind.Always || e.AllowDecline ||
                e.CardKinds.Count != 0 || e.Suits.Count != 0))
            throw new InvalidOperationException($"{path}: Feiyang requires two owned discards before clearing the judgment area.");
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.AfterCondition, Order, SkillProgramEffectOp.SelectOwnedCards)]
    internal bool Available(ProgramTriggerLegalityContext gate)
    {
        if (gate.SkillId != Skill) return true;
        var seat = gate.OwnerSeat;
        if (cards.Count(CardLocation.Judgment(seat)) == 0) return false;
        var remaining = 2;
        foreach (var zone in gate.Trigger.Effects[0].Zones)
        {
            var location = new CardLocation(zone, seat);
            foreach (var card in cards.CardsAt(location))
                if (!legality.IsSelfHandCategoryDiscardForbidden(seat, card, location, OwnedCardMoveIntent.Discard) &&
                    --remaining == 0) return true;
        }
        return false;
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    internal static bool Paid(ProgramSkillFrame frame) =>
        frame is { SkillId: Skill, TriggerId: "clear", InstructionIndex: >= 2 and <= 4 } &&
        frame.CardSetBindings.Any(b => b is { Name: "paid", IsReadOnlySnapshot: true, CardIds.Count: 2 });

    [ProgramContinuation(ProgramContinuationKind.Movement, Order)]
    internal bool FinishPaidDiscard(ProgramSkillFrame frame)
    {
        if (!Paid(frame) || frame.PendingMovementContinuation?.SubjectSeat != frame.OwnerSeat ||
            !facts.Alive(frame.OwnerSeat) || facts.CanInvokeProgramSkill(frame)) return false;
        frames.ReplaceTop(frame with { PendingMovementContinuation = null });
        frames.AdvanceProgram(frame.Id);
        return true;
    }
}
