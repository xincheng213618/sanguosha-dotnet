#nullable enable
namespace CardGame.Core.RuntimeEntries;
internal sealed partial class CharacterCaiFuRenBoundaryMobileEntries
{
    internal void AnswerBoundaryMobileQieting(ProgramSkillFrame frame, PromptChoice choice) => _resolve().AnswerBoundaryMobileQieting(frame, choice);
    internal IReadOnlyList<PromptChoice> BoundaryMobileQietingHandChoices(ProgramSkillFrame frame) => _resolve().BoundaryMobileQietingHandChoices(frame);
    internal CardSnapshot[] BoundaryMobileQietingPrivateCards(int viewer) => _resolve().BoundaryMobileQietingPrivateCards(viewer);
    internal bool CaiFuRenQietingDisqualified(string skill, CardUseHistoryPoint qualification) => _resolve().CaiFuRenQietingDisqualified(skill, qualification);
    internal PromptChoice ChooseBoundaryMobileQietingAi(PendingDecision decision, ProgramSkillFrame frame) => _resolve().ChooseBoundaryMobileQietingAi(decision, frame);
}
