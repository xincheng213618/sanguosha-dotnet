#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreActualTurnsRuntime
{
    internal void BeginTurn()
    {
        var current = _coreMatchParticipantsPlayersAccess._players[_coreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess._currentSeat];
        var isNormalTurn = _coreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess._turnProgression.Kind == ActualTurnKind.Normal;
        if (!current.IsAlive && (!isNormalTurn || !current.IsResting))
        {
            _coreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess._currentSeat = isNormalTurn
                ? _coreTableSeatQueriesOperations.FindNextNormalTurnSeat(current.Seat)
                : _coreTableSeatQueriesOperations.FindNextAliveSeat(current.Seat);
            current = _coreMatchParticipantsPlayersAccess._players[_coreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess._currentSeat];
        }

        if (_coreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess._turnNumber >= _coreMatchDefinitionOptionsAccess._options.MaxTurns)
        {
            if (_modeRuntimeOperations._modeRuntime.TryFinishAtTurnLimit(_coreMatchDefinitionOptionsAccess._options.MaxTurns))
            {
                _kernelCoreGameEngineRuleProgressionOperations.AdvanceRulesAndPublishState();
                return;
            }

            _coreMatchOutcomesOperations.EndAsDraw($"达到最大回合数 {(_coreMatchDefinitionOptionsAccess._options.MaxTurns)}");
            return;
        }

        if (isNormalTurn && current.IsResting)
        {
            if (current.IsAlive || current.MaxHp <= 0)
                throw new InvalidOperationException("A resting character must be off the table with a positive maximum HP.");

            current.Hp = current.MaxHp;
            current.IsResting = false;
            current.IsAlive = true;
            current.ReturnedFromRestThisTurn = true;
            _coreMatchLogOperations.AddLog("PlayerReturnedFromRest", $"{current.Name} 结束休整，回到游戏。", current.Seat);
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new PlayerReturnedFromRestEvent(current.Seat));
        }

        if (_characterLuBuOlMagicOperations.TryBeginMoLuBuOpening())
            return;
        if (TryBeginBeforeTurnPrelude(current))
            return;
        _coreMouLuMengOperations.Value.BeginRoundForTurn(current);
        BeginTurnAfterBeforeTurnPrelude(current);
    }

    internal void BeginTurnAfterBeforeTurnPrelude(CharacterState current)
    {
        if (current.Seat != _coreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess._currentSeat || !current.IsAlive || _resolutionStackOperations._resolutionStack.Count != 0 || _corePendingDecisionPolicyPipelineOperations._pendingDecision is not null)
            throw new InvalidOperationException("Actual turn initialization lost its completed before-turn boundary.");
        _coreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess._turnNumber++;
        _coreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess._turnProgression = _coreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess._turnProgression with
        {
            OwnerSeat = _coreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess._currentSeat,
            TurnNumber = _coreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess._turnNumber,
            HpChangedSeats = null,
            HpReducedSeats = null,
            HasRecovery = false,
            CardLossCounts = null,
            HandLossSeats = null,
            DiscardEntries = null,
            ProcessingOrigins = null,
            NextDamageGrants = null,
            RecoveryBlocks = null,
            NextJudgmentCard = null,
            TargetPredictions = [],
            DamageRecipientSeats = null,
            DamageAmountsBySeat = null,
            RetainedCardSets = null,
            HasElementalDamage = false,
            OwnerFirstDamageFrameId = null,
            OwnerSlashDamageRecipientSeats = null
        };
        _coreDelayedTurnEffectsPendingTurnDelayedEffectsAccess._pendingTurnDelayedEffects = ProgramPhaseSkips.TakeNextTurn(current);
        _coreCardUseModulesOperations.ExpireOwnerTurnStartDamageModifiers(current.Seat);
        _coreCurrentTurnStatisticsPlayPhaseDamageDealtByCurrentPlayerPlayPhaseKillCountByCurrentPlayerSlashCountThisTurnUsedOrPlayedSlashDuringPlayPhaseWoodenOxUsedThisTurnAccess._slashCountThisTurn = 0;
        _coreCardUseDebitsOperations.ResetCardUseDebitPhase();
        _coreCurrentTurnStatisticsPlayPhaseDamageDealtByCurrentPlayerPlayPhaseKillCountByCurrentPlayerSlashCountThisTurnUsedOrPlayedSlashDuringPlayPhaseWoodenOxUsedThisTurnAccess._usedOrPlayedSlashDuringPlayPhase = false;
        _coreCurrentTurnStatisticsPlayPhaseDamageDealtByCurrentPlayerPlayPhaseKillCountByCurrentPlayerSlashCountThisTurnUsedOrPlayedSlashDuringPlayPhaseWoodenOxUsedThisTurnAccess._woodenOxUsedThisTurn = false;
        current.UsedPlayPhaseAlcoholThisTurn = false;
        _skillRuntimeStateOperations._skillRuntimeState.ResetTurn();
        _coreNamedUseConversionsOperations.Value.ResetTurnProgramBooleanStates();
        foreach (var character in _coreMatchParticipantsPlayersAccess._players)
            foreach (var grant in character.SkillGrants.Grants.Where(grant => grant.TurnExpiry is null && grant.NextActualTurnStartExpiry is null && grant.SourceId.StartsWith("turn:", StringComparison.Ordinal)))
                character.SkillGrants.RemoveGrant(grant.GrantId);
        foreach (var key in _coreGameEngineSkillProgramsProgramPhaseUsesProgramUsesAccess._programUses.Keys.Where(key => key.Seat == current.Seat).ToArray())
            _coreGameEngineSkillProgramsProgramPhaseUsesProgramUsesAccess._programUses.Remove(key);
        _coreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess._phase = TurnPhase.Draw;
        _coreMatchLogOperations.AddLog("TurnStarted", $"第 {(_coreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess._turnNumber)} 回合：{(current.Name)}（{(_coreMatchPresentationOperations.GetPublicGeneralName(current))}）行动。", current.Seat);
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new TurnStartedEvent(_coreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess._turnNumber, current.Seat));
        if (_characterSunQuanAnniversaryGodOperations.TryBeginAnniversaryCangmingActualTurnStart(current))
            return;
        ContinueTurnAfterActualStart(current);
    }

    internal void ContinueTurnAfterActualStart(CharacterState current)
    {
        if (_characterSunQuanHappyGodOperations.Value.TryBeginHappyLearningActualStart(current))
            return;
        if (_characterLuBuHappyGodOperations.TryBeginHappyLuBuActualStart(current))
            return;
        if (_characterLuBuOlMagicOperations.TryStartMoLuBuOpeningPlay(current))
            return;
        if (_coreIdentityConcealmentOperations.TryBeginIdentityAppearanceForTurn(current))
            return;
        _coreEndRefillNextTurnOperations.ConsumeEndRefillNextTurn(current);
        if (_coreRecoveryReplacementOperations.TryQueueHengyeRecovery(current))
            return;
        _characterLuMengMouOperations.ResolveHengyeTurnStart(current);
        ContinueTurnAfterHengye(current);
    }

    internal void ContinueTurnAfterHengye(CharacterState current)
    {
        if (_characterGuoHuaiMouMobileOperations.Value.TryBeginMouGuoHuaiActualStart(current))
            return;
        if (_coreProgramLifecycleOperations.TryBeginRoundStartingProgramWindow(current))
            return;
        ContinueTurnAfterRoundPrograms(current);
    }

    internal void ContinueTurnAfterRoundPrograms(CharacterState current)
    {
        if (_coreForeignTurnContestsOperations.Value.TryBeginForeignActualTurnStart(current))
            return;
        ContinueTurnAfterForeignActualContests(current);
    }

    internal void ContinueTurnAfterForeignActualContests(CharacterState current)
    {
        if (_coreMatchOutcomeWinnerAccess._winner != Winner.None || !current.IsAlive)
        {
            // Deferred offers have already paid and returned their HP/death
            // children. They may end this actor before Preparation even starts.
            _coreActualDiscardRecoveryPhasesOperations.ClearActualDiscardRecoveryPhase();
            if (_coreMatchOutcomeWinnerAccess._winner == Winner.None)
                FinalizeEndTurn(current);
            else
                _kernelCoreGameEngineRuleProgressionOperations.AdvanceRulesAndPublishState();
            return;
        }

        if (_corePrivateCardOffersOperations.TryBeginDeferredPrivateOffers(current))
            return;
        _corePrepDiscardEndingPromisesOperations.ExpirePrepDiscardEndingPromises();
        _coreDeferredCardsOperations.ConsumeSkippedNextTurnDrawBenefits(current);
        _coreDeferredHandAlignmentsOperations.CleanupDeferredHandAlignments();
        _coreDeferredCardsOperations.CleanupLostDeferredPileSources();
        _corePublicPersistentPilesOperations.Value.CleanupLostPublicPersistentPiles();
        if (current.IsFaceDown)
        {
            _coreActualDiscardRecoveryPhasesOperations.ClearActualDiscardRecoveryPhase();
            current.IsFaceDown = false;
            _coreCharacterStateProgramsOperations.RecordCharacterStateChange(current.Seat, SkillProgramTriggerWindow.CharacterTurnedFaceUp);
            _coreCharacterTurnedOverProgramsOperations.RecordCharacterTurnedOver(current.Seat, wasFaceDown: true);
            _coreMatchLogOperations.AddLog("SkillTriggered", $"{(current.Name)} 将武将牌翻回正面并跳过本回合。", current.Seat);
            if (!_coreCharacterStateProgramsOperations.TryBeginCharacterStateProgramWindow(continuation: CharacterStateContinuation.SkippedTurn))
                _coreCharacterStateProgramsOperations.CompleteFaceUpSkippedTurn(current);
            return;
        }

        var skipPreparation = _coreDelayedTurnEffectsPendingTurnDelayedEffectsAccess._pendingTurnDelayedEffects
            .HasFlag(GameEngine.DelayedTurnEffects.SkipPreparationPhase);
        if (skipPreparation)
        {
            _coreDelayedTurnEffectsPendingTurnDelayedEffectsAccess._pendingTurnDelayedEffects &= ~GameEngine.DelayedTurnEffects.SkipPreparationPhase;
            _coreActualDiscardRecoveryPhasesOperations.RecordActualPhaseSkipped(ActualDiscardRecoveryPhaseKind.Preparation, current.Seat);
        }
        else
            _coreActualDiscardRecoveryPhasesOperations.StartActualDiscardRecoveryPhase(ActualDiscardRecoveryPhaseKind.Preparation, current.Seat);
        _coreDeferredBenefitsProgramsOperations.ApplyQueuedNextTurnRuleModifiers(current.Seat);
        _characterZhangLiaoAnniversaryGodOperations.ApplyAnniversaryCuixiDrawSkip(current.Seat);
        if (skipPreparation)
        {
            _coreMatchLogOperations.AddLog("DelayedCardEffect", $"{current.Name} 跳过准备阶段。", current.Seat);
            BeginTurnStartAfterProgramLifecycle(current);
            return;
        }
        if (_characterQiaoZhouOlOperations.TryBeginQiaoZhouPreparation(current))
            return;
        if (_coreProgramLifecycleOperations.TryBeginTurnStartProgramWindow(current))
        {
            return;
        }

        _coreProgramLifecycleOperations.BeginNormalTurnStartAfterProgramBindings(current);
    }

    internal void BeginTurnStartAfterProgramLifecycle(CharacterState current)
    {
        if (FinishInterruptedOpening(current))
            return;
        if (_coreProgramRuntimeHooksOperations.RuntimeHooks.TryAdvance(ProgramRuntimePhase.BeforeJudgmentPhase))
            return;
        if (_coreActualPhaseEndsOperations.TryBeginActualPhaseEnd(ActualDiscardRecoveryPhaseKind.Preparation, ActualPhaseEndContinuation.Preparation))
            return;
        if (_coreDelayedTurnEffectsPendingTurnDelayedEffectsAccess._pendingTurnDelayedEffects.HasFlag(GameEngine.DelayedTurnEffects.SkipJudgmentPhase))
        {
            _coreActualDiscardRecoveryPhasesOperations.RecordActualPhaseSkipped(ActualDiscardRecoveryPhaseKind.Judgment, current.Seat);
            _coreShanheS5ShensuOperations.RecordShanheS5ActualPhaseSkip(current.Seat, SkillProgramTurnPhase.Judgment);
            CompleteTurnStart(current, _coreDelayedTurnEffectsPendingTurnDelayedEffectsAccess._pendingTurnDelayedEffects);
        }
        else
            EnterJudgmentPhase(current);
    }

    internal void EnterJudgmentPhase(CharacterState current)
    {
        _coreActualDiscardRecoveryPhasesOperations.StartActualDiscardRecoveryPhase(ActualDiscardRecoveryPhaseKind.Judgment, current.Seat);
        if (!_coreCharacterStateProgramsOperations.TryBeginJudgmentPhaseStartingPrograms(current))
            BeginDelayedJudgmentOrTurnStart(current);
    }

    internal void BeginDelayedJudgmentOrTurnStart(CharacterState current, int? excludedCardId = null)
    {
        if (FinishInterruptedOpening(current))
            return;
        if (_coreOriginalUseLightningOperations.TryBeginHeldOriginalUseLightning(current, excludedCardId))
            return;
        var delayedCard = _corePhysicalOwnedCardQueriesOperations.GetJudgment(current).FirstOrDefault(card => _judgmentAttachments.Slot(card.Id) is null && CoreNativeCardClassificationsRuntime.IsDelayedCard(GetJudgmentEffectiveCardKind(card)) && card.Id != excludedCardId);
        if (delayedCard is not null)
        {
            var effectiveKind = GetJudgmentEffectiveCardKind(delayedCard);
            _coreDelayedNullificationOperations.Value.BeginDelayedNullificationWindow(current, delayedCard, effectiveKind);
            return;
        }

        CompleteTurnStart(current, _coreDelayedTurnEffectsPendingTurnDelayedEffectsAccess._pendingTurnDelayedEffects);
    }

    internal void CompleteTurnStart(CharacterState current, GameEngine.DelayedTurnEffects delayedEffects, bool skippedActualJudgment = false)
    {
        if (FinishInterruptedOpening(current))
            return;
        if (!skippedActualJudgment && _coreActualPhaseEndsOperations.TryBeginActualPhaseEnd(ActualDiscardRecoveryPhaseKind.Judgment, ActualPhaseEndContinuation.Judgment, (int)delayedEffects))
            return;
        if (TryReturnRepeatedEndingPhase(ActualDiscardRecoveryPhaseKind.Judgment))
            return;
        var hasScheduledDrawSkip = NextDrawSkip.Consume(current);
        if (_characterKanZeOlOperations.ConsumeKuanshiDrawSkip(current.Seat) || hasScheduledDrawSkip)
        {
            delayedEffects |= GameEngine.DelayedTurnEffects.SkipDrawPhase;
            _coreDelayedTurnEffectsPendingTurnDelayedEffectsAccess._pendingTurnDelayedEffects |= GameEngine.DelayedTurnEffects.SkipDrawPhase;
        }

        if (delayedEffects.HasFlag(GameEngine.DelayedTurnEffects.SkipDrawPhase))
            _coreActualDiscardRecoveryPhasesOperations.ClearActualDiscardRecoveryPhase();
        else
            _coreActualDiscardRecoveryPhasesOperations.StartActualDiscardRecoveryPhase(ActualDiscardRecoveryPhaseKind.Draw, current.Seat);
        if (_coreDrawPhaseAttemptsOperations.TryBeginNormalDrawAttemptPhase(current, delayedEffects))
            return;
        if (delayedEffects.HasFlag(GameEngine.DelayedTurnEffects.SkipDrawPhase))
        {
            _coreMatchLogOperations.AddLog("DelayedCardEffect", $"{(current.Name)} 跳过摸牌阶段。", current.Seat);
        }
        else if (_coreProgramLifecycleOperations.TryBeginDrawPhaseProgramWindow(current, delayedEffects.HasFlag(GameEngine.DelayedTurnEffects.SkipPlayPhase)))
        {
            return;
        }
        else
        {
            _coreDrawPhaseObligationsOperations.Value.ResolveDrawWithoutAttempt(current.Seat);
        }

        CompleteTurnStartAfterDraw(current, delayedEffects);
    }

    internal int GetTurnDrawCount(CharacterState current) => CoreGameEngineRuleQueriesRuntime.ConvertRuleValue(_coreRuleQueriesOperations.EvaluateDrawCount(current));
    internal void CompleteDrawPhaseAfterProgramWindow(CharacterState current, bool skipPlayPhaseAfterDraw, bool normalDrawReplaced, int normalDrawAdjustment, int? frozenBaseDrawCount = null, bool confirmedActualDrawSubstitution = false)
    {
        if (FinishInterruptedOpening(current))
            return;
        if (confirmedActualDrawSubstitution)
        {
            CompleteTurnStartAfterDraw(current, _coreDelayedTurnEffectsPendingTurnDelayedEffectsAccess._pendingTurnDelayedEffects | GameEngine.DelayedTurnEffects.SkipDrawPhase | (skipPlayPhaseAfterDraw ? GameEngine.DelayedTurnEffects.SkipPlayPhase : GameEngine.DelayedTurnEffects.None));
            return;
        }

        if (_coreDrawPhaseAttemptsOperations.TryBeginNormalDrawAttemptPhase(current, skipPlayPhaseAfterDraw ? GameEngine.DelayedTurnEffects.SkipPlayPhase : GameEngine.DelayedTurnEffects.None, afterStartingWindow: true, normalDrawReplaced, normalDrawAdjustment, frozenBaseDrawCount))
            return;
        _coreDrawPhaseObligationsOperations.Value.ResolveDrawWithoutAttempt(current.Seat, normalDrawReplaced, normalDrawAdjustment, frozenBaseDrawCount);
        CompleteTurnStartAfterDraw(current, skipPlayPhaseAfterDraw ? GameEngine.DelayedTurnEffects.SkipPlayPhase : GameEngine.DelayedTurnEffects.None);
    }

    private bool FinishInterruptedOpening(CharacterState current)
    {
        var decided = _coreMatchOutcomeWinnerAccess._winner != Winner.None;
        if ((decided || !current.IsAlive) && _programPhaseScheduleOperations._programPhaseSchedule?.IsPartOfEndingPhaseInsertion == true &&
            _coreProgramLifecycleOperations.ResumeScheduledProgramPhase())
            return true;
        if (decided)
            return true;
        if (current.IsAlive)
            return false;
        _coreProgramLifecycleOperations.CancelScheduledProgramPhase();
        _coreActualDiscardRecoveryPhasesOperations.ClearActualDiscardRecoveryPhase();
        FinalizeEndTurn(current);
        return true;
    }

    internal bool TryReturnRepeatedEndingPhase(ActualDiscardRecoveryPhaseKind kind) =>
        _programPhaseScheduleOperations._programPhaseSchedule?.EndingReturn?.PhaseKind == kind &&
        _coreProgramLifecycleOperations.ResumeScheduledProgramPhase();

    internal void CompleteTurnStartAfterDraw(CharacterState current, GameEngine.DelayedTurnEffects delayedEffects, bool afterNormalDrawProgramsCompleted = false, bool drawPhaseEndedProgramsCompleted = false, bool actualDrawCompletionCompleted = false)
    {
        if (_programPhaseScheduleOperations._programPhaseSchedule?.IsPartOfEndingPhaseInsertion == true && FinishInterruptedOpening(current))
            return;
        if (delayedEffects.HasFlag(GameEngine.DelayedTurnEffects.SkipDrawPhase))
        {
            _coreActualDiscardRecoveryPhasesOperations.RecordActualPhaseSkipped(ActualDiscardRecoveryPhaseKind.Draw, current.Seat);
            if (_programPipelineHooksOperations._programPipelineHooks.TryBeginPhaseSkipped(new(current.Seat, _coreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess._turnNumber, SkillProgramTurnPhase.Draw, (int)delayedEffects, afterNormalDrawProgramsCompleted, drawPhaseEndedProgramsCompleted, actualDrawCompletionCompleted)))
                return;
        }
        if (!drawPhaseEndedProgramsCompleted && !actualDrawCompletionCompleted && _coreDrawPhaseObligationsOperations.Value.TryBeginActualDrawCompletion(current, delayedEffects))
            return;
        if (!drawPhaseEndedProgramsCompleted && !delayedEffects.HasFlag(GameEngine.DelayedTurnEffects.SkipDrawPhase) && _coreProgramLifecycleOperations.TryBeginDrawPhaseEndedProgramWindow(current, delayedEffects))
            return;
        if (!afterNormalDrawProgramsCompleted)
        {
            if (!actualDrawCompletionCompleted && !delayedEffects.HasFlag(GameEngine.DelayedTurnEffects.SkipDrawPhase) &&
                _coreActualPhaseEndsOperations.TryBeginActualPhaseEnd(ActualDiscardRecoveryPhaseKind.Draw, ActualPhaseEndContinuation.Draw,
                    (int)delayedEffects, afterNormalDrawProgramsCompleted, drawPhaseEndedProgramsCompleted, actualDrawCompletionCompleted))
                return;
            if (TryReturnRepeatedEndingPhase(ActualDiscardRecoveryPhaseKind.Draw))
                return;
            if (!delayedEffects.HasFlag(GameEngine.DelayedTurnEffects.SkipPlayPhase) && _coreProgramLifecycleOperations.TryBeginAfterNormalDrawProgramWindow(current))
                return;
        }
        if (_programPhaseScheduleOperations._programPhaseSchedule?.Phase == TurnPhase.Draw && _coreProgramLifecycleOperations.ResumeScheduledProgramPhase())
            return;
        if (delayedEffects.HasFlag(GameEngine.DelayedTurnEffects.SkipPlayPhase))
        {
            _coreActualDiscardRecoveryPhasesOperations.RecordActualPhaseSkipped(ActualDiscardRecoveryPhaseKind.Play, current.Seat);
            if (_programPipelineHooksOperations._programPipelineHooks.TryBeginPhaseSkipped(new(current.Seat, _coreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess._turnNumber, SkillProgramTurnPhase.Play, (int)delayedEffects, afterNormalDrawProgramsCompleted, drawPhaseEndedProgramsCompleted, actualDrawCompletionCompleted)))
                return;
            _coreActualDiscardPhaseOperations.BeginDiscardPhase();
            _coreMatchLogOperations.AddLog("DelayedCardEffect", $"{(current.Name)} 跳过出牌阶段。", current.Seat);
        }
        else
        {
            EnterPlayPhase(current);
        }

        _kernelCoreGameEngineRuleProgressionOperations.AdvanceRulesAndPublishState();
    }

    internal void EnterPlayPhase(CharacterState current, ProgramPhaseSchedule? scheduled = null)
    {
        // Play-phase limits are distinct from turn-wide effects. Dangxian can
        // create two Play phases in one turn, so Slash count and phase-limited
        // actions reset here while Alcohol's once-per-turn flag remains intact.
        _coreCurrentTurnStatisticsPlayPhaseDamageDealtByCurrentPlayerPlayPhaseKillCountByCurrentPlayerSlashCountThisTurnUsedOrPlayedSlashDuringPlayPhaseWoodenOxUsedThisTurnAccess._slashCountThisTurn = 0;
        _coreCardUseDebitsOperations.ResetCardUseDebitPhase();
        // An inserted Play can enter before the previous Play-ending window returns.
        _coreStrategicProgramsOperations.ResetPlayPhaseProgramStates(current.Seat);
        _coreCurrentTurnStatisticsPlayPhaseDamageDealtByCurrentPlayerPlayPhaseKillCountByCurrentPlayerSlashCountThisTurnUsedOrPlayedSlashDuringPlayPhaseWoodenOxUsedThisTurnAccess._woodenOxUsedThisTurn = false;
        _coreSkillProgramsOperations.ResetProgramContributionUsesForPlayPhase(current.Seat);
        foreach (var key in _coreGameEngineSkillProgramsProgramPhaseUsesProgramUsesAccess._programPhaseUses.Keys.Where(key => key.Seat == current.Seat).ToArray())
            _coreGameEngineSkillProgramsProgramPhaseUsesProgramUsesAccess._programPhaseUses.Remove(key);
        _skillRuntimeStateOperations._skillRuntimeState.ResetPhase();
        _coreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess._phase = TurnPhase.Play;
        _coreActualDiscardRecoveryPhasesOperations.StartActualDiscardRecoveryPhase(ActualDiscardRecoveryPhaseKind.Play, current.Seat);
        if (scheduled is { Phase: TurnPhase.Play, Continuation: SkillProgramPhaseContinuation.BeforeNormalPreparation,
                ParentFrame.Window: SkillProgramTriggerWindow.TurnStartBeforeNormalFlow } &&
            _coreActualDiscardRecoveryPhasesOperations.CurrentActualDiscardRecoveryPhase() is { Kind: ActualDiscardRecoveryPhaseKind.Play } actualPlay)
        {
            if (!ReferenceEquals(_programPhaseScheduleOperations._programPhaseSchedule, scheduled) ||
                scheduled.StartedOwnTurnPlayPhase is not null || scheduled.Frame.OwnerSeat != current.Seat ||
                actualPlay.ActorSeat != current.Seat || actualPlay.ActualTurnOwnerSeat != current.Seat)
                throw new InvalidOperationException("An own-turn scheduled Play lost its original native entry.");
            _programPhaseScheduleOperations._programPhaseSchedule = scheduled with { StartedOwnTurnPlayPhase = actualPlay };
        }
        _coreCurrentTurnStatisticsPlayPhaseDamageDealtByCurrentPlayerPlayPhaseKillCountByCurrentPlayerSlashCountThisTurnUsedOrPlayedSlashDuringPlayPhaseWoodenOxUsedThisTurnAccess._playPhaseKillCountByCurrentPlayer = 0;
        _coreCurrentTurnStatisticsPlayPhaseDamageDealtByCurrentPlayerPlayPhaseKillCountByCurrentPlayerSlashCountThisTurnUsedOrPlayedSlashDuringPlayPhaseWoodenOxUsedThisTurnAccess._playPhaseDamageDealtByCurrentPlayer = 0;
        _coreGrantedEntityPhasesOperations.IssueGrantedEntityPhaseBoundary(current);
        _coreMatchLogOperations.AddLog("PhaseChanged", $"{(current.Name)} 进入出牌阶段。", current.Seat);
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new PhaseChangedEvent(_coreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess._phase, current.Seat));
        _characterLvQianOlOperations.ObserveLvQianActualPlayEntry(current.Seat, _coreGameEngineCardUseDebitsCardUseDebitPhaseInstanceIdAccess._cardUseDebitPhaseInstanceId);
        _coreProgramLifecycleOperations.TryBeginPlayPhaseStartingBoundary(current);
    }

    internal CardKind GetJudgmentEffectiveCardKind(Card card) => _coreJudgmentEffectiveCardsJudgmentEffectiveCardKindsAccess._judgmentEffectiveCardKinds.GetValueOrDefault(card.Id, card.Kind);
    internal bool HasJudgmentEffectiveCard(CharacterState player, CardKind kind) => _corePhysicalOwnedCardQueriesOperations.GetJudgment(player).Any(card => _judgmentAttachments.Slot(card.Id)is { } slot ? slot == kind : GetJudgmentEffectiveCardKind(card) == kind) || kind == CardKind.Lightning && _coreOriginalUseLightningOperations.HasHeldOriginalUseLightning(player);
    internal static bool IsDelayedJudgmentContinuation(JudgmentContinuationKind continuation) => RuntimeSkills.RuntimeRules_Core_CommonRules.IsDelayedJudgmentContinuation(continuation);
    internal static (string Reason, JudgmentContinuationKind Continuation) GetDelayedJudgmentInfo(CardKind kind) => RuntimeSkills.RuntimeRules_Core_CommonRules.GetDelayedJudgmentInfo(kind);
    internal static GameEngine.DelayedTurnEffects GetDelayedTurnEffects(CardKind kind) => kind switch
    {
        CardKind.Indulgence => GameEngine.DelayedTurnEffects.SkipPlayPhase,
        CardKind.SupplyShortage => GameEngine.DelayedTurnEffects.SkipDrawPhase,
        CardKind.Lightning => GameEngine.DelayedTurnEffects.None,
        _ => throw new ArgumentOutOfRangeException("kind", kind, "The card is not a delayed turn card.")};
    internal void EndTurn()
    {
        if (_characterLvQianOlOperations.TryBeginForcedWeiluPhaseEnd())
            return;
        if (_corePhaseHandSeizureOperations.TryBeginForcedPhaseHandDebtReturn())
            return;
        if (_characterLuBuOlMagicOperations.TryEndMoLuBuOpeningEarly())
            return;
        if (_coreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess._phase == TurnPhase.Play &&
            _programPhaseScheduleOperations._programPhaseSchedule is { Phase: TurnPhase.Play, IsPartOfEndingPhaseInsertion: true })
        {
            _coreProgramLifecycleOperations.CompletePlayPhaseAfterProgramWindow();
            return;
        }
        if (_coreActualPhaseEndsOperations.TryBeginActualPhaseEnd(ActualDiscardRecoveryPhaseKind.Play, ActualPhaseEndContinuation.Discard))
            return;
        if (_coreActualPhaseEndsOperations.TryBeginActualPhaseEnd(ActualDiscardRecoveryPhaseKind.Discard, ActualPhaseEndContinuation.Discard))
            return;
        if (_programPhaseScheduleOperations._programPhaseSchedule?.AfterTurnEndedReturn is not null)
        {
            _coreProgramLifecycleOperations.CompletePlayPhaseAfterProgramWindow();
            return;
        }
        if (_programPhaseScheduleOperations._programPhaseSchedule?.IsPartOfEndingPhaseInsertion == true &&
            _coreProgramLifecycleOperations.ResumeScheduledProgramPhase())
            return;

        var previous = _coreMatchParticipantsPlayersAccess._players[_coreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess._currentSeat];
        _coreProgramLifecycleOperations.CancelScheduledProgramPhase();
        if (_coreDelayedTurnEffectsPendingTurnDelayedEffectsAccess._pendingTurnDelayedEffects.HasFlag(GameEngine.DelayedTurnEffects.SkipEndingPhase))
        {
            // Retire the preceding phase without opening an Ending. The actual
            // turn still owns cleanup, TurnEnded and its deferred observers.
            _coreActualDiscardRecoveryPhasesOperations.ClearActualDiscardRecoveryPhase();
            _coreActualDiscardRecoveryPhasesOperations.RecordActualPhaseSkipped(ActualDiscardRecoveryPhaseKind.Ending, previous.Seat);
            _coreMatchLogOperations.AddLog("DelayedCardEffect", $"{previous.Name} 跳过结束阶段。", previous.Seat);
            FinalizeEndTurn(previous);
            return;
        }
        _coreActualDiscardRecoveryPhasesOperations.StartActualDiscardRecoveryPhase(ActualDiscardRecoveryPhaseKind.Ending, previous.Seat);
        _coreCardUseModulesOperations.IssueEndingHandColorRestrictions(previous);
        _characterHuaXiongMouMobileOperations.RecoverMouYangweiAtEnding(previous.Seat);
        if (_coreProgramLifecycleOperations.TryBeginTurnEndingBoundary(previous))
            return;
        FinalizeEndTurn(previous);
    }

    internal void FinalizeEndTurn(CharacterState previous, IReadOnlyList<ProgramAdditionalEndingPhase>? additionalPhases = null)
    {
        if (previous.Seat != _coreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess._currentSeat)
            throw new InvalidOperationException("The end-turn owner changed before finalization.");
        if (_coreActualPhaseEndsOperations.TryBeginActualPhaseEnd(ActualDiscardRecoveryPhaseKind.Ending,
                ActualPhaseEndContinuation.Ending, additionalEndingPhases: additionalPhases))
            return;
        if (additionalPhases is { Count: > 0 })
            throw new InvalidOperationException("Additional phases require completion of their original Ending.");
        ExpireActualTurnEndEffects(previous);
        _coreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess._phase = TurnPhase.Finished;
        _coreMatchLogOperations.AddLog("TurnEnded", $"{(previous.Name)} 的回合结束。", previous.Seat);
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new TurnEndedEvent(_coreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess._turnNumber, previous.Seat));
        if (_coreDeferredHandAlignmentsOperations.TryBeginDeferredTurnEnd(previous, skipped: false))
            return;
        AdvanceAfterDeferredTurnEnd(previous, skipped: false);
    }

    internal void ExpireActualTurnEndEffects(CharacterState previous)
    {
        if (previous.Seat != _coreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess._currentSeat)
            throw new InvalidOperationException("Turn-end effects must expire for their actual turn owner.");
        if (previous.HasAlcoholEffect && !_characterRuanJiAnniversaryOperations.KeepsAnniversaryRuanJiAlcohol(previous.Seat))
        {
            previous.HasAlcoholEffect = false;
            _coreMatchLogOperations.AddLog("EffectExpired", $"{(previous.Name)} 的酒效在回合结束时失效。", previous.Seat);
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new AlcoholExpiredEvent(previous.Seat));
        }

        _characterKeBiNengOlOperations.ExpireKeBiNengPingduanAlcohol(_coreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess._turnNumber, previous.Seat);
        _coreCardUseModulesOperations.ExpireTurnCardUseEffects(_coreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess._turnNumber, previous.Seat);
        _coreStrategicProgramsOperations.ExpireProgramSuppressions(previous.Seat);
        _coreProgramHoldCardsOperations.Value.ReturnProgramPojunHoldsAtTurnEnd();
        _corePrivateTurnHoldsOperations.Value.ReturnPrivateTurnHoldsAtTurnEnd();
        _coreConvertingGiftsOperations.ExpireGiftRetentionObligations();
        _characterQianZhaoOlOperations.ExpireWeifuActualTurnGrants();
    }

    internal void AdvanceAfterDeferredTurnEnd(CharacterState previous, bool skipped)
    {
        if (_modeRuntimeOperations._modeRuntime.TryBeginIntermission(previous.Seat, skipped))
            return;
        ContinueAfterWushuangShopping(previous, skipped);
    }

    internal void ContinueAfterWushuangShopping(CharacterState previous, bool skipped)
    {
        if (_coreRoundEndingOperations.Value.TryBeginRoundEndingBoundary(previous, skipped))
            return;
        CompleteActualTurnCursorAfterRoundEnding(previous, skipped);
    }

    internal void CompleteActualTurnCursorAfterRoundEnding(CharacterState previous, bool skipped)
    {
        if (_modeRuntimeOperations._modeRuntime.TryCompleteMatch(ModeCompletionBoundary.AfterTurnEnded))
            return;
        // Per-general tracking opts in declaratively through descriptor TracksActualTurnCursorReturn
        // markers; only engine-level aggregates and non-op dependencies stay listed here.
        if (_nativeFactDemand.RequiresFact(ProgramTrackedFact.ActualTurnReturn) || _coreRoundEndingOperations.Value.TracksRoundEnding || _coreActualPhaseEndsOperations.TracksActualPhaseEnds || _coreWholeActualTurnUsesOperations.TracksWholeActualTurnUseOrdinal || _coreTreatedWoundedOperations.UsesTreatedWounded || _contentRegistryOperations._contentRegistry.ProgramDependencies.UsesLeiluanBasicUse || _contentRegistryOperations._contentRegistry.ProgramDependencies.HasActivationOperation(SkillProgramEffectOp.ResolveJueshengLimitedDuel) || ProgramOperationCatalog.Default.TracksActualTurnCursorReturn(_contentRegistryOperations._contentRegistry.ProgramDependencies))
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new ActualTurnCursorReturnedEvent(_coreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess._turnNumber, previous.Seat) { SkippedTurn = skipped });
        _coreActualTurnProgressionOperations.Value.AdvanceActualTurnProgression(previous);
        _coreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess._phase = TurnPhase.NotStarted;
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceRulesAndPublishState();
    }
}
