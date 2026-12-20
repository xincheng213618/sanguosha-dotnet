namespace CardGame.Core;

// Actual phases are derived from the original fact journal. The action-query
// cache, physical card journal and owning resolution frames stay with their
// existing owners; this module keeps no phase cursor or recovery sidecar.
[ProgramRuntimeModule, ProgramCapability]
internal sealed class ActualDiscardRecoveryPhaseRuntime(IProgramRuntimeFrames frames, IProgramRuntimeEvents events,
    INativeFactDemand demand, IProgramEventHistoryQueries history, IProgramEventJournalQueries journal,
    ICardZoneEntryQueries entries, ICardMovementHistoryQueries movements, IProgramTurnQueries turn,
    IProgramPhaseQueries phase, ISelectionParticipantQueries participants, IMatchParticipantStateAccess participantState,
    IProgramWindowCandidateQueries candidates, IProgramBindingFacts bindings, IProgramOwnedZoneDiscardFacts discards,
    IActualDiscardRecoveryPhaseFacts facts, IActualPhaseQueryCache cache, IProgramPhaseScheduleState schedules)
    : IActualDiscardRecoveryPhaseQueries, IActualDiscardRecoveryPhaseOperations
{
    private bool Tracks => demand.RequiresFact(ProgramTrackedFact.ActualDiscardRecoveryPhase);
    private bool TracksPlay => Tracks || demand.RequiresFact(ProgramTrackedFact.ActualPlayPhase);

    public ActualDiscardRecoveryPhaseKey? Current()
    {
        if (cache.Current is not { } query) return Read();
        if (!query.HasActualDiscardRecoveryPhase)
        {
            query.ActualDiscardRecoveryPhase = Read();
            query.HasActualDiscardRecoveryPhase = true;
        }
        return query.ActualDiscardRecoveryPhase;
    }

    private ActualDiscardRecoveryPhaseKey? Read()
    {
        if (turn.TurnNumber < 1 || phase.Phase is TurnPhase.NotStarted or TurnPhase.Finished ||
            !(phase.Phase == TurnPhase.Play ? TracksPlay : Tracks)) return null;
        // Pending facts follow committed facts. The journal owner searches that
        // exact order in reverse without materializing a complete snapshot.
        var current = journal.LastMatching(e => e is ActualDiscardRecoveryPhaseStartedEvent or
            ActualDiscardRecoveryPhaseRestoredEvent or ActualDiscardRecoveryPhaseClearedEvent) switch
        {
            ActualDiscardRecoveryPhaseStartedEvent e => e.Phase,
            ActualDiscardRecoveryPhaseRestoredEvent e => e.Phase,
            _ => null
        };
        return current is not null && current.TurnNumber == turn.TurnNumber && current.ActualTurnOwnerSeat == turn.TurnOwnerSeat
            ? current : null;
    }

    public void Start(ActualDiscardRecoveryPhaseKind kind, int actor)
    {
        if (!(kind == ActualDiscardRecoveryPhaseKind.Play ? TracksPlay : Tracks) ||
            turn.TurnNumber < 1 || facts.Winner != Winner.None || !participants.IsAlive(actor)) return;
        var token = history.Read<ActualDiscardRecoveryPhaseStartedEvent>()
            .Select(e => e.Phase.Token).DefaultIfEmpty().Max() + 1;
        events.AdvanceFact(new ActualDiscardRecoveryPhaseStartedEvent(new(token, turn.TurnNumber,
            turn.TurnOwnerSeat, actor, kind)) { MovementSequenceBefore = movements.Last()?.Sequence ?? 0 });
    }

    public void RecordSkipped(ActualDiscardRecoveryPhaseKind kind, int actor, long? nativeFrameId = null, bool isExtra = false)
    {
        if (!Tracks || turn.TurnNumber < 1 || facts.Winner != Winner.None || !participants.IsAlive(actor)) return;
        var instruction = 0;
        if (nativeFrameId is null && schedules.Current is { } schedule &&
            (schedule.EndingReturn is { } ending ? ending.PhaseKind == kind :
                kind == ActualDiscardRecoveryPhaseKind.Draw && schedule.Phase == TurnPhase.Draw ||
                kind == ActualDiscardRecoveryPhaseKind.Play && schedule.Phase == TurnPhase.Play))
        {
            nativeFrameId = schedule.Frame.Id;
            instruction = schedule.Frame.InstructionIndex;
            isExtra |= schedule.IsPartOfEndingPhaseInsertion;
        }
        var skipped = new ActualPhaseSkippedEvent(turn.TurnNumber, turn.TurnOwnerSeat, actor, kind,
            nativeFrameId, instruction, isExtra);
        if (!history.Read<ActualPhaseSkippedEvent>().Contains(skipped)) events.AdvanceFact(skipped);
    }

    public bool IsRecorded(ActualDiscardRecoveryPhaseKey key) =>
        key.Token > 0 && key.TurnNumber > 0 && participants.IsValidSeat(key.ActualTurnOwnerSeat) &&
        participants.IsValidSeat(key.ActorSeat) && Enum.IsDefined(key.Kind) &&
        history.Read<ActualDiscardRecoveryPhaseStartedEvent>().Count(e => e.Phase == key) == 1;

    public void Clear()
    {
        if (Current() is not null)
            events.AdvanceFact(new ActualDiscardRecoveryPhaseClearedEvent(turn.TurnNumber));
    }

    public void Restore(ProgramPhaseSchedule schedule)
    {
        if (schedule.DiscardRecoveryReturnPhase is not { } key ||
            !(key.Kind == ActualDiscardRecoveryPhaseKind.Play ? TracksPlay : Tracks)) return;
        var returnKind = schedule.EndingReturn is not null ? ActualDiscardRecoveryPhaseKind.Ending :
            schedule.ParentFrame?.Window == SkillProgramTriggerWindow.PlayEnding ? ActualDiscardRecoveryPhaseKind.Play :
            ActualDiscardRecoveryPhaseKind.Preparation;
        var returnOwner = schedule.EndingReturn?.Parent.OwnerSeat ?? schedule.ParentFrame?.OwnerSeat;
        if (key.Kind != returnKind ||
            key.TurnNumber != turn.TurnNumber || key.ActualTurnOwnerSeat != turn.TurnOwnerSeat ||
            !IsRecorded(key) || returnOwner != key.ActorSeat)
            throw new InvalidOperationException("An inserted phase lost its exact original actual-phase return token.");
        events.AdvanceFact(new ActualDiscardRecoveryPhaseRestoredEvent(schedule.Frame.Id, key));
    }

    public void Restore(DrawPhaseObligationFrame parent)
    {
        if (!Tracks || parent.DiscardRecoveryPhase is not { } key) return;
        if (parent.Stage != DrawPhaseObligationStage.Finished || parent.ActiveWindowFrameId is not null ||
            frames.Top?.Id != parent.Id || parent.Skipped || key.Kind != ActualDiscardRecoveryPhaseKind.Draw ||
            key.ActorSeat != parent.OwnerSeat || key.ActualTurnOwnerSeat != turn.TurnOwnerSeat ||
            key.TurnNumber != parent.ActualTurnNumber || key.TurnNumber != turn.TurnNumber || !IsRecorded(key))
            throw new InvalidOperationException("An extra Draw child lost its exact finished original Draw-phase token.");
        if (facts.Winner != Winner.None || !participants.IsAlive(parent.OwnerSeat)) { Clear(); return; }
        events.AdvanceFact(new ActualDiscardRecoveryPhaseRestoredEvent(parent.Id, key));
    }

    internal IReadOnlyList<DiscardRecoveryEntity> Entities(CardMovementBatchContext batch, int source) =>
        Array.AsReadOnly(batch.Movements.Select(move => (Move: move, From: BatchDiscardSource(move)))
            .Where(entry => entry.From?.OwnerSeat == source)
            .GroupBy(entry => entry.Move.CardId).Select(group => group.OrderBy(entry => entry.Move.Sequence).First())
            .OrderBy(entry => entry.Move.Sequence)
            .Select(entry => new DiscardRecoveryEntity(entry.Move.CardId, entry.Move.Sequence, entry.From!.Value)).ToArray());

    public IReadOnlyList<DiscardRecoveryEntity> CurrentPhaseDiscards(ActualDiscardRecoveryPhaseKey key)
    {
        if (key.Kind != ActualDiscardRecoveryPhaseKind.Discard || Current() != key ||
            journal.LastMatching(e => e is ActualDiscardRecoveryPhaseStartedEvent started && started.Phase == key)
                is not ActualDiscardRecoveryPhaseStartedEvent start)
            return [];

        var executors = history.Read<NativeLogicalDiscardInvocationRecordedEvent>()
            .Where(invocation => invocation.Phase == key)
            .ToDictionary(invocation => invocation.InvocationId, invocation => invocation.ExecutorSeat);
        var completedMaterials = history.Read<NativeLogicalDiscardMaterialCompletedEvent>()
            .Where(material => material.CompletionSequence > start.MovementSequenceBefore &&
                material.To == CardLocation.DiscardPile && executors.ContainsKey(material.InvocationId))
            .ToLookup(material => (material.CompletionSequence, material.CardId));

        var discardsInPhase = new List<DiscardRecoveryEntity>();
        var seen = new HashSet<int>();
        var records = movements.Read();
        for (var i = records.Count - 1; i >= 0; i--)
        {
            var record = records[i];
            if (record.Sequence <= start.MovementSequenceBefore) break;
            if (!seen.Add(record.CardId) || record.To != CardLocation.DiscardPile) continue;

            var material = completedMaterials[(record.Sequence, record.CardId)].LastOrDefault();
            if (material is not null)
                discardsInPhase.Add(new(record.CardId, record.Sequence, material.From)
                {
                    OriginalExecutorSeat = executors[material.InvocationId]
                });
            else if (discards.DiscardSource(record) is { } from)
                discardsInPhase.Add(new(record.CardId, record.Sequence, from));
        }
        discardsInPhase.Reverse();
        return discardsInPhase;
    }

    public bool StillAvailable(DiscardRecoveryEntity entity) =>
        entries.CurrentEntry(CardLocation.DiscardPile, entity.CardId) == entity.MovementSequence;

    private CardLocation? BatchDiscardSource(CardMovementRecord movement) =>
        movement.To == CardLocation.DiscardPile && movement.From != movement.To
            ? movement.NativeDiscard?.From ?? discards.DiscardSource(movement)
            : null;

    private void CaptureBatch(long batchId, ActualDiscardRecoveryPhaseKey? key, IReadOnlyList<CardMovementRecord> records)
    {
        if (!Tracks || key is null) return;
        foreach (var group in records.Select(m => (Move: m, From: BatchDiscardSource(m)))
            .Where(x => x.From is { OwnerSeat: not null }).GroupBy(x => x.From!.Value.OwnerSeat!.Value))
        {
            var count = group.Select(x => x.Move.CardId).Distinct().Count();
            if (count >= 2) events.AdvanceFact(new ActualDiscardRecoveryBatchQualifiedEvent(batchId, key, group.Key, count));
        }
    }

    internal ActualDiscardRecoveryBatchQualifiedEvent? Qualification(CardMovementBatchContext batch, int source) =>
        journal.Complete().OfType<ActualDiscardRecoveryBatchQualifiedEvent>().SingleOrDefault(e =>
            e.BatchId == batch.Id && e.DiscardOwnerSeat == source && e.Phase == batch.DiscardRecoveryPhase);

    internal bool PhaseUsed(int owner, string skill, string stateId, ActualDiscardRecoveryPhaseKey key)
    {
        bool Matches(CardConversionSource source, string usedState, ActualDiscardRecoveryPhaseKey phase) =>
            source.OwnerSeat == owner && source.SkillId == skill && usedState == stateId && phase == key;

        return history.Read<ActualDiscardRecoveryReturnedEvent>().Any(e => Matches(e.Source, e.StateId, e.Phase)) ||
            history.Read<ActualDiscardRecoveryReturnRedirectedEvent>().Any(e => Matches(e.Source, e.StateId, e.Phase));
    }

    internal int[] MatchingIndexes(CardMovementBatchContext batch, ProgramTriggerCandidate candidate)
    {
        if (batch.DiscardRecoveryPhase is null) return [];
        var op = bindings.Trigger(candidate).Effects.Single(e => e.Op == SkillProgramEffectOp.RestoreActualDiscardBatch);
        if (PhaseUsed(candidate.OwnerSeat, candidate.SkillId, op.StateId!, batch.DiscardRecoveryPhase)) return [];
        return batch.Movements.Select((m, i) => (Move: m, Index: i, From: BatchDiscardSource(m)))
            .Where(x => x.From is { OwnerSeat: { } source } && source != candidate.OwnerSeat && participants.IsAlive(source))
            .GroupBy(x => x.From!.Value.OwnerSeat!.Value)
            .Where(g => Qualification(batch, g.Key) is { OriginalCount: >= 2 } && Entities(batch, g.Key).Any(StillAvailable))
            .Select(g => g.OrderBy(x => x.Move.Sequence).First().Index).ToArray();
    }

    private ProgramSkillWindowContext CreateContext(CardsMovedTriggerWindowFrame window, ProgramTriggerCandidate candidate)
    {
        var source = BatchDiscardSource(window.Batch.Movements[candidate.OccurrenceIndex])!.Value.OwnerSeat!.Value;
        var fact = Qualification(window.Batch, source) ?? throw new InvalidOperationException("Discard recovery lost its frozen batch qualification.");
        return new(SkillProgramTriggerWindow.DiscardPileReceived, window.Id, candidate.OwnerSeat, SourceSeat: source,
            TargetSeat: candidate.OwnerSeat, OccurrenceIndex: candidate.OccurrenceIndex,
            Facts: candidates.Capture(participantState.At(candidate.OwnerSeat)) with { MovedCardCount = fact.OriginalCount },
            MovementBatch: window.Batch, MovementIndex: candidate.OccurrenceIndex);
    }

    [ProgramPipelineHook(ProgramPipelinePhase.CreateMovementContext, 4300)]
    private ProgramSkillWindowContext? TryCreateActualDiscardRecoveryContext(CardsMovedTriggerWindowFrame frame, ProgramTriggerCandidate candidate)
    {
        var features = ProgramInstructionResolver.Default.Features(bindings.Trigger(candidate));
        return features.HasOperation(SkillProgramEffectOp.RestoreActualDiscardBatch) ? CreateContext(frame, candidate) : null;
    }

    [ProgramPipelineHook(ProgramPipelinePhase.SelectLegacyDiscardIndexes, 800)]
    private int[]? SelectWindowIndexes_MatchingActualDiscardRecoveryIndexes(CardMovementBatchContext batch, ProgramTriggerCandidate candidate, SkillProgramTrigger trigger)
    {
        var features = ProgramInstructionResolver.Default.Features(trigger);
        return features.HasOperation(SkillProgramEffectOp.RestoreActualDiscardBatch) ? MatchingIndexes(batch, candidate) : null;
    }

    [ProgramPipelineHook(ProgramPipelinePhase.BeginMovementBatch, 800)]
    private void CaptureMovementBatchStartDiscardRecoveryPhase(CardMovementBatchBuilder batch) =>
        batch.DiscardRecoveryPhase = Current();

    [ProgramPipelineHook(ProgramPipelinePhase.CaptureMovementBatchFacts, 100)]
    private void CaptureMovementBatchFactsCaptureActualDiscardRecoveryBatch(CardMovementBatchBuilder batch, IReadOnlyList<CardMovementRecord> records) =>
        CaptureBatch(batch.Id, batch.DiscardRecoveryPhase, records);
}
