namespace CardGame.Core;

internal sealed class AnniversaryKuangbiCommittedUseContract : IProgramCommittedUseContract
{
    public string SkillId => "card:anniversary-jie-kuangbi";

    public void ValidateTrigger(SkillProgramTrigger trigger)
    {
        if (trigger is not { Window: SkillProgramTriggerWindow.CardUseCommitted, OwnerRelation: SkillProgramCardActionOwnerRelation.Actor,
            IncludeResponseUses: true, Optional: false, IsSkillInvocation: false,
            Condition.Kind: SkillProgramTriggerConditionKind.Always, CardKinds.Count: 0, CardCategories.Count: 0,
            Effects: [
                { Op: SkillProgramEffectOp.SpendDeferredCardByUseSuit },
                { Op: SkillProgramEffectOp.Draw, Target: SkillProgramEffectTarget.SelectedTargets, Amount: 1,
                    NumberExpression: null, AmountExpression: null, TargetReference: null,
                    AwaitMovementTriggers: true, Condition.Kind: SkillProgramConditionKind.Always }
            ] })
            throw new InvalidOperationException("Kuangbi consumes one deposit per committed use and draws for the selected participants.");
    }
}
