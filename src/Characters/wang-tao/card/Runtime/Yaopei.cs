namespace CardGame.Core;

[ProgramRuntimeModule]
internal sealed class Yaopei(IHandLimitExemptions exemptions)
{
    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, 924266, SkillProgramEffectOp.SelectAndMoveOwnedCard)]
    private bool DeclaredSuitThisTurn(ProgramTriggerLegalityContext gate) =>
        gate.SkillId != "card:yaopei" ||
        gate.Context is { Window: SkillProgramTriggerWindow.DiscardPhaseEnded, SourceSeat: { } actor } &&
        actor != gate.OwnerSeat && exemptions.ActiveRelations("huguan", actor).Any(grant =>
            grant.Issue.Source is { SkillId: "card:huguan", BindingId: "huguan-first-red" } source &&
            source.OwnerSeat == gate.OwnerSeat);
}
