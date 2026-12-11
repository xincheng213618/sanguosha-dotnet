#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreNativeCardAppearanceRuntime
{
    internal CardKind? ChangedJudgmentResultKind(CharacterState subject, Card card)
    {
        var programs = judgmentSkills.GetSkillBindingShard(subject).CardIdentityPrograms;
        if (programs.Count == 0)
            return null;

        var context = skillContext.CreateSkillContext(subject);
        var identity = programs.OrderBy(program => program.Id, StringComparer.Ordinal)
            .SelectMany(program => program.CardIdentities.OrderBy(rule => rule.Id, StringComparer.Ordinal))
            .FirstOrDefault(rule => rule.AppliesToJudgmentResult && rule.MatchesMaterial(card.Kind, card.Suit) && rule.Condition.Evaluate(context));
        return identity is { } replacement && replacement.OutputKind != card.Kind ? replacement.OutputKind : null;
    }

    internal Suit EffectiveSuit(CharacterState owner, Card card, CardLocation? identityLocation = null) =>
        _coreCardDeclarationsOperations.LiveDeclarationPayment(card.Id)?.FrozenSuit ??
        _characterZhangFeiAnniversaryGodOperations.ShenZfIdentitySuit(owner, card, identityLocation) ??
        _coreProgramCardPoliciesOperations.GetProgramEffectiveSuit(owner, card, identityLocation);
}
