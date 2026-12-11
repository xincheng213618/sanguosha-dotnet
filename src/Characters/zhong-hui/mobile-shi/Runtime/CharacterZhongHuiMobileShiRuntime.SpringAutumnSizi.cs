#nullable enable

using System.Globalization;

namespace CardGame.Core.EngineOwners;

internal sealed partial class CharacterZhongHuiMobileShiRuntime
{
    private IEnumerable<SpringAutumnSiziDuration> ActiveSpringAutumnSizi() =>
        _coreMatchParticipantsPlayersAccess._players.Where(player => player.IsAlive)
            .SelectMany(player => player.SpringAutumnSiziDurations.Values);

    [ProgramPipelineHook(ProgramPipelinePhase.AppendTurnEndingItems, 67700)]
    internal void AppendSpringAutumnSiziEndings(List<TurnEndingBoundaryItem> items)
    {
        if (!_contentRegistryOperations._contentRegistry.Skills.TryGetValue(ShiZhHuiComposition.SpringAutumnSiziSkill, out var skill) ||
            skill.Program is not { } program)
            return;

        items.RemoveAll(item => item.Candidate is
            { SkillId: ShiZhHuiComposition.SpringAutumnSiziSkill, BindingId: ShiZhHuiComposition.SiziEndingTrigger });
        var trigger = program.Triggers.Single(item => item.Id == ShiZhHuiComposition.SiziEndingTrigger);
        foreach (var duration in ActiveSpringAutumnSizi())
        {
            var activation = duration.Activation;
            var source = activation.Source;
            var candidate = new ProgramTriggerCandidate(source.OwnerSeat, source.SkillId, trigger.Id,
                source.SkillInstanceId, activation.GameplayHash, trigger.Priority, activation.Ordinal);
            var identity = activation.Ordinal.ToString("D10", CultureInfo.InvariantCulture);
            items.Add(new(TurnEndingBoundaryItemKind.Program, candidate.Priority,
                $"program:{source.SkillId}:{trigger.Id}:{identity}", candidate));
        }
    }

    [ProgramPipelineHook(ProgramPipelinePhase.IssuedTriggerCandidate, 67700)]
    internal bool AdmitSpringAutumnSiziEnding(ProgramTriggerCandidate candidate, ProgramSkillWindowContext context) =>
        ReadSpringAutumnSiziEnding(candidate, context) is not null;

    private SpringAutumnSiziDuration? ReadSpringAutumnSiziEnding(ProgramTriggerCandidate candidate, ProgramSkillWindowContext context)
    {
        if (candidate.SkillId != ShiZhHuiComposition.SpringAutumnSiziSkill ||
            candidate.BindingId != ShiZhHuiComposition.SiziEndingTrigger ||
            candidate.OwnerSeat != context.OwnerSeat || candidate.OccurrenceIndex != context.OccurrenceIndex ||
            !_coreTableSeatQueriesOperations.IsValidPlayerSeat(candidate.OwnerSeat) ||
            !_coreMatchParticipantsPlayersAccess._players[candidate.OwnerSeat].IsAlive ||
            CurrentSpringAutumnSiziEndingCandidate(context) != candidate)
            return null;

        var duration = _coreMatchParticipantsPlayersAccess._players[candidate.OwnerSeat]
            .SpringAutumnSiziDurations.GetValueOrDefault(candidate.OccurrenceIndex);
        return duration is { RemainingEndings: > 0 } && duration.Activation.Source.SkillInstanceId == candidate.SkillInstanceId &&
            duration.Activation.GameplayHash == candidate.GameplayHash ? duration : null;
    }

    private ProgramTriggerCandidate? CurrentSpringAutumnSiziEndingCandidate(ProgramSkillWindowContext context)
    {
        var turn = _coreActualTurnProgressCurrentSeatTurnNumberTurnProgressionAccess;
        return context.Window == SkillProgramTriggerWindow.TurnEnding &&
            context.SourceSeat == turn._currentSeat && context.TargetSeat == turn._currentSeat &&
            _resolutionStackOperations._resolutionStack.SingleOrDefault(frame => frame.Id == context.ParentFrameId) is
                TurnEndingBoundaryFrame parent && parent.OwnerSeat == turn._currentSeat && parent.TurnNumber == turn._turnNumber &&
            parent.ItemIndex >= 0 && parent.ItemIndex < parent.Items.Count ? parent.Items[parent.ItemIndex].Candidate : null;
    }

    private ShiZhHuiSiziActivatedEvent? AcceptedSpringAutumnSiziEnding(ProgramSkillFrame frame) =>
        frame.SkillId == ShiZhHuiComposition.SpringAutumnSiziSkill && frame.WindowContext is { } context &&
        CurrentSpringAutumnSiziEndingCandidate(context) is { } candidate &&
        CoreGameEngineDamageTargetMountObserverRuntime.MountObserverCandidateMatches(frame, candidate)
            ? ReadSpringAutumnSiziEnding(candidate, context)?.Activation : null;

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, 67701)]
    internal bool ContinueSpringAutumnSiziAfterSkillLoss(ProgramSkillFrame frame) =>
        AcceptedSpringAutumnSiziEnding(frame) is not null;

    private void CompleteSpringAutumnSiziEnding(CharacterState owner, ShiZhHuiSiziActivatedEvent activation)
    {
        if (!owner.SpringAutumnSiziDurations.TryGetValue(activation.Ordinal, out var duration))
            return;

        var remaining = duration.RemainingEndings - 1;
        if (remaining == 0)
            owner.SpringAutumnSiziDurations.Remove(activation.Ordinal);
        else
            owner.SpringAutumnSiziDurations[activation.Ordinal] = duration with { RemainingEndings = remaining };
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(
            new ShiZhHuiSiziElapsedEvent(activation.Ordinal, activation.Consumed - remaining));
        if (remaining == 0)
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(
                new ShiZhHuiSiziExpiredEvent(activation.Ordinal, "turn-count"));
    }

    private void ExpireSpringAutumnSizi(CharacterState owner, string cause)
    {
        foreach (var ordinal in owner.SpringAutumnSiziDurations.Keys.Order().ToArray())
        {
            owner.SpringAutumnSiziDurations.Remove(ordinal);
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(
                new ShiZhHuiSiziExpiredEvent(ordinal, cause));
        }
    }
}
