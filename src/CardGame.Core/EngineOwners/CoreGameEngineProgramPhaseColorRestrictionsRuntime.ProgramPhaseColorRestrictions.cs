#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreGameEngineProgramPhaseColorRestrictionsRuntime
{
    private ActualDiscardRecoveryPhaseKey? CurrentPlayPhase() =>
        _coreActualTurnProgressCurrentSeatPhaseTurnNumberAccess._phase == TurnPhase.Play &&
        _actualPhases.Current() is { Kind: ActualDiscardRecoveryPhaseKind.Play } phase ? phase : null;

    internal void GrantProgramPlayPhaseColorRestriction(ProgramSkillFrame frame, string sourceBind, int targetSeat)
    {
        var active = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
        var binding = _coreProgramLifecycleOperations.GetProgramCardSet(active, sourceBind);
        if (CurrentPlayPhase() is not { } phase || phase.ActorSeat != targetSeat ||
            active.WindowContext is not { Window: SkillProgramTriggerWindow.PlayPhaseStarting, TargetSeat: var phaseTarget } || phaseTarget != targetSeat ||
            binding.CardIds.Count != 1 || binding.FrozenRevealedSuit is not { } suit || suit == Suit.None)
            throw new InvalidOperationException("A phase color restriction requires a frozen paid color and the current Play phase.");
        var restriction = new ProgramPhaseColorRestriction(active.SkillId, active.SkillInstanceId, active.OwnerSeat, targetSeat, phase.TurnNumber, CoreNativeCardClassificationsRuntime.IsRedSuit(suit))
        {
            PlayPhase = phase
        };
        Restrictions.Add(restriction);
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new ProgramPhaseColorRestrictionGrantedEvent(restriction));
    }

    internal bool IsPlayPhasePhysicalCardRestricted(CharacterState player, Card card)
    {
        if (Restrictions.Count == 0 || card.Suit == Suit.None || CurrentPlayPhase() is not { } phase || phase.ActorSeat != player.Seat)
            return false;
        var red = CoreNativeCardClassificationsRuntime.IsRedSuit(_coreNativeCardAppearanceOperations.EffectiveSuit(player, card));
        return Restrictions.Any(restriction => restriction.PlayPhase == phase && restriction.IsRed == red);
    }

    internal IReadOnlyList<string>? UnfulfilledPlayPhaseColorRestrictions(int ownerSeat)
    {
        if (Restrictions.Count == 0 || CurrentPlayPhase() is not { } phase)
            return null;
        var instances = Restrictions.Where(item => item.OwnerSeat == ownerSeat && item.PlayPhase == phase && !item.UsedSlash)
            .Select(item => item.SkillInstanceId).Distinct(StringComparer.Ordinal).ToArray();
        return instances.Length == 0 ? null : instances;
    }

    internal void CloseCurrentPlayPhaseColorRestrictions()
    {
        if (Restrictions.Count > 0 && CurrentPlayPhase() is { } phase)
            Restrictions.RemoveAll(item => item.PlayPhase == phase);
    }

    internal IReadOnlyList<ProgramPhaseColorRestriction> ActivePlayPhaseColorRestrictions() =>
        Restrictions.Count > 0 && CurrentPlayPhase() is { } phase
            ? Restrictions.Where(restriction => restriction.PlayPhase == phase).ToArray()
            : [];

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, 230)]
    internal void ObservePlayPhaseColorRestriction(IGameEvent payload)
    {
        if (payload is TurnStartedEvent)
            Restrictions.Clear();
        if (Restrictions.Count == 0 || payload is not CardUseDeclaredEvent use || !CoreNativeCardClassificationsRuntime.IsSlashCard(use.CardKind) ||
            CurrentPlayPhase() is not { } phase || phase.ActorSeat != use.SourceSeat)
            return;
        for (var index = 0; index < Restrictions.Count; index++)
            if (Restrictions[index] is { UsedSlash: false } restriction && restriction.PlayPhase == phase)
                Restrictions[index] = restriction with { UsedSlash = true };
    }

    private List<ProgramPhaseColorRestriction> Restrictions => _coreGameEngineProgramPhaseColorRestrictionsProgramPhaseColorRestrictionsAccess._programPhaseColorRestrictions;
}
