using System.Security.Cryptography;
using System.Text.Json;
using CardGame.Core;

namespace CardGame.Lan;

/// <summary>One serialized authority per room. Tokens bind a connection to a seat, never to client-supplied actor ids.</summary>
public sealed partial class GameRoom
{
    private sealed class Member(string name, string token, long now)
    {
        public string Name { get; } = name;
        public string Token { get; } = token;
        public bool Ready { get; set; }
        public long LastContact { get; set; } = now;
        public int Streams { get; set; }
        public bool CanRelease { get; set; }
        public Dictionary<Guid, (string Input, bool Accepted, string? Error)> Requests { get; } = [];
        public Queue<Guid> RequestOrder { get; } = new();
    }
    private readonly object _gate = new();
    private readonly Member?[] _members;
    private readonly bool[] _ai;
    private readonly Dictionary<int, LanSeatBot> _replacements = [];
    private readonly List<string> _messages = [];
    private readonly Dictionary<int, RoomView> _views = [];
    private readonly PublicBattleFeed _feed = new();
    private readonly TimeProvider _clock;
    private long _lastActivity;
    private bool _retired;
    private volatile RoomSummary _summary;
    private TaskCompletionSource? _changed;
    private GameEngine? _game;
    private RoomPhase _phase;
    private int _hostSeat;
    private long _version;
    private readonly Func<int> _seedSource;
    public string Id { get; }
    public string Name { get; }
    public LanMode Mode { get; }
    internal bool IsQuickMatch { get; init; }

    public GameRoom(string id, string name, LanMode mode, Func<int>? seedSource = null, TimeProvider? clock = null)
    {
        Id = id; Name = ValidateName(name, "房间名称"); Mode = mode;
        _members = new Member?[mode.PlayerCount]; _ai = new bool[mode.PlayerCount];
        _seedSource = seedSource ?? (() => RandomNumberGenerator.GetInt32(int.MaxValue));
        _clock = clock ?? TimeProvider.System;
        _lastActivity = _clock.GetTimestamp();
        _summary = SummaryCore();
    }

    public JoinRoomResult Join(string name, int? requestedSeat = null)
    {
        lock (_gate)
        {
            if (_retired) throw new RoomException("房间已经关闭。", 404);
            if (_phase != RoomPhase.Waiting) throw new RoomException("本局已开始，不能加入新玩家。", 409);
            var seat = requestedSeat ?? Enumerable.Range(0, _members.Length).FirstOrDefault(i => _members[i] is null && !_ai[i], -1);
            if (seat < 0 || seat >= _members.Length || _members[seat] is not null || _ai[seat])
                throw new RoomException("这个房间没有可用的空位。", 409);
            var firstHuman = _members.All(m => m is null);
            if (firstHuman) _hostSeat = seat;
            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var member = new Member(ValidateName(name, "玩家昵称"), token, _clock.GetTimestamp()) { Ready = firstHuman };
            _members[seat] = member;
            RefreshPresence();
            Changed($"{member.Name} 加入了 {seat + 1} 号位。");
            return new(new(Id, token, seat), View(seat));
        }
    }

    // Lobby reads cannot wait on an unrelated room's AI or game initialization.
    public RoomSummary Summary() => _summary;
    private RoomSummary SummaryCore() => new(Id, Name, Mode.Id, Mode.Name, _members.Length,
        _members.Count(m => m is not null), _ai.Count(ai => ai), _phase);
    public RoomView Read(string token) { lock (_gate) return View(Authenticate(token)); }

