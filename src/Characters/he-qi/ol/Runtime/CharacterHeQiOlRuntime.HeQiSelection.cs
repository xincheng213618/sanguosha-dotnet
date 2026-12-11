#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterHeQiOlRuntime
{
    int IHeQiSelectionQueries.CountUnoccupiedEquipmentSlots(int seat) =>
        _coreFieldEquipmentOperations.CountUnoccupiedEquipmentSlots(_coreMatchParticipantsPlayersAccess._players[seat]);
}
