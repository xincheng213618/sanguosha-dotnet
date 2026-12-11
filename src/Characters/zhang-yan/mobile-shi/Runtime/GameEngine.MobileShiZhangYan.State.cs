namespace CardGame.Core;

internal static class ShiZhangYanComposition
{
    internal const string MobileFeijing = "mobile:shi-feijing";
    internal const string SpringAutumnFeijing = "card:spring-autumn-shi-feijing";
    internal const string EliteIFeijing = "card:elite-i-shi-feijing";
    internal const string EliteIIFeijing = "card:elite-ii-shi-feijing";
    internal static bool IsFeijing(string id) => id is MobileFeijing or SpringAutumnFeijing or EliteIFeijing or EliteIIFeijing;

    private static bool ValidPathQuota(string id, SkillProgramTrigger trigger) => id switch
    {
        EliteIFeijing => trigger is { UsageScope: null, UsageLimit: null },
        EliteIIFeijing => trigger is { UsageScope: SkillUsageScope.Turn, UsageLimit: 1 },
        MobileFeijing or SpringAutumnFeijing => trigger is { UsageScope: SkillUsageScope.Turn, UsageLimit: 2 },
        _ => false
    };

    [ProgramCatalogValidation(50500)] internal static void Validate(string path, SkillProgram p)
    {
        var operations = new[] { SkillProgramEffectOp.ResolveMobileShiZhangYanFeijing, SkillProgramEffectOp.ResolveMobileShiZhangYanXiaogePrevent, SkillProgramEffectOp.ResolveMobileShiZhangYanXiaogeDuel };
        if (!p.Triggers.SelectMany(t => t.Effects).Any(e => operations.Contains(e.Op))) return;
        static bool One(SkillProgramTrigger t, SkillProgramEffectOp op) => t.Effects is [{ Target: SkillProgramEffectTarget.Owner, TargetReference: null, Condition.Kind: SkillProgramConditionKind.Always } e] && e.Op == op;
        // Canonical pre-Cold lists match all four native Slashes through ProgramCardKindMatch.
        static bool SlashFamily(SkillProgramTrigger t) => t.CardKinds.Count == 3 && ProgramCardKindMatch.IsFullSlashFamily(t.CardKinds);
        CardKind[] damageTricks = [CardKind.Duel, CardKind.FireAttack, CardKind.BarbarianAssault, CardKind.ArrowBarrage, CardKind.Lightning,
            CardKind.QizhengXiangsheng, CardKind.WumiaoFlood, CardKind.UnexpectedAssault];
        var valid = IsFeijing(p.Id) ? p.ViewAs is [{ Id: "damage-trick-slash", OutputKind: CardKind.Slash, ForPlay: true, ForResponse: true } view] &&
            view.InputKinds.Count == damageTricks.Length && view.InputKinds.ToHashSet().SetEquals(damageTricks) && view.InputSuits.Count == 0 &&
            view.SourceZones.SequenceEqual([CardZoneKind.Hand, CardZoneKind.Equipment]) &&
            p.Triggers is [{ Id: "sole-slash-path", Window: SkillProgramTriggerWindow.CardUseTargetsFinalized,
                OwnerRelation: SkillProgramCardActionOwnerRelation.Actor, Optional: true } t] &&
            ValidPathQuota(p.Id, t) && One(t, operations[0]) && SlashFamily(t) :
            p.Id == "mobile:shi-xiaoge" && p.ViewAs.Count == 0 && p.Triggers.Count == 2 && p.Triggers.Any(t => t.Id == "extra-target-prevent" && t.Window == SkillProgramTriggerWindow.BeforeDamageApplied && !t.Optional && One(t, operations[1])) &&
            p.Triggers.Any(t => t.Id == "sole-slash-duel" && t.Window == SkillProgramTriggerWindow.CardUseCompleted && !t.Optional && One(t, operations[2]) && SlashFamily(t));
        if (!valid || p.Activations.Count != 0 || p.BooleanStates.Count != 0 || p.Modifiers.Count != 0 || p.CardPolicies.Count != 0)
            throw new InvalidOperationException(path + ": Shi Zhang Yan requires damage-trick Slash conversion, the edition's path quota, exact extra-target prevention and completed-Slash native Duel.");
    }
}
