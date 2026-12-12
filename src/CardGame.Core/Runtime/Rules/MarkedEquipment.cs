using System.Text.Json.Serialization;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

public sealed record MarkedEquipmentDeparture(string Mark, EquipmentSlot Slot, bool IsFirstThisTurn);

public sealed partial record CardMovementRecord
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MarkedEquipmentDeparture? MarkedEquipmentDeparture { get; init; }
}

internal interface IMarkedEquipment : IProgramRuntimeOperations
{
    IReadOnlyList<EquipmentSlot> FreeSlots(int seat);
    bool Has(int seat, string mark);
    bool WasMarked(CardMovementRecord move, string mark);
    bool IsFirstDeparture(CardMovementRecord move, string mark);
    void Place(ProgramSkillFrame frame, Card card, CardLocation source, int target,
        EquipmentSlot slot, string mark, string label, CardMoveReason reason);
}

internal interface IMarkedEquipmentZone : IProgramRuntimeOperations
{
    (string Mark, FieldEquipmentRepresentation Face)? Current(int id);
    void Install(CardMovementRecord arrival, EquipmentSlot slot, string mark, string label);
    MarkedEquipmentDeparture? Depart(int id, CardLocation to, int turn);
}

// The alternate face belongs to the physical equipment entry. A transfer keeps
// that face, while every departure records the former holder's mark on its move.
internal sealed partial class CardZoneStore : IMarkedEquipmentZone
{
    private readonly Dictionary<int, (string Mark, FieldEquipmentRepresentation Face)> _markedEquipment = [];
    private readonly Dictionary<string, int> _lastEquipmentDepartureTurns = new(StringComparer.Ordinal);

    (string Mark, FieldEquipmentRepresentation Face)? IMarkedEquipmentZone.Current(int id) =>
        _markedEquipment.TryGetValue(id, out var entry) && GetLocation(id).Zone == CardZoneKind.Equipment
            ? entry : null;

    void IMarkedEquipmentZone.Install(CardMovementRecord arrival, EquipmentSlot slot, string mark, string label)
    {
        if (arrival.To.Zone != CardZoneKind.Equipment || GetLocation(arrival.CardId) != arrival.To ||
            arrival.From.Zone == CardZoneKind.Equipment || EquipmentCatalog.IsEquipment(arrival.CardKind) ||
            !Enum.IsDefined(slot) || string.IsNullOrWhiteSpace(mark) || string.IsNullOrWhiteSpace(label))
            throw new InvalidOperationException("A public equipment face requires a new physical equipment entry.");
        _markedEquipment.Add(arrival.CardId, (mark, new(arrival.CardKind, slot, label)));
    }

    MarkedEquipmentDeparture? IMarkedEquipmentZone.Depart(int id, CardLocation to, int turn)
    {
        if (!_markedEquipment.TryGetValue(id, out var entry)) return null;
        if (to.Zone != CardZoneKind.Equipment) _markedEquipment.Remove(id);
        // The first physical departure counts even if no listener can act on it.
        // Freeze it here, before any sibling move or nested movement window.
        var first = !_lastEquipmentDepartureTurns.TryGetValue(entry.Mark, out var last) || last != turn;
        _lastEquipmentDepartureTurns[entry.Mark] = turn;
        return new(entry.Mark, entry.Face.OccupiedSlot, first);
    }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class MarkedEquipment(IProgramRuntimeFrames frames, IMatchParticipantStateAccess players,
    ICardZoneQueries cards, IMarkedEquipmentZone zone,
    CoreGameEngineFieldEquipmentEntries equipment, CorePhysicalMovementFacadesEntries movement,
    IProgramRuntimeEvents events) : IMarkedEquipment
{
    [ProgramPipelineHook(ProgramPipelinePhase.FieldEquipmentRepresentation, 20)]
    internal FieldEquipmentRepresentation? FieldFace(int cardId) => zone.Current(cardId)?.Face;

    [ProgramPipelineHook(ProgramPipelinePhase.CardSkillMarkProjection, 270)]
    internal void ProjectMark(int cardId, ref CardSkillMarkProjection projection)
    {
        if (zone.Current(cardId) is { } entry && entry.Face.PublicLabel is { } label)
            projection.AppendMark(entry.Mark, label);
    }

    public IReadOnlyList<EquipmentSlot> FreeSlots(int seat)
    {
        if ((uint)seat >= (uint)players.Players.Count || !players.At(seat).IsAlive) return [];
        var occupants = cards.CardsAt(CardLocation.Equipment(seat)).ToLookup(equipment.FieldEquipmentSlot);
        return Enum.GetValues<EquipmentSlot>()
            .Where(slot => occupants[slot].Count() < players.At(seat).EquipmentSlotCapacity(slot)).ToArray();
    }

    public bool Has(int seat, string mark) => (uint)seat < (uint)players.Players.Count &&
        cards.CardsAt(CardLocation.Equipment(seat)).Any(card => zone.Current(card.Id) is { } entry && entry.Mark == mark);

    public bool WasMarked(CardMovementRecord move, string mark) =>
        move.From.Zone == CardZoneKind.Equipment && move.MarkedEquipmentDeparture is { } entry && entry.Mark == mark;

    public bool IsFirstDeparture(CardMovementRecord move, string mark) =>
        WasMarked(move, mark) && move.MarkedEquipmentDeparture is { IsFirstThisTurn: true };

    public void Place(ProgramSkillFrame frame, Card card, CardLocation source, int target,
        EquipmentSlot slot, string mark, string label, CardMoveReason reason)
    {
        if (frames.Top is not ProgramSkillFrame active || active.Id != frame.Id ||
            active.InstructionIndex != frame.InstructionIndex || !FreeSlots(target).Contains(slot) ||
            card.Id <= 0 || card.EquipmentOrigin is not null || card.IsGeneralWeapon || card.GrantedSkillIds.Count != 0 ||
            EquipmentCatalog.IsEquipment(card.Kind) || source.Zone is CardZoneKind.Equipment or CardZoneKind.OutsideGame ||
            !cards.TryGetLocation(card.Id, out var location) || location != source || !cards.CardsAt(source).Contains(card) ||
            string.IsNullOrWhiteSpace(mark) || string.IsNullOrWhiteSpace(label) || string.IsNullOrWhiteSpace(reason.Value))
            throw new InvalidOperationException("A marked placement needs its original non-equipment card and a free slot.");

        var destination = CardLocation.Equipment(target);
        movement.MoveCard(card, source, destination, reason, beforeFact: arrival =>
        {
            if (arrival.To == destination) zone.Install(arrival, slot, mark, label);
        }, disclosure: CardMovementDisclosure.FaceUp);
        if (zone.Current(card.Id) is { } installed && installed.Mark == mark)
            events.AdvanceFact(new EquipmentChangedEvent(frame.Id, target, slot, card.Id, card.Kind, null));
    }
}
