namespace CardGame.Core;

/// <summary>Incremental typed reads over this match's committed and pending facts.</summary>
internal sealed partial class ProgramEventHistoryIndex(IReadOnlyList<EventEnvelope> events, List<IGameEvent> pendingEvents)
    : IProgramEventHistoryQueries, IProgramEventBoundaryQueries, IProgramEventJournalQueries, IActualCardUseHistoryQueries, IActualPhaseHistoryQueries
{
    public long Cursor => events.Count + (long)pendingEvents.Count;
    public IEnumerable<IGameEvent> Complete() => events.Select(item => item.Payload).Concat(pendingEvents);

    public IGameEvent? LastMatching(Func<IGameEvent, bool> predicate)
    {
        var pendingIndex = pendingEvents.FindLastIndex(item => predicate(item));
        if (pendingIndex >= 0) return pendingEvents[pendingIndex];
        if (events is List<EventEnvelope> committed)
        {
            var index = committed.FindLastIndex(item => predicate(item.Payload));
            return index < 0 ? null : committed[index].Payload;
        }
        for (var index = events.Count - 1; index >= 0; index--)
            if (predicate(events[index].Payload)) return events[index].Payload;
        return null;
    }

    internal (TurnStartedEvent Start, int Ordinal)? FindOpenActualTurn(int turnNumber, int ownerSeat)
    {
        if (LastMatching(static item => item is TurnStartedEvent or ActualTurnCursorReturnedEvent) is not TurnStartedEvent start ||
            start.TurnNumber != turnNumber || start.ActorSeat != ownerSeat)
            return null;

        return (start, this.CountActualTurnStarts());
    }

    public IEnumerable<IGameEvent> SinceLastBoundary(Func<IGameEvent, bool> boundary)
    {
        var pendingBoundary = pendingEvents.FindLastIndex(item => boundary(item));
        if (pendingBoundary >= 0) return pendingEvents.Skip(pendingBoundary + 1);
        // Production owns a List. Keep its original search rather than paying
        // an interface indexer call for every historical fact on hot queries.
        var flushedBoundary = events is List<EventEnvelope> committed
            ? committed.FindLastIndex(item => boundary(item.Payload))
            : FindLastBoundary(boundary);
        return events.Skip(flushedBoundary + 1).Select(item => item.Payload).Concat(pendingEvents);
    }

    private int FindLastBoundary(Func<IGameEvent, bool> boundary)
    {
        for (var index = events.Count - 1; index >= 0; index--)
            if (boundary(events[index].Payload)) return index;
        return -1;
    }

    private readonly Dictionary<Type, object> _typedProgramEventHistory = [];
    // Within a batch the journal is append-only. Commit and rollback both
    // clear the batch, even if the next one grows to exactly the same size.
    private long _pendingBatch;

    internal void Append(IGameEvent payload) => pendingEvents.Add(payload);

    internal void ClearPending()
    {
        pendingEvents.Clear();
        _pendingBatch++;
    }

    // This is an index of journal facts, not another active-policy store. Pending
    // facts participate immediately; committed payloads retain their frozen form.
    public IReadOnlyList<T> Read<T>() where T : IGameEvent
    {
        if (!_typedProgramEventHistory.TryGetValue(typeof(T), out var value))
            _typedProgramEventHistory[typeof(T)] = value = new TypedProgramEventHistory<T>();
        return ((TypedProgramEventHistory<T>)value).Read(events, pendingEvents, _pendingBatch);
    }

    private sealed class TypedProgramEventHistory<T> where T : IGameEvent
    {
        private readonly List<T> _committed = [];
        private int _committedCount;
        private readonly List<T> _pending = [];
        private int _pendingScanned;
        private long _batch;
        private IReadOnlyList<T> _snapshot = Array.Empty<T>();

        internal IReadOnlyList<T> Read(IReadOnlyList<EventEnvelope> events, IReadOnlyList<IGameEvent> pending,
            long batch)
        {
            if (_committedCount == events.Count && _batch == batch && _pendingScanned == pending.Count) return _snapshot;
            var changed = false;
            for (; _committedCount < events.Count; _committedCount++)
                if (events[_committedCount].Payload is T fact)
                {
                    _committed.Add(fact);
                    changed = true;
                }
            if (_batch != batch)
            {
                changed |= _pending.Count != 0;
                _pending.Clear();
                _pendingScanned = 0;
                _batch = batch;
            }
            for (; _pendingScanned < pending.Count; _pendingScanned++)
                if (pending[_pendingScanned] is T typed)
                {
                    _pending.Add(typed);
                    changed = true;
                }
            if (!changed) return _snapshot;

            var length = _committed.Count + _pending.Count;
            if (length == 0) _snapshot = Array.Empty<T>();
            else
            {
                var selected = new T[length];
                _committed.CopyTo(selected);
                _pending.CopyTo(selected, _committed.Count);
                _snapshot = Array.AsReadOnly(selected);
            }
            // Commit preparation may replace a pending payload with a frozen
            // copy. Rebuilt snapshots always take that new committed identity.
            return _snapshot;
        }
    }
}
