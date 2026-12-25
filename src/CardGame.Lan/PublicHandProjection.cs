using System.Collections.ObjectModel;
using System.Text.Json.Serialization;
using CardGame.Core;
using CardGame.Presentation;

namespace CardGame.Lan;

/// <summary>A publicly known printed face, without an entity ID, hand index or private marks.</summary>
public sealed record LanPublicHandCard(CardKind Kind, Suit Suit, string DisplayName,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Rank = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RankText = null);

/// <summary>
/// A room remembers only faces it has positively announced. The keys below are
/// public reveal IDs for deduplication, never looked up in anyone's actual hand.
/// A fresh room starts empty, independently of the cue history and player saves.
/// </summary>
internal sealed class PublicHandProjection
{
    private readonly Dictionary<int, Dictionary<int, LanPublicHandCard>> _shown = [];
    private int _movementCursor;

    internal void Forget(int seat) => _shown.Remove(seat);

    private static LanPublicHandCard? Printed(CardSnapshot card) =>
        card is { Id: > 0, IsBone: false, Rank: >= 1 and <= 13, Suit: Suit.Spade or Suit.Heart or Suit.Club or Suit.Diamond }
            && Enum.IsDefined(card.Kind)
            ? new(card.Kind, card.Suit, card.DisplayName, card.Rank, card.RankText)
            : null;

    private void Remember(int seat, int publicId, LanPublicHandCard face)
    {
        if (!_shown.TryGetValue(seat, out var cards)) _shown.Add(seat, cards = []);
        if (face.Rank is null && cards.TryGetValue(publicId, out var earlier) &&
            earlier.Kind == face.Kind && earlier.Suit == face.Suit) return;
        cards[publicId] = face;
    }

    // Only the public play carries the printed face. Match a sole ordinary
    // payment in its committed revision using the owner, zone and action type;
    // do not inspect hand-movement IDs or try to decode virtual materials.
    private static CardSnapshot? PublicPayment(EventEnvelope[] events, int index, int seat, CardMoveReason reason)
    {
        var type = reason == CardMoveReasons.Use || reason == CardMoveReasons.EquipmentUse ||
            reason == CardMoveReasons.IronChainUse ? CardActionType.Use :
            reason == CardMoveReasons.Respond || reason == CardMoveReasons.Nullification ? CardActionType.Response :
            (CardActionType?)null;
        if (type is null) return null;
        var revision = events[index].Revision;
        var first = index;
        while (first > 0 && events[first - 1].Revision == revision) first--;
        CardKind? accepted = null;
        CardSnapshot? face = null;
        for (var i = first; i < events.Length && events[i].Revision == revision; i++)
        {
            switch (events[i].Payload)
            {
                case CardMovedEvent { From: { Zone: CardZoneKind.Hand, OwnerSeat: { } owner } } when owner == seat && i != index:
                    return null;
                case CardActionAcceptedEvent { Action: var action } when action.ActorSeat == seat || action.ProviderSeat == seat:
                    if (accepted.HasValue || action.Type != type || action.ProviderSeat != seat || action.ActorSeat != seat ||
                        action.ConversionChain.Count != 0 || action.PhysicalCards is not [var material] ||
                        material.From != CardLocation.Hand(seat) || material.CardKind != action.EffectiveKind)
                        return null;
                    accepted = action.EffectiveKind;
                    break;
                case CardUseDeclaredEvent use when use.SourceSeat == seat:
                    if (face is not null || type != CardActionType.Use || use.PublicCard is not { } used ||
                        used.Kind != use.CardKind || used.Id != use.CardId) return null;
                    face = used;
                    break;
                case CardRespondedEvent response when response.ResponderSeat == seat:
                    if (face is not null || type != CardActionType.Response || response.PublicCard is not { } played ||
                        played.Kind != response.EffectiveCardKind || played.Id != response.CardId ||
                        (reason == CardMoveReasons.Nullification) != (played.Kind == CardKind.Nullification)) return null;
                    face = played;
                    break;
            }
        }
        return face is not null && accepted == face.Kind && Printed(face) is not null ? face : null;
    }

