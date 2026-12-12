namespace CardGame.Core;

internal static class Zhanshi
{
    [ProgramCatalogValidation(924401)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != "mobile:star-zhanshi") return;
        if (program.Activations.Count != 0 || program.ViewAs.Count != 0 || program.Modifiers.Count != 0 ||
            program.Triggers is not [{ Id: "predict", Window: SkillProgramTriggerWindow.PindianCommitted,
                Subject: SkillProgramTriggerSubject.Owner, Optional: true, IsSkillInvocation: true,
                UsageScope: null, UsageLimit: null, DynamicUsageLimit: null, MarkerCost: null,
                EvaluateConditionAtResolution: false, Condition.Kind: SkillProgramTriggerConditionKind.Always,
                Effects: [{ Op: SkillProgramEffectOp.PredictPindianWinners, Target: SkillProgramEffectTarget.Owner,
                    Amount: 3, Condition.Kind: SkillProgramConditionKind.Always }] }])
            throw new InvalidOperationException($"{path}: Zhanshi requires a single optional prediction drawing three cards per winning participant.");
    }
}
