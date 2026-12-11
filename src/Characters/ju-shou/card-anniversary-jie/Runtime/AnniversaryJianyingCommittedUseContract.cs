namespace CardGame.Core;

internal sealed class AnniversaryJianyingCommittedUseContract : IProgramCommittedUseContract
{
    public string SkillId => "card:anniversary-jie-jianying";

    public void ValidateTrigger(SkillProgramTrigger trigger)
    {
        if (trigger.Id != "draw-on-matching-card" || trigger.Window != SkillProgramTriggerWindow.CardUseCommitted ||
            trigger.OwnerRelation != SkillProgramCardActionOwnerRelation.Actor || !trigger.IncludeResponseUses ||
            !trigger.Optional || !trigger.IsSkillInvocation || trigger.EvaluateConditionAtResolution ||
            trigger.Subject is not null || trigger.SourceSkillId is not null || trigger.SourceViewAsId is not null ||
            trigger.CardKinds.Count != 0 || trigger.CardCategories.Count != 0 || trigger.RequireNoCardConversion is not null ||
            trigger.UsageScope is not null || trigger.UsageLimit is not null || trigger.DynamicUsageLimit is not null ||
            trigger.NamedUsageGroup is not null || trigger.MarkerCost is not null ||
            trigger.Condition.Kind != SkillProgramTriggerConditionKind.CardActionMatchesPreviousActualUse ||
            trigger.Effects is not [
                { Op: SkillProgramEffectOp.Draw, Target: SkillProgramEffectTarget.Owner, Amount: 1,
                    NumberExpression: null, AmountExpression: null, SourceBind: null, ResultBind: null, TargetReference: null,
                    ReplacementSuits.Count: 0, AwaitMovementTriggers: true, Condition.Kind: SkillProgramConditionKind.Always }])
            throw new InvalidOperationException("Anniversary Jianying requires an optional one-card draw on the actor's matching committed use, including response uses.");
    }
}
