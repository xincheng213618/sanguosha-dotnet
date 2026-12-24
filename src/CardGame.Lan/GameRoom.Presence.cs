namespace CardGame.Lan;

public sealed partial class GameRoom
{
    private static readonly TimeSpan DisconnectGrace = TimeSpan.FromMinutes(2);
    private int _activeStreams;
    private ITimer? _presenceTimer;

    /// <summary>Protect the seat for the whole authenticated socket lifetime, including sends.</summary>
    public IDisposable OpenSubscription(string token)
    {
        lock (_gate)
        {
            var member = _members[Authenticate(token)]!;
            member.Streams++;
            if (++_activeStreams == 1)
            {
                // One lightweight timer per subscribed room. HTTP-only clients refresh
                // presence on reads. No room or game snapshots are built on timer ticks.
                var interval = TimeSpan.FromSeconds(2);
                _presenceTimer = _clock.CreateTimer(_ => { lock (_gate) RefreshPresence(); }, null, interval, interval);
            }
            return new Subscription(this, member);
        }
    }

    private sealed class Subscription(GameRoom room, Member member) : IDisposable
    {
        private bool _closed;
        public void Dispose()
        {
            lock (room._gate)
            {
                if (_closed) return;
                _closed = true;
                // Keep the original occupant, never the seat index. A previous socket
                // may finish closing after the same lobby seat has been reassigned.
                if (--member.Streams == 0)
                    member.LastContact = room._lastActivity = room._clock.GetTimestamp();
                if (--room._activeStreams == 0)
                {
                    room._presenceTimer?.Dispose();
                    room._presenceTimer = null;
                }
            }
        }
    }

    // Caller holds the room lock. Only a visibility transition changes the room version.
    // Time alone never transfers a seat and never extends the idle room lifetime.
    private void RefreshPresence()
    {
        if (_retired || _phase is not (RoomPhase.Waiting or RoomPhase.Playing)) return;
        var now = _clock.GetTimestamp();
        var changed = false;
        foreach (var member in _members)
        {
            if (member is null) continue;
            var expired = member.Streams == 0 && _clock.GetElapsedTime(member.LastContact, now) >= DisconnectGrace;
            if (expired == member.CanRelease) continue;
            member.CanRelease = expired;
            changed = true;
        }
        if (changed) InvalidateViews();
    }
}
