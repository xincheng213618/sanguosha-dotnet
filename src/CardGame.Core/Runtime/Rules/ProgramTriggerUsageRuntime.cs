using CardGame.Core.EngineOwners;

namespace CardGame.Core;

// A typed operation may supply the public phase limit from its owner and the current living seats.
// Admission, acceptance and the skill rail use the same calculation and phase ledger.
internal interface IProgramPhaseTriggerLimit
{
    int PhaseLimit(CharacterState owner, int alivePlayerCount);
}

internal interface IProgramTriggerUsageReservations : IProgramRuntimeOperations
{
    bool TryReserve(ProgramTriggerCandidate candidate, ProgramSkillWindowContext context,
        out SkillUsageConsumedEvent? fact);
}

internal interface IProgramTurnTriggerGroups : IProgramRuntimeOperations
{
    int RemainingIncludingCurrent(ProgramSkillFrame frame);
    void Reset(int ownerSeat, string skillId, string group);
}

internal interface IProgramReplacementAwakeningUsage : IProgramRuntimeOperations
{
    bool WasConsumed(int ownerSeat, string skillId);
    bool TryConsume(int ownerSeat, string skillId);
}

// Trigger admission and deferred issuance share one usage store and key policy.
// Event-scoped usage remains on its original native card-action window.
[ProgramRuntimeModule, ProgramCapability]
internal sealed class ProgramTriggerUsageRuntime(IKernelSkillRuntimeStateAccess state,
    IProgramRuntimeFrames frames, IProgramRuntimeEvents events,
    IMatchParticipantStateAccess participants, IProgramBindingFacts definitions, IProgramContentQueries content)
    : IProgramTriggerUsageQuery, IProgramTriggerUsageReservations, IProgramReplacementAwakeningUsage, IProgramTurnTriggerGroups
{
    public int RemainingIncludingCurrent(ProgramSkillFrame frame)
    {
        var trigger = ProgramInstructionResolver.Default.Resolve(frame, content.Skill(frame.SkillId).Program!).Trigger;
        if (trigger is not { UsageScope: SkillUsageScope.Turn, NamedUsageGroup: { } group, UsageLimit: int limit } ||
            limit is < 1 or > 4 || frame.InstructionIndex != 1)
            throw new InvalidOperationException("Remaining uses require a bounded opening trigger.");
        var used = GetUsage(frame.OwnerSeat, frame.SkillId, ProgramTriggerUsageRules.GroupKey(group), SkillUsageScope.Turn);
        if (used < 1 || used > limit)
            throw new InvalidOperationException("The current trigger has no committed turn use.");
        return limit - used + 1;
    }

    public void Reset(int ownerSeat, string skillId, string group) =>
        state._skillRuntimeState.ClearUsage(ownerSeat, skillId, ProgramTriggerUsageRules.GroupKey(group), SkillUsageScope.Turn);

    private const string ReplacementAwakeningKey = "awakening";

    bool IProgramReplacementAwakeningUsage.WasConsumed(int ownerSeat, string skillId) =>
        GetUsage(ownerSeat, skillId, ReplacementAwakeningKey, SkillUsageScope.Game) > 0;

    bool IProgramReplacementAwakeningUsage.TryConsume(int ownerSeat, string skillId) =>
        TryConsumeUsage(ownerSeat, skillId, ReplacementAwakeningKey, SkillUsageScope.Game, 1);

    public int AlivePlayerCount => participants.Players.Count(player => player.IsAlive);

    public int GetUsage(int ownerSeat, string skillId, string bindingId, SkillUsageScope scope,
        ProgramSkillWindowContext? context = null) =>
        scope != SkillUsageScope.Event ? state._skillRuntimeState.GetUsage(ownerSeat, skillId, bindingId, scope) :
        EventUsageFrame(context) is { } frame ? frame.EventUsages.SingleOrDefault(usage =>
            usage.OwnerSeat == ownerSeat && usage.SkillId == skillId && usage.BindingId == bindingId)?.Count ?? 0 : int.MaxValue;

    public bool TryConsumeUsage(int ownerSeat, string skillId, string bindingId, SkillUsageScope scope,
        int limit, ProgramSkillWindowContext? context = null)
    {
        if (scope != SkillUsageScope.Event)
            return state._skillRuntimeState.TryConsumeUsage(ownerSeat, skillId, bindingId, scope, limit);
        if (EventUsageFrame(context) is not { } frame) return false;
        var count = GetUsage(ownerSeat, skillId, bindingId, scope, context);
        if (count >= limit) return false;
        frames.Replace(frame.Id, frame with
        {
            EventUsages = frame.EventUsages.Where(usage =>
                usage.OwnerSeat != ownerSeat || usage.SkillId != skillId || usage.BindingId != bindingId)
                .Append(new(ownerSeat, skillId, bindingId, count + 1)).ToArray()
        });
        return true;
    }

    private ProgramCardTriggerWindowFrame? EventUsageFrame(ProgramSkillWindowContext? context) =>
        context?.CardUse is not { } action ? null : frames.OfType<ProgramCardTriggerWindowFrame>()
            .SingleOrDefault(frame => frame.Id == context.ParentFrameId && frame.Action.ActionId == action.CardActionId &&
                EngineOwners.CoreGameEngineCardActionsRuntime.GetCardActionWindow(frame) == context.Window);

    public void RecordUsageConsumed(SkillUsageConsumedEvent fact) => events.AdvanceFact(fact);

    public bool TryReserve(ProgramTriggerCandidate candidate, ProgramSkillWindowContext context,
        out SkillUsageConsumedEvent? fact)
    {
        fact = null;
        var trigger = definitions.Trigger(candidate);
        if (trigger.UsageScope == SkillUsageScope.Event) return false;
        if (trigger.UsageScope is not { } scope ||
            ProgramTriggerUsageRules.Limit(trigger, AlivePlayerCount, participants.At(candidate.OwnerSeat)) is not { } limit)
            return true;
        if (limit <= 0 || !TryConsumeUsage(candidate.OwnerSeat, candidate.SkillId,
            ProgramTriggerUsageRules.Id(trigger, candidate), scope, limit, context))
            return false;
        fact = new(candidate.OwnerSeat, candidate.SkillId, candidate.BindingId, scope, 1);
        return true;
    }
}

