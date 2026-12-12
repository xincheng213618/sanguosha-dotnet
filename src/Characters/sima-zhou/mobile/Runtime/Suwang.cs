namespace CardGame.Core;

[ProgramRuntimeModule]
[ProgramPassiveFactRequirements(Skill, ProgramTrackedFact.ActualCardUseHistory | ProgramTrackedFact.ActualTurnDamageAmounts)]
internal sealed class Suwang(IActualCardUseHistoryQueries history, IActualTurnDamageRecipients damage)
{
    private const string Skill = "mobile:suwang";
    private const int Order = 924441;

    [ProgramCatalogValidation(Order)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill) return;
        if (program.Activations.Count != 0 || program.Modifiers.Count != 0 || program.ViewAs.Count != 0 ||
            program.Triggers is not [
                { Id: "store", Window: SkillProgramTriggerWindow.AfterTurnEnded,
                  Subject: SkillProgramTriggerSubject.Owner, TurnOwnerScope: SkillProgramTurnOwnerScope.AnyLiving,
                  Optional: false, IsSkillInvocation: true, UsageScope: null, UsageLimit: null, DynamicUsageLimit: null,
                  MarkerCost: null, Condition.Kind: SkillProgramTriggerConditionKind.Always,
                  Effects: [{ Op: SkillProgramEffectOp.StoreTopCardInPublicPile, Target: SkillProgramEffectTarget.Owner,
                      Amount: int.MaxValue, Condition.Kind: SkillProgramConditionKind.Always }] },
                { Id: "obtain", Window: SkillProgramTriggerWindow.DrawPhaseStarting,
                  Subject: SkillProgramTriggerSubject.Owner, TurnOwnerScope: SkillProgramTurnOwnerScope.Own,
                  DrawPhaseMode: SkillProgramDrawPhaseMode.Replacement, Optional: true, IsSkillInvocation: true,
                  UsageScope: null, UsageLimit: null, DynamicUsageLimit: null, MarkerCost: null,
                  Condition.Kind: SkillProgramTriggerConditionKind.Always,
                  Effects: [
                      { Op: SkillProgramEffectOp.ObtainOwnPublicPile, Target: SkillProgramEffectTarget.Owner,
                        Condition.Kind: SkillProgramConditionKind.Always },
                      { Op: SkillProgramEffectOp.SelectTargets, Target: SkillProgramEffectTarget.Owner,
                        TargetKind: SkillProgramTargetKind.OtherLiving, MinimumTargets: 0, MaximumTargets: 1,
                        TargetAiOrder: SkillProgramTargetAiOrder.SupportDraw, Condition.Kind: SkillProgramConditionKind.Always },
                      { Op: SkillProgramEffectOp.Draw, Target: SkillProgramEffectTarget.SelectedTargets, Amount: 2,
                        TargetKind: null, AwaitMovementTriggers: true, FromBottom: false,
                        Condition.Kind: SkillProgramConditionKind.Always }
                  ] }
            ])
            throw new InvalidOperationException($"{path}: Suwang stores one top card at turn end and can replace Draw with the whole pile and one optional two-card gift.");
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, Order, SkillProgramEffectOp.StoreTopCardInPublicPile)]
    internal bool CanStore(ProgramTriggerLegalityContext gate)
    {
        if (gate.SkillId != Skill) return true;
        if (gate.Context is not { Window: SkillProgramTriggerWindow.AfterTurnEnded, SourceSeat: { } actor,
                HistoryPoint: { } current } || current.TurnOwnerSeat != actor ||
            damage.DamageReceivedAtTurnEnd(gate.OwnerSeat, current.ActualTurn, actor) is not (0 or 1) ||
            history.FindTurnEndPoint(current.ActualTurn, actor) is not { } end)
            return false;

        // A cancellation does not undo the original designation. Use the completed
        // turn's cutoff so another end-of-turn skill cannot add a qualifying use.
        bool Targeted(CardUseHistoryFact fact) => fact.Type == CardActionType.Use && fact.ActorSeat == actor &&
            ActualCardUseTargets.WasPrincipalTarget(history, fact, gate.OwnerSeat);
        if (history.ReadCardUseFacts(end, CardUseHistoryView.Finalizations).Any(Targeted)) return true;

        // A native virtual card without an action ID has a real confirmation
        // but never enters the accepted-action finalization view.
        return history.ReadCardUseFacts(end, CardUseHistoryView.Confirmations)
            .Any(fact => fact.ActionId is null && Targeted(fact));
    }
}
