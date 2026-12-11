#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreGameEngineProgramPersistentCombatPoliciesRuntime
{
    void IPersistentCombatPolicyProgramHost.SetTurnHandLimitFromPlayDamage(ProgramSkillFrame frame, SkillProgramEffect effect) => SetProgramTurnHandLimitFromPlayDamage(frame, effect);
    void IPersistentCombatPolicyProgramHost.GrantGameFactionAttackRangeTargets(ProgramSkillFrame frame, string factionId) => GrantProgramGameFactionAttackRangeTargets(frame, factionId);
    internal void SetProgramTurnHandLimitFromPlayDamage(ProgramSkillFrame frame, SkillProgramEffect? effect = null)
    {
        if (frame.OwnerSeat != _coreActualTurnProgressCurrentSeatPhaseTurnNumberAccess._currentSeat || _coreActualTurnProgressCurrentSeatPhaseTurnNumberAccess._phase != TurnPhase.Play || frame.WindowContext?.Window != SkillProgramTriggerWindow.PlayPhaseStarting)
            throw new InvalidOperationException("Damage-derived hand limit requires the owner's current play phase start.");
        var turn = _coreActualTurnProgressCurrentSeatPhaseTurnNumberAccess._turnNumber;
        var limits = _coreGameEngineProgramPersistentCombatPoliciesProgramGameFactionRangeTargetsProgramPlayDamageHandLimitsAccess._programPlayDamageHandLimits;
        var recoveries = limits.TryGetValue(frame.OwnerSeat, out var previous) && previous.TurnNumber == turn
            ? previous.Recoveries : [];
        var state = new GameEngine.ProgramPlayDamageHandLimit(frame.OwnerSeat, frame.SkillId, frame.SkillInstanceId, turn,
            _coreGameEngineCardUseDebitsCardUseDebitPhaseInstanceIdAccess._cardUseDebitPhaseInstanceId,
            _coreCurrentTurnStatisticsPlayPhaseDamageDealtByCurrentPlayerAccess._playPhaseDamageDealtByCurrentPlayer)
        { Recoveries = recoveries };
        if (effect is { SourceBind: { } draw, PhaseEndRecoveryTrigger: { } end })
        {
            var skill = _contentRegistry._contentRegistry.GetSkill(frame.SkillId).Program;
            var start = skill?.Triggers.SingleOrDefault(trigger => trigger.Id == frame.TriggerId);
            var finish = skill?.Triggers.SingleOrDefault(trigger => trigger.Id == end);
            if (_actualPhases.Current() is not { Kind: ActualDiscardRecoveryPhaseKind.Play } phase ||
                phase.ActorSeat != frame.OwnerSeat || phase.TurnNumber != turn || skill?.GameplayHash != frame.GameplayHash ||
                start is null || frame.InstructionIndex < 2 || frame.InstructionIndex > start.Effects.Count ||
                !SetTurnHandLimitFromPlayDamageDescriptor.IsRecoveryPayment(start.Effects[frame.InstructionIndex - 2], draw) ||
                !SetTurnHandLimitFromPlayDamageDescriptor.IsRecoveryBinding(finish))
                throw new InvalidOperationException("Damage-derived hand limit recovery lost its paid draw or actual Play phase.");
            var drawn = ProgramBoundCardRuntime.GetProgramCardSet(frame, draw);
            if (drawn.SourceLocations.Count != drawn.CardIds.Count || drawn.SourceLocations.Any(location => location != CardLocation.Hand(frame.OwnerSeat)))
                throw new InvalidOperationException("Damage-derived hand limit recovery requires the owner's actual draw.");
            var candidate = new ProgramTriggerCandidate(frame.OwnerSeat, frame.SkillId, end, frame.SkillInstanceId,
                frame.GameplayHash, finish!.Priority, 0);
            state = state with
            {
                Phase = phase,
                Recoveries = [.. recoveries, new(frame.Id, phase, candidate, drawn.CardIds.Count, state.DamageCount)]
            };
        }
        limits[frame.OwnerSeat] = state;
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new ProgramDamageHandLimitChangedEvent(state.OwnerSeat, state.SkillId, state.TurnNumber, state.PhaseInstanceId, state.DamageCount));
    }

    internal void AccumulateProgramPlayDamageHandLimit(int sourceSeat, int amount)
    {
        var limits = _coreGameEngineProgramPersistentCombatPoliciesProgramGameFactionRangeTargetsProgramPlayDamageHandLimitsAccess._programPlayDamageHandLimits;
        if (amount <= 0 || _coreActualTurnProgressCurrentSeatPhaseTurnNumberAccess._phase != TurnPhase.Play ||
            sourceSeat != _coreActualTurnProgressCurrentSeatPhaseTurnNumberAccess._currentSeat ||
            !limits.TryGetValue(sourceSeat, out var state) || state.TurnNumber != _coreActualTurnProgressCurrentSeatPhaseTurnNumberAccess._turnNumber)
            return;
        var phase = state.Phase is not null || state.Recoveries.Count > 0 ? _actualPhases.Current() : null;
        var updatesLimit = state.Phase is { } origin ? phase == origin :
            state.PhaseInstanceId == _coreGameEngineCardUseDebitsCardUseDebitPhaseInstanceIdAccess._cardUseDebitPhaseInstanceId;
        var updatesRecovery = phase is not null && state.Recoveries.Any(recovery => recovery.Phase == phase);
        if (!updatesLimit && !updatesRecovery) return;
        state = state with
        {
            DamageCount = updatesLimit ? checked(state.DamageCount + amount) : state.DamageCount,
            Recoveries = updatesRecovery ? state.Recoveries.Select(recovery => recovery.Phase == phase
                ? recovery with { DamageCount = checked(recovery.DamageCount + amount) } : recovery).ToArray() : state.Recoveries
        };
        limits[sourceSeat] = state;
        if (updatesLimit)
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new ProgramDamageHandLimitChangedEvent(state.OwnerSeat, state.SkillId, state.TurnNumber, state.PhaseInstanceId, state.DamageCount));
    }

    public bool HasOpenRecovery(ActualDiscardRecoveryPhaseKey phase) =>
        _coreGameEngineProgramPersistentCombatPoliciesProgramGameFactionRangeTargetsProgramPlayDamageHandLimitsAccess._programPlayDamageHandLimits.TryGetValue(phase.ActorSeat, out var state) &&
        state.Recoveries.Any(recovery => recovery.Phase == phase);

    public IReadOnlyList<ActualPhaseEndItem> CollectRecovery(ActualDiscardRecoveryPhaseKey phase)
    {
        var limits = _coreGameEngineProgramPersistentCombatPoliciesProgramGameFactionRangeTargetsProgramPlayDamageHandLimitsAccess._programPlayDamageHandLimits;
        if (phase.Kind != ActualDiscardRecoveryPhaseKind.Play || !limits.TryGetValue(phase.ActorSeat, out var state) ||
            state.TurnNumber != phase.TurnNumber || !state.Recoveries.Any(recovery => recovery.Phase == phase)) return [];

        limits[phase.ActorSeat] = state with
        { Recoveries = state.Recoveries.Where(recovery => recovery.Phase != phase).ToArray() };
        return state.Recoveries.Where(recovery => recovery.Phase == phase && recovery.DamageCount >= recovery.DrawCount)
            .Select(recovery => new ActualPhaseEndItem(recovery.Candidate, recovery.Order) { RetainAfterSkillLoss = true }).ToArray();
    }

    internal IEnumerable<RuleQueryContribution> ProgramDamageHandLimitContributions(CharacterState owner)
    {
        if (_coreActualTurnProgressCurrentSeatPhaseTurnNumberAccess._currentSeat == owner.Seat && _coreGameEngineProgramPersistentCombatPoliciesProgramGameFactionRangeTargetsProgramPlayDamageHandLimitsAccess._programPlayDamageHandLimits.TryGetValue(owner.Seat, out var state) && state.TurnNumber == _coreActualTurnProgressCurrentSeatPhaseTurnNumberAccess._turnNumber)
            yield return new FiniteRuleQueryContribution($"turn:{(state.TurnNumber)}:{(state.SkillId)}:{(state.SkillInstanceId)}:play-damage-hand-limit", SkillRuleOperation.Set, state.DamageCount);
    }

    internal void GrantProgramGameFactionAttackRangeTargets(ProgramSkillFrame frame, string factionId)
    {
        if (!_coreLordSkillProjectionsOperations.HasSkillRoleQualification(_coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat], frame.SkillId, frame.SkillInstanceId, Role.Lord) || frame.SelectedTargetSeats.Count is < 1 or > 2 || frame.SelectedTargetSeats.Distinct().Count() != frame.SelectedTargetSeats.Count || frame.SelectedTargetSeats.Any(seat => !_coreTableSeatQueriesOperations.IsValidPlayerSeat(seat) || !_coreMatchParticipantsPlayersAccess._players[seat].IsAlive))
            throw new InvalidOperationException("A game-long faction range grant requires a lord and one or two distinct living targets.");
        using var declaration = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(new[] { "isFaction", "eventSource", factionId }));
        var condition = ProgramExpressions.Parse(declaration.RootElement, "attack-range.faction");
        var options = new DirectedCardPolicyOptions
        {
            RequiresEffectiveSource = false, CaptureOnUse = false, Until = [], While = condition
        };
        foreach (var actor in _coreMatchParticipantsPlayersAccess._players.Where(actor => actor.Seat != frame.OwnerSeat))
            foreach (var target in frame.SelectedTargetSeats.Where(target => target != actor.Seat))
                _coreDirectedTurnCardPoliciesOperations.GrantDirectedCardPolicy(frame, actor.Seat, target, [],
                    DirectedTurnCardPolicyEffect.InAttackRange, options,
                    issuanceSlot: actor.Seat * _coreMatchParticipantsPlayersAccess._players.Count + target);
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new ProgramGameFactionAttackRangeTargetsGrantedEvent(frame.OwnerSeat, frame.SkillId, factionId, Array.AsReadOnly(frame.SelectedTargetSeats.ToArray())));
    }

}
