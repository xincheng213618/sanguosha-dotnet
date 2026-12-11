using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal interface IJieHuaiyiPhaseState : IProgramSelectionQuery
{
    bool HasExtraUse(int ownerSeat);
}

[ProgramSelectionModule(ProgramSelectionStage.PhaseLimit, 922300, SkillProgramEffectOp.RevealHandColorDiscardAndTake)]
internal sealed class JieHuaiyiPhaseLimit : IProgramSelectionPhaseLimitProvider
{
    internal const string SkillId = "card:jie-huaiyi";
    internal const string ActivationId = "reveal-color-take";
    internal const string ExtraUse = "one-color-extra-use";

    public int? GetLimit(ProgramSelectionContext context, IProgramSelectionQueries queries) =>
        context.SkillId == SkillId && context.Activation.Id == ActivationId &&
        queries.Get<IJieHuaiyiPhaseState>().HasExtraUse(context.OwnerSeat)
            ? 2 : context.Activation.UsesPerPhase;
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class JieHuaiyiPhaseState(IMatchParticipantStateAccess participants,
    CoreGameEngineNationalSkillsEntries skills, CoreGameEngineProgramPersistentStateEntries states)
    : IJieHuaiyiPhaseState
{
    public bool HasExtraUse(int ownerSeat)
    {
        var skill = JieHuaiyiPhaseLimit.SkillId;
        var instance = skills.GetRuntimeSkillInstanceId(participants.Players[ownerSeat], skill);
        return states.GetProgramBooleanState2(ownerSeat, skill, instance, JieHuaiyiPhaseLimit.ExtraUse);
    }
}
