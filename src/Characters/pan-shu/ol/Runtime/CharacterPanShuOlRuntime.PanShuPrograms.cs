#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterPanShuOlRuntime
{
    internal int CountNonConvertedActualUsesThisTurn(int ownerSeat) => _corePlayCardHistoryOperations.EventsSinceLastBoundary(item => item is TurnStartedEvent or TurnEndedEvent).OfType<CardActionAcceptedEvent>().Count(item => item.Action.Type == CardActionType.Use && item.Action.ActorSeat == ownerSeat && item.Action.ConversionChain.Count == 0 && item.Action.PhysicalCards.Count > 0 && item.Action.PhysicalCards.All(cost => cost.CardKind == item.Action.EffectiveKind));
    internal static bool IsOtherLastHandLossTrigger(SkillProgramTrigger trigger) => RuntimeSkills.RuntimeRules_pan_shu_ol_PanShuPrograms.IsOtherLastHandLossTrigger(trigger);
    internal IEnumerable<ProgramTriggerCandidate> CollectOtherLastHandLossCandidates(CardMovementBatchContext batch)
    {
        var actor = _coreActualTurnProgressCurrentSeatPhaseAccess._currentSeat;
        if (YanerLastHandDepartureIndex(batch, actor) is not { } index)
            yield break;

        var hand = batch.Movements[index].From;
        var sourceCount = _coreProgramMovementSourceCountsOperations.ProgramMovementSourceCounts(batch, SkillProgramTriggerWindow.CardsMoved)
            .FirstOrDefault(item => item.Count.Location == hand).Count;
        foreach (var owner in _coreMatchParticipantsPlayersAccess._players.Where(player => player.IsAlive && player.Seat != actor))
            foreach (var candidate in _coreProgramLifecycleOperations.CollectProgramTriggerCandidates(owner, SkillProgramTriggerWindow.CardsMoved))
            {
                var trigger = _coreProgramLifecycleOperations.GetProgramTrigger2(candidate);
                if (candidate.SkillId != "ol:yaner" || !IsOtherLastHandLossTrigger(trigger))
                    continue;
                var facts = _coreCardMovementProgramsOperations.CaptureCardsMovedTriggerFacts(owner, 1,
                    sourceCount ?? new CardMovementSourceCount(hand, 0, 1), SkillProgramTriggerWindow.CardsMoved, batch.MovementTiming);
                if (trigger.Condition.Evaluate(facts, candidate.SkillId, candidate.SkillInstanceId))
                    yield return candidate with { OccurrenceIndex = index };
            }
    }

    private int? YanerLastHandDepartureIndex(CardMovementBatchContext batch, int seat)
    {
        if (_coreActualTurnProgressCurrentSeatPhaseAccess._phase != TurnPhase.Play ||
            _coreActualTurnProgressCurrentSeatPhaseAccess._currentSeat != seat ||
            !_coreTableSeatQueriesOperations.IsValidPlayerSeat(seat) || !_coreMatchParticipantsPlayersAccess._players[seat].IsAlive ||
            !LostLastHandCard(batch, seat))
            return null;

        var hand = CardLocation.Hand(seat);
        // The batch empties the hand once. Its first qualifying departure identifies that opportunity.
        for (var index = 0; index < batch.Movements.Count; index++)
            if (batch.Movements[index].From == hand && batch.Movements[index].To.OwnerSeat != seat)
                return index;
        return null;
    }

    internal static bool LostLastHandCard(CardMovementBatchContext batch, int sourceSeat) => RuntimeSkills.RuntimeRules_pan_shu_ol_PanShuPrograms.LostLastHandCard(batch, sourceSeat);
    internal void SetForeignProgramBooleanState(ProgramSkillFrame frame, string targetSkillId, string stateId, bool value)
    {
        var instance = _coreNationalSkillsOperations.GetSkillBindingShard(_coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat]).ProgramInstances.SingleOrDefault(item => item.SkillId == targetSkillId) ?? throw new InvalidOperationException($"The paired program instance '{(targetSkillId)}' is not installed.");
        var definition = _coreProgramPersistentStateOperations.GetProgramBooleanStateDefinition2(targetSkillId, stateId);
        var key = new GameEngine.ProgramBooleanStateKey(frame.OwnerSeat, targetSkillId, instance.SkillInstanceId, stateId);
        if (_coreProgramPersistentStateOperations.GetProgramBooleanState2(frame.OwnerSeat, targetSkillId, instance.SkillInstanceId, stateId) == value)
            return;
        _coreGameEngineProgramPersistentStateProgramBooleanStatesAccess._programBooleanStates[key] = value;
        if (definition.Visibility == SkillProgramStateVisibility.Public)
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new ProgramBooleanStateChangedEvent(frame.OwnerSeat, targetSkillId, instance.SkillInstanceId, stateId, value, definition.Visibility));
    }

    internal void ApplyProgramSkillRecovery(long frameId, int sourceSeat, int targetSeat)
    {
        var target = _coreMatchParticipantsPlayersAccess._players[targetSeat];
        if (!target.IsAlive || !target.HasHpValue)
            return;
        var recovered = Math.Min(1, target.MaxHp - target.Hp);
        if (recovered <= 0)
            return;
        if (_coreRecoveryReplacementOperations.TryQueueRecoveryReplacement(frameId, sourceSeat, targetSeat, recovered, new(RecoveryAttemptProducer.Program, _coreProgramLifecycleOperations.GetActiveProgramFrame(frameId).InstructionIndex)))
            return;
        var recovery = _coreNativeRecoveryFramesOperations.BeginRecovery(frameId, sourceSeat, targetSeat, recovered);
        target.Hp += recovered;
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new RecoveryAppliedEvent(sourceSeat, targetSeat, recovered, target.Hp));
        _coreRuntimeOperations.PopResolutionFrame(recovery, ResolutionFrameKind.Recovery);
    }

    SkillProgramStepOutcome IPanShuProgramHost.ZhirenReorderTopByLength(ProgramSkillFrame frame, SkillProgramEffect effect) => ZhirenProgramReorderTopByLength(frame, effect);
    SkillProgramStepOutcome IPanShuProgramHost.ZhirenResolveFieldTiers(ProgramSkillFrame frame, SkillProgramEffect effect) => ZhirenProgramResolveFieldTiers(frame, effect);
    SkillProgramStepOutcome IPanShuProgramHost.YanerResolvePairBenefit(ProgramSkillFrame frame, SkillProgramEffect effect) => YanerProgramResolvePairBenefit(frame, effect);
    [ProgramPipelineHook(ProgramPipelinePhase.CollectMovementCandidates, 1300)]
    internal void CollectWindow_CollectOtherLastHandLossCandidates(CardMovementBatchContext batch, List<ProgramTriggerCandidate> result) => result.AddRange(CollectOtherLastHandLossCandidates(batch));
    [ProgramPipelineHook(ProgramPipelinePhase.ExcludeOrdinaryMovementCandidate, 2900)]
    internal bool ExcludeOrdinaryMovement_IsOtherLastHandLossTrigger(ProgramTriggerCandidate candidate, SkillProgramTrigger trigger) => IsOtherLastHandLossTrigger(trigger);
    [ProgramTriggerProof(ProgramTriggerProofPhase.MovementOwner, 260, ProgramTriggerProofMatch.Decision)]
    internal bool? ProveOtherLastHandMovement(ProgramTriggerCandidate candidate, SkillProgramTrigger trigger, ProgramSkillWindowContext context, CardMovementBatchContext batch, CharacterState owner)
    {
        if (candidate.SkillId != "ol:yaner" || !IsOtherLastHandLossTrigger(trigger))
            return null;
        return context.SourceSeat is { } seat && seat != owner.Seat && YanerLastHandDepartureIndex(batch, seat) is { } index &&
            context.MovementIndex == index && context.OccurrenceIndex == index;
    }
}
