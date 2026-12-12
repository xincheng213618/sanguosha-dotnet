#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreGameEngineProgramHandExchangesRuntime
{
    internal SkillProgramStepOutcome ExchangeProgramSelectedTargetHands(ProgramSkillFrame frame) => ExchangeProgramSelectedTargetHands(frame, _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id).SelectedTargetSeats);
    internal SkillProgramStepOutcome ExchangeProgramSelectedTargetHands(ProgramSkillFrame frame, IReadOnlyList<int> seats,
        CardMovementDisclosure disclosure = CardMovementDisclosure.Unspecified) =>
        Exchange(frame, seats, null, null, disclosure);

    internal SkillProgramStepOutcome ExchangeEqualHandCards(ProgramSkillFrame frame,
        int firstSeat, IReadOnlyList<int> firstIds, int secondSeat, IReadOnlyList<int> secondIds)
    {
        if (firstIds.Count == 0 || firstIds.Count != secondIds.Count)
            throw new InvalidOperationException("A partial hand exchange requires equal nonempty selections.");
        return Exchange(frame, [firstSeat, secondSeat], firstIds, secondIds, CardMovementDisclosure.FaceDown);
    }

    private SkillProgramStepOutcome Exchange(ProgramSkillFrame frame, IReadOnlyList<int> seats,
        IReadOnlyList<int>? firstIds, IReadOnlyList<int>? secondIds, CardMovementDisclosure disclosure)
    {
        var active = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
        if (active.SkillId != frame.SkillId || active.SkillInstanceId != frame.SkillInstanceId || active.OwnerSeat != frame.OwnerSeat || active.GameplayHash != frame.GameplayHash || seats.Count != 2 || seats[0] == seats[1] || !_coreTableSeatQueriesOperations.IsValidPlayerSeat(seats[0]) || !_coreTableSeatQueriesOperations.IsValidPlayerSeat(seats[1]))
            throw new InvalidOperationException("A hand exchange requires two distinct current program targets.");
        var first = _coreMatchParticipantsPlayersAccess._players[seats[0]];
        var second = _coreMatchParticipantsPlayersAccess._players[seats[1]];
        if (!_coreTableSeatQueriesOperations.IsValidPlayerSeat(first.Seat) || !_coreTableSeatQueriesOperations.IsValidPlayerSeat(second.Seat) || !first.IsAlive || !second.IsAlive)
            throw new InvalidOperationException("A hand exchange requires two living program targets.");
        // Resolve both snapshots before any card changes hands.
        Card[] SelectHand(CharacterState player, IReadOnlyList<int>? ids)
        {
            var hand = _corePhysicalOwnedCardQueriesOperations.GetHand(player);
            if (ids is null) return hand.OrderBy(card => card.Id).ToArray();
            var selected = hand.Where(card => ids.Contains(card.Id)).OrderBy(card => card.Id).ToArray();
            if (selected.Length != ids.Count)
                throw new InvalidOperationException("A hand exchange requires distinct current hand entries.");
            return selected;
        }

        var firstHand = SelectHand(first, firstIds);
        var secondHand = SelectHand(second, secondIds);
        if (firstHand.Length == 0 && secondHand.Length == 0)
        {
            _coreHalfHandPhaseDebtProgramsOperations.FinalizeDeferredHandExchange(frame.Id);
            return SkillProgramStepOutcome.Continue;
        }

        var reason = new CardMoveReason($"skill-program.{(frame.SkillId)}.exchange");
        _coreRuntimeOperations.ReplaceRuntimeTop(active with { PendingMovementContinuation = new ProgramMovementContinuation(frame.OwnerSeat, 0, null) });
        void Transfer(IEnumerable<Card> cards, int from, int to)
        {
            foreach (var card in cards)
            {
                _corePhysicalMovementFacadesOperations.MoveCard(card, CardLocation.Hand(from), CardLocation.Processing, reason, disclosure: disclosure);
                _corePhysicalMovementFacadesOperations.MoveCard(card, CardLocation.Processing, CardLocation.Hand(to), reason, disclosure: disclosure);
            }
        }

        Transfer(firstHand, first.Seat, second.Seat);
        Transfer(secondHand, second.Seat, first.Seat);

        _coreHalfHandPhaseDebtProgramsOperations.FinalizeDeferredHandExchange(frame.Id);
        if (!_coreCardMovementProgramsOperations.TryBeginCardsMovedProgramWindow())
            _coreRuntimeOperations.ReturnRuntimeProgramMovement(frame.Id);
        return SkillProgramStepOutcome.AwaitChild;
    }
}
