namespace CardGame.Core;

internal static class AnniversaryDuchi
{
    [ProgramCatalogValidation(924361)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != "anniversary:duchi") return;
        if (program.Activations.Count != 0 || program.ViewAs.Count != 0 || program.Modifiers.Count != 0 ||
            program.Triggers is not [{
                Id: "bottom-draw-and-reveal", Window: SkillProgramTriggerWindow.CardUseTargetsFinalized,
                OwnerRelation: SkillProgramCardActionOwnerRelation.Target, OnlyDesignatedCardTargets: true,
                Optional: true, IsSkillInvocation: true, UsageScope: SkillUsageScope.Turn, UsageLimit: 1,
                MarkerCost: null, CardKinds.Count: 0, CardCategories.Count: 0, EvaluateConditionAtResolution: false,
                Condition: { Kind: SkillProgramTriggerConditionKind.Not,
                    Children: [{ Kind: SkillProgramTriggerConditionKind.CardActionActorIsOwner }] },
                Effects: [
                    { Op: SkillProgramEffectOp.Draw, Target: SkillProgramEffectTarget.Owner, TargetReference: null,
                      Amount: 1, FromBottom: true, AwaitMovementTriggers: true, Condition.Kind: SkillProgramConditionKind.Always },
                    { Op: SkillProgramEffectOp.SelectOwnedCards, Target: SkillProgramEffectTarget.Owner,
                      NumberExpression: SkillProgramNumberExpression.AllOwnedZoneCards, Zones: [CardZoneKind.Hand],
                      CardKinds.Count: 0, Suits.Count: 0, ResultBind: "shown-hand", Condition.Kind: SkillProgramConditionKind.Always },
                    { Op: SkillProgramEffectOp.RevealBoundCards, SourceBind: "shown-hand", Condition.Kind: SkillProgramConditionKind.Always },
                    { Op: SkillProgramEffectOp.NullifyCurrentCardEffect,
                      Condition: { Kind: SkillProgramConditionKind.BoundCardsSameColor, SourceBind: "shown-hand" } }
                ]
            }])
            throw new InvalidOperationException($"{path}: Duchi requires a once-per-turn bottom draw after another player targets the owner, a full hand reveal and same-color nullification.");
    }
}
