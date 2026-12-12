using static CardGame.Core.RuntimeSkills.RuntimeRules_Core_CommonRules;
using static CardGame.Core.RuntimeSkills.RuntimeRules_Core_ProgramCardPayments;

namespace CardGame.Core;

internal interface IPeiXiuCardRewards : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Obtain(ProgramSkillFrame frame, string skillId);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class PeiXiuCardRewards(ICardZoneQueries zones, IMatchRandomSource random,
    IProgramBoundCardMovementOperations moves, IBoundCardMovementContinuationHost movements) : IPeiXiuCardRewards
{
    private const string Linzi = "ol:map-linzi";

    internal static bool Supports(string skillId) => skillId == Linzi || Search(skillId) is not null;

    public SkillProgramStepOutcome Obtain(ProgramSkillFrame frame, string skillId)
    {
        if (frame.MapReward is not { SkillId: { Length: > 0 } selected, GrantId: { Length: > 0 } } ||
            selected != skillId)
            throw new InvalidOperationException("A map card reward requires the selected skill's committed grant.");

        var hand = CardLocation.Hand(frame.OwnerSeat);
        var from = skillId == Linzi ? CardLocation.DiscardPile : CardLocation.DrawPile;
        var pile = zones.CardsAt(from);
        var cards = skillId == Linzi
            ? random.Sample(pile.Where(card => card.Suit == Suit.Club).ToArray(), 3)
            : FromDeck(skillId, pile, zones.CardsAt(hand));
        if (cards.Length == 0) return SkillProgramStepOutcome.Continue;

        moves.MoveCards(cards, from, hand, new($"skill-program.{skillId}.obtain"),
            disclosure: from == CardLocation.DiscardPile ? CardMovementDisclosure.FaceUp : CardMovementDisclosure.FaceDown);
        return movements.AwaitBoundCardMovements(frame.Id, frame.OwnerSeat);
    }

    // Freeze all matches against the same hand and deck before any gain observer can act.
    internal static Card[] FromDeck(string skillId, IReadOnlyList<Card> pile, IReadOnlyList<Card> hand)
    {
        var search = Search(skillId) ?? throw new InvalidOperationException($"Unknown deck reward '{skillId}'.");
        return search(pile.Reverse(), hand).ToArray();
    }

    private delegate IEnumerable<Card> DeckSearch(IEnumerable<Card> deck, IReadOnlyList<Card> hand);

    private static DeckSearch? Search(string skillId) => skillId switch
    {
        "ol:map-jizhou" => (deck, _) => deck.Where(c => c.Kind == CardKind.ArrowBarrage).Take(1),
        "ol:map-changshan" => (deck, _) => deck.Where(c => c.Kind == CardKind.Dodge).Take(2),
        "ol:map-beiping" => (deck, _) => deck.Where(c => IsSlashCard(c.Kind)).Take(2),
        "ol:map-wuxiang" => (deck, _) => deck.Where(c => c.Kind == CardKind.FireAttack).Take(1),
        "ol:map-lean" => (deck, _) => deck.Where(c => c.Kind == CardKind.IronChain ||
                c.Kind != CardKind.Slash && IsSlashCard(c.Kind))
            .DistinctBy(c => c.Kind == CardKind.IronChain).Take(2),
        "ol:map-longxi" => (deck, _) => deck.Where(c => Slot(c) == EquipmentSlot.DefensiveHorse).Take(1),
        "ol:map-yanmen" => (deck, _) => deck.Where(c => Slot(c) is EquipmentSlot.Weapon or EquipmentSlot.OffensiveHorse)
            .DistinctBy(Slot).Take(2),
        "ol:map-juyan" => (deck, _) => deck.Where(c => Slot(c) == EquipmentSlot.Weapon)
            .DistinctBy(c => c.PrintedAttackRange ?? EquipmentCatalog.Get(c.Kind).WeaponAttackRange ?? 1).Take(3),
        "ol:map-fufeng" => (deck, hand) =>
        {
            var held = hand.Select(c => GetProgramCardCategory(c.Kind)).ToHashSet();
            return deck.Where(c => !held.Contains(GetProgramCardCategory(c.Kind))).Take(1);
        },
        _ => null
    };

    private static EquipmentSlot? Slot(Card card) =>
        EquipmentCatalog.IsEquipment(card.Kind) ? EquipmentCatalog.Get(card.Kind).Slot : null;
}
