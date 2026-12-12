using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed record HandBottomExchange(long Batch, int SuitCount, IReadOnlyList<MaterialUseEntry> Entries);

internal interface IHandBottomExchanges : IProgramRuntimeOperations
{
    void Exchange(ProgramSkillFrame frame, int holder, IReadOnlyList<MaterialUseEntry> selection,
        CardMoveReason reason, Action<HandBottomExchange> committed);
}

// The new bottom has the order selected by the holder/chooser, bottom first.
// Commit the two directions as a single batch before either player can react.
[ProgramRuntimeModule, ProgramCapability]
internal sealed class HandBottomExchanges(ICardZoneQueries zones, ICardZoneEntryQueries entries,
    IKernelCardZoneStoreAccess store, CoreGameEngineProgramAtomicCardMovesEntries movements) : IHandBottomExchanges
{
    public void Exchange(ProgramSkillFrame frame, int holder, IReadOnlyList<MaterialUseEntry> selection,
        CardMoveReason reason, Action<HandBottomExchange> committed)
    {
        var hand = CardLocation.Hand(holder);
        var deck = CardLocation.DrawPile;
        var given = selection.Select(c => c.CardId).ToArray();
        var taken = zones.CardsAt(deck).Take(given.Length).ToArray();
        if (given.Length == 0 || given.Distinct().Count() != given.Length || taken.Length != given.Length ||
            selection.Any(c => c.Source != hand || entries.CurrentEntry(hand, c.CardId) != c.Entry))
            throw new InvalidOperationException("A bottom exchange requires equal original hand and deck entries.");
        var suits = zones.CardsAt(hand).Where(c => given.Contains(c.Id)).Concat(taken)
            .Select(c => c.Suit).Where(s => s != Suit.None).Distinct().Count();
        int[] ids = [.. given, .. taken.Select(c => c.Id)];
        movements.MoveProgramCardsFromMultipleSources(ids, deck, reason, (batch, records) =>
        {
            // Keep any redirected gains out of the permission. Moving to the bottom
            // changes only the position of a new entry, never its movement sequence.
            var actual = records.Where(m => m.From == hand && m.To == deck || m.From == deck && m.To == hand)
                .Select(m => new MaterialUseEntry(m.CardId, m.To, m.Sequence)).ToArray();
            var bottom = given.Where(id => actual.Any(m => m.CardId == id && m.Source == deck)).ToArray();
            var current = zones.CardsAt(deck).Reverse().Select(c => c.Id).ToArray();
            store._cardZones.ReorderDrawPileTop(current, current.Where(id => !bottom.Contains(id)).ToArray(), bottom);
            committed(new(batch, suits, Array.AsReadOnly(actual)));
        }, (_, from) => from == deck ? hand : deck, disclosure: CardMovementDisclosure.FaceDown,
            producerFrameId: frame.Id);
    }
}
