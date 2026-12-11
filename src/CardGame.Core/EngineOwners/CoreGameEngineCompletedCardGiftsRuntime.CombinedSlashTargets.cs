#nullable enable

using System.Globalization;

namespace CardGame.Core.EngineOwners;

internal sealed partial class CoreGameEngineCompletedCardGiftsRuntime
{
    private IEnumerable<(LegalAction Action, int RangeAnchor)> CombinedGiftGroupSlashPlans(ProgramSkillFrame frame, CharacterState actor)
    {
        if (_slashRequests.GetOffer(frame, actor.Seat) is not { Spec.IgnoreDistanceForAdditionalTargets: true })
            yield break;

        var anchors = _slashRequests.GetTargets(frame, actor.Seat).ToHashSet();
        if (anchors.Count == 0)
            yield break;

        foreach (var action in _nativeLegalActions.BuildLegalActions(actor, includeProgramActions: false))
        {
            if (action is not { Kind: LegalActionKind.Slash, MinCardCount: 0, TargetSeats.Count: > 1 })
                continue;
            var anchor = action.TargetSeats.FirstOrDefault(anchors.Contains, -1);
            if (anchor >= 0)
                yield return (action, anchor);
        }
    }

    private void ExpandCombinedGiftSlashChoices(ProgramSkillFrame frame, CharacterState actor, List<PromptChoice> choices)
    {
        foreach (var (plan, index) in CombinedGiftGroupSlashPlans(frame, actor).Select((plan, index) => (plan, index)))
        {
            var parameters = new Dictionary<string, string>
            {
                ["program-action"] = "completed-card-gift",
                ["gift-option"] = "group-slash",
                ["frame-id"] = frame.Id.ToString(CultureInfo.InvariantCulture),
                ["plan-index"] = index.ToString(CultureInfo.InvariantCulture)
            };
            if (plan.Action.PlayedCardKind is { } kind)
                parameters["effective-kind"] = kind.ToString();
            choices.Add(new(new ChoiceId($"completed-gift.{frame.Id}.group-slash.{index}"),
                plan.Action.Description, plan.Action.CardId is > 0 ? [plan.Action.CardId.Value] : [],
                plan.Action.TargetSeats, parameters));
        }
    }

    private bool TryResolveCombinedGiftMultiSlash(ProgramSkillFrame frame, CharacterState actor, PromptChoice selected,
        PendingDecision originalDecision)
    {
        if (selected.Parameters.GetValueOrDefault("gift-option") != "group-slash")
            return false;

        var index = int.Parse(selected.Parameters["plan-index"], CultureInfo.InvariantCulture);
        var (action, anchor) = CombinedGiftGroupSlashPlans(frame, actor).ElementAt(index);
        if (!selected.Targets.SequenceEqual(action.TargetSeats) ||
            !selected.Cards.SequenceEqual(action.CardId is > 0 ? [action.CardId.Value] : []))
            throw new InvalidOperationException("The completed gift Slash lost its exact native group selection.");

        _coreRuntimeOperations.ReplaceRuntimeTop(frame = frame with
        {
            CompletedCardGiftDraft = frame.CompletedCardGiftDraft! with { GroupSlashPending = true },
            Step = ResolutionFrameStep.ResolvingEffect
        });
        var accepted = _slashRequests.Accept(frame, actor.Seat, anchor);
        _nativeActionDispatch.ExecuteAction(actor, action, programSlashRequest: accepted, originalDecision: originalDecision);
        return true;
    }

    [NativeUseReturn(826)]
    internal bool ReturnCompletedGiftGroupSlash(CardUseFrame use)
    {
        if (use.ProgramSlashRequestExecution is not { Acceptance: { Identity.Spec.IgnoreDistanceForAdditionalTargets: true } accepted } execution ||
            _resolutionStackOperations._resolutionStack.LastOrDefault() is not ProgramSkillFrame
                { CompletedCardGiftDraft.GroupSlashPending: true } frame ||
            frame.Id != execution.ProgramFrameId)
            return false;

        if (use.Step != ResolutionFrameStep.Completed || execution.UseFrameId != use.Id ||
            !_slashRequests.OwnsAcceptance(frame, accepted, accepted.Identity.ActorSeat))
            throw new InvalidOperationException("The completed gift lost its original native group Slash return.");

        CompleteProgramCardGift(frame);
        return true;
    }
}
