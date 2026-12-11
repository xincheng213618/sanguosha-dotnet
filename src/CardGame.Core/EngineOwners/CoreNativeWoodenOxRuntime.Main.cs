#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreNativeWoodenOxRuntime
{
    internal bool CanTransferWoodenOx(CharacterState actor, Card woodenOx, CharacterState recipient) =>
        _coreEquipmentPlacementOperations.CanTransferOwnedEquipmentToFreeSlot(
            woodenOx, CardLocation.Equipment(actor.Seat), recipient.Seat, CardMoveReasons.WoodenOxTransfer) &&
        _corePhysicalOwnedCardQueriesOperations.GetEquipment(recipient)
            .All(card => _coreFieldEquipmentOperations.FieldEquipmentSlot(card) != EquipmentSlot.Treasure);

    internal void ResolveWoodenOx(CharacterState actor, int storedCardId, int targetSeat)
    {
        var storedCard = _corePhysicalOwnedCardQueriesOperations.GetHand(actor).Single(card => card.Id == storedCardId);
        _corePhysicalMovementFacadesOperations.MoveCard(storedCard, CardLocation.Hand(actor.Seat), CardLocation.WoodenOxGrain(actor.Seat), CardMoveReasons.WoodenOxStore, disclosure: CardMovementDisclosure.FaceDown);
        _coreCurrentTurnStatisticsWoodenOxUsedThisTurnAccess._woodenOxUsedThisTurn = true;
        _coreMatchLogOperations.AddLog("EquipmentEffect", $"{(actor.Name)} 将一张手牌扣置于【木牛流马】下。", actor.Seat);
        if (targetSeat < 0)
        {
            return;
        }

        var recipient = _coreMatchParticipantsPlayersAccess._players[targetSeat];
        var woodenOx = _coreFieldEquipmentOperations.GetEquipmentWithPrintedEffects(actor)
            .SingleOrDefault(card => card.Kind == CardKind.WoodenOx);
        if (woodenOx is null || !CanTransferWoodenOx(actor, woodenOx, recipient))
            return;

        _corePhysicalMovementFacadesOperations.MoveCard(woodenOx, CardLocation.Equipment(actor.Seat), CardLocation.Equipment(targetSeat), CardMoveReasons.WoodenOxTransfer);
        _coreMatchLogOperations.AddLog("EquipmentEffect", $"{actor.Name} 将【木牛流马】移动给 {recipient.Name}。", actor.Seat);
    }
}
