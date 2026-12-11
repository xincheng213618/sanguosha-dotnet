using CardGame.Core.RuntimeEntries;

namespace CardGame.Core.EngineOwners;

[ProgramRuntimeModule]
internal sealed class AnniversaryJieLiaoHuaPlayStartRuntime(IProgramScheduledPlayStartQueries scheduledPlay,
    CoreGameEngineProgramPersistentStateEntries persistentState)
{
    private const string Dangxian = "card:anniversary-jie-dangxian";
    private const string Fuli = "card:anniversary-jie-fuli";

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.Collection, 60150)]
    internal bool CollectDangxianCost(ProgramTriggerLegalityContext gate) =>
        !IsDangxianCost(gate.Candidate) || gate.Candidate.BindingId ==
            (persistentState.HasTrueProgramBooleanState(gate.OwnerSeat, Fuli, "cost-optional") ? "pay-optional" : "pay");

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeGainQualification, 60150)]
    internal bool AllowsDangxianCost(ProgramTriggerLegalityContext gate) =>
        !IsDangxianCost(gate.Candidate) || gate.Owner is { IsAlive: true, HasHpValue: true, Hp: > 0 } &&
            scheduledPlay.IsOwnTurnStartPlayStarting(gate.Candidate, gate.Context);

    private static bool IsDangxianCost(ProgramTriggerCandidate candidate) =>
        candidate.SkillId == Dangxian && candidate.BindingId is "pay" or "pay-optional";
}
