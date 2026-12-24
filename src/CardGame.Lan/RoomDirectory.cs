using System.Security.Cryptography;

namespace CardGame.Lan;

public sealed class RoomDirectory(Func<int>? seedSource = null, TimeProvider? clock = null)
{
    private readonly object _gate = new();
    private readonly Dictionary<string, GameRoom> _rooms = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _creating = new();
    public IReadOnlyList<RoomSummary> List(string? modeId = null)
    {
        lock (_gate)
        {
            CollectClosedRooms();
            return _rooms.Values.Where(room => !room.IsQuickMatch).Select(room => room.Summary())
                .Where(room => modeId is null || room.ModeId == modeId).ToArray();
        }
    }
    public JoinRoomResult Create(CreateRoomRequest request, bool quick = false)
    {
        CheckProtocol(request.ProtocolVersion);
        var mode = LanContent.Modes.SingleOrDefault(mode => mode.Id == request.ModeId)
            ?? throw new RoomException("当前服务器不支持这个模式。");
        string id;
        lock (_gate)
        {
            CollectClosedRooms();
            if (_rooms.Count + _creating.Count >= 64)
                throw new RoomException("服务器的 64 个房间已满，请稍后重试。", 409);
            do { id = RandomNumberGenerator.GetInt32(100000, 1000000).ToString(); }
            while (_rooms.ContainsKey(id) || !_creating.Add(id));
        }
        // Reserve capacity, not the directory lock. A quick match never exposes a joinable
        // intermediate room, and a failed initialization releases its reservation.
        try
        {
            var room = new GameRoom(id, request.Name, mode, seedSource, clock) { IsQuickMatch = quick };
            var result = room.Join(request.PlayerName);
            if (quick)
            {
                var token = result.Connection.Token;
                var fill = room.Edit(token, new(result.View.Version, "ai:fill"));
                if (!fill.Accepted) throw new RoomException(fill.Error ?? "补齐 AI 失败。", 409);
                var start = room.Edit(token, new(fill.View.Version, "start"));
                if (!start.Accepted) throw new RoomException(start.Error ?? "开局失败。", 409);
                result = result with { View = start.View };
            }
            lock (_gate)
            {
                _creating.Remove(id);
                _rooms.Add(id, room);
            }
            return result;
        }
        catch
        {
            lock (_gate) _creating.Remove(id);
            throw;
        }
    }
    public GameRoom Get(string id)
    {
        lock (_gate)
        {
            if (_rooms.TryGetValue(id, out var room))
            {
                if (!room.TryRetire()) return room;
                _rooms.Remove(id);
            }
            throw new RoomException("房间不存在，或服务器已经重启。", 404);
        }
    }
    private void CollectClosedRooms()
    {
        foreach (var id in _rooms.Where(pair => pair.Value.TryRetire()).Select(pair => pair.Key).ToArray())
            _rooms.Remove(id);
    }
    public static void CheckProtocol(int version)
    { if (version != LanProtocol.Version) throw new RoomException("客户端与服务器协议不兼容，请使用同一批代码构建。", 409); }
}
