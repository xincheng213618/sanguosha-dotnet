using System.Text.Json.Serialization;
using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed record EquipmentPlacementMovements(CardMovementRecord Entry, CardMovementRecord? Replacement)
{
    internal bool Matches(int cardId, CardLocation source, CardLocation recipient, CardMoveReason reason, int? replacedId,
        long before, long after, IReadOnlyList<CardMovementRecord> journal)
    {
        if (Entry.CardId != cardId || Entry.From != source || Entry.To != recipient || Entry.Reason != reason ||
            Entry.BatchId <= 0 || Entry.Sequence <= before || Entry.Sequence > after || !journal.Contains(Entry))
            return false;
        if (replacedId is not { } id)
            return Replacement is null;
        return id != cardId && Replacement is { } replaced && replaced.CardId == id &&
            replaced.From == recipient && replaced.To != recipient && replaced.Reason == CardMoveReasons.EquipmentReplace &&
            replaced.BatchId > 0 && replaced.Sequence > before && replaced.Sequence < Entry.Sequence && journal.Contains(replaced);
    }

    internal bool IncludesMovement(CardMovementRecord movement) =>
        movement == Entry || movement == Replacement || IsTransferredGrain(movement) || IsDiscardedGrain(movement);

    internal bool HasSilverLionDeparture(int holder, int? cardId = null, CardMoveReason? reason = null)
    {
        bool MatchesLion(CardMovementRecord move) => move.CardKind == CardKind.SilverLion &&
            move.From == CardLocation.Equipment(holder) && (cardId is null || move.CardId == cardId) &&
            (reason is null || move.Reason == reason);
        return MatchesLion(Entry) || Replacement is { } replaced && MatchesLion(replaced);
    }

    internal bool IncludesBatch(CardMovementBatchContext batch) =>
        (batch.Id == Entry.BatchId && batch.Movements is [var entry] && entry == Entry) ||
        (Replacement is { } replaced && batch.Id == replaced.BatchId && batch.Movements is [var departure] && departure == replaced) ||
        (batch.Movements.Count > 0 && batch.Movements.All(move => move.BatchId == batch.Id &&
            (batch.ParentBatchId == Entry.BatchId && IsTransferredGrain(move) ||
             Replacement is { } old && batch.ParentBatchId == old.BatchId && IsDiscardedGrain(move))));

    private bool IsTransferredGrain(CardMovementRecord movement) =>
        Entry.CardKind == CardKind.WoodenOx && Entry.From is { Zone: CardZoneKind.Equipment, OwnerSeat: { } source } &&
        Entry.To.OwnerSeat is { } recipient && movement.Sequence > Entry.Sequence &&
        movement.From == CardLocation.WoodenOxGrain(source) && movement.To == CardLocation.WoodenOxGrain(recipient) &&
        movement.Reason == CardMoveReasons.WoodenOxTransfer;

    private bool IsDiscardedGrain(CardMovementRecord movement) =>
        Replacement is { CardKind: CardKind.WoodenOx, From.OwnerSeat: { } holder } replaced &&
        movement.Sequence > replaced.Sequence && movement.Sequence < Entry.Sequence &&
        movement.From == CardLocation.WoodenOxGrain(holder) && movement.To == CardLocation.DiscardPile &&
        movement.Reason == CardMoveReasons.WoodenOxGrainDiscard;
}

public sealed record EquipmentDepartureCandidate(int CardId, ProgramTriggerCandidate Candidate);
public sealed partial record CardMovementBatchContext
{
    private readonly IReadOnlyList<EquipmentDepartureCandidate>? _equipmentDepartures;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<EquipmentDepartureCandidate>? EquipmentDepartures
    { get => _equipmentDepartures; init => _equipmentDepartures = value is null ? null : Array.AsReadOnly(value.ToArray()); }
}
public sealed partial class SkillProgramTrigger
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool OwnEquipmentOnly { get; internal init; }
}

