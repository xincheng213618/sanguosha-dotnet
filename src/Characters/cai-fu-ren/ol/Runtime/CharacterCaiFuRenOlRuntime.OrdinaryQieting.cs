#nullable enable

using System.Globalization;

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterCaiFuRenOlRuntime
{
    internal const string OrdinaryQietingMoveReason = "skill-program.cai-fu-ren.qieting.move";
    internal const string OrdinaryQietingDrawReason = "skill-program.cai-fu-ren.qieting.draw";
    private bool CanMoveOrdinaryQietingEquipment(ProgramSkillFrame f, Card card)
    {
        var peer = f.OrdinaryQieting!.Qualification.TurnOwnerSeat;
        if (!_coreEquipmentPlacementAndHpPairOperations.CanTransferFieldCardToEquipmentSlot(
            card, CardLocation.Equipment(peer), f.OwnerSeat, new(OrdinaryQietingMoveReason)))
            return false;
        if (CharacterCaiFuRenBoundaryMobileRuntime.IsBoundaryMobileQieting(f))
            return true;
        var slot = _coreFieldEquipmentOperations.FieldEquipmentSlot(card);
        return _corePhysicalOwnedCardQueriesOperations.GetEquipment(_coreMatchParticipantsPlayersAccess._players[f.OwnerSeat])
            .All(equipped => _coreFieldEquipmentOperations.FieldEquipmentSlot(equipped) != slot);
    }

    internal SkillProgramStepOutcome BeginOrdinaryQieting(ProgramSkillFrame supplied)
    {
        var f = _coreProgramLifecycleOperations.GetActiveProgramFrame(supplied.Id);
        if (f.OrdinaryQieting is not null || f.InstructionIndex != 1 || f.SelectedCardIds.Count != 0 || f.SelectedTargetSeats.Count != 0 || !CharacterCaiFuRenBoundaryMobileRuntime.IsKnownCaiFuRenQietingBinding(f.SkillId, f.TriggerId) || f.WindowContext is not { HistoryPoint: { } q } c || _resolutionStackOperations._resolutionStack.OfType<DeferredTurnEndFrame>().SingleOrDefault(p => p.Id == c.ParentFrameId)is not { } parent || !IsEligibleOrdinaryCaiFuRenQietingCandidate(parent, new(f.OwnerSeat, f.SkillId, f.TriggerId!, f.SkillInstanceId, f.GameplayHash, _coreProgramLifecycleOperations.GetProgramTrigger(f).Priority, c.OccurrenceIndex), c))
            throw new InvalidOperationException("Ordinary Qieting requires its exact unused-on-others actual turn and original binding.");
        var r = new OrdinaryQietingReceipt(OrdinaryCaiFuRenSource(f), f.GameplayHash, q, parent.Id, c.OccurrenceIndex, OrdinaryQietingStage.Choice);
        _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { OrdinaryQieting = r });
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new OrdinaryQietingStartedEvent(f.Id, r.Source, r.GameplayHash, q, parent.Id, c.OccurrenceIndex));
        PublishOrdinaryQieting(f);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    internal IReadOnlyList<PromptChoice> OrdinaryQietingChoices(ProgramSkillFrame f)
    {
        if (CharacterCaiFuRenBoundaryMobileRuntime.IsBoundaryMobileQieting(f) && f.OrdinaryQieting?.Stage == OrdinaryQietingStage.Viewing)
            return _characterCaiFuRenBoundaryMobileOperations.BoundaryMobileQietingHandChoices(f);
        if (f.OrdinaryQieting is not { Stage: OrdinaryQietingStage.Choice, Paid: false } r || !_coreMatchParticipantsPlayersAccess._players[f.OwnerSeat].IsAlive || _coreMatchOutcomeStatusWinnerAccess._winner != Winner.None)
            return[];
        PromptChoice Choice(string option, string label, IReadOnlyList<int> cards) => new(new($"ordinary-qieting.{(f.Id)}.{(option)}"), label, cards, [f.OwnerSeat], new Dictionary<string, string> { ["program-action"] = "ordinary-qieting", ["frame-id"] = f.Id.ToString(CultureInfo.InvariantCulture), ["option"] = option });
        var mobile = CharacterCaiFuRenBoundaryMobileRuntime.IsBoundaryMobileQieting(f);
        var peer = _coreMatchParticipantsPlayersAccess._players[r.Qualification.TurnOwnerSeat];
        var destination = mobile ? "装备区" : "空装备栏";
        var choices = _corePhysicalOwnedCardQueriesOperations.GetEquipment(peer)
            .Where(card => CanMoveOrdinaryQietingEquipment(f, card))
            .OrderBy(card => card.Id)
            .Select(card => Choice($"equipment:{card.Id}",
                $"将【{_snapshots.Snapshot(card).DisplayName}】置入你的{destination}", [card.Id]))
            .ToList();
        if (mobile && _corePhysicalOwnedCardQueriesOperations.GetHand(peer).Count > 0)
            choices.Add(Choice("hand", "观看其两张手牌，获得其中一张", []));
        choices.Add(Choice("draw", "摸一张牌", []));
        return Array.AsReadOnly(choices.ToArray());
    }

    internal void PublishOrdinaryQieting(ProgramSkillFrame f)
    {
        var choices = OrdinaryQietingChoices(f);
        if (choices.Count == 0)
        {
            FinishOrdinaryQieting(f);
            return;
        }

        var skill = _contentRegistryOperations._contentRegistry.GetSkill(f.SkillId);
        _coreRuntimeOperations.ReplaceRuntimeTop(f with { Step = ResolutionFrameStep.AwaitingResponse });
        _corePendingDecisionPolicyPipelineOperations._pendingDecision = new(DecisionKind.ProgramTrigger, f.OwnerSeat, CharacterCaiFuRenBoundaryMobileRuntime.IsBoundaryMobileQieting(f) ? "窃听：观看两张手牌取一、置入装备，或摸一张牌。" : "窃听：置入其一张空槽装备，或摸一张牌。", choices.SelectMany(c => c.Cards).Distinct().ToArray(), [f.OwnerSeat], SourceSeat: f.OrdinaryQieting!.Qualification.TurnOwnerSeat)
        {
            PromptId = _coreNativePromptBoundaryOperations.CreatePromptId(),
            IsPrivate = true,
            TargetSeat = f.OwnerSeat,
            Choices = choices,
            SkillPrompt = new(f.SkillId, skill.Name, skill.Name, skill.Description)
        };
        _coreMatchOutcomeStatusWinnerAccess._status = _coreMatchParticipantsPlayersAccess._players[f.OwnerSeat].IsHuman ? EngineStatus.AwaitingHumanResponse : EngineStatus.Running;
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceRulesAndPublishState();
    }

    [ProgramAnswer("ordinary-qieting")]
    internal void AnswerOrdinaryQieting(PromptChoice selected)
    {
        if (_resolutionStackOperations._resolutionStack.LastOrDefault()is ProgramSkillFrame mobile && CharacterCaiFuRenBoundaryMobileRuntime.IsBoundaryMobileQieting(mobile))
        {
            _characterCaiFuRenBoundaryMobileOperations.AnswerBoundaryMobileQieting(mobile, selected);
            return;
        }

        if (_resolutionStackOperations._resolutionStack.LastOrDefault()is not ProgramSkillFrame { OrdinaryQieting: { Stage: OrdinaryQietingStage.Choice, Paid: false } r } f || _corePendingDecisionPolicyPipelineOperations._pendingDecision?.PlayerSeat != f.OwnerSeat || !OrdinaryQietingChoices(f).Any(c => CoreGameEngineAssistedPhysicalCardsRuntime.AssistedChoicesEqual([c], [selected])))
            throw new InvalidOperationException("Ordinary Qieting requires its current original single option.");
        _coreNativePromptBoundaryOperations.ClearPendingDecision();
        if (selected.Parameters["option"] != "draw")
        {
            CommitOrdinaryQietingEquipment(f, _coreAdvancedLifecycleOperations.GetAdvancedCard(selected.Cards.Single()));
            return;
        }

        var before = _coreCardMovementJournalCardMovementsMovementSequenceAccess._movementSequence;
        _coreRuntimeOperations.ReplaceRuntimeTop(f with
        {
            Step = ResolutionFrameStep.ResolvingEffect,
            OrdinaryQieting = r with { Paid = true, Option = "draw", Stage = OrdinaryQietingStage.Draw, Before = before, After = before }
        });
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new OrdinaryQietingOptionIssuedEvent(f.Id, "draw", null, null, before));
        ContinueOrdinaryQieting(f.Id);
    }

    internal void CommitOrdinaryQietingEquipment(ProgramSkillFrame f, Card card)
    {
        if (f.OrdinaryQieting is not { Stage: OrdinaryQietingStage.Choice, Paid: false } receipt ||
            !CanMoveOrdinaryQietingEquipment(f, card))
            throw new InvalidOperationException("Qieting requires its original eligible field card and destination.");

        var target = _coreMatchParticipantsPlayersAccess._players[f.OwnerSeat];
        var source = _coreMatchParticipantsPlayersAccess._players[receipt.Qualification.TurnOwnerSeat];
        var slot = _coreFieldEquipmentOperations.FieldEquipmentSlot(card);
        var mobile = CharacterCaiFuRenBoundaryMobileRuntime.IsBoundaryMobileQieting(f);
        Card? replaced = null;
        if (mobile)
        {
            var occupants = _corePhysicalOwnedCardQueriesOperations.GetEquipment(target)
                .Where(item => _coreFieldEquipmentOperations.FieldEquipmentSlot(item) == slot).ToArray();
            if (occupants.Length >= target.EquipmentSlotCapacity(slot))
                replaced = occupants[0];
        }

        var concealed = _coreEquipmentPlacementAndHpPairOperations.FieldEquipmentTransferDisclosure(card) == CardMovementDisclosure.FaceDown;
        var from = CardLocation.Equipment(source.Seat);
        var destination = CardLocation.Equipment(target.Seat);
        var grainIds = _corePhysicalMovementFacadesOperations.PlanWoodenOxGrainMove(card, from, destination) is not null
            ? _corePhysicalOwnedCardQueriesOperations.GetWoodenOxGrain(source).Select(item => item.Id).ToArray() : [];
        var before = _coreCardMovementJournalCardMovementsMovementSequenceAccess._movementSequence;
        _coreRuntimeOperations.ReplaceRuntimeTop(f with
        {
            Step = ResolutionFrameStep.ResolvingEffect,
            OrdinaryQieting = receipt with
            {
                Paid = true,
                Option = "equipment",
                Stage = OrdinaryQietingStage.MovementChildren,
                CardId = card.Id,
                PrintedKind = card.Kind,
                Before = before,
                After = before,
                MobileSelection = mobile ? new(0, 0) { ReplacedCardId = replaced?.Id, ReplacedKind = replaced?.Kind } : null,
                GrainIds = grainIds
            },
            PendingMovementContinuation = new(f.OwnerSeat, 0, null)
        });
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new OrdinaryQietingOptionIssuedEvent(f.Id, "equipment", card.Id, card.Kind, before));
        CardMovementRecord? replacement = null;
        if (replaced is not null)
        {
            _coreAdvancedWeaponsOperations.CopyFirstReplacedWeapon(card, replaced);
            _corePhysicalMovementFacadesOperations.MoveCard(replaced, destination, CardLocation.DiscardPile,
                CardMoveReasons.EquipmentReplace, beforeFact: move => replacement = move);
        }

        _corePhysicalMovementFacadesOperations.MoveCard(card, from, destination,
            new(OrdinaryQietingMoveReason), movement => RecordOrdinaryQietingEquipmentEntry(f.Id, movement, replacement),
            disclosure: concealed ? CardMovementDisclosure.FaceDown : CardMovementDisclosure.Unspecified);
        var current = _coreProgramLifecycleOperations.GetActiveProgramFrame(f.Id);
        if (current.OrdinaryQieting?.EquipmentMovements is null)
            throw new InvalidOperationException("Qieting lost the selected equipment entry.");
        _coreRuntimeOperations.ReplaceRuntimeTop(current with
        {
            OrdinaryQieting = current.OrdinaryQieting with { After = _coreCardMovementJournalCardMovementsMovementSequenceAccess._movementSequence }
        });
        if (!concealed)
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new EquipmentChangedEvent(f.Id, target.Seat, slot, card.Id, card.Kind, replaced?.Id));
        if (!mobile)
            _coreMatchLogOperations.AddLog("EquipmentChanged", $"{target.Name} 发动窃听，将【{_snapshots.Snapshot(card).DisplayName}】置入自己的装备区。", target.Seat);
        ContinueOrdinaryQieting(f.Id);
    }

    private void RecordOrdinaryQietingEquipmentEntry(long frameId, CardMovementRecord entry, CardMovementRecord? replacement)
    {
        var frame = _coreProgramLifecycleOperations.GetActiveProgramFrame(frameId);
        var receipt = frame.OrdinaryQieting! with { After = entry.Sequence, EquipmentMovements = new(entry, replacement) };
        if (!ValidOrdinaryQietingEquipment(frame, receipt))
            throw new InvalidOperationException("Qieting equipment must settle the original entry and replacement.");
        _coreRuntimeOperations.ReplaceRuntimeTop(frame with { OrdinaryQieting = receipt });
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new OrdinaryQietingEquipmentMovedEvent(
            frameId, entry.CardId, entry.CardKind, entry.From, entry.To, entry.Sequence));
    }

    [ProgramNativeDrawReturn(SkillProgramEffectOp.ResolveOrdinaryCaiFuRenQieting, SkillProgramEffectOp.ResolveBoundaryMobileQieting)]
    internal void ReturnOrdinaryQietingDraw(ProgramSkillFrame f, NativeDrawOutcome outcome)
    {
        if (f.OrdinaryQieting is not { Paid: true, Stage: OrdinaryQietingStage.Draw, Option: "draw" } r || outcome.RecipientSeat != f.OwnerSeat || outcome.RequestedCount != 1 || _coreProgramEventHistoryOperations.Value.ProgramEventHistory<OrdinaryQietingDrawReturnedEvent>().Any(e => e.FrameId == f.Id))
            throw new InvalidOperationException("Ordinary Qieting lost its one native draw and typed return.");
        _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { OrdinaryQieting = r with { Stage = OrdinaryQietingStage.DrawChildren, DrawOutcome = outcome, Before = outcome.SequenceBefore, After = outcome.SequenceAfter }, PendingMovementContinuation = new(f.OwnerSeat, 0, null) });
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new OrdinaryQietingDrawReturnedEvent(f.Id, outcome.ActualDrawIds.Count, outcome.ReplacementGainedIds.Count, outcome.SequenceBefore, outcome.SequenceAfter, outcome.AttemptFrameId));
        ContinueOrdinaryQieting(f.Id);
    }

    internal bool DrainOrdinaryQieting(ProgramSkillFrame f) => _coreProgramContinuationsOperations.TryBeginProgramChildWindows(f.Id, PostEventContinuation.AwaitedProgramMovement);
    internal void ContinueOrdinaryQieting(long id)
    {
        if (_resolutionStackOperations._resolutionStack.LastOrDefault()is not ProgramSkillFrame { OrdinaryQieting: { } r } f || f.Id != id)
            return;
        if (r.Stage is OrdinaryQietingStage.Choice or OrdinaryQietingStage.Viewing)
        {
            if (!_coreMatchParticipantsPlayersAccess._players[f.OwnerSeat].IsAlive || _coreMatchOutcomeStatusWinnerAccess._winner != Winner.None || !_coreProgramLifecycleOperations.CanInvokeProgramSkill(f))
            {
                FinishOrdinaryQieting(f);
                return;
            }

            if (_corePendingDecisionPolicyPipelineOperations._pendingDecision is null)
                PublishOrdinaryQieting(f);
            return;
        }

        if (r.Stage == OrdinaryQietingStage.Draw)
        {
            if (f.NativeDraw is not null)
                return;
            if (!_coreMatchParticipantsPlayersAccess._players[f.OwnerSeat].IsAlive || _coreMatchOutcomeStatusWinnerAccess._winner != Winner.None)
            {
                FinishOrdinaryQieting(f);
                return;
            }

            _coreProgramNativeDrawOperations.BeginOperationProgramDraw(f, f.OwnerSeat, 1, new(OrdinaryQietingDrawReason));
            return;
        }

        if (r.Stage is OrdinaryQietingStage.MovementChildren or OrdinaryQietingStage.DrawChildren)
        {
            if (r.Option == "equipment" && !ValidOrdinaryQietingEquipment(f, r))
                throw new InvalidOperationException("Qieting lost its actual equipment placement.");
            if (DrainOrdinaryQieting(f))
                return;
            f = _coreProgramLifecycleOperations.GetActiveProgramFrame(id);
            _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { PendingMovementContinuation = null });
            FinishOrdinaryQieting(f);
            return;
        }

        throw new InvalidOperationException("Ordinary Qieting returned outside its issued option.");
    }

    internal void FinishOrdinaryQieting(ProgramSkillFrame f)
    {
        var paid = f.OrdinaryQieting?.Paid == true;
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new OrdinaryQietingCompletedEvent(f.Id, paid));
        _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { OrdinaryQieting = null, PendingMovementContinuation = null });
        _coreSkillProgramsOperations.FinishProgramSkill(f, paid);
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, 27596)]
    internal bool ResumeOrdinaryQieting(long id)
    {
        if (_resolutionStackOperations._resolutionStack.LastOrDefault()is not ProgramSkillFrame { OrdinaryQieting: not null } f || f.Id != id)
            return false;
        ContinueOrdinaryQieting(id);
        return true;
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, 27596)]
    internal bool ReturnOrdinaryQietingMovement(ProgramSkillFrame f)
    {
        if (f.OrdinaryQieting is null)
            return false;
        ContinueOrdinaryQieting(f.Id);
        return true;
    }

    [ProgramAiChoice(SkillProgramEffectOp.ResolveOrdinaryCaiFuRenQieting)]
    internal PromptChoice ChooseOrdinaryQietingAi(PendingDecision decision, ProgramSkillFrame f) => decision.Choices
        .OrderByDescending(choice =>
        {
            if (choice.Cards is not [var id])
                return 5d;
            var card = _coreAdvancedLifecycleOperations.GetAdvancedCard(id);
            return _snapshots.Snapshot(card).IsBone
                ? 5d : CoreNativeAiDecisionsRuntime.GetKeepValue(card, _coreMatchParticipantsPlayersAccess._players[f.OwnerSeat]);
        }).ThenBy(choice => choice.Cards.FirstOrDefault()).First();
}
