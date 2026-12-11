using System.Text.Json.Serialization;

namespace CardGame.Core;

public sealed partial record ProgramSkillWindowContext
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? PreviousActualUseCommonTargetCount { get; init; }
}

/// <summary>Projects one optional draw from the original finalized use and its immediate predecessor.</summary>
[ProgramRuntimeModule]
internal sealed class PreviousUseTargetDrawRuntime(IProgramContentQueries content, IActualCardUseHistoryQueries history)
{
    [ProgramPipelineHook(ProgramPipelinePhase.CollectIssuedCardTrigger, 87440)]
    internal void CaptureCommonTargets(CardActionContext action, SkillProgramTriggerWindow window,
        List<ProgramCardTriggerCandidate> candidates)
    {
        if (window != SkillProgramTriggerWindow.CardUseTargetsFinalized || action.Type != CardActionType.Use)
            return;

        for (var index = candidates.Count - 1; index >= 0; index--)
        {
            var candidate = candidates[index];
            var trigger = content.FindSkill(candidate.SkillId)?.Program?.Triggers
                .SingleOrDefault(trigger => trigger.Id == candidate.TriggerId);
            if (trigger?.Effects is not [{ NumberExpression: SkillProgramNumberExpression.PreviousActualUseCommonTargetCount }])
                continue;

            var context = candidate.FrozenContext;
            var count = context is null ? 0 : CountCommonTargets(action, context);
            if (count == 0)
                candidates.RemoveAt(index);
            else
                candidates[index] = candidate with { FrozenContext = context! with { PreviousActualUseCommonTargetCount = count } };
        }
    }

    private int CountCommonTargets(CardActionContext action, ProgramSkillWindowContext context)
    {
        if (context.OwnerSeat != action.ActorSeat || context.CardUse?.CardActionId != action.ActionId ||
            context.HistoryPoint is not { CurrentNativeUseId: { } useId, CurrentActionId: { } actionId } point ||
            actionId != action.ActionId || history.FindFinalizedUse(useId) is not { PrimaryTargets: { } current } observed ||
            observed.HistoryPoint != point || observed.AcceptedActorSeat != context.OwnerSeat ||
            history.FindPreviousActualUseTargets(useId, context.OwnerSeat, point.Cursor) is not { } previous)
            return 0;

        return current.Intersect(previous).Count();
    }

    internal static int ReadCommittedCount(IProgramRuntimeFrames frames, ProgramSkillFrame frame, int recipient)
    {
        if (recipient != frame.OwnerSeat || frame.WindowContext is not
            { Window: SkillProgramTriggerWindow.CardUseTargetsFinalized, PreviousActualUseCommonTargetCount: { } count,
              CardUse: { } identity, HistoryPoint: { } point } context ||
            count <= 0 || context.OwnerSeat != frame.OwnerSeat || context.SourceSeat != frame.OwnerSeat || identity.ActorSeat != frame.OwnerSeat ||
            frames.ParentOf(frame.Id) is not ProgramCardTriggerWindowFrame window || context.ParentFrameId != window.Id ||
            RuntimeSkills.RuntimeRules_Core_CardActions.GetCardActionWindow(window) != context.Window ||
            window.Action is not { Type: CardActionType.Use } action ||
            action.ActionId != identity.CardActionId || action.ActorSeat != frame.OwnerSeat ||
            window.ParentFrameId != identity.ParentCardUseFrameId ||
            point.CurrentNativeUseId != window.ParentFrameId || point.CurrentActionId != action.ActionId ||
            frames.ParentOf(window.Id) is not CardUseFrame use || use.Id != window.ParentFrameId ||
            use.Action?.ActionId != action.ActionId ||
            window.CandidateIndex < 0 || window.CandidateIndex >= window.Candidates.Count ||
            window.Candidates[window.CandidateIndex] is not { FrozenContext: { } frozen } candidate ||
            candidate.OwnerSeat != frame.OwnerSeat || candidate.SkillId != frame.SkillId ||
            candidate.TriggerId != frame.TriggerId || candidate.SkillInstanceId != frame.SkillInstanceId ||
            candidate.GameplayHash != frame.GameplayHash || frozen.HistoryPoint != point ||
            frozen.PreviousActualUseCommonTargetCount != count)
            throw new InvalidOperationException("Previous-use target count requires the original finalized-use candidate and recipient.");

        return count;
    }
}
