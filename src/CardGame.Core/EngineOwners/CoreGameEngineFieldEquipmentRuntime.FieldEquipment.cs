#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreGameEngineFieldEquipmentRuntime
{
    internal FieldEquipmentRepresentation? GetFieldEquipmentRepresentation(Card card) =>
        pipelineHooks._programPipelineHooks.GetFieldEquipmentRepresentation(card.Id) is { } representation &&
        representation.PrintedKind == card.Kind
            ? representation : null;

    internal EquipmentSlot FieldEquipmentSlot(Card card) =>
        GetFieldEquipmentRepresentation(card)?.OccupiedSlot ?? _coreEquipmentContentOperations.EquipmentRules.Get(card.Kind).Slot;

    internal bool IsEquipmentSlotOccupied(int seat, EquipmentSlot slot, int? excludedEquipmentId = null) =>
        cards.CardsAt(CardLocation.Equipment(seat))
            .Any(card => card.Id != excludedEquipmentId && FieldEquipmentSlot(card) == slot);

    internal int CountUnoccupiedEquipmentSlots(CharacterState owner)
    {
        var occupants = cards.CardsAt(CardLocation.Equipment(owner.Seat)).ToLookup(FieldEquipmentSlot);
        return Enum.GetValues<EquipmentSlot>().Sum(slot =>
            Math.Max(0, owner.EquipmentSlotCapacity(slot) - occupants[slot].Count()));
    }

    internal IReadOnlyList<Card> GetEquipmentWithPrintedEffects(CharacterState player) =>
        player.SkillGrants.ArePrintedEquipmentEffectsSuppressed ? [] : cards.CardsAt(CardLocation.Equipment(player.Seat))
            .Where(card => pipelineHooks._programPipelineHooks.GetFieldEquipmentRepresentation(card.Id) is null).ToArray();
}
