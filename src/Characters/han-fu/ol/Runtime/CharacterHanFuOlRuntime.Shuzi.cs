#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterHanFuOlRuntime
{
    internal IReadOnlyList<HanFuMaterial> ShuziBoardCards(int target)
    {
        var cards = from player in _coreMatchParticipantsPlayersAccess._players
                    where player.IsAlive && player.Seat != target
                    from card in _corePhysicalOwnedCardQueriesOperations.GetEquipment(player)
                        .Concat(_corePhysicalOwnedCardQueriesOperations.GetJudgment(player))
                    let source = _cardZonesOperations._cardZones.GetLocation(card.Id)
                    where ShuziBoardDestination(card, source, target) is not null
                    select HanFuMaterialFor(card.Id);
        return Array.AsReadOnly(cards.ToArray());
    }

    private CardLocation? ShuziBoardDestination(Card card, CardLocation source, int target)
    {
        if (source.OwnerSeat is not { } owner || owner == target || _cardZonesOperations._cardZones.GetLocation(card.Id) != source ||
            !_coreMatchParticipantsPlayersAccess._players[owner].IsAlive || card.IsGeneralWeapon ||
            _coreForeignEquipmentDiscardPoliciesOperations.IsForeignEquipmentDiscardPrevented(owner, card, source, OwnedCardMoveIntent.Transfer))
            return null;
        return source.Zone switch
        {
            CardZoneKind.Equipment when _coreEquipmentPlacementOperations.CanTransferOwnedEquipmentToFreeSlot(
                card, source, target, new(ShuziBoardReason)) => CardLocation.Equipment(target),
            CardZoneKind.Judgment when _coreProgramCardPaymentsOperations.CanMoveProgramCardToCorrespondingZone(
                card, source.Zone, target) => CardLocation.Judgment(target),
            _ => null
        };
    }

    internal void PayShuziBoard(ProgramSkillFrame f, HanFuMaterial m)
    {
        var r = f.HanFu!;
        var card = _coreAdvancedLifecycleOperations.GetAdvancedCard(m.CardId);
        if (r.Stage != HanFuStage.BoardChoice || m.PrintedKind != card.Kind || ShuziBoardDestination(card, m.From, r.TargetSeat) is not { } destination)
            throw new InvalidOperationException("Shuzi lost its original eligible board placement.");
        EquipmentSlot? slot = destination.Zone == CardZoneKind.Equipment ? _coreFieldEquipmentOperations.FieldEquipmentSlot(card) : null;
        var concealedEquipment = slot is not null &&
            _coreEquipmentPlacementOperations.FieldEquipmentTransferDisclosure(card) == CardMovementDisclosure.FaceDown;
        var disclosure = concealedEquipment ? CardMovementDisclosure.FaceDown : CardMovementDisclosure.Unspecified;
        var before = _coreCardMovementJournalCardMovementsMovementSequenceAccess._movementSequence;
        _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { HanFu = r with { Stage = HanFuStage.BoardChildren, Board = m }, PendingMovementContinuation = new(f.OwnerSeat, 0, null) });
        CardMovementRecord? movement = null;
        _coreProgramAtomicCardMovesOperations.MoveProgramCardsFromMultipleSources([m.CardId], destination, new(ShuziBoardReason),
            afterPhysicalRecords: (_, records) => movement = records.Single(), disclosure: disclosure);
        if (movement is null || movement.CardId != m.CardId || movement.From != m.From || movement.To != destination ||
            movement.Reason.Value != ShuziBoardReason)
            throw new InvalidOperationException("Shuzi did not deliver its original board card.");
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new HanFuMaterialPaidEvent(f.Id, HanFuStage.BoardChildren, 0, m, movement.To, movement.Sequence));
        if (!concealedEquipment && slot is { } occupiedSlot)
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(
                new EquipmentChangedEvent(f.Id, r.TargetSeat, occupiedSlot, card.Id, card.Kind, ReplacedCardId: null));
        RecordHanFuMovement(f.Id, HanFuStage.BoardChildren, ShuziBoardReason, before, 1);
    }
}
