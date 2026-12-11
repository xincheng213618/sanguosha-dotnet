using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal interface ICardJiePaiyiSelection : IProgramSelectionQuery
{
    int PhaseLimit(int ownerSeat);
}

[ProgramSelectionModule(ProgramSelectionStage.PhaseLimit, 7111, SkillProgramEffectOp.BindRandomOwnedZoneCards)]
internal sealed class CardJiePaiyiPhaseLimit : IProgramSelectionPhaseLimitProvider
{
    internal const string SkillId = "card:jie-paiyi";
    internal const string ActivationId = "exile-authority";
    internal const string ExtraUse = "exile-extra-use";

    public int? GetLimit(ProgramSelectionContext context, IProgramSelectionQueries queries) =>
        context.SkillId == SkillId && context.Activation.Id == ActivationId
            ? queries.Get<ICardJiePaiyiSelection>().PhaseLimit(context.OwnerSeat)
            : context.Activation.UsesPerPhase;
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class CardJiePaiyiSelection(IMatchParticipantStateAccess players,
    CoreGameEngineNationalSkillsEntries skills, CoreGameEngineProgramPersistentStateEntries states) : ICardJiePaiyiSelection
{
    public int PhaseLimit(int ownerSeat)
    {
        var owner = players.Players[ownerSeat];
        var instance = skills.GetRuntimeSkillInstanceId(owner, CardJiePaiyiPhaseLimit.SkillId);
        return states.GetProgramBooleanState2(ownerSeat, CardJiePaiyiPhaseLimit.SkillId, instance,
            CardJiePaiyiPhaseLimit.ExtraUse) ? 2 : 1;
    }
}
