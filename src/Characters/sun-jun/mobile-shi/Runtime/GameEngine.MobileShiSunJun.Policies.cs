using static CardGame.Core.EngineOwners.CharacterSunJunMobileShiRuntime;

namespace CardGame.Core;

internal static class ShiSunJunComposition
{
    [ProgramCatalogValidation(49200)] internal static void Validate(string path, SkillProgram p)
    {
        var activation = SkillProgramEffectOp.ResolveMobileShiXiongtu;
        var benefit = SkillProgramEffectOp.ResolveMobileShiXiongtuDamageBenefit;
        if (!IsShiSjXiongtu(p.Id) && !p.Activations.SelectMany(a => a.Effects).Concat(p.Triggers.SelectMany(t => t.Effects)).Any(e => e.Op == activation || e.Op == benefit)) return;
        if (!IsShiSjXiongtu(p.Id) || p.Activations is not [{ Id: "show-hand", MinCards: 0, MaxCards: 0, MinTargets: 1, MaxTargets: 1,
                TargetKind: SkillProgramTargetKind.OtherLivingWithHand, UsesPerTurn: null, UsesPerGame: null } a] ||
            a.UsesPerPhase != (p.Id == TestShiSjXiongtu ? 1 : 2) ||
            a.Effects is not [{ Op: SkillProgramEffectOp.ResolveMobileShiXiongtu, Target: SkillProgramEffectTarget.Owner, Condition.Kind: SkillProgramConditionKind.Always }] ||
            !MatchesXiongtuBenefit(p) ||
            p.ViewAs.Count != 0 || p.Modifiers.Count != 0 || p.CardPolicies.Count != 0)
            throw new InvalidOperationException(path + ": Xiongtu requires its edition's Play limit, damage listener and reward states.");
    }

    private static bool MatchesXiongtuBenefit(SkillProgram p)
    {
        if (p.Id == TestShiSjXiongtu)
            return p.Triggers.Count == 0 && p.BooleanStates.Count == 0;

        var expectedCount = p.Id == OverseasShiSjXiongtu ? 2 : 1;
        return p.Triggers is [{ Id: "other-damage", Window: SkillProgramTriggerWindow.AfterDamageApplied, Subject: SkillProgramTriggerSubject.DamageSource,
                DamageOccurrence: SkillProgramDamageOccurrence.PerDamage, Optional: false, IsSkillInvocation: false } t] &&
            t.Effects is [{ Op: SkillProgramEffectOp.ResolveMobileShiXiongtuDamageBenefit, Target: SkillProgramEffectTarget.Owner, Condition.Kind: SkillProgramConditionKind.Always }] &&
            p.BooleanStates.Count == expectedCount &&
            p.BooleanStates.Any(state => state is
                { Id: "armed", InitialValue: false, Visibility: SkillProgramStateVisibility.Public, ResetScope: SkillProgramStateResetScope.Turn }) &&
            (expectedCount == 1 || p.BooleanStates.Any(state => state is
                { Id: ShiSjRewardedInPlay, InitialValue: false, Visibility: SkillProgramStateVisibility.Private, ResetScope: SkillProgramStateResetScope.PlayPhase }));
    }
}