internal static class ProgramTriggerUsageRules
{
    internal static string GroupKey(string group) => $"named-group:{group}";

    internal static string Id(SkillProgramTrigger trigger, ProgramTriggerCandidate candidate)
    {
        if (trigger.UsageScope == SkillUsageScope.Event) return candidate.BindingId;
        if (trigger.NamedUsageGroup is { } named) return GroupKey(named);
        if (trigger.DynamicUsageLimit is not null) return $"named-binding:{candidate.BindingId}";
        // An after-damage group shares a decision, while each branch owns its turn limit.
        var binding = trigger.Window != SkillProgramTriggerWindow.AfterDamageApplied &&
            trigger.ChoiceGroup is { } group ? $"choice-group:{group}" : candidate.BindingId;
        return $"{binding}@{candidate.SkillInstanceId}";
    }

    internal static int? Limit(SkillProgramTrigger trigger, int alivePlayerCount, CharacterState? owner = null)
    {
        if (trigger.PhaseLimitProvider is { } provider)
            return owner is null ? null : provider.PhaseLimit(owner, alivePlayerCount);
        return trigger.DynamicUsageLimit is { Kind: SkillProgramDynamicUsageLimitKind.AlivePlayersCapped } dynamic
            ? Math.Min(dynamic.Cap, alivePlayerCount) : trigger.UsageLimit;
    }

    internal static bool RestoreGameUse(SkillRuntimeStateStore state, SkillProgramTrigger trigger, ProgramTriggerCandidate candidate) =>
        state.ClearUsage(candidate.OwnerSeat, candidate.SkillId, Id(trigger, candidate), SkillUsageScope.Game);
}