    /// <summary>Wait for a newer room view without queuing private payloads on a slow connection.</summary>
    public Task WaitForChangeAsync(string token, long version, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            Authenticate(token);
            if (version != _version) return Task.CompletedTask; // A write may have occurred during the previous send.
            return (_changed ??= new(TaskCreationOptions.RunContinuationsAsynchronously)).Task.WaitAsync(cancellationToken);
        }
    }

    // A directory lookup and the following Join are separate. Close the room under its own
    // lock before removing it so a stale reference cannot resurrect an orphaned room.
    internal bool TryRetire()
    {
        if (!Monitor.TryEnter(_gate)) return false;
        try
        {
            if (_members.Any(member => member is not null) &&
                (_activeStreams > 0 || _clock.GetElapsedTime(_lastActivity) < TimeSpan.FromHours(2))) return false;
            _retired = true;
            return true;
        }
        finally { Monitor.Exit(_gate); }
    }

    public RoomReply Edit(string token, RoomEditRequest edit)
    {
        lock (_gate)
        {
            var actor = Authenticate(token);
            if (edit.ExpectedVersion != _version) return new(false, "房间已更新，请重试。", View(actor));
            if (edit.Operation == "seat:release")
            {
                if (_phase is not (RoomPhase.Waiting or RoomPhase.Playing) || edit.Seat is not { } target ||
                    target < 0 || target >= _members.Length || target == actor ||
                    _members[target] is not { CanRelease: true, Streams: 0 })
                    return new(false, "只能释放已离线满两分钟的其他真人座位。", View(actor));
                LeaveCore(target, disconnected: true);
                return new(true, null, View(actor));
            }
            if (_phase != RoomPhase.Waiting) return new(false, "本局已经开始，座位不能再修改。", View(actor));
            if (edit.Operation == "ready")
            {
                _members[actor]!.Ready = edit.Ready ?? !_members[actor]!.Ready;
                Changed($"{_members[actor]!.Name} {(_members[actor]!.Ready ? "已准备" : "取消准备")}。");
            }
            else
            {
                if (actor != _hostSeat) throw new RoomException("只有房主可以安排 AI 或开始对局。", 403);
                switch (edit.Operation)
                {
                    case "ai:add":
                    case "ai:remove":
                        if (edit.Seat is not { } seat || seat < 0 || seat >= _members.Length || _members[seat] is not null)
                            throw new RoomException("请选择空位或 AI 座位。");
                        _ai[seat] = edit.Operation == "ai:add";
                        Changed($"{seat + 1} 号位{(_ai[seat] ? "已添加 AI" : "已设为空位")}。");
                        break;
                    case "ai:fill":
                        for (var i = 0; i < _members.Length; i++) if (_members[i] is null) _ai[i] = true;
                        Changed("空位已补齐 AI。");
                        break;
                    case "start":
                        if (Enumerable.Range(0, _members.Length).Any(i => _members[i] is null && !_ai[i]) ||
                            _members.Any(m => m is { Ready: false }))
                            return new(false, "请补齐所有空位，并等待每位真人准备。", View(actor));
                        Start();
                        break;
                    default: throw new RoomException("未知的房间操作。");
                }
            }
            return new(true, null, View(actor));
        }
    }

    public void Leave(string token) { lock (_gate) LeaveCore(Authenticate(token), disconnected: false); }

    private void LeaveCore(int seat, bool disconnected)
    {
        var name = _members[seat]!.Name;
        var message = disconnected ? $"{name} 离线超过两分钟，座位已释放" : $"{name} 离开房间";
        _members[seat] = null;
        if (seat == _hostSeat)
        {
            _hostSeat = Array.FindIndex(_members, m => m is not null);
            if (_hostSeat >= 0) _members[_hostSeat]!.Ready = true;
            else _retired = true;
        }
        if (_phase != RoomPhase.Playing || _retired)
        {
            Changed(message + "。");
            return;
        }
        _ai[seat] = true;
        _replacements.Add(seat, new(seat, _game!.Seed));
        try
        {
            AdvanceMatch(_game.Events.Count);
            Changed($"{message}，{seat + 1} 号位由 AI 接管。");
        }
        catch { FaultMatch(); throw; }
    }

    public RoomReply Submit(string token, RoomInput input)
    {
        lock (_gate)
        {
            var seat = Authenticate(token);
            var member = _members[seat]!;
            if (input.RequestId == Guid.Empty) throw new RoomException("操作缺少请求编号。");
            var fingerprint = JsonSerializer.Serialize(input, LanProtocol.Json);
            if (member.Requests.TryGetValue(input.RequestId, out var previous))
                return previous.Input == fingerprint ? new(previous.Accepted, previous.Error, View(seat))
                    : new(false, "同一个请求编号不能用于不同操作。", View(seat));
            var accepted = false;
            string? error = null;
            if (_phase != RoomPhase.Playing || _game is null) error = "当前牌局不能接受操作。";
            else
            {
                try
                {
                    var command = LanActions.CreateCommand(_game, seat, input);
                    var eventIndex = _game.Events.Count;
                    var result = _game.Submit(command);
                    accepted = result.Accepted;
                    error = result.Error?.Message;
                    if (accepted)
                    {
                        AdvanceMatch(eventIndex);
                        Changed(null);
                    }
                }
                catch (RoomException exception) when (!accepted) { error = exception.Message; }
                catch
                {
                    FaultMatch();
                    throw; // Server logs the failure; no private diagnostic data is sent to a player.
                }
            }
            member.Requests[input.RequestId] = (fingerprint, accepted, error);
            member.RequestOrder.Enqueue(input.RequestId);
            if (member.RequestOrder.Count > 128) member.Requests.Remove(member.RequestOrder.Dequeue());
            return new(accepted, error, View(seat));
        }
    }

    private void Start()
    {
        try
        {
            _game = GameEngine.CreateStandard(new GameOptions
            {
                Seed = _seedSource(), PlayerCount = Mode.PlayerCount,
                ModeId = Mode.ContentModeId, HumanSeat = _hostSeat, HumanRole = null,
                HumanSeats = Enumerable.Range(0, _members.Length).Where(i => _members[i] is not null).ToArray(),
                UseInteractiveSetup = true, ConfirmOpeningHand = false,
                AiPolicyVersion = AiDecisionPolicy.CurrentVersion
            }, LanContent.Content);
            var start = _game.Submit(new StartGameCommand());
            if (!start.Accepted) throw new InvalidOperationException(start.Error?.Message);
            Pump();
            AddPublicEvents(0);
            _phase = RoomPhase.Playing;
            Changed("对局开始，请按各自的提示选将，AI 自动选将。");
        }
        catch { _phase = RoomPhase.Faulted; Changed("开局失败，请查看服务端日志。"); throw; }
    }

    private void FaultMatch()
    {
        _phase = RoomPhase.Faulted;
        Changed("对局遇到异常，房间已暂停。请查看服务端日志。");
    }

    private void AdvanceMatch(int eventIndex)
    {
        Pump();
        AddPublicEvents(eventIndex);
        if (_game!.State.Status != EngineStatus.Completed) return;
        _phase = RoomPhase.Completed;
        _messages.Add("本局已结束。");
    }

    private void Pump()
    {
        var game = _game!;
        var advances = 0;
        // A dead spectator may be the last connected member. Several full turns of
        // replacement decisions can then be necessary before a terminal state.
        for (var step = 0; game.State.Status != EngineStatus.Completed; step++)
        {
            if (step >= 8192) throw new InvalidOperationException("Replacement players did not reach a player boundary.");
            GameCommand? command = null;
            for (var seat = 0; seat < _members.Length; seat++)
            {
                if (_members[seat] is null && !_replacements.ContainsKey(seat)) continue;
                var view = game.CreateSnapshot(seat);
                if (view.PendingDecision is null) continue;
                if (_members[seat] is not null) return;
                command = _replacements[seat].Decide(view, game.GetLegalActions(seat));
                break;
            }
            // Some native continuations intentionally return Running before the next decision.
            if (command is null)
            {
                if (++advances > 4) throw new InvalidOperationException("The match did not reach a player boundary.");
                command = new AdvanceCommand(game.Revision);
            }
            else advances = 0;
            var result = game.Submit(command);
            if (!result.Accepted) throw new InvalidOperationException(result.Error?.Message);
        }
    }

    private RoomView View(int seat)
    {
        if (_views.TryGetValue(seat, out var cached)) return cached;
        var seats = Enumerable.Range(0, _members.Length).Select(i => new RoomSeat(i,
            _members[i] is not null ? RoomSeatKind.Human : _ai[i] ? RoomSeatKind.Ai : RoomSeatKind.Empty,
            _members[i]?.Name ?? (_ai[i] ? $"AI {i + 1}" : "空位"), _members[i]?.Ready ?? _ai[i], i == _hostSeat)
            { CanRelease = _phase is RoomPhase.Waiting or RoomPhase.Playing && _members[i]?.CanRelease == true }).ToArray();
        // Never use GameEngine.State/CommandResult.State here: they belong to the legacy primary viewer.
        var game = _game is not null && !_game.IsFaulted ? _game.CreateSnapshot(seat) : null;
        if (game is not null && _replacements.Count > 0)
            game = game with { Players = game.Players.Select(player => _replacements.ContainsKey(player.Seat)
                ? player with { IsHuman = false } : player).ToArray() };
        var view = new RoomView(_summary, _version, seat, seat == _hostSeat, seats, game,
            _phase == RoomPhase.Playing ? LanActions.Describe(_game!, seat) : [], _messages.ToArray())
            { Cues = _feed.Snapshot };
        _views[seat] = view;
        return view;
    }

    private void AddPublicEvents(int start)
    {
        var committed = _game!.Events.Skip(start).ToArray();
        _feed.Append(committed, _game.CreateSnapshot(_hostSeat));
        foreach (var envelope in committed)
        {
            var message = envelope.Payload switch
            {
                CardUsedEvent card => $"{card.SourceSeat + 1} 号位对 {card.TargetSeat + 1} 号位使用【{CardCatalog.Get(card.CardKind).DisplayName}】。",
                GroupCardUsedEvent card => $"{card.SourceSeat + 1} 号位使用【{CardCatalog.Get(card.CardKind).DisplayName}】。",
                TurnStartedEvent turn => $"轮到 {turn.ActorSeat + 1} 号位行动。",
                _ => null
            };
            if (message is not null) _messages.Add(message);
        }
    }
    private int Authenticate(string token)
    {
        if (_retired) throw new RoomException("房间已经关闭。", 404);
        var seat = Array.FindIndex(_members, member => member is not null && member.Token == token);
        if (seat < 0) throw new RoomException("房间连接凭证无效，请重新加入。", 401);
        _members[seat]!.LastContact = _lastActivity = _clock.GetTimestamp();
        RefreshPresence();
        return seat;
    }
    private void Changed(string? message)
    {
        _summary = SummaryCore();
        _lastActivity = _clock.GetTimestamp();
        if (message is not null) _messages.Add(message);
        if (_messages.Count > 60) _messages.RemoveRange(0, _messages.Count - 60);
        InvalidateViews();
    }
    private void InvalidateViews()
    {
        _version++; _views.Clear();
        _changed?.TrySetResult();
        _changed = null;
    }
    public static string ValidateName(string? name, string label)
    {
        name = name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 30 || name.Any(char.IsControl))
            throw new RoomException($"{label}须为 1–30 个字符。");
        return name;
    }
}
