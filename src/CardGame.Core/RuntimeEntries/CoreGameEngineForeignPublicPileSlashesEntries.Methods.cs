#nullable enable
namespace CardGame.Core.RuntimeEntries;
internal sealed partial class CoreGameEngineForeignPublicPileSlashesEntries
{
    internal IEnumerable<PromptChoice> RequestedVirtualSlashes(ProgramSkillFrame frame, int actorSeat, IReadOnlyList<int> targets) =>
        _resolve().RequestedVirtualSlashes(frame, actorSeat, targets);
    internal bool HasQinglongVirtualSlash(CharacterState actor, CharacterState target) => _resolve().HasQinglongVirtualSlash(actor, target);
    internal IEnumerable<PromptChoice> ForcedVirtualSlashes(CharacterState actor, CharacterState target, long frameId, bool qinglong) =>
        _resolve().ForcedVirtualSlashes(actor, target, frameId, qinglong);
    internal void ResolveForcedVirtualSlash(PromptChoice selected, bool advance) => _resolve().ResolveForcedVirtualSlash(selected, advance);
    internal IEnumerable<LegalAction> BuildPublicPileSlashActions(CharacterState actor) => _resolve().BuildPublicPileSlashActions(actor);
    internal int GetPublicPileSlashBaseDamage(long resolutionId) => _resolve().GetPublicPileSlashBaseDamage(resolutionId);
    internal bool IsPaidPublicPileSlashUse(long resolutionId) => _resolve().IsPaidPublicPileSlashUse(resolutionId);
    internal bool TryExecutePublicPileSlash(CharacterState actor, LegalAction selected, IReadOnlyList<int> cards, IReadOnlyList<int> targets) => _resolve().TryExecutePublicPileSlash(actor, selected, cards, targets);
    internal bool TrySubmitPublicPileSlash(UseProgramSkillCommand command, scoped out CommandResult result) => _resolve().TrySubmitPublicPileSlash(command, out result);
}
