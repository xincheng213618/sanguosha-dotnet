namespace CardGame.Core;

public sealed record ProgramHoldCardsPlacedEvent(
    long FrameId, string SkillId, string BindingId, int OwnerSeat, int HolderSeat,
    string ResultBind, IReadOnlyList<int> CardIds) : IGameEvent;

public sealed record PojunHoldReturnedEvent(int HolderSeat, IReadOnlyList<int> CardIds) : IGameEvent;

public sealed partial class GameEngine
{
    private ChoiceId ResolveRecordedHoldChoice(AnswerPromptCommand command)
    {
        var original = command.Choice;
        if (original.Value is not { } key || !key.StartsWith(ProgramHoldCardSelection.ChoicePrefix, StringComparison.Ordinal) ||
            !key.Contains(".card-", StringComparison.Ordinal) ||
            _resolutionStack.LastOrDefault() is not ProgramSkillFrame { HoldCardSelection: { } draft } frame ||
            draft.ChooserSeat != command.ActorSeat ||
            this.PendingDecisionPolicyPipelineEntries._pendingDecision is not { Kind: DecisionKind.ProgramTrigger, IsPrivate: true } pending ||
            pending.PlayerSeat != command.ActorSeat || pending.PromptId != command.Prompt ||
            pending.Revision != command.ExpectedRevision || pending.SkillPrompt?.SkillId != frame.SkillId)
            return original;

        var picked = draft.SelectedCardIds.Count;
        foreach (var candidate in draft.RemainingCandidates())
        {
            if (!candidate.Hidden || candidate.RecordedCardChoiceId(frame.Id, picked) != original)
                continue;

            var current = candidate.ChoiceId(frame.Id, picked);
            return pending.Choices.Any(choice => choice.Id == current) ? current : original;
        }

        return original;
    }
}
