namespace CardGame.Core;

[ProgramRuntimeModule]
internal sealed class Shishu(IProgramTurnQueries turns)
{
    private const int Order = 924502;
    private const string Skill = "mobile:shishu";

    [ProgramCatalogValidation(Order)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill) return;
        if (program.Activations.Count != 0 || program.ViewAs.Count != 0 || program.Modifiers.Count != 0 ||
            program.Triggers is not [
                { Id: "receive", Window: SkillProgramTriggerWindow.CardsMoved, Subject: SkillProgramTriggerSubject.Owner,
                  MovementOccurrence: SkillProgramMovementOccurrence.PerOwnerCardsReceived,
                  SourceZones: [CardZoneKind.Hand, CardZoneKind.Equipment], MovementDiscardOnly: false,
                  MovementReasons.Count: 0, ExcludedMovementReasons.Count: 0, IgnoreOwnSkillMovements: false,
                  CardKinds.Count: 0, CardCategories.Count: 0, Suits.Count: 0, GainPhaseQualification: null,
                  OwnerZoneLoss: null, Invocation: null,
                  Optional: false, IsSkillInvocation: true, MarkerCost: null, UsageScope: null, UsageLimit: null,
                  DynamicUsageLimit: null, Condition.Kind: SkillProgramTriggerConditionKind.Always,
                  Effects: [{ Op: SkillProgramEffectOp.DiscardReceivedOrGiveOtherCategory,
                      Target: SkillProgramEffectTarget.Owner, Condition.Kind: SkillProgramConditionKind.Always }] }])
            throw new InvalidOperationException($"{path}: Shishu requires a mandatory recipient choice for each owned delivery.");
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, Order,
        SkillProgramEffectOp.DiscardReceivedOrGiveOtherCategory)]
    internal bool DuringRecipientTurn(ProgramTriggerLegalityContext gate) => gate.SkillId != Skill ||
        gate.WindowContext is { TargetSeat: { } recipient, MovementBatch: { TurnNumber: > 0 } batch } &&
        batch.TurnNumber == turns.TurnNumber && batch.MovementTiming is { ActualTurnOwnerSeat: var owner,
            Phase: not (TurnPhase.NotStarted or TurnPhase.Finished) } && recipient == owner;
}
