#nullable enable
namespace CardGame.Core.RuntimeEntries;
internal sealed partial class CoreGameEngineFieldEquipmentEntries
{
    internal EquipmentSlot FieldEquipmentSlot(Card card) => _resolve().FieldEquipmentSlot(card);
    internal bool IsEquipmentSlotOccupied(int seat, EquipmentSlot slot, int? excludedEquipmentId = null) =>
        _resolve().IsEquipmentSlotOccupied(seat, slot, excludedEquipmentId);
    internal int CountUnoccupiedEquipmentSlots(CharacterState owner) => _resolve().CountUnoccupiedEquipmentSlots(owner);
    internal FieldEquipmentRepresentation? GetFieldEquipmentRepresentation(Card card) => _resolve().GetFieldEquipmentRepresentation(card);
    internal IReadOnlyList<Card> GetEquipmentWithPrintedEffects(CharacterState player) => _resolve().GetEquipmentWithPrintedEffects(player);
}
