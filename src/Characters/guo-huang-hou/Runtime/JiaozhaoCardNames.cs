namespace CardGame.Core;

internal static class JiaozhaoCardNames
{
    internal static IReadOnlyList<CardKind> Allowed(SkillProgram program, ContentRegistry registry, ModeRuleSet mode)
    {
        var registered = registry.Cards.Values.Select(card => card.LegacyKind).OfType<CardKind>().ToHashSet();
        return Array.AsReadOnly(program.ViewAs.Select(rule => rule.OutputKind)
            .Where(kind => registered.Contains(kind) && mode.Cards.IsDeclaredCardNameAllowed(kind))
            .Distinct().ToArray());
    }
}
