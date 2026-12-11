#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterCaoRenBoundaryRuntime
{
    internal SkillProgramStepOutcome BeginMoveFieldEquipment(ProgramSkillFrame frame)
    {
        var active = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
        if (active.SelectedTargetSeats is not [var destination])
            throw new InvalidOperationException("Jiewei lost its destination participant.");
        var reason = JieweiMoveReason(active.SkillId);
        var candidates = _coreMatchParticipantsPlayersAccess._players.Where(player => player.IsAlive)
            .SelectMany(player => _corePhysicalOwnedCardQueriesOperations.GetEquipment(player))
            .Where(card => _coreEquipmentPlacementOperations.CanTransferOwnedEquipmentToFreeSlot(
                card, _cardZonesOperations._cardZones.GetLocation(card.Id), destination, reason))
            .Select(card => card.Id).OrderBy(id => id).ToArray();
        if (candidates.Length == 0)
            return SkillProgramStepOutcome.Continue;
        _coreRuntimeOperations.ReplaceRuntimeTop(frame = active with { StrategicDraft = new(SkillProgramEffectOp.MoveFieldEquipment, destination, null, 1) { Candidates = candidates } });
        _coreStrategicProgramsOperations.PublishStrategicPrompt(frame);
        return _corePendingDecisionPolicyPipelineOperations._pendingDecision is null ? SkillProgramStepOutcome.Continue : SkillProgramStepOutcome.AwaitChoice;
    }

    internal void ResolveMoveFieldEquipment(ProgramSkillFrame frame, int cardId)
    {
        var active = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
        if (active.SelectedTargetSeats is not [var destination])
            throw new InvalidOperationException("Jiewei lost its destination participant.");
        if (frame.StrategicDraft is not { Op: SkillProgramEffectOp.MoveFieldEquipment } draft ||
            draft.TargetSeat != destination || !draft.Candidates.Contains(cardId))
            throw new InvalidOperationException("Jiewei requires its original offered equipment choice.");
        var location = _cardZonesOperations._cardZones.GetLocation(cardId);
        if (location.Zone != CardZoneKind.Equipment)
            throw new InvalidOperationException("The Jiewei equipment left the field.");
        var card = _cardZonesOperations._cardZones.CardsAt(location).Single(item => item.Id == cardId);
        var reason = JieweiMoveReason(active.SkillId);
        if (!_coreEquipmentPlacementOperations.CanTransferOwnedEquipmentToFreeSlot(card, location, destination, reason))
            throw new InvalidOperationException("The Jiewei destination no longer accepts the equipment.");

        _coreRuntimeOperations.ReplaceRuntimeTop(active with { PendingMovementContinuation = new(active.OwnerSeat, 0, null) });
        _corePhysicalMovementFacadesOperations.MoveCard(card, location, CardLocation.Equipment(destination), reason,
            disclosure: _coreEquipmentPlacementOperations.FieldEquipmentTransferDisclosure(card));
        if (!_coreCardMovementProgramsOperations.TryBeginCardsMovedProgramWindow())
            _coreRuntimeOperations.ReturnRuntimeProgramMovement(active.Id);
    }

    private static CardMoveReason JieweiMoveReason(string skillId) => new($"skill-program.{skillId}.jiewei-move");
}
