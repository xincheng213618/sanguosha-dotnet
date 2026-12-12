#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreGameEngineEquipmentPlacementAndHpPairRuntime
{
    internal bool CanPlaceOwnedEquipment(int ownerSeat, int targetSeat, Card card, CardLocation source) =>
        GetPlaceableEquipmentSlot(ownerSeat, targetSeat, card, source, allowRepresentedFieldCard: false) is not null;

    private EquipmentSlot? GetPlaceableEquipmentSlot(int ownerSeat, int targetSeat, Card card, CardLocation source,
        bool allowRepresentedFieldCard)
    {
        if (!_coreTableSeatQueriesOperations.IsValidPlayerSeat(ownerSeat) || !_coreTableSeatQueriesOperations.IsValidPlayerSeat(targetSeat) ||
            !_coreMatchParticipantsPlayersAccess._players[ownerSeat].IsAlive || !_coreMatchParticipantsPlayersAccess._players[targetSeat].IsAlive ||
            source.OwnerSeat != ownerSeat || source.Zone is not (CardZoneKind.Hand or CardZoneKind.Equipment) ||
            _cardZonesOperations._cardZones.GetLocation(card.Id) != source || source == CardLocation.Equipment(targetSeat))
            return null;
        var representedSlot = source.Zone == CardZoneKind.Equipment
            ? _coreFieldEquipmentOperations.GetFieldEquipmentRepresentation(card)?.OccupiedSlot : null;
        if (!_coreEquipmentContentOperations.EquipmentRules.IsEquipment(card.Kind) &&
            (!allowRepresentedFieldCard || representedSlot is null))
            return null;
        var slot = representedSlot ?? _coreEquipmentContentOperations.EquipmentRules.Get(card.Kind).Slot;
        return _coreMatchParticipantsPlayersAccess._players[targetSeat].EquipmentSlotCapacity(slot) > 0 ? slot : null;
    }

    internal bool CanTransferOwnedEquipmentToSlot(int ownerSeat, int targetSeat, Card card, CardLocation source,
        CardMoveReason reason) =>
        GetTransferableEquipmentSlot(ownerSeat, targetSeat, card, source, reason, allowRepresentedFieldCard: false) is not null;

    private EquipmentSlot? GetTransferableEquipmentSlot(int ownerSeat, int targetSeat, Card card, CardLocation source,
        CardMoveReason reason, bool allowRepresentedFieldCard)
    {
        if (card.IsGeneralWeapon ||
            GetPlaceableEquipmentSlot(ownerSeat, targetSeat, card, source, allowRepresentedFieldCard) is not { } slot)
            return null;
        var destination = CardLocation.Equipment(targetSeat);
        return !CoreGameEngineGuanduEquipmentRuntime.IsGuanduThunderChariotDeparture(card, source, destination) &&
            _coreEphemeralCardMaterialsOperations.NormalizeEphemeralCardDestination(card, source, destination, reason) == destination
            ? slot : null;
    }

    internal bool CanPlaceActivationEquipment(int ownerSeat, int targetSeat, int cardId) =>
        CanTransferOwnedEquipmentToSlot(ownerSeat, targetSeat, _coreAdvancedLifecycleOperations.GetAdvancedCard(cardId),
            _cardZonesOperations._cardZones.GetLocation(cardId), CardMoveReasons.EquipmentEnter);

    internal bool CanTransferFieldCardToEquipmentSlot(Card card, CardLocation source, int recipient, CardMoveReason reason) =>
        source is { Zone: CardZoneKind.Equipment, OwnerSeat: { } owner } &&
        GetTransferableEquipmentSlot(owner, recipient, card, source, reason, allowRepresentedFieldCard: true) is not null;

    internal bool CanTransferOwnedEquipmentToFreeSlot(Card card, CardLocation source, int recipient, CardMoveReason reason)
    {
        if (source.OwnerSeat is not { } owner ||
            GetTransferableEquipmentSlot(owner, recipient, card, source, reason, allowRepresentedFieldCard: true) is not { } slot)
            return false;
        var target = _coreMatchParticipantsPlayersAccess._players[recipient];
        return _corePhysicalOwnedCardQueriesOperations.GetEquipment(target)
            .Count(item => _coreFieldEquipmentOperations.FieldEquipmentSlot(item) == slot) < target.EquipmentSlotCapacity(slot);
    }

    internal CardMovementDisclosure FieldEquipmentTransferDisclosure(Card card) =>
        _coreFieldEquipmentOperations.GetFieldEquipmentRepresentation(card) is { PublicLabel: null }
            ? CardMovementDisclosure.FaceDown : CardMovementDisclosure.FaceUp;

    internal SkillProgramStepOutcome PlaceProgramSelectedEquipment(ProgramSkillFrame frame, int targetSeat, string bind)
    {
        var active = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
        var source = _coreProgramLifecycleOperations.GetProgramCardSet(active, bind);
        if (source.CardIds.Count != 1 || !source.CardIds.SequenceEqual(active.SelectedCardIds))
            throw new InvalidOperationException("Equipment placement requires its one captured activation cost.");
        var card = _coreAdvancedLifecycleOperations.GetAdvancedCard(source.CardIds[0]);
        var from = source.SourceLocations.Single();
        if (!CanTransferOwnedEquipmentToSlot(frame.OwnerSeat, targetSeat, card, from, CardMoveReasons.EquipmentEnter) ||
            active.SelectedCardPayment is not null || active.SelectedCardPaymentResult is not null)
            throw new InvalidOperationException("The captured equipment placement cost is no longer legal.");
        _coreRuntimeOperations.ReplaceRuntimeTop(active with { SelectedCardPayment = new(active.InstructionIndex, SkillProgramEffectOp.PlaceSelectedEquipment, Array.AsReadOnly(source.CardIds.ToArray()), targetSeat) { PlacementSourceLocation = from } });
        var slot = _coreFieldEquipmentOperations.FieldEquipmentSlot(card);
        var equipped = _corePhysicalOwnedCardQueriesOperations.GetEquipment(_coreMatchParticipantsPlayersAccess._players[targetSeat]).Where(item => _coreFieldEquipmentOperations.FieldEquipmentSlot(item) == slot).ToArray();
        Card? replaced = equipped.Length >= _coreMatchParticipantsPlayersAccess._players[targetSeat].EquipmentSlotCapacity(slot) ? equipped[0] : null;
        var destination = CardLocation.Equipment(targetSeat);
        var journal = _movementJournalAccess._cardMovements;
        var before = journal.LastOrDefault()?.Sequence ?? 0;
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
            throw new InvalidOperationException("The equipment payment lost its selected entry.");
        var movements = new EquipmentPlacementMovements(entry, replacement);
        if (!movements.Matches(card.Id, from, destination, CardMoveReasons.EquipmentEnter, replaced?.Id, before, entry.Sequence, journal))
            throw new InvalidOperationException("The equipment payment did not settle its actual placement.");
        active = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
        _coreRuntimeOperations.ReplaceRuntimeTop(active with
        {
            SelectedCardPayment = active.SelectedCardPayment! with { MovementCommitted = true, PlacementMovements = movements }
        });
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new EquipmentChangedEvent(frame.Id, targetSeat, slot, card.Id, card.Kind, replaced?.Id));
        _coreMatchLogOperations.AddLog("EquipmentChanged", $"{(_coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat].Name)} 将【{(card.DisplayName)}】置入 {(_coreMatchParticipantsPlayersAccess._players[targetSeat].Name)} 的装备区。", targetSeat);
        if (!_coreHpChangeProgramsOperations.TryBeginHpChangedProgramWindow(frame.Id, PostEventContinuation.AwaitedProgramMovement) &&
            !_coreCardMovementProgramsOperations.TryBeginCardsMovedProgramWindow())
            _coreRuntimeOperations.ReturnRuntimeProgramMovement(frame.Id);
        return SkillProgramStepOutcome.AwaitChild;
    }

    internal void FreezeProgramSelectedHpPair(ProgramSkillFrame frame)
    {
        var active = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
        if (active.HpPairSnapshot is not null || active.SelectedTargetSeats is not [var selected] || active.PendingMovementContinuation is not null || active.SelectedCardPayment is not null && active.SelectedCardPaymentResult is not { Completed: true })
            throw new InvalidOperationException("An HP pair must freeze once after its payment children return.");
        var ownerHp = _coreMatchParticipantsPlayersAccess._players[active.OwnerSeat].Hp;
        var targetHp = _coreMatchParticipantsPlayersAccess._players[selected].Hp;
        var awards = active.OwnerSeat != selected && _coreMatchParticipantsPlayersAccess._players[selected].IsAlive && ownerHp != targetHp;
        _coreRuntimeOperations.ReplaceRuntimeTop(active with { HpPairSnapshot = new(active.InstructionIndex, active.OwnerSeat, selected, ownerHp, targetHp, _coreMatchParticipantsPlayersAccess._players[active.OwnerSeat].IsAlive && _coreMatchParticipantsPlayersAccess._players[selected].IsAlive, awards ? (ownerHp > targetHp ? active.OwnerSeat : selected) : null, awards ? (ownerHp < targetHp ? active.OwnerSeat : selected) : null) });
    }
}
