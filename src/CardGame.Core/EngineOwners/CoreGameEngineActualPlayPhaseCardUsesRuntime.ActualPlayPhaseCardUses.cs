#nullable enable

namespace CardGame.Core.EngineOwners;
[ProgramCapability]
internal sealed partial class CoreGameEngineActualPlayPhaseCardUsesRuntime : IActualPlaySuitCounts
{
    internal bool TracksActualPlayPhaseCardUses => _contentRegistryOperations._contentRegistry.ProgramDependencies.UsesActualPlayPhaseUseLedger;

    private Dictionary<long, ActualPlayPhaseUse> PhaseUses =>
        _coreGameEngineActualPlayPhaseCardUsesActualPlayPhaseUseActionsAccess._actualPlayPhaseUseActions;
    private bool InOwnPlayPhase(int actorSeat) =>
        _coreActualTurnProgressCurrentSeatPhaseTurnNumberAccess._phase == TurnPhase.Play &&
        actorSeat == _coreActualTurnProgressCurrentSeatPhaseTurnNumberAccess._currentSeat;

    internal int GetActualPlayPhaseUseCount(int actorSeat) => InOwnPlayPhase(actorSeat) ? PhaseUses.Count : 0;

    public int CountUses(int seat, Suit suit) => InOwnPlayPhase(seat) && suit != Suit.None
        ? PhaseUses.Values.Count(use => use.EffectiveSuit == suit) : 0;

    // A nested use may already have committed when the next observer of the original action runs.
    internal bool IsCurrentPlayPhaseUse(int actorSeat, long actionId, int ordinal) =>
        InOwnPlayPhase(actorSeat) && PhaseUses.TryGetValue(actionId, out var recorded) && recorded.Ordinal == ordinal;

    internal bool IsFirstPlayPhaseUseOfKinds(int actorSeat, long actionId, IReadOnlyCollection<CardKind> kinds) =>
        InOwnPlayPhase(actorSeat) && PhaseUses.TryGetValue(actionId, out var current) &&
        ProgramCardKindMatch.Contains(kinds, current.EffectiveKind) &&
        !PhaseUses.Values.Any(earlier => earlier.Ordinal < current.Ordinal &&
            ProgramCardKindMatch.Contains(kinds, earlier.EffectiveKind));

    internal void RecordActualPlayPhaseUse(CardActionContext action)
    {
        _corePhaseNamePredictionOperations.ObservePhaseNamePredictionUse(action, qualifiedActualUse: true);
        _coreEndingHistoricalUsesOperations.RecordOwnPlayEligibleUse(action);
        _coreAlternatingSuitAndCompletedTopOperations.RecordFirstTurnCategoryUse(action);
        if (!TracksActualPlayPhaseCardUses || !InOwnPlayPhase(action.ActorSeat))
            return;
        var ordinal = PhaseUses.Count + 1;
        if (PhaseUses.TryAdd(action.ActionId, new(ordinal, action.EffectiveSuit ?? Suit.None, action.EffectiveKind)))
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new ActualPlayPhaseCardUseRecordedEvent(new(action.ActorSeat, _coreActualTurnProgressCurrentSeatPhaseTurnNumberAccess._turnNumber, _coreGameEngineCardUseDebitsCardUseDebitPhaseInstanceIdAccess._cardUseDebitPhaseInstanceId, ordinal), action.ActionId) { EffectiveCardKind = _contentRegistryOperations._contentRegistry.ProgramDependencies.HasCardPolicy(SkillProgramCardPolicyKind.StopUsingAfterTrickOrHpCount) ? action.EffectiveKind : null });
    }
}
