using CardGame.Core;
using CardGame.Presentation;

namespace CardGame.Lan;

public sealed partial class GameRoom
{
    private long? _clockStarted;
    private int _timeBudget;
    private int _debitedMilliseconds;
    private (long Window, int Seat)? _shopWindow;
    private int _shopDeadline;
    private ITimer? _deadlineTimer;
    private const int DecisionMilliseconds = 20_000;
    private sealed record DecisionDeadline(long Window, PromptId Prompt, int Seat, bool Public, long Started, int Delay);
    private DecisionDeadline? _decision;
    private long _decisionSequence;

    // Pump already found the exact human boundary. The public feed, not the
    // underlying private event stream, determines the time for the preceding plays.
    private void SetDecisionDeadline(GameSnapshot host, PendingDecision? pending, long previousCue)
    {
        if (pending is null || pending.Kind is DecisionKind.SelectGeneral or DecisionKind.SelectFaction or DecisionKind.OpeningHand ||
            host.TurnNumber == 0 || _members.Count(member => member is not null) < 2)
        {
            _decision = null;
            return;
        }
        // Simultaneous invitations have a single prompt id and one shared deadline.
        // A second participant replying or a replacement joining cannot renew it.
        if (_decision is { } current && current.Prompt == pending.PromptId)
        {
            _decision = current with { Seat = pending.PlayerSeat };
            return;
        }
        _decision = new(++_decisionSequence, pending.PromptId, pending.PlayerSeat,
            pending.Kind == DecisionKind.PlayCard && host.Phase == TurnPhase.Play && pending.PlayerSeat == host.CurrentSeat,
            _clock.GetTimestamp(), PresentationDelay(previousCue));
    }

    // The public draft and each target-card movement occupy the table in
    // their own right. Other effects (damage, passive skills) can share a play.
    private int PresentationDelay(long previousCue)
    {
        bool IsAi(int seat) => (uint)seat < (uint)_ai.Length && _ai[seat];
        var playMilliseconds = 0;
        var effect = false;
        foreach (var cue in _feed.Snapshot)
        {
            if (cue.Sequence <= previousCue) continue;
            if (cue.Harvest is { } draft)
                playMilliseconds += draft.Stage switch
                {
                    "Pick" when cue.TargetSeats is [var recipient] && IsAi(recipient) => 600,
                    "Open" or "Pick" => 420,
                    _ => 0
                };
            else if (cue.Kind is BattleCueKind.Card or BattleCueKind.Response)
                playMilliseconds += IsAi(cue.SourceSeat) ? 600 : 350;
            else if (cue.OriginZone is not null && cue.Kind is BattleCueKind.CardTransfer or BattleCueKind.CardDiscard or BattleCueKind.CardRemoved)
                playMilliseconds += 500;
            else if (cue.Kind == BattleCueKind.Judgment)
                playMilliseconds += cue.JudgmentStage is null or JudgmentCueStage.Resolved ? 740 : 350;
            else if (cue.Kind == BattleCueKind.PublicReveal && cue.CardKind is not null)
                playMilliseconds += 550;
            else if (cue.Kind == BattleCueKind.LightningTransfer)
                playMilliseconds += 500;
            else if (cue.Kind is BattleCueKind.FireAttackResult or BattleCueKind.FaceState)
                playMilliseconds += 350;
            else if (cue.Kind == BattleCueKind.Draw && cue.DrawCount > 0)
                playMilliseconds += 300;
            else if (cue.Kind is BattleCueKind.Skill or BattleCueKind.Weapon or BattleCueKind.ChainState or
                BattleCueKind.Damage or BattleCueKind.HpLoss or BattleCueKind.Recovery or BattleCueKind.Death or
                BattleCueKind.Dying or BattleCueKind.Rescued or BattleCueKind.ChainPropagation or BattleCueKind.Stage or
                BattleCueKind.PublicReveal)
                effect = true;
        }
        return Math.Min(3_000, Math.Max(playMilliseconds, effect ? 350 : 0));
    }

    private int DecisionRemaining(DecisionDeadline window)
    {
        var duration = DecisionMilliseconds + window.Delay;
        return duration - (int)Math.Clamp(_clock.GetElapsedTime(window.Started).TotalMilliseconds, 0, duration);
    }

