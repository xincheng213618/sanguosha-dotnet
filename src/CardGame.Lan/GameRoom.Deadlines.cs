using CardGame.Core;

namespace CardGame.Lan;

public sealed partial class GameRoom
{
    private long? _clockStarted;
    private int _timeBudget;
    private int _debitedMilliseconds;
    private (long Window, int Seat)? _shopWindow;
    private int _shopDeadline;
    private ITimer? _deadlineTimer;

    // The trusted server clock runs independently of tab visibility or network activity.
    // Reading it must not increment the command revision, including after a reconnect.
    private int ElapsedMilliseconds => _clockStarted is { } start
        ? (int)Math.Clamp(_clock.GetElapsedTime(start).TotalMilliseconds, 0, _timeBudget) : 0;

    private RoomView WithClock(RoomView view)
    {
        if (_clockStarted is null) return view;
        var elapsed = ElapsedMilliseconds;
        var remaining = _timeBudget - elapsed;
        if (view.Nian is { } nian) return view with { ClockRunning = true, Nian = nian with { RemainingMilliseconds = remaining } };
        if (view.Game?.Wushuang is not { } shop) return view;
        return view with
        {
            ClockRunning = true,
            ShopRemainingMilliseconds = shop.CanShop ? Math.Clamp(_shopDeadline - elapsed, 0, remaining) : null,
            Game = view.Game with { Wushuang = shop with { RemainingMilliseconds = remaining } }
        };
    }

    private WushuangSnapshot? ActiveShop()
    {
        if (Mode.Id != WushuangMode.ModeId || _game is null) return null;
        for (var seat = 0; seat < _members.Length; seat++)
            if (_members[seat] is not null && _game.CreateWushuangSnapshot(seat) is { CanShop: true } shop)
                return shop;
        return null;
    }

    // Both buyers share the intermission frame. A new seat receives a fresh deadline,
    // while a lock, reroll or purchase cannot reset the current buyer's time.
    private void ScheduleDeadline()
    {
        if (Mode.GroupId is not ("wushuang" or "nian")) return;
        if (_retired || _phase != RoomPhase.Playing || _game is null ||
            !(Mode.GroupId == "nian" ? _game.IsNianClockRunning : _game.IsWushuangClockRunning))
        {
            _deadlineTimer?.Dispose();
            _deadlineTimer = null;
            _clockStarted = null;
            return;
        }
        if (_clockStarted is null)
        {
            _clockStarted = _clock.GetTimestamp();
            _timeBudget = _game.NianRemainingMilliseconds ?? _game.WushuangRemainingMilliseconds!.Value;
        }
        var elapsed = ElapsedMilliseconds;
        var next = _timeBudget;
        if (ActiveShop() is { } shop)
        {
            if ((shop.WindowId, shop.Seat) != _shopWindow)
            {
                _shopWindow = (shop.WindowId, shop.Seat);
                _shopDeadline = elapsed + (shop.Phase == WushuangShopPhase.OpeningTactic ? 15_000 : 20_000);
            }
            next = Math.Min(next, _shopDeadline);
        }
        _deadlineTimer ??= _clock.CreateTimer(_ => OnDeadline(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _deadlineTimer.Change(TimeSpan.FromMilliseconds(Math.Max(1, next - elapsed)), Timeout.InfiniteTimeSpan);
    }

    private void OnDeadline()
    {
        lock (_gate)
        {
            try
            {
                if (_clockStarted is not null && !ResolveDeadline(ElapsedMilliseconds)) ScheduleDeadline();
            }
            catch (Exception exception)
            {
                // Exceptions must not escape a timer callback and terminate unrelated rooms.
                var incident = FaultMatch(exception, "timer");
                System.Diagnostics.Trace.TraceError("Timed match {0} stopped: {1}", Id, incident);
            }
        }
    }

    private bool ResolveDeadline(int elapsed)
    {
        if (_clockStarted is null) return false;
        var game = _game!;
        var expired = elapsed >= _timeBudget;
        WushuangSnapshot? shop = null;
        if (!expired)
        {
            if (elapsed < _shopDeadline || _shopWindow is not { } buyer) return false;
            shop = game.CreateWushuangSnapshot(buyer.Seat);
            if (shop is not { CanShop: true } || shop.WindowId != buyer.Window) return false;
        }
        var firstEvent = game.Events.Count;
        CommitElapsed(elapsed);
        if (shop is not null)
        {
            GameCommand command = shop.Phase == WushuangShopPhase.OpeningTactic
                ? new BuyWushuangOfferCommand(shop.Seat, shop.Offers.First().Id, null, game.Revision)
                : new FinishWushuangShopCommand(shop.Seat, game.Revision);
            var result = GameDiagnostics.Submit(game, command, Reports);
            if (!result.Accepted) throw new InvalidOperationException(result.Error?.Message);
        }
        AdvanceMatch(firstEvent);
        Changed(!expired ? "商店时间已到，已自动完成本次选择。" :
            Mode.GroupId == "nian" ? "三十分钟已到，年兽挑战结束。" : "十五分钟已到，按剩余体力结算。");
        return true;
    }

    // This is called only after validating the player's original revision and action,
    // or at a trusted deadline. Elapsed time and timeouts are ordinary replayable commands.
    private bool CommitElapsed(int elapsed)
    {
        if (_clockStarted is null || elapsed <= _debitedMilliseconds) return false;
        var amount = elapsed - _debitedMilliseconds;
        var game = _game!;
        var result = GameDiagnostics.Submit(game, Mode.GroupId == "nian"
            ? new TickNianClockCommand(amount, game.Revision)
            : new TickWushuangClockCommand(amount, game.Revision), Reports);
        if (!result.Accepted) throw new InvalidOperationException(result.Error?.Message);
        _debitedMilliseconds = elapsed;
        return true;
    }
}