internal interface IEquipmentMovementCapture : IProgramSelectionQuery
{
    IReadOnlyList<EquipmentDepartureCandidate>? Capture(IEnumerable<CardLocation> sources);
}

/// <summary>Freezes only the departing equipment's effective trigger, then authorizes its own movement window.</summary>
[ProgramRuntimeModule, ProgramCapability]
internal sealed class EquipmentMovementRuntime(ICardZoneQueries cards, IMatchParticipantStateAccess players,
    IProgramContentQueries content, CoreGameEngineProgramLifecycleEntries bindings,
    DeferredRuntime<CoreGameEngineEquipmentContentRuntime> equipment) : IEquipmentMovementCapture
{
    public IReadOnlyList<EquipmentDepartureCandidate>? Capture(IEnumerable<CardLocation> sources)
    {
        var result = new List<EquipmentDepartureCandidate>();
        foreach (var source in sources.Where(s => s.Zone == CardZoneKind.Equipment && s.OwnerSeat is not null))
            foreach (var card in cards.CardsAt(source))
            {
                var skill = equipment.Value.EquipmentRules.GetSkillBinding(card.Kind);
                if (skill is null || content.FindSkill(skill.SkillId)?.Program?.Triggers.Any(t =>
                    t.OwnEquipmentOnly && t.Window == SkillProgramTriggerWindow.CardsMoved) != true) continue;
                result.AddRange(bindings.CollectProgramTriggerCandidates(players.At(source.OwnerSeat!.Value), SkillProgramTriggerWindow.CardsMoved)
                    .Where(c => c.SkillId == skill.SkillId && c.SkillInstanceId == skill.CreateGrantId(card.Id) &&
                        bindings.GetProgramTrigger2(c).OwnEquipmentOnly).Select(c => new EquipmentDepartureCandidate(card.Id, c)));
            }
        return result.Count == 0 ? null : Array.AsReadOnly(result.ToArray());
    }
    internal IEnumerable<ProgramTriggerCandidate> Departures(CardMovementBatchContext batch, int seat) =>
        (batch.EquipmentDepartures ?? []).Where(d => d.Candidate.OwnerSeat == seat && batch.Movements.Any(m =>
            m.CardId == d.CardId && m.From == CardLocation.Equipment(seat) && m.From != m.To)).Select(d => d.Candidate);

    internal bool MatchesOwnCard(ProgramTriggerCandidate candidate, CardMovementRecord movement) =>
        equipment.Value.EquipmentRules.GetSkillBinding(movement.CardKind) is { } binding &&
        binding.SkillId == candidate.SkillId && binding.CreateGrantId(movement.CardId) == candidate.SkillInstanceId;

    internal bool IsDeparture(CardMovementBatchContext batch, ProgramTriggerCandidate candidate) =>
        batch.EquipmentDepartures?.Any(d => d.Candidate == candidate with { OccurrenceIndex = d.Candidate.OccurrenceIndex } &&
            candidate.OccurrenceIndex >= 0 && candidate.OccurrenceIndex < batch.Movements.Count &&
            batch.Movements[candidate.OccurrenceIndex].CardId == d.CardId &&
            batch.Movements[candidate.OccurrenceIndex].From == CardLocation.Equipment(candidate.OwnerSeat)) == true;

    internal static void ValidateTrigger(string path, SkillProgramTrigger trigger)
    {
        if (!trigger.OwnEquipmentOnly) return;
        if (trigger.MovementOccurrence != SkillProgramMovementOccurrence.PerCard ||
            !(trigger.Window == SkillProgramTriggerWindow.CardsMoved && trigger.SourceZones.SequenceEqual([CardZoneKind.Equipment]) ||
              trigger.Window == SkillProgramTriggerWindow.CardsGained && trigger.DestinationZones.SequenceEqual([CardZoneKind.Equipment])))
            throw new InvalidOperationException(path + ": ownEquipmentOnly requires a per-card equipment entry or departure window.");
    }
}