    // The trusted server clock runs independently of tab visibility or network activity.
    // Reading it must not increment the command revision, including after a reconnect.
    private int ElapsedMilliseconds => _clockStarted is { } start
        ? (int)Math.Clamp(_clock.GetElapsedTime(start).TotalMilliseconds, 0, _timeBudget) : 0;

    private RoomView WithClock(RoomView view)
    {
        var elapsed = ElapsedMilliseconds;
        var remaining = _clockStarted is null ? int.MaxValue : _timeBudget - elapsed;
        if (_decision is { } window)
        {
            var total = Math.Min(remaining, DecisionRemaining(window));
            int? actor = view.Game?.PendingDecision?.PromptId == window.Prompt ? view.ViewerSeat :
                window.Public ? window.Seat : null;
            view = view with { DecisionClock = new(window.Window, actor, DecisionMilliseconds,
                Math.Min(total, DecisionMilliseconds), Math.Max(0, total - DecisionMilliseconds)) };
        }
        if (_clockStarted is null) return view;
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
        if (_retired || _phase != RoomPhase.Playing || _game is null) _decision = null;
        var due = _decision is { } pending ? DecisionRemaining(pending) : int.MaxValue;
        if (!_retired && _phase == RoomPhase.Playing && _game is not null &&
            (Mode.GroupId == "nian" && _game.IsNianClockRunning || Mode.GroupId == "wushuang" && _game.IsWushuangClockRunning))
        {
            if (_clockStarted is null)
            {
                _clockStarted = _clock.GetTimestamp();
                _timeBudget = _game.NianRemainingMilliseconds ?? _game.WushuangRemainingMilliseconds!.Value;
            }
            var elapsed = ElapsedMilliseconds;
            due = Math.Min(due, _timeBudget - elapsed);
            if (ActiveShop() is { } shop)
            {
                if ((shop.WindowId, shop.Seat) != _shopWindow)
                {
                    _shopWindow = (shop.WindowId, shop.Seat);
                    _shopDeadline = elapsed + (shop.Phase == WushuangShopPhase.OpeningTactic ? 15_000 : 20_000);
                }
                due = Math.Min(due, _shopDeadline - elapsed);
            }
            else _shopWindow = null;
        }
        else _clockStarted = null;
        if (due == int.MaxValue)
        {
            _deadlineTimer?.Dispose();
            _deadlineTimer = null;
            return;
        }
        _deadlineTimer ??= _clock.CreateTimer(_ => OnDeadline(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _deadlineTimer.Change(TimeSpan.FromMilliseconds(Math.Max(1, due)), Timeout.InfiniteTimeSpan);
    }

    private void OnDeadline()
    {
        lock (_gate)
        {
            try
            {
                if (_deadlineTimer is not null && !ResolveDeadline(ElapsedMilliseconds)) ScheduleDeadline();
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
        var game = _game!;
        var expired = _clockStarted is not null && elapsed >= _timeBudget;
        if (!expired && _decision is { } pending)
        {
            if (DecisionRemaining(pending) > 0) return false;
            var before = game.Events.Count;
            CommitElapsed(elapsed);
            // A simultaneous invitation may still be waiting for several people.
            // Re-read each private view after the preceding answer, never replay
            // an old handle or time out an unrelated child prompt.
            var answered = new HashSet<int>();
            while (_decision is { } current && current.Window == pending.Window)
            {
                var view = game.CreateSnapshot(current.Seat);
                if (view.PendingDecision?.PromptId != current.Prompt || _members[current.Seat] is null ||
                    !answered.Add(current.Seat))
                    throw new InvalidOperationException("The timed decision is no longer pending.");
                var command = LanSeatBot.TimeoutCommand(game, view);
                var result = GameDiagnostics.Submit(game, command, Reports);
                if (!result.Accepted) throw new InvalidOperationException(result.Error?.Message);
                AdvanceMatch(before);
                before = game.Events.Count;
            }
            Changed("操作时间已到，已自动完成本次操作。", activity: false);
            return true;
        }
        if (_clockStarted is null) return false;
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
            Mode.GroupId == "nian" ? "三十分钟已到，年兽挑战结束。" : "十五分钟已到，按剩余体力结算。", activity: false);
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
