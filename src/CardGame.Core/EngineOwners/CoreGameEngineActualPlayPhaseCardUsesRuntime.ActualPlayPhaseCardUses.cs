#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreGameEngineActualPlayPhaseCardUsesRuntime
{
    internal bool TracksActualPlayPhaseCardUses => _contentRegistryOperations._contentRegistry.ProgramDependencies.UsesActualPlayPhaseUseLedger;

    private Dictionary<long, int> PlayPhaseOrdinals =>
        _coreGameEngineActualPlayPhaseCardUsesActualPlayPhaseUseActionsAccess._actualPlayPhaseUseActions;
    private bool InOwnPlayPhase(int actorSeat) =>
        _coreActualTurnProgressCurrentSeatPhaseTurnNumberAccess._phase == TurnPhase.Play &&
        actorSeat == _coreActualTurnProgressCurrentSeatPhaseTurnNumberAccess._currentSeat;

    internal int GetActualPlayPhaseUseCount(int actorSeat) => InOwnPlayPhase(actorSeat) ? PlayPhaseOrdinals.Count : 0;

    // A nested use may already have committed when the next observer of the original action runs.
    internal bool IsCurrentPlayPhaseUse(int actorSeat, long actionId, int ordinal) =>
        InOwnPlayPhase(actorSeat) && PlayPhaseOrdinals.TryGetValue(actionId, out var recorded) && recorded == ordinal;

    internal void RecordActualPlayPhaseUse(CardActionContext action)
    {
        _corePhaseNamePredictionOperations.ObservePhaseNamePredictionUse(action, qualifiedActualUse: true);
        _coreEndingHistoricalUsesOperations.RecordOwnPlayEligibleUse(action);
        _coreAlternatingSuitAndCompletedTopOperations.RecordFirstTurnCategoryUse(action);
        if (!TracksActualPlayPhaseCardUses || !InOwnPlayPhase(action.ActorSeat))
            return;
        var ordinal = PlayPhaseOrdinals.Count + 1;
        if (PlayPhaseOrdinals.TryAdd(action.ActionId, ordinal))
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new ActualPlayPhaseCardUseRecordedEvent(new(action.ActorSeat, _coreActualTurnProgressCurrentSeatPhaseTurnNumberAccess._turnNumber, _coreGameEngineCardUseDebitsCardUseDebitPhaseInstanceIdAccess._cardUseDebitPhaseInstanceId, ordinal), action.ActionId) { EffectiveCardKind = _contentRegistryOperations._contentRegistry.ProgramDependencies.HasCardPolicy(SkillProgramCardPolicyKind.StopUsingAfterTrickOrHpCount) ? action.EffectiveKind : null });
    }
}
