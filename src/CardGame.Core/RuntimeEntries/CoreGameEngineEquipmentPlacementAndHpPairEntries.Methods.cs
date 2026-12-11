#nullable enable
namespace CardGame.Core.RuntimeEntries;
internal sealed partial class CoreGameEngineEquipmentPlacementAndHpPairEntries
{
    internal bool CanPlaceActivationEquipment(int ownerSeat, int targetSeat, int cardId) => _resolve().CanPlaceActivationEquipment(ownerSeat, targetSeat, cardId);
    internal bool CanPlaceOwnedEquipment(int ownerSeat, int targetSeat, Card card, CardLocation source) => _resolve().CanPlaceOwnedEquipment(ownerSeat, targetSeat, card, source);
    internal bool CanTransferOwnedEquipmentToSlot(int ownerSeat, int targetSeat, Card card, CardLocation source, CardMoveReason reason) => _resolve().CanTransferOwnedEquipmentToSlot(ownerSeat, targetSeat, card, source, reason);
    internal bool CanTransferFieldCardToEquipmentSlot(Card card, CardLocation source, int recipient, CardMoveReason reason) =>
        _resolve().CanTransferFieldCardToEquipmentSlot(card, source, recipient, reason);
    internal bool CanTransferOwnedEquipmentToFreeSlot(Card card, CardLocation source, int recipient, CardMoveReason reason) =>
        _resolve().CanTransferOwnedEquipmentToFreeSlot(card, source, recipient, reason);
    internal CardMovementDisclosure FieldEquipmentTransferDisclosure(Card card) => _resolve().FieldEquipmentTransferDisclosure(card);
    internal void FreezeProgramSelectedHpPair(ProgramSkillFrame frame) => _resolve().FreezeProgramSelectedHpPair(frame);
    internal SkillProgramStepOutcome PlaceProgramSelectedEquipment(ProgramSkillFrame frame, int targetSeat, string bind) => _resolve().PlaceProgramSelectedEquipment(frame, targetSeat, bind);
}