    private void Depart(EventEnvelope[] events, int index, int seat, CardMovedEvent move)
    {
        if (!_shown.TryGetValue(seat, out var cards)) return;
        if (move.To.Zone != CardZoneKind.Processing || PublicPayment(events, index, seat, move.Reason) is not { } played)
        {
            Forget(seat);
            return;
        }
        // Remove at most one matching face, preferring a fully known copy.
        if (!cards.Remove(played.Id))
        {
            var matching = cards.Where(pair => pair.Value.Kind == played.Kind && pair.Value.Suit == played.Suit &&
                (!pair.Value.Rank.HasValue || pair.Value.Rank == played.Rank));
            var copy = matching.OrderByDescending(pair => pair.Value.Rank.HasValue).FirstOrDefault();
            if (copy.Key > 0) cards.Remove(copy.Key);
        }
        if (cards.Count == 0) Forget(seat);
    }

    private void ObserveExplicitShow(PublicCardRevealHistoryRecordedEvent witness, IGameEvent show)
    {
        // The BeforeEvent witness identifies the holder. The skill owner can
        // instead be the person who made another player show one of their cards.
        foreach (var fact in witness.Facts)
        {
            if (fact.Purpose != PublicCardRevealPurpose.Explicit) continue;
            var cards = show switch
            {
                ProgramCardsRevealedEvent skill when skill.FrameId == fact.RevealFrameId => skill.Cards,
                CardsRevealedEvent reveal when reveal.ResolutionId == fact.RevealFrameId => reveal.Cards,
                _ => null
            };
            if (cards?.FirstOrDefault(c => c.Id == fact.CardId) is { } card && Printed(card) is { } face)
                Remember(fact.OwnerSeat, card.Id, face);
        }
    }

    internal void Observe(EventEnvelope[] events, GameSnapshot view, List<BattleCue>? gains)
    {
        for (var position = 0; position < events.Length; position++)
        {
            var entry = events[position];
            switch (entry.Payload)
            {
                case GameStartedEvent:
                case CardMovedEvent shuffle when shuffle.Reason == CardMoveReasons.Reshuffle:
                    _shown.Clear();
                    break;
                case IdentityConcealmentStartedEvent conceal:
                    Forget(conceal.OwnerSeat);
                    break;
                case PlayerDiedEvent death:
                    Forget(death.VictimSeat);
                    break;
                case PublicCardRevealHistoryRecordedEvent witness when position + 1 < events.Length &&
                    events[position + 1].Revision == entry.Revision && events[position + 1].Sequence == entry.Sequence + 1:
                    ObserveExplicitShow(witness, events[position + 1].Payload);
                    break;
                case CardMovedEvent { From: { Zone: CardZoneKind.Hand, OwnerSeat: { } owner } } loss:
                    Depart(events, position, owner, loss);
                    break;
                case CardMovedEvent { From.Zone: CardZoneKind.Processing,
                        To: { Zone: CardZoneKind.Hand, OwnerSeat: { } recipient } } delivery when gains is { Count: > 0 }:
                    // A target can be destroyed or its acquisition replaced. Only the publicly
                    // announced card's actual delivery to the announced recipient qualifies.
                    var index = gains.FindIndex(gain => gain.TargetSeats[0] == recipient &&
                        gain.PublicCardId == delivery.CardId && gain.PublicCard!.Id == delivery.CardId &&
                        gain.PublicCard.Kind == delivery.CardKind && (gain.OriginZone switch
                        {
                            CardZoneKind.Processing => delivery.Reason == CardMoveReasons.HarvestPick && entry.Sequence < gain.Sequence,
                            CardZoneKind.Equipment => delivery.Reason == CardMoveReasons.SnatchFinished && entry.Sequence > gain.Sequence,
                            CardZoneKind.Judgment => delivery.Reason == CardMoveReasons.SnatchJudgmentFinished && entry.Sequence > gain.Sequence,
                            _ => false
                        }));
                    if (index < 0) break;
                    var card = gains[index].PublicCard!;
                    gains.RemoveAt(index);
                    if (Printed(card) is { } face) Remember(recipient, card.Id, face);
                    break;
                case FireAttackCardRevealedEvent { CardId: > 0, Suit: Suit.Spade or Suit.Heart or Suit.Club or Suit.Diamond }
                        reveal when Enum.IsDefined(reveal.CardKind):
                    var shown = view.PublicRevealedCards.FirstOrDefault(c => c.Id == reveal.CardId &&
                        c.Kind == reveal.CardKind && c.Suit == reveal.Suit && !c.IsBone);
                    // A reveal resolved in this same batch may have no public rank.
                    Remember(reveal.TargetSeat, reveal.CardId, shown is not null && Printed(shown) is { } full ? full :
                        new(reveal.CardKind, reveal.Suit, CardCatalog.Get(reveal.CardKind).DisplayName));
                    break;
            }
        }
        foreach (var player in view.Players)
            if (!player.IsAlive || player.IdentityConcealed || player.HandCount <= 0 ||
                _shown.TryGetValue(player.Seat, out var cards) && cards.Count > player.HandCount)
                Forget(player.Seat);
    }

