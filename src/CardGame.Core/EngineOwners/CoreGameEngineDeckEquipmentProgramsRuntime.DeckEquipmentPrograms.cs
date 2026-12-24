#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreGameEngineDeckEquipmentProgramsRuntime
{
    void IDeckEquipmentProgramHost.GrantRandomSkillAndSuitShield(ProgramSkillFrame f, int seat, IReadOnlyList<string> skills, Suit suit) => GrantProgramRandomSkillAndSuitShield(f, seat, skills, suit);
    internal bool IsShieldedRescueSelection(CharacterState owner, ProgramMultiCardViewAsSelection selection) => _coreDyingCursorRuntimeOperations.Value.ActiveDying is { } dying && HasBeneficiarySuitShield(owner.Seat, dying.VictimSeat, _coreWushuangJinzhiOperations.IsWushuangJinzhiSelection(selection) ? Suit.None : selection.Cards.Select(card => _coreNativeCardAppearanceOperations.EffectiveSuit(owner, card)).Distinct().ToArray()is [var suit] ? suit : null);
    internal bool HasBeneficiarySuitShield(int actor, int target, Suit? suit) => actor != target && suit is { } actual && (_coreGameEngineDeckEquipmentProgramsBeneficiarySuitShieldSequenceBeneficiarySuitShieldsAccess._beneficiarySuitShields.Any(s => s.BeneficiarySeat == target && s.Suit == actual) || _characterDuXiOlOperations.IsDuXiSuitTargetProhibited(actor, target, actual));
    internal IReadOnlyList<LegalAction> FilterBeneficiarySuitShieldActions(CharacterState actor, IReadOnlyList<LegalAction> actions)
    {
        if (_coreGameEngineDeckEquipmentProgramsBeneficiarySuitShieldSequenceBeneficiarySuitShieldsAccess._beneficiarySuitShields.Count == 0 && !_characterDuXiOlOperations.HasAnyDuXiSuitProhibition())
            return actions;
        return actions.Where(action =>
        {
            if (action.Kind is LegalActionKind.Recast || action.CardId is not { } id)
                return true;
            var card = _cardZonesOperations._cardZones.CardsAt(_cardZonesOperations._cardZones.GetLocation(id)).Single(c => c.Id == id);
            var suit = _coreNativeCardAppearanceOperations.EffectiveSuit(actor, _corePlayCardHistoryOperations.ApplyProgramUseAppearance(actor, card, action.ConversionSource));
            var targets = action.Kind == LegalActionKind.BorrowedSword ? action.TargetSeats.Where((_, index) => index % 2 == 0) : _coreDirectedCardPolicyQueriesOperations.GetDeclaredCardTargets(actor, action.Kind, action.TargetSeats);
            return action.Kind is LegalActionKind.BarbarianAssault or LegalActionKind.ArrowBarrage or LegalActionKind.PeachGarden or LegalActionKind.FiveGrains ? targets.Any(t => !HasBeneficiarySuitShield(actor.Seat, t, suit)) : targets.All(t => !HasBeneficiarySuitShield(actor.Seat, t, suit));
        }).ToArray();
    }

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, 200)]
    internal void ObserveBeneficiarySuitShield(IGameEvent payload)
    {
        if (payload is TurnStartedEvent turn)
            _coreGameEngineDeckEquipmentProgramsBeneficiarySuitShieldSequenceBeneficiarySuitShieldsAccess._beneficiarySuitShields.RemoveAll(s => s.BeneficiarySeat == turn.ActorSeat);
    }

    internal SkillProgramStepOutcome UseProgramRandomDeckEquipment(ProgramSkillFrame frame, int targetSeat, string bind)
    {
        var active = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
        // Typed callers own their instruction and its result binding.
        if (active.SelectedTargetSeats is not [var selected] || selected != targetSeat || targetSeat == active.OwnerSeat)
            throw new InvalidOperationException("Random equipment requires the selected other participant.");
        return UseDeckEquipment(active, targetSeat, bind, null, null);
    }

    SkillProgramStepOutcome IDeckEquipmentProgramHost.UseRandomDeckEquipment(ProgramSkillFrame frame, int targetSeat, string bind)
    {
        var active = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
        var instruction = ProgramInstructionResolver.Default.Resolve(active, _contentRegistryOperations._contentRegistry.GetSkill(active.SkillId).Program!).GetPausedInstruction(active.InstructionIndex).Effect;
        var ownRecipient = instruction.TargetReference?.Kind == ProgramParticipantRef.Owner && targetSeat == active.OwnerSeat;
        if (instruction.Op != SkillProgramEffectOp.UseRandomDeckEquipment || instruction.ResultBind != bind ||
            (!ownRecipient && (active.SelectedTargetSeats is not [var selected] || selected != targetSeat)))
            throw new InvalidOperationException("Random equipment lost its exact selected participant.");
        EquipmentSlot? slot = instruction.SourceBind is { } slotBind ? EquipmentSlotPayment.Read(active, slotBind) : null;
        if ((slot is null) != (instruction.OutcomeBind is null) || slot is not null &&
            (targetSeat == active.OwnerSeat || instruction.TargetReference is not null ||
             instruction.Condition.Kind != SkillProgramConditionKind.Always ||
             active.ChoiceBindings.Any(b => b.Name == instruction.OutcomeBind)))
            throw new InvalidOperationException("Slot-matched equipment lost its selected other or already has an outcome.");

        return UseDeckEquipment(active, targetSeat, bind, slot, instruction.OutcomeBind);
    }

    private SkillProgramStepOutcome UseDeckEquipment(ProgramSkillFrame frame, int targetSeat, string bind, EquipmentSlot? slot, string? outcome)
    {
        var target = _coreMatchParticipantsPlayersAccess._players[targetSeat];
        // Search the current pile without drawing or recycling. A matching card
        // that the recipient cannot use does not qualify for a missing-card draw.
        var equipment = _coreEquipmentContentOperations.EquipmentRules;
        var matching = _cardZonesOperations._cardZones.CardsAt(CardLocation.DrawPile)
            .Where(c => equipment.IsEquipment(c.Kind) &&
                (slot is null || !c.IsGeneralWeapon && equipment.Get(c.Kind).Slot == slot)).ToArray();
        var candidates = target.IsAlive ? matching.Where(c =>
            target.EquipmentSlotCapacity(equipment.Get(c.Kind).Slot) > 0 &&
            !_coreCardUseModulesOperations.IsCardUseForbidden(targetSeat, c.Kind, CardActionType.Use) &&
            !_coreHandComparisonOperations.IsSelfTargetForbiddenAction(target, c.Kind, [targetSeat]) &&
            !_coreResponseEntityExchangeOperations.IsResponseEntityRestricted(targetSeat, c.Id) &&
            !_coreProgramPhaseColorRestrictionsOperations.IsPlayPhasePhysicalCardRestricted(target, c) &&
            _coreCardUseModulesOperations.FilterTurnCardUseRestrictions(target,
                [new LegalAction(LegalActionKind.Equip, c.Id, null, c.DisplayName)], c).Count != 0)
            .OrderBy(c => c.Id).ToArray() : [];
        if (outcome is not null)
        {
            var value = candidates.Length > 0 ? UseRandomDeckEquipmentDescriptor.Used :
                target.IsAlive && matching.Length == 0 ? UseRandomDeckEquipmentDescriptor.Missing :
                UseRandomDeckEquipmentDescriptor.Unavailable;
            _coreRuntimeOperations.ReplaceRuntimeTop(frame with
            {
                ChoiceBindings = Array.AsReadOnly(frame.ChoiceBindings.Append(
                    new ProgramChoiceResultBinding(outcome, value, targetSeat)).ToArray())
            });
        }
        if (candidates.Length == 0)
        {
            _coreProgramLifecycleOperations.SetProgramCardSet(frame.Id, bind, [], SkillProgramCardSetVisibility.Public, []);
            return SkillProgramStepOutcome.Continue;
        }

        var card = candidates[_randomOperations._random.Next(candidates.Length)];
        _coreProgramLifecycleOperations.SetProgramCardSet(frame.Id, bind, [card.Id], SkillProgramCardSetVisibility.Public, [CardLocation.DrawPile], _coreNativeCardAppearanceOperations.EffectiveSuit(target, card));
        var active = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
        _coreRuntimeOperations.ReplaceRuntimeTop(active with { PendingMovementContinuation = new ProgramMovementContinuation(targetSeat, 0, null) });
        var source = new CardConversionSource(frame.SkillId, CoreGameEngineProgramLifecycleRuntime.GetProgramBindingId(frame), frame.OwnerSeat, frame.SkillInstanceId);
        var id = _coreNativeCardUseOperations.BeginCardUse(card, targetSeat, [], conversionSource: source);
        _corePhysicalMovementFacadesOperations.MoveCard(card, CardLocation.DrawPile, CardLocation.Processing, CardMoveReasons.EquipmentUse);
        if (!_coreFinalizedCardTargetsOperations.TryBeginEquipmentTargetPrograms(target, card, id))
            _coreNativeEquipmentUseOperations.CompleteEquipmentUse(target, card, id);
        return SkillProgramStepOutcome.AwaitChild;
    }

    [NativeUseReturn(130)]
    internal void ContinueProgramAfterRandomEquipmentUse(CardUseFrame use)
    {
        if (_resolutionStackOperations._resolutionStack.LastOrDefault() is not ProgramSkillFrame { PendingMovementContinuation: { } pending } frame ||
            !RandomEquipmentUseMatches(frame, use))
            return;

        // Hand off the native child's committed batches before its first movement window opens.
        var batches = new List<CardMovementBatchContext>();
        for (var index = 0; index < _pendingMovementBatches.PendingBatchCount; index++)
        {
            var batch = _pendingMovementBatches.PendingBatchAt(index);
            if (IsRandomEquipmentUseBatch(frame, use.Id, batch))
                batches.Add(batch);
        }

        var equipment = CardLocation.Equipment(use.SourceSeat);
        var replacement = batches.SingleOrDefault(batch => batch.Movements is [var move] &&
            move.From == equipment && move.To != move.From && move.Reason == CardMoveReasons.EquipmentReplace);
        var settled = batches.Where(batch =>
            batch == replacement ||
            batch.Movements is [var entry] && entry.CardId == use.CardId && entry.From == CardLocation.Processing &&
                entry.To == equipment && entry.Reason == CardMoveReasons.EquipmentEnter ||
            replacement is { Movements: [{ CardKind: CardKind.WoodenOx }] } && batch.ParentBatchId == replacement.Id &&
                batch.Movements.All(move => move.From == CardLocation.WoodenOxGrain(use.SourceSeat) &&
                    move.To == CardLocation.DiscardPile && move.Reason == CardMoveReasons.WoodenOxGrainDiscard)).ToArray();
        _coreRuntimeOperations.ReplaceRuntimeTop(frame with
        {
            PendingMovementContinuation = pending with
            {
                RandomDeckEquipmentReturn = new(use.Id, Array.AsReadOnly(settled))
            }
        });

        if (!_coreCardMovementProgramsOperations.TryBeginCardsMovedProgramWindow())
            _coreRuntimeOperations.ReturnRuntimeProgramMovement(frame.Id);
    }

    internal bool RandomEquipmentFrameRidesOn(ResolutionFrame ride, ResolutionFrame beneath)
    {
        if (ride is CardsMovedTriggerWindowFrame returned && beneath is ProgramSkillFrame returnedProducer && ReturnedRandomEquipmentMovementMatches(returnedProducer, returned))
            return true;
        if (_characterMaChaoAnniversaryGodOperations.IsShouliStartingEquipmentRide(ride, beneath))
            return true;
        if (_characterXiangChongOlOperations.IsXiangChongGuyingEquipmentRide(ride, beneath) || _characterYangFuOlOperations.IsSuyiEquipmentRide(ride, beneath))
            return true;
        if (_characterHuoJunOlOperations.Value.IsHuoJunFenruiNativeEquipment(ride, beneath))
            return true;
        if (_characterGuoZhaoAnniversaryOperations.Value.IsAnniversaryGuoZhaoNativeEquipment(ride, beneath))
            return true;
        if (_coreFriendTrioOperations.FriendXuanjianFrameRidesOn(ride, beneath))
            return true;
        if (ride is ProgramSkillFrame { WindowContext: { } observer } && observer.ParentFrameId == beneath.Id && beneath is HpChangedTriggerWindowFrame or CardsMovedTriggerWindowFrame)
        {
            var resume = beneath switch
            {
                HpChangedTriggerWindowFrame hp => hp.ResumeFrameId,
                CardsMovedTriggerWindowFrame movement => movement.Batch.AwaitingProgramFrameId ?? movement.Batch.ParentFrameId,
                _ => null
            };
            var producer = _resolutionStackOperations._resolutionStack.OfType<ProgramSkillFrame>().SingleOrDefault(f => f.Id == resume);
            if (producer?.TriggerId is { } binding && ProgramInstructionResolver.Default.Resolve(_contentRegistryOperations._contentRegistry.GetSkill(producer.SkillId).Program!, ProgramInstructionSourceKind.Trigger, binding).Trigger is { NoDyingAtActivation: true } trigger && ProgramInstructionResolver.Default.Features(trigger).HasEquipmentObserverInterruptOptIn)
                return observer.Window == (beneath is HpChangedTriggerWindowFrame ? SkillProgramTriggerWindow.AfterHpRecovered : SkillProgramTriggerWindow.CardsMoved);
        }

        if (ride is ProgramSkillFrame { WindowContext: { } context } && beneath is ProgramCardTriggerWindowFrame window)
            return context.ParentFrameId == window.Id && context.CardUse?.ParentCardUseFrameId == window.ParentFrameId && _coreEquipmentContentOperations.EquipmentRules.IsEquipment(window.Action.EffectiveKind);
        if (ride is ProgramCardTriggerWindowFrame cardWindow && beneath is CardUseFrame use)
            return cardWindow.ParentFrameId == use.Id && cardWindow.Action.ActionId == use.Action?.ActionId && _coreEquipmentContentOperations.EquipmentRules.IsEquipment(use.CardKind);
        return ride is CardUseFrame equipment && beneath is ProgramSkillFrame parent &&
            RandomEquipmentUseMatches(parent, equipment);
    }

    private bool RandomEquipmentUseMatches(ProgramSkillFrame parent, CardUseFrame equipment)
    {
        if (parent.PendingMovementContinuation is not { BeforeCount: 0, CoverageResultBind: null, RandomDeckEquipmentReturn: null } pending ||
            equipment.Id <= parent.Id || equipment.Action is not { Type: CardActionType.Use, PhysicalCards: [var cost] } action ||
            !_coreEquipmentContentOperations.EquipmentRules.IsEquipment(action.EffectiveKind))
            return false;
        var definition = _contentRegistryOperations._contentRegistry.GetSkill(parent.SkillId).Program!;
        if (definition.GameplayHash != parent.GameplayHash)
            return false;
        var plan = ProgramInstructionResolver.Default.Resolve(parent, definition);
        if (parent.InstructionIndex == 0 ||
            plan.Instructions[parent.InstructionIndex - 1] is not { Op: SkillProgramEffectOp.UseRandomDeckEquipment, ResultBind: { } bind } effect)
            return false;
        var target = effect.TargetReference?.Kind == ProgramParticipantRef.Owner
            ? parent.OwnerSeat
            : parent.SelectedTargetSeats is [var selected] ? selected : -1;
        if (target < 0 || pending.SubjectSeat != target || equipment.SourceSeat != target || action.ActorSeat != target ||
            parent.CardSetBindings.SingleOrDefault(b => b.Name == bind) is not { CardIds: [var cardId], SourceLocations: [var source] } ||
            source != CardLocation.DrawPile || cardId != equipment.CardId || cost.CardId != cardId || cost.From != source)
            return false;
        if (effect.SourceBind is { } slotBind &&
            (target == parent.OwnerSeat || equipment.CardKind != action.EffectiveKind || cost.CardKind != equipment.CardKind ||
             _coreEquipmentContentOperations.EquipmentRules.Get(equipment.CardKind).Slot != EquipmentSlotPayment.Read(parent, slotBind) ||
             parent.ChoiceBindings.SingleOrDefault(b => b.Name == effect.OutcomeBind) is not
                 { OptionId: UseRandomDeckEquipmentDescriptor.Used } outcome || outcome.ChooserSeat != target))
            return false;
        return action.ConversionChain.Contains(new CardConversionSource(parent.SkillId,
            CoreGameEngineProgramLifecycleRuntime.GetProgramBindingId(parent), parent.OwnerSeat, parent.SkillInstanceId));
    }

    private static bool IsRandomEquipmentUseBatch(ProgramSkillFrame parent, long useId, CardMovementBatchContext batch) =>
        batch.ParentFrameId == useId && batch.AwaitingProgramFrameId == parent.Id &&
        batch.OriginOwnerSeat == parent.OwnerSeat && batch.OriginSkillId == parent.SkillId &&
        batch.OriginSkillInstanceId == parent.SkillInstanceId;

    internal bool ReturnedRandomEquipmentMovementMatches(ProgramSkillFrame parent, CardsMovedTriggerWindowFrame moved)
    {
        var batch = moved.Batch;
        return parent.PendingMovementContinuation is { BeforeCount: 0, CoverageResultBind: null, RandomDeckEquipmentReturn: { } receipt } &&
            moved.Id == batch.Id && (moved.ResumeProgramFrameId is null || moved.ResumeProgramFrameId == parent.Id) &&
            !RuntimeSkills.RuntimeRules_Core_CommonRules.HasAlternateProgramMovementReturn(moved) &&
            IsRandomEquipmentUseBatch(parent, receipt.UseFrameId, batch) &&
            batch.TurnNumber == _coreActualTurnProgressTurnNumberAccess._turnNumber &&
            receipt.Batches.Any(paid => paid.Id == batch.Id && paid.ParentBatchId == batch.ParentBatchId &&
                paid.Movements.SequenceEqual(batch.Movements)) &&
            batch.Movements.All(_coreCardMovementJournalCardMovementsAccess._cardMovements.Contains);
    }

    internal void GrantProgramRandomSkillAndSuitShield(ProgramSkillFrame frame, int targetSeat, IReadOnlyList<string> skills, Suit suit)
    {
        if (frame.WindowContext?.Window != SkillProgramTriggerWindow.OwnerDied || frame.SelectedTargetSeats is not [var selected] || selected != targetSeat || !_coreMatchParticipantsPlayersAccess._players[targetSeat].IsAlive)
            throw new InvalidOperationException("Random death bequest lost its living beneficiary.");
        var source = new CardConversionSource(frame.SkillId, CoreGameEngineProgramLifecycleRuntime.GetProgramBindingId(frame), frame.OwnerSeat, frame.SkillInstanceId);
        var chosen = skills[_randomOperations._random.Next(skills.Count)];
        _coreCharacterHostOperations.AcquireRuntimeSkills(_coreMatchParticipantsPlayersAccess._players[targetSeat], $"bequest:{(frame.OwnerSeat)}:{(frame.SkillInstanceId)}:{(frame.Id)}", [chosen]);
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new RandomSkillGrantedEvent(targetSeat, chosen, source));
        var shield = new BeneficiarySuitShield(++_coreGameEngineDeckEquipmentProgramsBeneficiarySuitShieldSequenceBeneficiarySuitShieldsAccess._beneficiarySuitShieldSequence, targetSeat, suit, source);
        _coreGameEngineDeckEquipmentProgramsBeneficiarySuitShieldSequenceBeneficiarySuitShieldsAccess._beneficiarySuitShields.Add(shield);
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new BeneficiarySuitShieldGrantedEvent(shield));
    }
}
