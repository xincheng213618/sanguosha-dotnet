#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreGameEnginePindianPoliciesRuntime
{
    internal bool CanOfferPindianTopChoice(CharacterState owner) => (_cardZonesOperations._cardZones.Count(CardLocation.DrawPile) > 0 || _cardZonesOperations._cardZones.Count(CardLocation.DiscardPile) > 0) && _coreProgramCardPoliciesOperations.CardPolicies(owner, SkillProgramCardPolicyKind.PindianTopCardChoice).Any();
    internal int EffectivePindianRank(CharacterState owner, Card card)
    {
        var rank = _coreProgramCardPoliciesOperations.CardPolicies(owner, SkillProgramCardPolicyKind.PindianRankBySuit).Where(binding => binding.Policy.InputSuit == _coreNativeCardAppearanceOperations.EffectiveSuit(owner, card)).Select(binding => binding.Policy.Value).DefaultIfEmpty(_coreAlcoholIdentityPoliciesOperations.EffectiveOwnedCardRank(owner, card)).Max();
        // Several policy nodes on one enabled instance still describe one bonus.
        // Recompute from the real face/identity each time, never from a prior result.
        foreach (var instance in _coreProgramCardPoliciesOperations.CardPolicies(owner, SkillProgramCardPolicyKind.PindianRankBonus).GroupBy(binding => (binding.Source.SkillId, binding.Source.SkillInstanceId)))
            rank = (int)Math.Min(13L, (long)rank + instance.Max(binding => binding.Policy.Value));
        rank = (int)Math.Min(13L, (long)rank + _characterCuiLieAnniversaryOperations.AnniversaryCuiLiePindianBonus(owner.Seat));
        return rank;
    }

    internal bool HasCurrentPindianSourceCard(PindianFrame frame)
    {
        if (frame.WuLuKangContest is { SourcesReady: true } contest)
            return contest.Assignments[0].CardId > 0 &&
                _cardZonesOperations._cardZones.GetLocation(contest.Assignments[0].CardId) ==
                _characterLuKangWumiaoOperations.WuLuKangAssignedLocation(frame, frame.SourceSeat);
        var source = _coreMatchParticipantsPlayersAccess._players[frame.SourceSeat];
        if (frame.SourceCardId == 0 && _pindianPolicyQueries.CanDiscardForPindian(source.Seat))
            return true;
        if (frame.OwnedPileSource is not null)
            return _characterGuanHaiOlOperations.IsGuanHaiPindianSource(frame, false);
        return frame.SourceUsesDrawPileTop
            ? HoldsPindianSourceTop(frame)
            : _corePhysicalOwnedCardQueriesOperations.GetHand(source).Any(card => card.Id == frame.SourceCardId);
    }

    private bool HoldsPindianSourceTop(PindianFrame frame) => frame.SourceCardId is { } id &&
        frame.SourceTopReservationSequence is { } entry && HoldsPindianTop(frame, new(id, entry));

    internal bool HoldsPindianTop(PindianFrame frame, PindianProcessingEntry entry) =>
        _zoneEntries.CurrentEntry(CardLocation.Processing, entry.CardId) == entry.EntrySequence &&
        !(frame.ParentProcessingCardIds ?? []).Contains(entry.CardId);

    internal (int CardId, int? ReservationSequence) ReserveOrReadPindianTop(CharacterState owner, bool reserve)
    {
        if (!CanOfferPindianTopChoice(owner) || !_corePhysicalDrawFacadesOperations.EnsureDrawPile())
            throw new InvalidOperationException("The optional Pindian top source is unavailable.");
        var card = _cardZonesOperations._cardZones.CardsAt(CardLocation.DrawPile).Last();
        var binding = _coreProgramCardPoliciesOperations.CardPolicies(owner, SkillProgramCardPolicyKind.PindianTopCardChoice).First();
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new PindianTopSourceChosenEvent(owner.Seat, new(binding.Source.SkillId, binding.Policy.Id, owner.Seat, binding.Source.SkillInstanceId), card.Id));
        _coreMatchLogOperations.AddLog("SkillTriggered", $"{(owner.Name)} 发动【{(_contentRegistryOperations._contentRegistry.GetSkill(binding.Source.SkillId).Name)}】，使用牌堆顶的牌拼点。", owner.Seat);
        return (card.Id, reserve ? ReservePindianTop(card, false) : null);
    }

    internal PindianProcessingEntry ReservePrivatePindianTop(int cardId)
    {
        var card = _cardZonesOperations._cardZones.CardsAt(CardLocation.DrawPile).Last();
        if (card.Id != cardId)
            throw new InvalidOperationException("Pindian lost the opponent's original draw-pile selection.");
        return new(card.Id, ReservePindianTop(card, true));
    }

    private int ReservePindianTop(Card card, bool hidden)
    {
        CardMovementRecord? reservation = null;
        _corePhysicalMovementFacadesOperations.MoveCard(card, CardLocation.DrawPile, CardLocation.Processing,
            hidden ? CoreGameEngineSimultaneousPindianSelectionsDefinitions.SimultaneousTopReservationReason
                : new CardMoveReason("pindian.reserve-top"), movement => reservation = movement,
            emitCardMovedEvents: !hidden, disclosure: hidden ? CardMovementDisclosure.FaceDown : default);
        if (reservation is not { From: var from, To: var to } || from != CardLocation.DrawPile || to != CardLocation.Processing)
            throw new InvalidOperationException("Pindian did not reserve its original draw-pile selection in Processing.");
        return reservation.Sequence;
    }

    internal PindianProcessingEntry RevealPindianMaterial(Card card, CardLocation from, long? reservationSequence)
    {
        if (from == CardLocation.Processing)
        {
            if (reservationSequence is not { } reserved || _zoneEntries.CurrentEntry(from, card.Id) != reserved)
                throw new InvalidOperationException("Pindian lost the original Processing reservation of its reveal material.");
            return new(card.Id, reserved);
        }

        int? entrySequence = null;
        _corePhysicalMovementFacadesOperations.MoveCard(card, from, CardLocation.Processing, CardMoveReasons.PindianReveal,
            movement =>
            {
                if (movement.To == CardLocation.Processing) entrySequence = movement.Sequence;
            });
        return new(card.Id, entrySequence ?? throw new InvalidOperationException("Pindian reveal did not deliver its original material."));
    }

    internal int[] CurrentPindianProcessingIds(PindianFrame frame)
    {
        if (frame.Result is not null)
            return _corePindianOperations.AvailablePindianCards(frame);
        if (frame.WuLuKangContest is not null)
            return _characterLuKangWumiaoOperations.WuLuKangHeldProcessing(frame).ToArray();
        int[] source = frame.SourceUsesDrawPileTop && frame.SourceCardId is { } id && HoldsPindianSourceTop(frame) ? [id] : [];
        return frame.Commitment?.OpponentReservation is { } opponent && HoldsPindianTop(frame, opponent)
            ? [.. source, opponent.CardId] : source;
    }
}
