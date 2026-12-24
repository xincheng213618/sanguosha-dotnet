using System.Security.Cryptography;
using CardGame.Core;

namespace CardGame.Lan;

public sealed partial class RoomDirectory(Func<int>? seedSource = null, TimeProvider? clock = null,
    IGameExceptionReportStore? reports = null)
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
    public JoinRoomResult Create(CreateRoomRequest request, bool quick = false, ContentRegistry? customContent = null)
    {
        CheckProtocol(request.ProtocolVersion);
        var mode = LanContent.GetMode(request.ModeId);
        ValidateSetup(mode, request, quick, customContent);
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
            var room = new GameRoom(id, request.Name, mode, seedSource, clock)
                { IsQuickMatch = quick, OverrideContent = customContent, Setup = request, Reports = reports };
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
    private static void ValidateSetup(LanMode mode, CreateRoomRequest request, bool quick, ContentRegistry? customContent)
    {
        if (!quick && !mode.Multiplayer)
            throw new RoomException("这个模式只能与 AI 对局，请选择快速开局。");
        if (!quick && request.HumanTeamId is not null && mode.HumanSeatSlots is null)
            throw new RoomException("只有协作活动可以为多人房间指定阵营。");
        if (!quick && (request.HumanGuanduRole is not null || request.WenheAspirationRank is not null))
            throw new RoomException("多人官渡随机分配阵营和职责，文和乱武所有人均以夺冠为目标。");
        if (!quick && (request.HumanRole is not null || request.ConfirmOpeningHand ||
                       request.UseCustomGenerals || customContent is not null))
            throw new RoomException("多人房间不支持指定身份、换起手牌或自定义武将。");
        if ((request.UseCustomGenerals || customContent is not null) && mode.GroupId is not ("classic" or "boundary"))
            throw new RoomException("自定义武将仅可用于单人正式身份局或界限突破局。");
        LanContent.ResolveDeckId(mode, request.DeckId);
        if (request.HumanRole is { } role && (mode.Category != "identity" ||
            role is not (Role.Lord or Role.Loyalist or Role.Rebel or Role.Renegade)))
            throw new RoomException("这个模式不支持所选身份。");
        if (request.HumanTeamId is { } team && mode.TeamChoices?.Any(t => t.Id == team) != true)
            throw new RoomException("这个模式不支持所选阵营。");
        if (request.HumanGuanduRole is { } guandu && mode.GuanduRoleChoices?.Any(r => r.Id == guandu.ToString()) != true)
            throw new RoomException("这个模式不支持所选官渡职责。");
        if (request.WenheAspirationRank is { } rank && mode.AspirationRanks?.Contains(rank) != true)
            throw new RoomException("这个模式不支持所选志向。");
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
