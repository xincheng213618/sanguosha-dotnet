#nullable enable

namespace CardGame.Core.EngineOwners;

internal sealed partial class CoreGameEngineNativeUsedDiscardOriginsRuntime
{
    [ProgramPipelineHook(ProgramPipelinePhase.CaptureMovementBatchFacts, 600)]
    internal void CaptureSettledActionDiscards(CardMovementBatchBuilder batch, IReadOnlyList<CardMovementRecord> movements)
    {
        if (_contentRegistryOperations._contentRegistry?.ProgramDependencies.RequiresFact(ProgramTrackedFact.NativeSettledActionDiscard) != true)
            return;

        foreach (var movement in movements)
        {
            if (movement.To != CardLocation.DiscardPile || movement.From != CardLocation.Processing ||
                movement.Reason != CardMoveReasons.UseFinished && movement.Reason != CardMoveReasons.ResponseFinished)
                continue;

            if (SettledActionContext(movement.CardId) is { } action)
                _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(
                    new SettledActionCardDiscardEvent(batch.Id, movement.Sequence, movement.CardId, action.ActorSeat, batch.TurnNumber));
        }
    }

    internal void CaptureAcceptedCounterspellDiscard(NullificationWindowFrame window, CardMovementRecord movement)
    {
        if (_contentRegistryOperations._contentRegistry?.ProgramDependencies.RequiresFact(ProgramTrackedFact.NativeSettledActionDiscard) != true ||
            movement.From != CardLocation.Processing || movement.To != CardLocation.DiscardPile ||
            movement.Reason != CardMoveReasons.NullificationFinished)
            return;

        var journal = _coreCardMovementJournalCardMovementsAccess._cardMovements;
        if (_resolutionStackOperations._resolutionStack.LastOrDefault() is not NullificationWindowFrame current ||
            current.Id != window.Id || current.ChainDepth != window.ChainDepth ||
            current.NamedAmbushResponse is not { } response || current.ResponseRuleNode is not { } node ||
            node.ChainDepth != current.ChainDepth || node.Action.ActionId != response.ActionId ||
            node.Action.ActorSeat != response.ResponderSeat || response.CardId != movement.CardId ||
            node.Action.PhysicalCards is not [var material] || material.CardId != movement.CardId || material.CardKind != movement.CardKind ||
            movement.BatchId <= 0 || movement.Sequence <= 0 || movement.Sequence > journal.Count || journal[movement.Sequence - 1] != movement)
            throw new InvalidOperationException("A settled counterspell discard must belong to the exact accepted native response.");

        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(
            new SettledActionCardDiscardEvent(movement.BatchId, movement.Sequence, movement.CardId, node.Action.ActorSeat, movement.TurnNumber));
    }

    internal CardActionContext? SettledActionContext(int cardId)
    {
        var use = _resolutionStackOperations._resolutionStack.OfType<CardUseFrame>().Select(frame => frame.Action)
            .LastOrDefault(action => action is { Type: CardActionType.Use } && action.PhysicalCards.Any(cost => cost.CardId == cardId));
        if (use is not null)
            return use;

        var parent = _resolutionStackOperations._resolutionStack.OfType<CardUseFrame>().LastOrDefault(frame => frame.Action is not null)?.Action;
        if (parent is null)
            return null;

        return _coreProgramEventHistoryOperations.Value.ProgramHistory.Complete().OfType<CardActionAcceptedEvent>()
            .Select(accepted => accepted.Action).LastOrDefault(action => action.Type == CardActionType.Response &&
                action.ParentActionId == parent.ActionId && action.PhysicalCards.Any(cost => cost.CardId == cardId));
    }
}
