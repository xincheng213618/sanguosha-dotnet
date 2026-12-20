using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

/// <summary>Physical equipment provenance and lifetime. Skills only declare its source policy.</summary>
[ProgramRuntimeModule]
internal sealed class GeneratedEquipmentRuntime(ICardZoneQueries cards, ICardMovementHistoryQueries history,
    IProgramTurnQueries turn, DeferredRuntime<CoreGameEngineEquipmentContentRuntime> rules,
    CorePhysicalMovementFacadesEntries movement,
    INativeMaterialClaims materialClaims)
{
    internal const string DestroyReason = "equipment.lifetime.destroy";
    internal const string DestroyedThisTurn = "equipment.destroyedThisTurn";
    internal static bool IsNumberFact(string? name) => name == DestroyedThisTurn;
    internal Card Card(int id) => cards.CardsAt(cards.GetLocation(id)).Single(c => c.Id == id);

    internal CardLocation Normalize(Card card, CardLocation from, CardLocation to) => card.EquipmentOrigin is not { } origin ? to :
        rules.Value.EquipmentRules.NormalizeDestination(new(card, from, to, origin,
            history.Read().Any(m => m.CardId == card.Id),
            history.Read().Any(m => m.CardId == card.Id && m.Reason.Value == DestroyReason)));

    private bool DestroysOnDiscard(Card card) =>
        card.EquipmentOrigin is { } origin &&
        rules.Value.EquipmentRules.DestinationPolicies.TryGetValue(origin.SourceId, out var policy) &&
        policy.DestroysOnArrival(CardLocation.DiscardPile);

    internal bool IsDiscardDestruction(CardMovementRecord discard, CardMovementRecord destruction) =>
        discard.To == CardLocation.DiscardPile && destruction.From == discard.To &&
        destruction.To == CardLocation.OutsideGame && destruction.Reason.Value == DestroyReason &&
        destruction.CardId == discard.CardId && destruction.CardKind == discard.CardKind &&
        destruction.Sequence == discard.Sequence + 1 && destruction.TurnNumber == discard.TurnNumber &&
        DestroysOnDiscard(Card(discard.CardId));

    internal void DestroyOnEntry(CardMovementRecord fact)
    {
        if (fact.To != CardLocation.DiscardPile) return;
        var card = Card(fact.CardId);
        if (!DestroysOnDiscard(card) || cards.GetLocation(card.Id) != fact.To) return;
        movement.MoveCard(card, fact.To, CardLocation.OutsideGame, new(DestroyReason), beforeFact: destroyed =>
        {
            if (destroyed.From != CardLocation.DiscardPile || destroyed.To != CardLocation.OutsideGame ||
                destroyed.Reason.Value != DestroyReason) return;
            materialClaims.CaptureRetirement(destroyed);
        });
    }

    internal void CaptureNativeMaterialDeparture(CardMovementRecord fact)
    {
        if (IsDirectDestruction(fact)) materialClaims.CaptureRetirement(fact);
    }

    // Direct destruction keeps the original reason (including a recast). Both the
    // material retirement and the payment check must use the same source policy.
    private bool IsDirectDestruction(CardMovementRecord fact) =>
        fact.From.Zone == CardZoneKind.Equipment && fact.To == CardLocation.OutsideGame &&
        Card(fact.CardId) is { EquipmentOrigin: { } origin } card && origin.CardId == card.Id &&
        card.Kind == fact.CardKind &&
        rules.Value.EquipmentRules.DestinationPolicies.TryGetValue(origin.SourceId, out var policy) &&
        policy.DestroyOnEquipmentExit && policy.AcceptsKind(card.Kind);

    internal bool IsDestroyedMaterial(CardMovementRecord m)
    {
        if (m.To != CardLocation.OutsideGame) return false;
        if (m.Reason.Value == DestroyReason) return Card(m.CardId).EquipmentOrigin is not null;
        var journal = history.Read();
        return m.Sequence > 0 && m.Sequence <= journal.Count && journal[m.Sequence - 1] == m && IsDirectDestruction(m);
    }

    internal bool WasDestroyed(int cardId, CardLocation from, CardLocation to)
    {
        if (to != CardLocation.OutsideGame || Card(cardId).EquipmentOrigin is null) return false;
        var destroyed = history.Last(m => m.CardId == cardId && IsDestroyedMaterial(m));
        return destroyed is not null && (destroyed.From == from || destroyed.From == CardLocation.DiscardPile &&
            history.Last(m => m.CardId == cardId && m.Sequence < destroyed.Sequence &&
                m.To == CardLocation.DiscardPile)?.From == from);
    }

    // Both records are existing public physical facts. Batch identity makes a simultaneous
    // multi-card discard one occurrence, while independent replacement discards stack.
    internal int DestroyedBatches(ProgramSkillFrame frame)
    {
        var movements = history.Read();
        var lost = movements.Where(m => m.TurnNumber == turn.TurnNumber && IsDestroyedMaterial(m) &&
            Card(m.CardId).EquipmentOrigin is { } origin && origin.InitialOwnerSeat == frame.OwnerSeat &&
            origin.IssuingSkillId == frame.SkillId).ToArray();
        return lost.Select(m => m.From.Zone == CardZoneKind.Equipment ? m :
                movements.Last(p => p.Sequence < m.Sequence && p.CardId == m.CardId && p.To == CardLocation.DiscardPile))
            .Select(m => m.BatchId == 0 ? m.Sequence : m.BatchId).Distinct().Count();
    }
}
