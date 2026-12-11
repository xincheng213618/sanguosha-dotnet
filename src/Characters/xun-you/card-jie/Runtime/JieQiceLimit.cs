using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal interface ICardJieQiceLimit : IProgramRuntimeOperations, IProgramSelectionQuery
{
    void Grant(ProgramSkillFrame zhiyu);
    int AdditionalUses(int ownerSeat);
}

[ProgramSelectionModule(ProgramSelectionStage.PhaseLimit, 921150, SkillProgramEffectOp.UseAllHandCardsAsOrdinaryTrick)]
internal sealed class CardJieQicePhaseLimit : IProgramSelectionPhaseLimitProvider
{
    internal const string SkillId = "card:jie-qice";
    internal const string ActivationId = "all-hand-as-ordinary-trick";

    public int? GetLimit(ProgramSelectionContext context, IProgramSelectionQueries queries)
    {
        var limit = context.Activation.UsesPerPhase;
        return context.SkillId == SkillId && context.Activation.Id == ActivationId && limit is { } baseLimit
            ? checked(baseLimit + queries.Get<ICardJieQiceLimit>().AdditionalUses(context.OwnerSeat))
            : limit;
    }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class CardJieQiceLimit(IProgramRuntimeFrames frames, IMatchParticipantStateAccess participants,
    CoreGameEngineNationalSkillsEntries skills)
    : ICardJieQiceLimit
{
    private readonly Dictionary<int, Dictionary<string, int>> _additionalUses = [];

    public void Grant(ProgramSkillFrame zhiyu)
    {
        if (frames.Top is not ProgramSkillFrame
            {
                SkillId: JieZhiyuRuntime.Skill, TriggerId: JieZhiyuRuntime.Trigger,
                JieZhiyu.SettlementStarted: true,
                WindowContext: { Window: SkillProgramTriggerWindow.AfterDamageApplied } window
            } active ||
            active.Id != zhiyu.Id || active.OwnerSeat != zhiyu.OwnerSeat || active.SkillInstanceId != zhiyu.SkillInstanceId ||
            window.OwnerSeat != active.OwnerSeat || active.RuntimeOrigin?.Program is not { } origin ||
            !origin.Matches(active))
            throw new InvalidOperationException("A Qice limit grant requires its original Jie Zhiyu resolution.");

        var owner = participants.At(active.OwnerSeat);
        if (!owner.IsAlive || FindQiceInstance(owner) is not { } instance)
            return;

        if (!_additionalUses.TryGetValue(active.OwnerSeat, out var byInstance))
            _additionalUses.Add(active.OwnerSeat, byInstance = new(StringComparer.Ordinal));
        byInstance[instance] = checked(byInstance.GetValueOrDefault(instance) + 1);
    }

    public int AdditionalUses(int ownerSeat)
    {
        if (!_additionalUses.TryGetValue(ownerSeat, out var byInstance) ||
            FindQiceInstance(participants.At(ownerSeat)) is not { } instance)
            return 0;
        return byInstance.GetValueOrDefault(instance);
    }

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, 921150)]
    internal void ExpireAtOwnTurnReturn(ActualTurnCursorReturnedEvent returned) => _additionalUses.Remove(returned.OwnerSeat);

    private string? FindQiceInstance(CharacterState owner)
    {
        const string qice = CardJieQicePhaseLimit.SkillId;
        if (skills.HasRuntimeSkill(owner, qice))
            return skills.GetRuntimeSkillInstanceId(owner, qice);

        // A suppressed instance is still owned. Its grant can apply once it
        // becomes usable again, within the same actual-turn lifetime.
        return skills.GetOwnedSkillGrants(owner).Where(grant => grant.SkillId == qice)
            .Select(grant => grant.SkillInstanceId).Order(StringComparer.Ordinal).FirstOrDefault();
    }
}
