#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreGameEngineCapturedEquipmentDrawsRuntime
{
    internal bool CanPlaceCapturedEquipmentCost(int owner, int recipient, int id)
    {
        var card = _coreAdvancedLifecycleOperations.GetAdvancedCard(id);
        var from = _cardZonesOperations._cardZones.GetLocation(id);
        var source = _resolutionStackOperations._resolutionStack.OfType<ProgramSkillFrame>().LastOrDefault();
        return recipient != owner && _coreEquipmentPlacementAndHpPairOperations.CanTransferOwnedEquipmentToSlot(owner, recipient, card, from, CardMoveReasons.EquipmentEnter) &&
            !_coreEquipmentSkillsOperations.IsActiveProgramSourceEquipmentCard(owner, source?.SkillId ?? "", source?.SkillInstanceId ?? "", card);
    }

    internal bool CanPlaceCapturedEquipmentActivation(int owner, int recipient, int id, string skillId)
    {
        var card = _coreAdvancedLifecycleOperations.GetAdvancedCard(id);
        var from = _cardZonesOperations._cardZones.GetLocation(id);
        return recipient != owner && _coreEquipmentPlacementAndHpPairOperations.CanTransferOwnedEquipmentToSlot(owner, recipient, card, from, CardMoveReasons.EquipmentEnter) &&
            !_coreMatchParticipantsPlayersAccess._players[owner].SkillGrants.Grants.Any(b => b.IsEnabled && b.SkillId == skillId &&
                _coreEquipmentSkillsOperations.IsActiveProgramSourceEquipmentCard(owner, skillId, b.SkillInstanceId, card));
    }

    internal SkillProgramStepOutcome BeginCapturedEquipmentAndDraw(ProgramSkillFrame f, int recipient, string bind, int requested)
    {
        var set = _coreProgramLifecycleOperations.GetProgramCardSet(f, bind);
        if (f.CapturedEquipmentDraw is not null || f.TriggerId is not null || _resolutionStackOperations._resolutionStack.LastOrDefault()?.Id != f.Id || set.CardIds is not [var id] || set.SourceLocations is not [var from] || !set.CardIds.SequenceEqual(f.SelectedCardIds) || f.SelectedTargetSeats is not [var target] || target != recipient || target == f.OwnerSeat || from.OwnerSeat != f.OwnerSeat || from.Zone is not (CardZoneKind.Hand or CardZoneKind.Equipment))
            throw new InvalidOperationException("Captured equipment placement lost its unpaid exact active source/material/recipient.");
        if (_coreActualTurnProgressCurrentSeatPhaseTurnNumberAccess._currentSeat != f.OwnerSeat || _coreActualTurnProgressCurrentSeatPhaseTurnNumberAccess._phase != TurnPhase.Play || !CanPlaceCapturedEquipmentCost(f.OwnerSeat, recipient, id) || _cardZonesOperations._cardZones.GetLocation(id) != from || !_coreProgramLifecycleOperations.CanInvokeProgramSkill(f))
        {
            _coreProgramLifecycleOperations.CancelProgramBindingAndCleanup(f, "直置前参与者、所选实体或技能来源已失效，未支付装备。");
            return SkillProgramStepOutcome.AwaitChild;
        }

        var card = _coreAdvancedLifecycleOperations.GetAdvancedCard(id);
        var slot = _coreFieldEquipmentOperations.FieldEquipmentSlot(card);
        var equipped = _corePhysicalOwnedCardQueriesOperations.GetEquipment(_coreMatchParticipantsPlayersAccess._players[recipient]).Where(c => _coreFieldEquipmentOperations.FieldEquipmentSlot(c) == slot).ToArray();
        var replaced = equipped.Length >= _coreMatchParticipantsPlayersAccess._players[recipient].EquipmentSlotCapacity(slot) ? equipped[0] : null;
        var before = _coreCardMovementJournalCardMovementsAccess._cardMovements.LastOrDefault()?.Sequence ?? 0;
        var source = new CardConversionSource(f.SkillId, CoreGameEngineProgramLifecycleRuntime.GetProgramBindingId(f), f.OwnerSeat, f.SkillInstanceId);
        var receipt = new ProgramCapturedEquipmentDrawReceipt(f.InstructionIndex, bind, source, f.GameplayHash, _coreActualTurnProgressCurrentSeatPhaseTurnNumberAccess._turnNumber, recipient, id, from, slot, replaced?.Id, replaced?.IsGeneralWeapon ?? false, before, before, 0, CapturedEquipmentDrawStage.Placed);
        _coreRuntimeOperations.ReplaceRuntimeTop(f with { PendingMovementContinuation = new(f.OwnerSeat, 0, null), CapturedEquipmentDraw = receipt });
        var destination = CardLocation.Equipment(recipient);
        CardMovementRecord? replacement = null;
        if (replaced is not null)
        {
            _coreAdvancedWeaponsOperations.CopyFirstReplacedWeapon(card, replaced);
            _corePhysicalMovementFacadesOperations.MoveCard(replaced, destination, CardLocation.DiscardPile,
                CardMoveReasons.EquipmentReplace, beforeFact: move => replacement = move);
        }

        CardMovementRecord? entry = null;
        _corePhysicalMovementFacadesOperations.MoveCard(card, from, destination, CardMoveReasons.EquipmentEnter,
            beforeFact: move => entry = move);
        if (entry is null)
            throw new InvalidOperationException("Captured equipment lost its actual placement entry.");
        var journal = _coreCardMovementJournalCardMovementsAccess._cardMovements;
        var after = journal.LastOrDefault()?.Sequence ?? before;
        var active = _coreProgramLifecycleOperations.GetActiveProgramFrame(f.Id);
        receipt = receipt with
        {
            SequenceAfter = after,
            EntryMovementSequence = entry.Sequence,
            PlacementMovements = new(entry, replacement)
        };
        if (!receipt.HasRecordedPlacement(journal))
            throw new InvalidOperationException("Captured equipment lost its original placement or replacement.");
        _coreRuntimeOperations.ReplaceRuntimeTop(active with { CapturedEquipmentDraw = receipt });
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new EquipmentChangedEvent(f.Id, recipient, slot, id, card.Kind, replaced?.Id));
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new CapturedEquipmentPlacedEvent(f.Id, source, f.GameplayHash, recipient, id, from, slot, replaced?.Id, replaced?.IsGeneralWeapon ?? false, before, after, entry.Sequence));
        _coreMatchLogOperations.AddLog("EquipmentChanged", $"{(_coreMatchParticipantsPlayersAccess._players[f.OwnerSeat].Name)} 将【{(card.DisplayName)}】置入 {(_coreMatchParticipantsPlayersAccess._players[recipient].Name)} 的装备区。", recipient);
        _coreRuntimeOperations.AdvanceRuntimeProgram(f.Id);
        return SkillProgramStepOutcome.AwaitChild;
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, 450)]
    internal bool ResumeCapturedEquipmentAndDraw(long id)
    {
        if (_resolutionStackOperations._resolutionStack.LastOrDefault()is not ProgramSkillFrame f || f.Id != id || f.CapturedEquipmentDraw is not { } r)
            return false;
        if (!r.HasRecordedPlacement(_coreCardMovementJournalCardMovementsAccess._cardMovements))
            throw new InvalidOperationException("The captured equipment reward requires its already-settled placement.");
        if (_coreActualDiscardRecoveriesOperations.Value.DrainCapturedEquipmentOrDiscardChildren(f))
            return true;
        f = _coreProgramLifecycleOperations.GetActiveProgramFrame(id);
        r = f.CapturedEquipmentDraw!;
        if (f.PendingMovementContinuation is not null)
            _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { PendingMovementContinuation = null });
        if (r.Stage == CapturedEquipmentDrawStage.Placed && _coreMatchParticipantsPlayersAccess._players[f.OwnerSeat].IsAlive && _coreMatchOutcomeWinnerAccess._winner == Winner.None)
        {
            var effect = ProgramInstructionResolver.Default.Resolve(f, _contentRegistryOperations._contentRegistry.GetSkill(f.SkillId).Program!).GetPausedInstruction(f.InstructionIndex).Effect;
            var before = _coreCardMovementJournalCardMovementsAccess._cardMovements.LastOrDefault()?.Sequence ?? 0;
            _coreRuntimeOperations.ReplaceRuntimeTop(f with { PendingMovementContinuation = new(f.OwnerSeat, 0, null), CapturedEquipmentDraw = r with { Stage = CapturedEquipmentDrawStage.Drawn, DrawSequenceBefore = before } });
            var reason = new CardMoveReason($"skill-program.{(f.SkillId)}.captured-equipment-reward");
            var actual = _corePhysicalDrawFacadesOperations.DrawCards(_coreMatchParticipantsPlayersAccess._players[f.OwnerSeat], effect.Amount, true, reason).Count;
            var after = _coreCardMovementJournalCardMovementsAccess._cardMovements.LastOrDefault()?.Sequence ?? before;
            var active = _coreProgramLifecycleOperations.GetActiveProgramFrame(id);
            _coreRuntimeOperations.ReplaceRuntimeTop(active with { CapturedEquipmentDraw = active.CapturedEquipmentDraw!with { DrawSequenceAfter = after, ActualDrawCount = actual } });
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new CapturedEquipmentRewardDrawnEvent(id, f.OwnerSeat, effect.Amount, actual, before, after));
            _coreRuntimeOperations.AdvanceRuntimeProgram(id);
            return true;
        }

        _coreRuntimeOperations.ReplaceRuntimeTop(f with { CapturedEquipmentDraw = null });
        _coreRuntimeOperations.AdvanceRuntimeProgram(id);
        return true;
    }
}
