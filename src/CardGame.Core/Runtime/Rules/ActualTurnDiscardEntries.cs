using System.Collections.Immutable;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal readonly record struct ActualTurnDiscardEntry(int CardId, int Sequence, int? OwnerSeat, Suit EffectiveSuit);
internal readonly record struct ProcessingCardOrigin(int OwnerSeat, Suit EffectiveSuit);

public sealed partial class SkillProgramTrigger
{
    // An unrestricted personal suit observer includes a card used or played
    // through Processing. True discard requests retain their stricter source rules.
    internal bool ObservesOwnedDiscardEntries => Window == SkillProgramTriggerWindow.DiscardPileReceived &&
        DiscardOwnerScope == SkillProgramDiscardOwnerScope.Own && MovementOccurrence == SkillProgramMovementOccurrence.PerBatch &&
        !MovementDiscardOnly && SourceZones.Count == 0 && Suits.Count > 0 &&
        CardKinds.Count == 0 && CardCategories.Count == 0;
}

public sealed partial record ActualTurnProgression
{
    internal ImmutableDictionary<int, ActualTurnDiscardEntry>? DiscardEntries { get; init; }
    internal ImmutableDictionary<int, ProcessingCardOrigin>? ProcessingOrigins { get; init; }
}

public sealed partial record CardMovementRecord
{
    // A discard observer sees the actual entry even if an earlier observer took the card.
    internal ActualTurnDiscardEntry? DiscardEntry { get; init; }
}

internal interface IActualTurnDiscardEntries : IProgramSelectionQuery
{
    IReadOnlyList<ActualTurnDiscardEntry> Current();
    bool IsCurrent(int cardId, long sequence);
}

internal interface IActualTurnDiscardRecorder : IProgramRuntimeOperations
{
    ActualTurnDiscardEntry? Record(Card card, CardLocation from, CardLocation to, int sequence,
        NativeLogicalDiscardMaterial? discard);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class ActualTurnDiscardEntries(
    ICoreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess turns,
    INativeFactDemand demand, IMatchParticipantStateAccess participants, ICardZoneQueries cards,
    CoreNativeCardAppearanceEntries appearance) : IActualTurnDiscardEntries, IActualTurnDiscardRecorder
{
    private bool CurrentTurn(ActualTurnProgression turn) => turn.TurnNumber > 0 &&
        turn.TurnNumber == turns._turnNumber && turn.OwnerSeat == turns._currentSeat &&
        turns._phase is not (TurnPhase.NotStarted or TurnPhase.Finished);

    public IReadOnlyList<ActualTurnDiscardEntry> Current()
    {
        var turn = turns._turnProgression;
        return CurrentTurn(turn) && turn.DiscardEntries is { } entries
            ? entries.Values.Where(entry => cards.GetLocation(entry.CardId) == CardLocation.DiscardPile)
                .OrderBy(entry => entry.Sequence).ToArray()
            : [];
    }

    public bool IsCurrent(int cardId, long sequence)
    {
        var turn = turns._turnProgression;
        return CurrentTurn(turn) && turn.DiscardEntries is { } entries &&
            entries.TryGetValue(cardId, out var entry) && entry.Sequence == sequence &&
            cards.GetLocation(cardId) == CardLocation.DiscardPile;
    }

    // Called at the native physical movement boundary, before a nested move or
    // equipment loss can change the card's owner or effective suit.
    public ActualTurnDiscardEntry? Record(Card card, CardLocation from, CardLocation to, int sequence,
        NativeLogicalDiscardMaterial? discard)
    {
        if (from == to || (from != CardLocation.Processing && to != CardLocation.Processing &&
            from != CardLocation.DiscardPile && to != CardLocation.DiscardPile) ||
            !demand.RequiresFact(ProgramTrackedFact.ActualTurnDiscardEntries))
            return null;
        var turn = turns._turnProgression;
        if (!CurrentTurn(turn)) return null;

        var pile = turn.DiscardEntries ?? ImmutableDictionary<int, ActualTurnDiscardEntry>.Empty;
        var processing = turn.ProcessingOrigins ?? ImmutableDictionary<int, ProcessingCardOrigin>.Empty;
        if (from == CardLocation.DiscardPile) pile = pile.Remove(card.Id);
        ProcessingCardOrigin? origin = null;
        if (from == CardLocation.Processing && processing.TryGetValue(card.Id, out var original))
        {
            origin = original;
            processing = processing.Remove(card.Id);
        }
        else if (from is { Zone: CardZoneKind.Hand or CardZoneKind.Equipment, OwnerSeat: { } owner })
        {
            var suit = discard is { EffectiveSuitAtPayment: { } paid } && discard.CardId == card.Id && discard.From == from
                ? paid : appearance.EffectiveSuit(participants.At(owner), card, from);
            origin = new(owner, suit);
        }

        ActualTurnDiscardEntry? entered = null;
        if (to == CardLocation.Processing && origin is { } held)
            processing = processing.SetItem(card.Id, held);
        if (to == CardLocation.DiscardPile)
        {
            var entry = new ActualTurnDiscardEntry(card.Id, sequence, origin?.OwnerSeat, origin?.EffectiveSuit ?? card.Suit);
            pile = pile.SetItem(card.Id, entry);
            entered = entry;
        }
        if (pile != turn.DiscardEntries || processing != turn.ProcessingOrigins)
            turns._turnProgression = turn with { DiscardEntries = pile, ProcessingOrigins = processing };
        return entered;
    }
}
