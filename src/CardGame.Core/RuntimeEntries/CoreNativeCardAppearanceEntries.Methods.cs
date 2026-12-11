#nullable enable
namespace CardGame.Core.RuntimeEntries;
internal sealed partial class CoreNativeCardAppearanceEntries
{
    internal CardKind? ChangedJudgmentResultKind(CharacterState subject, Card card) => _resolve().ChangedJudgmentResultKind(subject, card);
    internal Suit EffectiveSuit(CharacterState owner, Card card, CardLocation? identityLocation = null) => _resolve().EffectiveSuit(owner, card, identityLocation);
}