    // Certain face-down reservations suppress CardMovedEvent, even in a batch
    // with no net count change. Check only departure counts for this new slice
    // of the host's ledger. Never inspect the ID, face or destination of a loss.
    internal void CheckDepartures(EventEnvelope[] events, IReadOnlyList<CardMovementRecord> movements)
    {
        int start = _movementCursor;
        _movementCursor = movements.Count;
        if (start > _movementCursor) _shown.Clear();
        if (_shown.Count == 0) return;
        var counts = new Dictionary<int, int>();
        for (var i = start; i < _movementCursor; i++)
            if (movements[i].From is { Zone: CardZoneKind.Hand, OwnerSeat: { } owner })
                counts[owner] = counts.GetValueOrDefault(owner) + 1;
        foreach (var entry in events)
            if (entry.Payload is CardMovedEvent { From: { Zone: CardZoneKind.Hand, OwnerSeat: { } owner } })
                counts[owner] = counts.GetValueOrDefault(owner) - 1;
        foreach (var (seat, delta) in counts)
            if (delta != 0) Forget(seat);
    }

    internal IReadOnlyDictionary<int, IReadOnlyList<LanPublicHandCard>>? ForViewer(GameSnapshot? view)
    {
        if (view is null || view.Status is EngineStatus.NotStarted or EngineStatus.Completed or EngineStatus.Faulted)
            return null;
        Dictionary<int, IReadOnlyList<LanPublicHandCard>>? result = null;
        foreach (var player in view.Players)
        {
            if (player.Seat == view.HumanSeat || !player.IsAlive || player.IdentityConcealed ||
                player.ViewerCanUseHand || player.HandCount <= player.Hand.Count) continue;
            _shown.TryGetValue(player.Seat, out var known);
            // Skill-specific public hand cards are visible only while the current
            // viewer's projection explicitly attests to their owner.
            Dictionary<int, LanPublicHandCard>? current = null;
            foreach (var card in view.PublicRevealedCards)
                if (card.PublicHandOwnerSeat == player.Seat && Printed(card) is { } face)
                    (current ??= known is null ? [] : new(known))[card.Id] = face;
            current ??= known;
            if (current is null || current.Count == 0 || current.Count > player.HandCount) continue;
            (result ??= [])[player.Seat] = Array.AsReadOnly(current.Values.ToArray());
        }
        return result is null ? null : new ReadOnlyDictionary<int, IReadOnlyList<LanPublicHandCard>>(result);
    }
}
