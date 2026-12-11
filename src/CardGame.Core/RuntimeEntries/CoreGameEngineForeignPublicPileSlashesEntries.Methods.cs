#nullable enable
namespace CardGame.Core.RuntimeEntries;
internal sealed partial class CoreGameEngineForeignPublicPileSlashesEntries
{
    internal IEnumerable<PromptChoice> RequestedPileSlashes(ProgramSkillFrame frame, int actorSeat, IReadOnlyList<int> targets) =>
        _resolve().RequestedPileSlashes(frame, actorSeat, targets);
    internal bool HasQinglongPileSlash(CharacterState actor, CharacterState target) => _resolve().HasQinglongPileSlash(actor, target);
    internal IEnumerable<PromptChoice> ForcedPileSlashes(CharacterState actor, CharacterState target, long frameId, bool qinglong) =>
        _resolve().ForcedPileSlashes(actor, target, frameId, qinglong);
    internal void ResolveForcedPileSlash(PromptChoice selected, bool advance) => _resolve().ResolveForcedPileSlash(selected, advance);
    internal IEnumerable<LegalAction> BuildPublicPileSlashActions(CharacterState actor) => _resolve().BuildPublicPileSlashActions(actor);
    internal int GetPublicPileSlashBaseDamage(long resolutionId) => _resolve().GetPublicPileSlashBaseDamage(resolutionId);
    internal bool IsPaidPublicPileSlashUse(long resolutionId) => _resolve().IsPaidPublicPileSlashUse(resolutionId);
    internal bool TryExecutePublicPileSlash(CharacterState actor, LegalAction selected, IReadOnlyList<int> cards, IReadOnlyList<int> targets) => _resolve().TryExecutePublicPileSlash(actor, selected, cards, targets);
    internal bool TrySubmitPublicPileSlash(UseProgramSkillCommand command, scoped out CommandResult result) => _resolve().TrySubmitPublicPileSlash(command, out result);
}
