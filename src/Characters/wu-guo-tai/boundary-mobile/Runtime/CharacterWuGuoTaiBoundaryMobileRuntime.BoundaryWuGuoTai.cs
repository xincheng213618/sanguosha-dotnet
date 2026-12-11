#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterWuGuoTaiBoundaryMobileRuntime
{
    bool IBoundaryWuGuoTaiQueries.CanExchange(int owner, int first, int second) => IsBoundaryWuGuoTaiGanluPair(owner, first, second);
    internal bool IsBoundaryWuGuoTaiGanluPair(int ownerSeat, int firstSeat, int secondSeat)
    {
        if (!_coreTableSeatQueriesOperations.IsValidPlayerSeat(ownerSeat) || !_coreTableSeatQueriesOperations.IsValidPlayerSeat(firstSeat) || !_coreTableSeatQueriesOperations.IsValidPlayerSeat(secondSeat) || firstSeat == secondSeat || !_coreMatchParticipantsPlayersAccess._players[ownerSeat].IsAlive || !_coreMatchParticipantsPlayersAccess._players[firstSeat].IsAlive || !_coreMatchParticipantsPlayersAccess._players[secondSeat].IsAlive)
            return false;
        return firstSeat == ownerSeat || secondSeat == ownerSeat || Math.Abs(_corePhysicalOwnedCardQueriesOperations.GetEquipment2(firstSeat).Count - _corePhysicalOwnedCardQueriesOperations.GetEquipment2(secondSeat).Count) <= Math.Max(0, _coreMatchParticipantsPlayersAccess._players[ownerSeat].MaxHp - _coreMatchParticipantsPlayersAccess._players[ownerSeat].Hp);
    }

    internal int? BoundaryWuGuoTaiBuyiDiscardActor(ProgramSkillFrame frame, string bind, IReadOnlyList<int> ids, IReadOnlyList<CardLocation> locations)
    {
        if (frame.SkillId is not (BoundaryWuGuoTaiMobile.Buyi or "card:anniversary-jie-buyi") ||
            bind != "nonbasic" || frame.SelectedTargetSeats is not [var holder] ||
            frame.WindowContext is not { Window: SkillProgramTriggerWindow.DyingEntering, TargetSeat: var target } ||
            target != holder)
            return null;

        var program = _contentRegistryOperations._contentRegistry.GetSkill(frame.SkillId).Program!;
        var filter = ProgramInstructionResolver.Default.Resolve(frame, program).GetPausedInstruction(frame.InstructionIndex).Effect;
        if (filter is not { Op: SkillProgramEffectOp.FilterBoundCards, SourceBind: "revealed", ResultBind: "nonbasic",
                CardCategories: [SkillProgramCardCategory.Trick, SkillProgramCardCategory.Equipment] } ||
            frame.CardSetBindings.SingleOrDefault(binding => binding.Name == "revealed") is not { } reveal ||
            ids.Count != locations.Count || ids.Count > 1)
            return null;
        if (ids.Count == 1 && (locations[0] != CardLocation.Hand(holder) || !reveal.CardIds.Contains(ids[0]) ||
                !reveal.SourceLocations.Contains(locations[0]) || _cardZonesOperations._cardZones.GetLocation(ids[0]) != locations[0] ||
                CardUseCategoryCatalog.Get(_coreAdvancedLifecycleOperations.GetAdvancedCard(ids[0]).Kind) == CardUseCategories.Basic))
            return null;

        return holder;
    }
}
