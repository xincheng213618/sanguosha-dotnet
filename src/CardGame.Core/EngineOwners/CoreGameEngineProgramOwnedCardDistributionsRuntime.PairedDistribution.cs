#nullable enable

namespace CardGame.Core.EngineOwners;

internal sealed partial class CoreGameEngineProgramOwnedCardDistributionsRuntime
{
    private void AssignPairedDistribution(ProgramSkillFrame frame, ProgramOwnedCardDistribution distribution,
        int cardId, CardLocation from, int targetSeat, CardMoveReason reason)
    {
        var source = _coreProgramLifecycleOperations.GetProgramCardSet(frame, distribution.SourceBind);
        if (!source.CardIds.Zip(source.SourceLocations).Any(pair => pair.First == cardId && pair.Second == from) ||
            !frame.SelectedCardIds.Contains(cardId) || distribution.GivenCardIds.Contains(cardId) ||
            !frame.SelectedTargetSeats.Contains(targetSeat) || distribution.TargetSeats.Contains(targetSeat))
            throw new InvalidOperationException("Paired distribution requires an unmatched original card in its captured zone and an unmatched original target.");

        _coreNativePromptBoundaryOperations.ClearPendingDecision();
        distribution = distribution with
        {
            GivenCardIds = Array.AsReadOnly(distribution.GivenCardIds.Append(cardId).ToArray()),
            TargetSeats = Array.AsReadOnly(distribution.TargetSeats.Append(targetSeat).ToArray())
        };
        frame = frame with { OwnedCardDistribution = distribution };
        _coreRuntimeOperations.ReplaceRuntimeTop(frame);
        if (distribution.GivenCardIds.Count < distribution.RequiredCount)
            PublishProgramOwnedCardDistribution(frame, reason);
        else
            DeliverPairedDistribution(frame, distribution, reason);
    }

    private void DeliverPairedDistribution(ProgramSkillFrame frame, ProgramOwnedCardDistribution distribution,
        CardMoveReason reason)
    {
        var source = _coreProgramLifecycleOperations.GetProgramCardSet(frame, distribution.SourceBind);
        if (distribution.GivenCardIds.Count != distribution.RequiredCount || distribution.TargetSeats.Count != distribution.RequiredCount ||
            !distribution.GivenCardIds.Order().SequenceEqual(frame.SelectedCardIds.Order()) ||
            !distribution.TargetSeats.Order().SequenceEqual(frame.SelectedTargetSeats.Order()))
            throw new InvalidOperationException("Paired distribution lost the original complete card and target sets.");

        var originalLocations = source.CardIds.Zip(source.SourceLocations).ToDictionary(pair => pair.First, pair => pair.Second);
        var pairs = distribution.GivenCardIds.Zip(distribution.TargetSeats, (id, seat) =>
            (Id: id, From: originalLocations[id], Seat: seat, To: CardLocation.Hand(seat))).ToArray();
        var legalTargets = _coreProgramLifecycleOperations.GetProgramTargetSeats(frame.OwnerSeat, distribution.TargetKind);
        if (pairs.Any(pair => _cardZonesOperations._cardZones.GetLocation(pair.Id) != pair.From) ||
            distribution.TargetSeats.Any(seat => !legalTargets.Contains(seat)))
        {
            _coreRuntimeOperations.ReplaceRuntimeTop(frame with { OwnedCardDistribution = null });
            _coreProgramLifecycleOperations.SetProgramCardSet(frame.Id, distribution.ResultBind!, [], source.Visibility, []);
            _coreRuntimeOperations.AdvanceRuntimeProgram(frame.Id);
            return;
        }

        _coreRuntimeOperations.ReplaceRuntimeTop(frame with
        {
            OwnedCardDistribution = null,
            PendingMovementContinuation = new(frame.OwnerSeat, 0, null)
        });
        var delivered = new List<(int Id, CardLocation To)>();
        var disclosure = source.Visibility == SkillProgramCardSetVisibility.Public
            ? CardMovementDisclosure.FaceUp : CardMovementDisclosure.FaceDown;
        foreach (var pair in pairs)
            _coreHappyWeiYanGainDestinationsOperations.MoveNativeGivenCards(frame.Id, frame.OwnerSeat, pair.Seat,
                [pair.Id], reason, settlement =>
                {
                    if (settlement.Movements.Any(movement => movement.CardId == pair.Id && movement.From == pair.From && movement.To == pair.To))
                        delivered.Add((pair.Id, pair.To));
                }, disclosure);

        _coreProgramLifecycleOperations.SetProgramCardSet(frame.Id, distribution.ResultBind!,
            delivered.Select(pair => pair.Id).ToArray(), source.Visibility, delivered.Select(pair => pair.To).ToArray());
        if (!_coreCardMovementProgramsOperations.TryBeginCardsMovedProgramWindow())
            _coreRuntimeOperations.ReturnRuntimeProgramMovement(frame.Id);
    }
}
