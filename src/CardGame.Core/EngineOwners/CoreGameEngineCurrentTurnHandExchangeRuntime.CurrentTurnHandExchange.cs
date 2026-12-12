#nullable enable

using System.Collections.ObjectModel;
using System.Globalization;

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreGameEngineCurrentTurnHandExchangeRuntime
{
    internal int CurrentTurnHandExchangeSequence => _coreCardMovementJournalCardMovementsMovementSequenceAccess._cardMovements.LastOrDefault()?.Sequence ?? 0;

    internal static string CurrentTurnHandExchangeReason(ProgramSkillFrame frame, string part) => RuntimeSkills.RuntimeRules_Core_CurrentTurnHandExchange.CurrentTurnHandExchangeReason(frame, part);
    internal static CardConversionSource CurrentTurnHandExchangeSource(ProgramSkillFrame frame) => RuntimeSkills.RuntimeRules_Core_CurrentTurnHandExchange.CurrentTurnHandExchangeSource(frame);
    internal TurnEndingBoundaryFrame RequireCurrentTurnHandExchangeParent(ProgramSkillFrame frame)
    {
        var index = _resolutionStackOperations._resolutionStack.FindIndex(item => item.Id == frame.Id);
        if (frame.WindowContext is not { Window: SkillProgramTriggerWindow.TurnEnding, Facts: { } facts } context || frame.TriggerId is null || frame.ActivationId != frame.TriggerId || frame.InstructionIndex != 1 || frame.SelectedCardIds.Count != 0 || frame.SelectedTargetSeats.Count != 0 || context.OwnerSeat != frame.OwnerSeat || index < 1 || _resolutionStackOperations._resolutionStack[index - 1] is not TurnEndingBoundaryFrame parent || parent.Id != context.ParentFrameId || parent.OwnerSeat != _coreActualTurnProgressCurrentSeatTurnNumberAccess._currentSeat || parent.TurnNumber != _coreActualTurnProgressCurrentSeatTurnNumberAccess._turnNumber || context.SourceSeat != parent.OwnerSeat || context.TargetSeat != parent.OwnerSeat || parent.ItemIndex < 0 || parent.ItemIndex >= parent.Items.Count || parent.Items[parent.ItemIndex] is not { Kind: TurnEndingBoundaryItemKind.Program, Candidate: { } candidate } || !CoreGameEngineDamageTargetMountObserverRuntime.MountObserverCandidateMatches(frame, candidate) || context.OccurrenceIndex != candidate.OccurrenceIndex || _contentRegistryOperations._contentRegistry.GetSkill(frame.SkillId).Program is not { } program || program.GameplayHash != frame.GameplayHash)
            throw new InvalidOperationException("Current-turn hand exchange lost its exact TurnEnding parent, candidate, instruction or source.");
        var trigger = _coreProgramLifecycleOperations.GetProgramTrigger(frame);
        CurrentTurnHandExchangeContract.ValidateTrigger(frame.SkillId, trigger.Effects, trigger.Window, trigger.Subject, trigger.TurnOwnerScope, trigger.Optional, trigger.Condition);
        if (trigger.Effects is not [{ Op: SkillProgramEffectOp.OfferCurrentTurnHandExchange }] || (trigger.TurnOwnerScope == SkillProgramTurnOwnerScope.Own) != (parent.OwnerSeat == frame.OwnerSeat) || facts != (parent.Items[parent.ItemIndex].Facts ?? parent.Facts) || !trigger.Condition.Evaluate(facts, frame.SkillId, frame.SkillInstanceId) || _coreAlternatingBenefitsOperations.CompleteProgramEventHistory().OfType<ProgramBindingStartedEvent>().Count(fact => fact.FrameId == frame.Id && fact.SkillId == frame.SkillId && fact.BindingId == frame.TriggerId && fact.SkillInstanceId == frame.SkillInstanceId && fact.OwnerSeat == frame.OwnerSeat && fact.Window == context.Window) != 1)
            throw new InvalidOperationException("Current-turn hand exchange lost its frozen low-hand eligibility or original binding.");
        return parent;
    }

    internal SkillProgramStepOutcome BeginCurrentTurnHandExchange(ProgramSkillFrame supplied)
    {
        var frame = _coreProgramLifecycleOperations.GetActiveProgramFrame(supplied.Id);
        var parent = RequireCurrentTurnHandExchangeParent(frame);
        if (frame.CurrentTurnHandExchange is not null || frame.PendingMovementContinuation is not null || !_coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat].IsAlive || !_coreMatchParticipantsPlayersAccess._players[parent.OwnerSeat].IsAlive || !_coreProgramLifecycleOperations.CanInvokeProgramSkill(frame) || _coreMatchOutcomeStatusWinnerAccess._winner != Winner.None)
            throw new InvalidOperationException("Current-turn hand exchange cannot offer twice or replace its living original skill instance.");
        var receipt = new ProgramCurrentTurnHandExchangeReceipt(1, CurrentTurnHandExchangeSource(frame), frame.GameplayHash, parent.Id, parent.TurnNumber, parent.OwnerSeat, CurrentTurnHandExchangeStage.Offered);
        _coreRuntimeOperations.ReplaceRuntimeTop(frame = frame with { CurrentTurnHandExchange = receipt });
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new CurrentTurnHandExchangeOfferedEvent(frame.Id, receipt.Source, receipt.GameplayHash, receipt.ParentFrameId, receipt.ActualTurnNumber, receipt.ParticipantSeat));
        PublishCurrentTurnHandExchangeChoice(frame);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    internal Card[] CurrentTurnHandExchangeReturnCards(ProgramSkillFrame frame) => _corePhysicalOwnedCardQueriesOperations.GetHand(_coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat]).Concat(_corePhysicalOwnedCardQueriesOperations.GetEquipment2(frame.OwnerSeat)).Where(card => !(card.IsGeneralWeapon && _cardZonesOperations._cardZones.GetLocation(card.Id).Zone == CardZoneKind.Equipment) && !_coreForeignEquipmentDiscardPoliciesOperations.IsForeignEquipmentDiscardPrevented(frame.OwnerSeat, card, _cardZonesOperations._cardZones.GetLocation(card.Id), OwnedCardMoveIntent.Transfer)).OrderBy(card => card.Id).ToArray();
    private bool MayDeclineHandReturn(ProgramSkillFrame frame) =>
        _coreProgramLifecycleOperations.GetProgramTrigger(frame).Effects.Single().AllowDeclineBeforeFirst;

    internal IReadOnlyList<PromptChoice> CurrentTurnHandExchangeChoices(ProgramSkillFrame frame)
    {
        var receipt = frame.CurrentTurnHandExchange ?? throw new InvalidOperationException("The exchange choice lost its owning receipt.");
        var choices = new List<PromptChoice>();
        void Add(string option, string description, IReadOnlyList<int> cards)
        {
            choices.Add(new(new($"current-turn-hand-exchange.{(frame.Id)}.{(receipt.Stage)}.{(option)}"), description, Array.AsReadOnly(cards.ToArray()), Array.AsReadOnly(new[] { receipt.ParticipantSeat }), new ReadOnlyDictionary<string, string>(new Dictionary<string, string> { ["program-action"] = "current-turn-hand-exchange", ["frame-id"] = frame.Id.ToString(CultureInfo.InvariantCulture), ["option"] = option })));
        }

        if (receipt.Stage == CurrentTurnHandExchangeStage.Offered)
        {
            Add("accept", receipt.ParticipantSeat == frame.OwnerSeat ? "摸一张牌。" :
                MayDeclineHandReturn(frame) ? "摸一张牌并交出所有手牌，对方可选择是否返还等量的牌。" :
                    "摸一张牌，然后按原赠牌数量交换。", []);
            Add("decline", "不发动。", []);
        }
        else if (receipt.Stage == CurrentTurnHandExchangeStage.SelectingReturn)
        {
            if (receipt.SelectedCardIds.Count == 0 && MayDeclineHandReturn(frame))
                Add("decline-return", "不交回牌。", []);
            foreach (var id in receipt.CandidateCardIds.Where(id => !receipt.SelectedCardIds.Contains(id)))
                Add($"card:{(id)}", $"交回【{(_coreAdvancedLifecycleOperations.GetAdvancedCard(id).DisplayName)}】（{(receipt.SelectedCardIds.Count + 1)}/{(receipt.RequiredReturnCount)}）", [id]);
        }
        else
            throw new InvalidOperationException("A movement child cannot expose an exchange choice.");
        return Array.AsReadOnly(choices.ToArray());
    }

    internal void PublishCurrentTurnHandExchangeChoice(ProgramSkillFrame frame)
    {
        var receipt = frame.CurrentTurnHandExchange!;
        var chooser = receipt.Stage == CurrentTurnHandExchangeStage.Offered ? receipt.ParticipantSeat : frame.OwnerSeat;
        var choices = CurrentTurnHandExchangeChoices(frame);
        if (choices.Count == 0)
            throw new InvalidOperationException("An unfinished exchange must publish a payable exact choice.");
        var skill = _contentRegistryOperations._contentRegistry.GetSkill(frame.SkillId);
        var remaining = receipt.RequiredReturnCount - receipt.SelectedCardIds.Count;
        var prompt = receipt.Stage switch
        {
            CurrentTurnHandExchangeStage.Offered when receipt.ParticipantSeat == frame.OwnerSeat => "是否摸一张牌？",
            CurrentTurnHandExchangeStage.Offered when MayDeclineHandReturn(frame) =>
                "是否摸一张牌并交出所有手牌？对方可以不返还。",
            CurrentTurnHandExchangeStage.Offered => "是否摸一张牌并交换手牌？",
            _ when receipt.SelectedCardIds.Count == 0 && MayDeclineHandReturn(frame) =>
                $"可交回{remaining}张手牌或装备牌，也可以不交回。选择第一张后须交足。",
            _ => $"还需选择{remaining}张手牌或装备牌交回。"
        };
        _corePendingDecisionPolicyPipelineOperations._pendingDecision = new(DecisionKind.ProgramTrigger, chooser, prompt,
            Array.AsReadOnly(choices.SelectMany(choice => choice.Cards).Distinct().ToArray()), [receipt.ParticipantSeat], frame.OwnerSeat)
        {
            PromptId = _coreNativePromptBoundaryOperations.CreatePromptId(),
            IsPrivate = true,
            TargetSeat = receipt.ParticipantSeat,
            Choices = choices,
            RequiredCardCount = remaining,
            SkillPrompt = new(frame.SkillId, skill.Name, skill.Name, skill.Description)
        };
        _coreMatchOutcomeStatusWinnerAccess._status = _coreMatchParticipantsPlayersAccess._players[chooser].IsHuman ? EngineStatus.AwaitingHumanResponse : EngineStatus.Running;
    }

    internal void ResolveCurrentTurnHandExchangeChoice(ProgramSkillFrame frame, PromptChoice supplied)
    {
        if (_resolutionStackOperations._resolutionStack.LastOrDefault()?.Id != frame.Id || frame.CurrentTurnHandExchange is not { } receipt || _corePendingDecisionPolicyPipelineOperations._pendingDecision is not { Kind: DecisionKind.ProgramTrigger } decision || decision.PlayerSeat != (receipt.Stage == CurrentTurnHandExchangeStage.Offered ? receipt.ParticipantSeat : frame.OwnerSeat) || supplied.Parameters.GetValueOrDefault("frame-id") != frame.Id.ToString(CultureInfo.InvariantCulture) || supplied.Parameters.GetValueOrDefault("program-action") != "current-turn-hand-exchange")
            throw new InvalidOperationException("The exchange answer lost its exact actor, prompt, owning frame or stage.");
        var choice = CurrentTurnHandExchangeChoices(frame).SingleOrDefault(item => item.Id == supplied.Id) ?? throw new InvalidOperationException("The exchange answer is not an exact current choice.");
        if (receipt.Stage == CurrentTurnHandExchangeStage.Offered)
        {
            _coreNativePromptBoundaryOperations.ClearPendingDecision();
            if (choice.Parameters["option"] == "decline")
            {
                CompleteCurrentTurnHandExchange(frame, "declined");
                return;
            }

            if (choice.Parameters["option"] != "accept" || _coreMatchOutcomeStatusWinnerAccess._winner != Winner.None || !_coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat].IsAlive || !_coreMatchParticipantsPlayersAccess._players[receipt.ParticipantSeat].IsAlive || !_coreProgramLifecycleOperations.CanInvokeProgramSkill(frame))
                throw new InvalidOperationException("Only the original living participant may accept an unpaid exchange.");
            var before = CurrentTurnHandExchangeSequence;
            receipt = receipt with
            {
                Stage = CurrentTurnHandExchangeStage.DrawChildren,
                DrawBefore = before,
                DrawAfter = before
            };
            _coreRuntimeOperations.ReplaceRuntimeTop(frame = frame with { CurrentTurnHandExchange = receipt, PendingMovementContinuation = new(frame.OwnerSeat, 0, null) });
            var drawn = _corePhysicalDrawFacadesOperations.DrawCards(_coreMatchParticipantsPlayersAccess._players[receipt.ParticipantSeat], 1, true, new(CurrentTurnHandExchangeReason(frame, "draw")));
            var after = CurrentTurnHandExchangeSequence;
            _coreRuntimeOperations.ReplaceRuntimeTop(frame = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id)with { CurrentTurnHandExchange = receipt with { ActualDrawCount = drawn.Count, DrawAfter = after } });
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new CurrentTurnHandExchangeDrawIssuedEvent(frame.Id, receipt.ParticipantSeat, drawn.Count, before, after));
            DrainCurrentTurnHandExchangeMovement(frame.Id);
            return;
        }

        // The rebuilt choices only allow declining before the first selection.
        // The original transfer has already finished and remains settled.
        if (choice.Parameters["option"] == "decline-return")
        {
            _coreNativePromptBoundaryOperations.ClearPendingDecision();
            CompleteCurrentTurnHandExchange(frame, "return-declined");
            return;
        }

        if (receipt.Stage != CurrentTurnHandExchangeStage.SelectingReturn || choice.Cards is not [var selectedId] || receipt.SelectedCardIds.Contains(selectedId) || receipt.SelectedCardIds.Count >= receipt.RequiredReturnCount || !CurrentTurnHandExchangeReturnCards(frame).Any(card => card.Id == selectedId) || _cardZonesOperations._cardZones.GetLocation(selectedId) != receipt.CandidateLocations[receipt.CandidateCardIds.ToList().IndexOf(selectedId)])
            throw new InvalidOperationException("Exchange return requires distinct original private HE candidates up to its frozen payable count.");
        _coreNativePromptBoundaryOperations.ClearPendingDecision();
        receipt = receipt with
        {
            SelectedCardIds = receipt.SelectedCardIds.Append(selectedId).ToArray()
        };
        _coreRuntimeOperations.ReplaceRuntimeTop(frame = frame with { CurrentTurnHandExchange = receipt });
        if (receipt.SelectedCardIds.Count < receipt.RequiredReturnCount)
        {
            PublishCurrentTurnHandExchangeChoice(frame);
            return;
        }

        IssueCurrentTurnHandExchangeReturn(frame);
    }

    internal bool TryDrainCurrentTurnHandExchangeMovement(ProgramSkillFrame frame) => _coreRecoveryReplacementOperations.TryBeginQueuedRecoveryReplacement(frame.Id, PostEventContinuation.AwaitedProgramMovement) || _coreHpChangeProgramsOperations.TryBeginHpChangedProgramWindow(frame.Id, PostEventContinuation.AwaitedProgramMovement) || _coreCharacterStateProgramsOperations.TryBeginCharacterStateProgramWindow(frame.Id, CharacterStateContinuation.Program) || _coreCardMovementProgramsOperations.TryBeginCardsMovedProgramWindow(frame.Id) || _coreSkillOwnershipWindowsOperations.TryBeginAdvancedSkillsChanged(frame.Id);
    internal void DrainCurrentTurnHandExchangeMovement(long frameId)
    {
        var frame = _coreProgramLifecycleOperations.GetActiveProgramFrame(frameId);
        if (!TryDrainCurrentTurnHandExchangeMovement(frame))
            ReturnCurrentTurnHandExchangeMovement(frame);
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, 180)]
    internal bool ReturnCurrentTurnHandExchangeMovement(ProgramSkillFrame frame)
    {
        if (frame.CurrentTurnHandExchange is null)
            return false;
        if (frame.PendingMovementContinuation is not { } pending || !IsCurrentTurnHandExchangeMovement(frame, _corePrivateOfferReturnsOperations.GetPausedPrivateOfferEffect(frame), pending))
            throw new InvalidOperationException("Exchange movement returned to a different instruction or unpaid stage.");
        if (TryDrainCurrentTurnHandExchangeMovement(frame))
            return true;
        _coreRuntimeOperations.ReplaceRuntimeTop(frame with { PendingMovementContinuation = null });
        ResumeCurrentTurnHandExchange(frame.Id);
        return true;
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, 740)]
    internal bool ResumeCurrentTurnHandExchange(long frameId)
    {
        if (_resolutionStackOperations._resolutionStack.LastOrDefault()is not ProgramSkillFrame frame || frame.Id != frameId || frame.CurrentTurnHandExchange is not { } receipt)
            return false;
        if (frame.PendingMovementContinuation is not null)
        {
            DrainCurrentTurnHandExchangeMovement(frameId);
            return true;
        }

        if (receipt.Stage is CurrentTurnHandExchangeStage.Offered or CurrentTurnHandExchangeStage.SelectingReturn)
            return true;
        if (receipt.Stage == CurrentTurnHandExchangeStage.ReturnChildren)
        {
            CompleteCurrentTurnHandExchange(frame, "returned");
            return true;
        }

        if (_coreMatchOutcomeStatusWinnerAccess._winner != Winner.None || !_coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat].IsAlive || !_coreMatchParticipantsPlayersAccess._players[receipt.ParticipantSeat].IsAlive)
        {
            CompleteCurrentTurnHandExchange(frame, "participant-unavailable");
            return true;
        }

        if (receipt.Stage == CurrentTurnHandExchangeStage.DrawChildren)
        {
            if (receipt.ParticipantSeat == frame.OwnerSeat)
            {
                CompleteCurrentTurnHandExchange(frame, "self-draw");
                return true;
            }

            if (!_coreProgramLifecycleOperations.CanInvokeProgramSkill(frame))
            {
                CompleteCurrentTurnHandExchange(frame, "source-unavailable-before-gift");
                return true;
            }

            var cards = _corePhysicalOwnedCardQueriesOperations.GetHand(_coreMatchParticipantsPlayersAccess._players[receipt.ParticipantSeat]).Select(card => card.Id).ToArray();
            var before = CurrentTurnHandExchangeSequence;
            receipt = receipt with
            {
                Stage = CurrentTurnHandExchangeStage.GiftChildren,
                GivenCardIds = cards,
                GiftBefore = before,
                GiftAfter = before
            };
            _coreRuntimeOperations.ReplaceRuntimeTop(frame = frame with { CurrentTurnHandExchange = receipt, PendingMovementContinuation = new(frame.OwnerSeat, 0, null) });
            void Commit(HappyWeiYanGainRequestSettlement? settlement)
            {
                var after = ExchangeTransferEnd(settlement, before);
                var delivered = ExchangeCardsDelivered(settlement, frame.OwnerSeat);
                _coreRuntimeOperations.ReplaceRuntimeTop(_coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id) with
                {
                    CurrentTurnHandExchange = receipt with { GiftSettlement = settlement, GiftAfter = after, FrozenGivenCount = delivered }
                });
                _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(
                    new CurrentTurnHandExchangeGiftIssuedEvent(frame.Id, receipt.ParticipantSeat, frame.OwnerSeat, delivered, before, after));
            }

            if (cards.Length == 0)
                Commit(null);
            else
                _coreHappyWeiYanGainDestinationsOperations.MoveNativeGivenCards(frame.Id, receipt.ParticipantSeat, frame.OwnerSeat,
                    cards, new(CurrentTurnHandExchangeReason(frame, "gift")), Commit);
            DrainCurrentTurnHandExchangeMovement(frame.Id);
            return true;
        }

        var candidates = CurrentTurnHandExchangeReturnCards(frame);
        if (candidates.Length < receipt.FrozenGivenCount && MayDeclineHandReturn(frame))
        {
            CompleteCurrentTurnHandExchange(frame, "return-unavailable");
            return true;
        }
        var required = Math.Min(receipt.FrozenGivenCount, candidates.Length);
        receipt = receipt with
        {
            Stage = CurrentTurnHandExchangeStage.SelectingReturn,
            RequiredReturnCount = required,
            CandidateCardIds = candidates.Select(card => card.Id).ToArray(),
            CandidateLocations = candidates.Select(card => _cardZonesOperations._cardZones.GetLocation(card.Id)).ToArray()
        };
        _coreRuntimeOperations.ReplaceRuntimeTop(frame = frame with { CurrentTurnHandExchange = receipt });
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new CurrentTurnHandExchangeReturnStartedEvent(frame.Id, receipt.FrozenGivenCount, candidates.Length, required));
        if (required == 0)
            IssueCurrentTurnHandExchangeReturn(frame);
        else
            PublishCurrentTurnHandExchangeChoice(frame);
        return true;
    }

    internal void IssueCurrentTurnHandExchangeReturn(ProgramSkillFrame frame)
    {
        var receipt = frame.CurrentTurnHandExchange!;
        if (receipt.Stage != CurrentTurnHandExchangeStage.SelectingReturn || receipt.SelectedCardIds.Count != receipt.RequiredReturnCount || receipt.SelectedCardIds.Any(id => !CurrentTurnHandExchangeReturnCards(frame).Any(card => card.Id == id)))
            throw new InvalidOperationException("Exchange return cannot pay a smaller unissued count or replace its chosen entities.");
        var before = CurrentTurnHandExchangeSequence;
        receipt = receipt with
        {
            Stage = CurrentTurnHandExchangeStage.ReturnChildren,
            ReturnBefore = before,
            ReturnAfter = before
        };
        _coreRuntimeOperations.ReplaceRuntimeTop(frame = frame with { CurrentTurnHandExchange = receipt, PendingMovementContinuation = new(frame.OwnerSeat, 0, null) });
        void Commit(HappyWeiYanGainRequestSettlement? settlement)
        {
            var after = ExchangeTransferEnd(settlement, before);
            _coreRuntimeOperations.ReplaceRuntimeTop(_coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id) with
            {
                CurrentTurnHandExchange = receipt with { ReturnSettlement = settlement, ReturnAfter = after }
            });
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new CurrentTurnHandExchangeReturnIssuedEvent(
                frame.Id, frame.OwnerSeat, receipt.ParticipantSeat, receipt.FrozenGivenCount,
                ExchangeCardsDelivered(settlement, receipt.ParticipantSeat), before, after));
        }

        if (receipt.RequiredReturnCount == 0)
            Commit(null);
        else
            _coreHappyWeiYanGainDestinationsOperations.MoveNativeGivenCards(frame.Id, frame.OwnerSeat, receipt.ParticipantSeat,
                receipt.SelectedCardIds, new(CurrentTurnHandExchangeReason(frame, "return")), Commit);
        DrainCurrentTurnHandExchangeMovement(frame.Id);
    }

    internal void CompleteCurrentTurnHandExchange(ProgramSkillFrame frame, string outcome)
    {
        if (frame.PendingMovementContinuation is not null)
            throw new InvalidOperationException("Exchange cannot finish before its native movement children return.");
        var receipt = frame.CurrentTurnHandExchange!;
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new CurrentTurnHandExchangeResolvedEvent(
            frame.Id, outcome, receipt.FrozenGivenCount, ExchangeCardsDelivered(receipt.ReturnSettlement, receipt.ParticipantSeat)));
        _coreRuntimeOperations.ReplaceRuntimeTop(frame = frame with { CurrentTurnHandExchange = null });
        _coreSkillProgramsOperations.FinishProgramSkill(frame, true);
    }

    [ProgramAiChoice(SkillProgramEffectOp.OfferCurrentTurnHandExchange)]
    internal PromptChoice SelectAiCurrentTurnHandExchange(PendingDecision decision, ProgramSkillFrame frame)
    {
        var receipt = frame.CurrentTurnHandExchange!;
        var actor = decision.PlayerSeat;
        bool Favors(int other) => _brains._aiBrains[actor].ScoreProgramTarget(_views.Value.ProjectPlayerView(actor, false),
            other, new(0, 0, 0, 1, 0, 0, true, false)) > 0;
        if (receipt.Stage == CurrentTurnHandExchangeStage.Offered)
        {
            var decline = actor != frame.OwnerSeat && MayDeclineHandReturn(frame) && !Favors(frame.OwnerSeat);
            return decision.Choices.Single(choice => choice.Parameters.GetValueOrDefault("option") == (decline ? "decline" : "accept"));
        }
        if (decision.Choices.SingleOrDefault(choice => choice.Parameters.GetValueOrDefault("option") == "decline-return")
                is { } skip && !Favors(receipt.ParticipantSeat))
            return skip;
        // These are the chooser's own published entities; no foreign hidden hand is used for scoring.
        return decision.Choices.Where(choice => choice.Cards.Count == 1)
            .OrderBy(choice => _coreAdvancedLifecycleOperations.GetAdvancedCard(choice.Cards[0]).Kind == CardKind.Peach ? 1 : 0)
            .ThenBy(choice => choice.Cards[0]).First();
    }

    internal bool IsCurrentTurnHandExchangeMovement(ProgramSkillFrame frame, SkillProgramEffect? effect, ProgramMovementContinuation pending) => effect?.Op == SkillProgramEffectOp.OfferCurrentTurnHandExchange && frame.CurrentTurnHandExchange?.Stage is CurrentTurnHandExchangeStage.DrawChildren or CurrentTurnHandExchangeStage.GiftChildren or CurrentTurnHandExchangeStage.ReturnChildren && pending.SubjectSeat == frame.OwnerSeat && pending.BeforeCount == 0 && pending.CoverageResultBind is null && ValidCurrentTurnHandExchangeReceipt(frame);

    private static int ExchangeCardsDelivered(HappyWeiYanGainRequestSettlement? settlement, int recipient) =>
        settlement?.Movements.Count(move => move.To == CardLocation.Hand(recipient)) ?? 0;

    private static int ExchangeTransferEnd(HappyWeiYanGainRequestSettlement? settlement, int before) =>
        settlement is { Movements.Count: > 0 } ? settlement.Movements.Max(move => move.Sequence) : before;

    private static bool MatchesExchangeTransfer(ProgramSkillFrame frame, HappyWeiYanGainRequestSettlement? settlement,
        IReadOnlyList<int> intended, int before, int after, string part, Func<int, CardLocation> source)
    {
        if (intended.Count == 0)
            return settlement is null && before == after;
        if (settlement is null || settlement.ProducerFrameId != frame.Id ||
            settlement.Reason.Value != CurrentTurnHandExchangeReason(frame, part) ||
            settlement.SequenceBefore != before || ExchangeTransferEnd(settlement, before) != after ||
            (settlement.Movements.Count == 0 ? settlement.MovementBatchId is not null : settlement.MovementBatchId is not > 0))
            return false;

        return settlement.Movements.Select(move => move.CardId)
            .Concat(settlement.RetainedGains.Select(gain => gain.Plan.CardId)).Order().SequenceEqual(intended.Order()) &&
            settlement.Movements.All(move => move.BatchId == settlement.MovementBatchId &&
                move.Reason == settlement.Reason && move.From == source(move.CardId) && move.Sequence > before) &&
            settlement.RetainedGains.All(gain => gain.ProducerFrameId == frame.Id && gain.Plan.From == source(gain.Plan.CardId));
    }

    internal bool ValidCurrentTurnHandExchangeReceipt(ProgramSkillFrame frame)
    {
        if (frame.CurrentTurnHandExchange is not { } receipt)
            return true;
        var parent = RequireCurrentTurnHandExchangeParent(frame);
        if (receipt.InstructionIndex != frame.InstructionIndex || receipt.Source != CurrentTurnHandExchangeSource(frame) || receipt.GameplayHash != frame.GameplayHash || receipt.ParentFrameId != parent.Id || receipt.ActualTurnNumber != parent.TurnNumber || receipt.ParticipantSeat != parent.OwnerSeat || !Enum.IsDefined(receipt.Stage) || receipt.ActualDrawCount is < 0 or > 1 || receipt.DrawBefore < 0 || receipt.DrawAfter < receipt.DrawBefore || receipt.DrawAfter > CurrentTurnHandExchangeSequence || receipt.FrozenGivenCount != ExchangeCardsDelivered(receipt.GiftSettlement, frame.OwnerSeat) || receipt.GivenCardIds.Distinct().Count() != receipt.GivenCardIds.Count || receipt.CandidateCardIds.Count != receipt.CandidateLocations.Count || receipt.CandidateCardIds.Distinct().Count() != receipt.CandidateCardIds.Count || receipt.CandidateLocations.Any(location => location.OwnerSeat != frame.OwnerSeat || location.Zone is not (CardZoneKind.Hand or CardZoneKind.Equipment)) || receipt.SelectedCardIds.Distinct().Count() != receipt.SelectedCardIds.Count || receipt.SelectedCardIds.Any(id => !receipt.CandidateCardIds.Contains(id)) || receipt.RequiredReturnCount < 0 || receipt.RequiredReturnCount > receipt.FrozenGivenCount || receipt.RequiredReturnCount > receipt.CandidateCardIds.Count || receipt.SelectedCardIds.Count > receipt.RequiredReturnCount)
            return false;
        var history = _coreAlternatingBenefitsOperations.CompleteProgramEventHistory().ToArray();
        if (history.OfType<CurrentTurnHandExchangeOfferedEvent>().Where(fact => fact.FrameId == frame.Id).ToArray()is not [var offered] || offered != new CurrentTurnHandExchangeOfferedEvent(frame.Id, receipt.Source, receipt.GameplayHash, parent.Id, parent.TurnNumber, parent.OwnerSeat) || history.OfType<CurrentTurnHandExchangeResolvedEvent>().Any(fact => fact.FrameId == frame.Id))
            return false;
        bool Invoice(int before, int after, string part, int count, Func<CardMovementRecord, bool> matches) => before >= 0 && after >= before && after <= CurrentTurnHandExchangeSequence && _coreCardMovementJournalCardMovementsMovementSequenceAccess._cardMovements.Count(movement => movement.Sequence > before && movement.Sequence <= after && movement.Reason.Value == CurrentTurnHandExchangeReason(frame, part)) == count && _coreCardMovementJournalCardMovementsMovementSequenceAccess._cardMovements.Where(movement => movement.Sequence > before && movement.Sequence <= after && movement.Reason.Value == CurrentTurnHandExchangeReason(frame, part)).All(matches) && (count > 0 || before == after);
        var draws = history.OfType<CurrentTurnHandExchangeDrawIssuedEvent>().Where(fact => fact.FrameId == frame.Id).ToArray();
        var gifts = history.OfType<CurrentTurnHandExchangeGiftIssuedEvent>().Where(fact => fact.FrameId == frame.Id).ToArray();
        var starts = history.OfType<CurrentTurnHandExchangeReturnStartedEvent>().Where(fact => fact.FrameId == frame.Id).ToArray();
        var returns = history.OfType<CurrentTurnHandExchangeReturnIssuedEvent>().Where(fact => fact.FrameId == frame.Id).ToArray();
        if (receipt.Stage == CurrentTurnHandExchangeStage.Offered)
            return draws.Length == 0 && gifts.Length == 0 && starts.Length == 0 && returns.Length == 0 && receipt.GivenCardIds.Count == 0 && receipt.CandidateCardIds.Count == 0 && receipt.SelectedCardIds.Count == 0 && frame.PendingMovementContinuation is null;
        if (draws is not [var draw] || draw != new CurrentTurnHandExchangeDrawIssuedEvent(frame.Id, receipt.ParticipantSeat, receipt.ActualDrawCount, receipt.DrawBefore, receipt.DrawAfter) || !Invoice(receipt.DrawBefore, receipt.DrawAfter, "draw", receipt.ActualDrawCount, movement => movement.From == CardLocation.DrawPile && movement.To == CardLocation.Hand(receipt.ParticipantSeat)))
            return false;
        if (receipt.Stage == CurrentTurnHandExchangeStage.DrawChildren)
            return gifts.Length == 0 && starts.Length == 0 && returns.Length == 0 && receipt.FrozenGivenCount == 0 && receipt.CandidateCardIds.Count == 0;
        if (receipt.ParticipantSeat == frame.OwnerSeat || receipt.GiftBefore < receipt.DrawAfter ||
            !MatchesExchangeTransfer(frame, receipt.GiftSettlement, receipt.GivenCardIds, receipt.GiftBefore, receipt.GiftAfter,
                "gift", _ => CardLocation.Hand(receipt.ParticipantSeat)))
            return false;
        if (receipt.Stage == CurrentTurnHandExchangeStage.GiftChildren)
            return receipt.ReturnSettlement is null && starts.Length == 0 && returns.Length == 0 &&
                receipt.RequiredReturnCount == 0 && receipt.CandidateCardIds.Count == 0;
        if (starts is not [var start] || start != new CurrentTurnHandExchangeReturnStartedEvent(frame.Id, receipt.FrozenGivenCount, receipt.CandidateCardIds.Count, receipt.RequiredReturnCount) || receipt.RequiredReturnCount != Math.Min(receipt.FrozenGivenCount, receipt.CandidateCardIds.Count))
            return false;
        if (receipt.Stage == CurrentTurnHandExchangeStage.SelectingReturn)
            return returns.Length == 0 && frame.PendingMovementContinuation is null && receipt.CandidateCardIds.Select((id, index) => (id, index)).All(item => _cardZonesOperations._cardZones.GetLocation(item.id) == receipt.CandidateLocations[item.index] && CurrentTurnHandExchangeReturnCards(frame).Any(card => card.Id == item.id));
        return receipt.SelectedCardIds.Count == receipt.RequiredReturnCount && receipt.ReturnBefore >= receipt.GiftAfter &&
            MatchesExchangeTransfer(frame, receipt.ReturnSettlement, receipt.SelectedCardIds, receipt.ReturnBefore, receipt.ReturnAfter,
                "return", id => receipt.CandidateLocations[receipt.CandidateCardIds.ToList().IndexOf(id)]);
    }

    SkillProgramStepOutcome ICurrentTurnHandExchangeHost.OfferCurrentTurnHandExchange(ProgramSkillFrame frame) => BeginCurrentTurnHandExchange(frame);
}
