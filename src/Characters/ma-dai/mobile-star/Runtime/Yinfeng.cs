namespace CardGame.Core;

[ProgramRuntimeModule]
internal sealed class Yinfeng
{
    private const string Skill = "mobile:star-yinfeng";

    [ProgramCatalogValidation(924370)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill) return;
        if (program.Activations.Count != 0 || program.ViewAs.Count != 0 || program.Modifiers.Count != 0 ||
            program.Triggers is not [{ Id: "damage", Window: SkillProgramTriggerWindow.BeforeDamageApplied,
                Subject: SkillProgramTriggerSubject.Any, Optional: false, IsSkillInvocation: true,
                UsageScope: null, UsageLimit: null, DynamicUsageLimit: null, MarkerCost: null,
                EvaluateConditionAtResolution: false, Condition.Kind: SkillProgramTriggerConditionKind.Always,
                Effects: [
                    { Op: SkillProgramEffectOp.ChooseOption, Target: SkillProgramEffectTarget.Owner,
                      Condition.Kind: SkillProgramConditionKind.Always, ResultBind: "yinfeng", ChooserRef: null,
                      Options: [{ Id: "block", Condition.Kind: SkillProgramConditionKind.Always },
                                { Id: "claim", Condition.Kind: SkillProgramConditionKind.Always }] },
                    { Op: SkillProgramEffectOp.BlockDamageParticipantsRecoveryForTurn,
                      Condition: { Kind: SkillProgramConditionKind.ChoiceIs, SourceBind: "yinfeng", OptionId: "block" } },
                    { Op: SkillProgramEffectOp.DeferDamageTargetMaxHpLoss, Amount: 1,
                      Condition: { Kind: SkillProgramConditionKind.ChoiceIs, SourceBind: "yinfeng", OptionId: "claim" } },
                    { Op: SkillProgramEffectOp.ClaimIncomingDamageCards,
                      Condition: { Kind: SkillProgramConditionKind.ChoiceIs, SourceBind: "yinfeng", OptionId: "claim" } }
                ] }])
            throw new InvalidOperationException($"{path}: Yinfeng requires one forced choice, blocking both participants or claiming the card and losing one maximum HP after damage.");
    }

    // One event, even when the source and the recipient are the same player.
    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, 924370,
        SkillProgramEffectOp.BlockDamageParticipantsRecoveryForTurn)]
    internal bool IsDamageParticipant(ProgramTriggerLegalityContext gate) =>
        gate.SkillId != Skill ||
        gate.Context is { Window: SkillProgramTriggerWindow.BeforeDamageApplied, Amount: > 0 } damage &&
        (damage.SourceSeat == gate.OwnerSeat || damage.TargetSeat == gate.OwnerSeat);
}
