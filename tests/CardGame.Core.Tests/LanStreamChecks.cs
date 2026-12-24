using System.Net;
using System.Net.WebSockets;
using System.Text.Json;
using CardGame.Core;
using CardGame.Lan;
using CardGame.Server;

internal static class LanStreamChecks
{
    public static void StreamsAndQuickMatch() => CheckServer().GetAwaiter().GetResult();
    public static void RoomLifetime() => CheckDirectory().GetAwaiter().GetResult();
    public static void DisconnectGrace() => CheckPresence().GetAwaiter().GetResult();

    private static async Task CheckServer()
    {
        await using var app = LanServer.Build(["--urls", "http://127.0.0.1:0", "--Logging:LogLevel:Default", "Warning"],
            new RoomDirectory(() => 337));
        await app.StartAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var ct = timeout.Token;
        try
        {
            var origin = app.Urls.Single();
            using var client = new LanClient(origin);
            var modes = await client.Modes(ct);
            foreach (var size in new[] { 5, 8 })
            foreach (var military in new[] { false, true })
            {
                var id = (military ? "identity:lan-military-" : "identity:lan-") + size;
                var mode = modes.Single(m => m.Id == id);
                var content = LanContent.Content;
                var setup = content.Modes[LanContent.Modes.Single(m => m.Id == id).ContentModeId];
                Require(mode.PlayerCount == size && mode.DeckId == (military ? "classic:standard-deck" : "classic:standard-108") &&
                    setup.Id.StartsWith("identity:classic-", StringComparison.Ordinal) && setup.GeneralCandidateCount == 3 &&
                    setup.DeckId == mode.DeckId && content.Decks[mode.DeckId].PhysicalCards!.Count == (military ? 160 : 108) &&
                    setup.GeneralPoolIds is { Count: 25 } pool && pool.All(g =>
                        g.StartsWith("classic:", StringComparison.Ordinal) && content.IsGeneralPlayable(g) &&
                        content.Generals[g].PortraitKey == g[8..].Replace('-', '_')),
                    "The room used an incorrect classic roster, portrait or deck.");
                var match = await client.Quick(new("私人牌桌", "独自练习", id), ct);
                Require(match.View is { IsHost: true, Room.Phase: RoomPhase.Playing, Room.Humans: 1 } &&
                    match.View.Room.Ai == size - 1 && match.View.Game?.PendingDecision?.Kind == DecisionKind.SelectGeneral &&
                    (await client.Rooms(id, ct)).Length == 0, "A quick match was visible, incomplete or waiting for others.");
                var play = await SelectFirst(client, match.Connection, match.View, ct);
                Require(play.Game?.PendingDecision is not null && play.Actions.Count > 0 &&
                    play.Game.Players.All(p => p.MaxHp == content.Generals[p.GeneralId].BaseHp + (p.Role == Role.Lord ? 1 : 0)),
                    "Quick match did not advance to the human with classic HP rules.");
                await client.Leave(match.Connection, ct);
                try { await client.Read(match.Connection, ct); throw new Exception("Abandoned quick match still alive."); }
                catch (RoomException error) when (error.StatusCode == 404) { }
            }

            var host = await client.Create(new("军争牌桌", "房主", "identity:lan-military-8"), ct);
            var h = host.Connection;
            var uri = new UriBuilder(origin) { Scheme = "ws", Path = $"/api/rooms/{h.RoomId}/stream" }.Uri;
            await RejectUpgrade(uri, null, HttpStatusCode.Forbidden, ct);
            await RejectUpgrade(uri, "https://other.invalid", HttpStatusCode.Forbidden, ct);
            await RejectUpgrade(new UriBuilder(uri) { Query = "invalid=yes" }.Uri, origin, HttpStatusCode.BadRequest, ct);

            var other = await client.Create(new("另一房间", "其他玩家", "identity:lan-5"), ct);
            using (var wrongRoom = await Open(uri, origin, other.Connection.Token, ct))
                await RequireError(wrongRoom, ct);
            using var hostStream = await Open(uri, origin, h.Token, ct);
            Require((await Read<RoomView>(hostStream, ct)).Version == host.View.Version, "No initial host view.");
            var guest = await client.Join(h.RoomId, new("临时玩家", 7), ct);
            var joined = await Read<RoomView>(hostStream, ct);
            Require(joined.ViewerSeat == h.Seat && joined.Room.Humans == 2 && joined.Version == guest.View.Version,
                "Host did not receive own updated view after join.");

            using (var old = await Open(uri, origin, guest.Connection.Token, ct))
            {
                Require((await Read<RoomView>(old, ct)).ViewerSeat == 7, "Guest stream used the host seat.");
                await client.Leave(guest.Connection, ct);
                await RequireError(old, ct);
            }
            Require((await Read<RoomView>(hostStream, ct)).Room.Humans == 1, "Leave did not wake the lobby.");
            var replacement = await client.Join(h.RoomId, new("新玩家", 7), ct);
            var g = replacement.Connection;
            using (var revoked = await Open(uri, origin, guest.Connection.Token, ct))
                await RequireError(revoked, ct);
            var version = (await Read<RoomView>(hostStream, ct)).Version;
            var filled = await client.Edit(h, new(version, "ai:fill"), ct);
            var ready = await client.Edit(g, new(filled.View.Version, "ready", Ready: true), ct);
            var started = await client.Edit(h, new(ready.View.Version, "start"), ct);
            Require(started.Accepted && started.View.Room.Ai == 6, "Military room could not start.");
            RoomView hostView;
            do { hostView = await Read<RoomView>(hostStream, ct); } while (hostView.Version < started.View.Version);
            using var guestStream = await Open(uri, origin, g.Token, ct);
            var guestView = await Read<RoomView>(guestStream, ct);
            for (var turn = 0; turn < 2; turn++)
            {
                Require(hostView.ViewerSeat == h.Seat && guestView.ViewerSeat == g.Seat &&
                    hostView.Version == guestView.Version && (hostView.Actions.Count == 0) != (guestView.Actions.Count == 0),
                    "Private choice was broadcast to multiple seats or a view got out of sync.");
                var (actor, view) = hostView.Actions.Count > 0 ? (h, hostView) : (g, guestView);
                var result = await SelectFirst(client, actor, view, ct);
                hostView = await Read<RoomView>(hostStream, ct);
                guestView = await Read<RoomView>(guestStream, ct);
                Require(hostView.Version == result.Version && guestView.Version == result.Version, "A seat missed the command.");
            }
            await guestStream.CloseAsync(WebSocketCloseStatus.NormalClosure, null, ct);
            using var reconnect = await Open(uri, origin, g.Token, ct);
            var restored = await Read<RoomView>(reconnect, ct);
            Require(restored.Version == guestView.Version && restored.Game?.HumanSeat == 7 &&
                restored.Game.Players.All(p => p.Seat == 7 || p.Hand.Count == 0) &&
                restored.Game.Players[7].Hand.Count > 0 && restored.Game.Seed is null, "Private reconnect failed.");
            Require((await client.Read(other.Connection, ct)).Version == other.View.Version, "Another room was mutated.");
            await reconnect.SendAsync("input"u8.ToArray(), WebSocketMessageType.Text, true, ct);
            await RequireError(reconnect, ct);
            await client.Leave(h, ct);
            await RequireError(hostStream, ct);
            var transferred = await client.Read(g, ct);
            Require(transferred.IsHost && transferred.Room.Humans == 1 && transferred.Room.Ai == 7 &&
                transferred.Seats[h.Seat].Kind == RoomSeatKind.Ai && !transferred.Game!.Players[h.Seat].IsHuman,
                "Explicit leave did not revoke the host and transfer control.");
        }
        finally { await app.StopAsync(); }
    }

    private static async Task<RoomView> SelectFirst(LanClient client, RoomConnection seat, RoomView view, CancellationToken ct)
    {
        var prompt = view.Game!.PendingDecision!;
        Require(prompt.Kind == DecisionKind.SelectGeneral && view.Actions.First().General is not null,
            "Starting a game failed to publish the viewer's general choices.");
        var reply = await client.Submit(seat, new(Guid.NewGuid(), view.Game.Revision, prompt.PromptId.Value,
            view.Actions[0].Id), ct);
        Require(reply.Accepted, reply.Error ?? "General selection was rejected.");
        return reply.View;
    }

    private static async Task<ClientWebSocket> Open(Uri uri, string origin, string token, CancellationToken ct)
    {
        var socket = new ClientWebSocket();
        try
        {
            socket.Options.SetRequestHeader("Origin", origin);
            await socket.ConnectAsync(uri, ct);
            var greeting = JsonSerializer.SerializeToUtf8Bytes(new { token });
            await socket.SendAsync(greeting.AsMemory(0, 8), WebSocketMessageType.Text, false, ct);
            await socket.SendAsync(greeting.AsMemory(8), WebSocketMessageType.Text, true, ct);
            return socket;
        }
        catch { socket.Dispose(); throw; }
    }

    private static async Task RejectUpgrade(Uri uri, string? origin, HttpStatusCode status, CancellationToken ct)
    {
        using var socket = new ClientWebSocket();
        socket.Options.CollectHttpResponseDetails = true;
        if (origin is not null) socket.Options.SetRequestHeader("Origin", origin);
        try { await socket.ConnectAsync(uri, ct); throw new Exception("Unsafe WebSocket upgrade accepted."); }
        catch (WebSocketException) when (socket.HttpStatusCode == status) { }
    }

    private static async Task<T> Read<T>(ClientWebSocket socket, CancellationToken ct) where T : class
    {
        using var data = new MemoryStream();
        var buffer = new byte[4096];
        while (true)
        {
            var part = await socket.ReceiveAsync(buffer.AsMemory(), ct);
            Require(part.MessageType == WebSocketMessageType.Text, "Expected a JSON message.");
            data.Write(buffer, 0, part.Count);
            if (part.EndOfMessage) break;
        }
        return JsonSerializer.Deserialize<T>(data.ToArray(), LanProtocol.Json) ?? throw new Exception("Empty message.");
    }

    private static async Task RequireError(ClientWebSocket socket, CancellationToken ct)
    {
        var error = await Read<LanError>(socket, ct);
        Require(!string.IsNullOrWhiteSpace(error.Error), "Invalid token received a player view.");
        var close = await socket.ReceiveAsync(new byte[1].AsMemory(), ct);
        Require(close.MessageType == WebSocketMessageType.Close && socket.CloseStatus == WebSocketCloseStatus.PolicyViolation,
            "Invalid subscription stayed open.");
    }

    private sealed class ManualClock : TimeProvider
    {
        private long _tick;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Interlocked.Read(ref _tick);
        public void Advance(int seconds = 10800) => Interlocked.Add(ref _tick, TimeSpan.FromSeconds(seconds).Ticks);
    }

    private static async Task CheckPresence()
    {
        var clock = new ManualClock();
        var rooms = new RoomDirectory(() => 337, clock);
        await using var app = LanServer.Build(["--urls", "http://127.0.0.1:0", "--Logging:LogLevel:Default", "Warning"], rooms);
        await app.StartAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        try
        {
            var origin = app.Urls.Single();
            using var client = new LanClient(origin);
            var host = (await client.Create(new("网络", "房主", "identity:lan-5"), ct)).Connection;
            var guest = (await client.Join(host.RoomId, new("访客"), ct)).Connection;
            var room = rooms.Get(host.RoomId);
            var uri = new UriBuilder(origin) { Scheme = "ws", Path = $"/api/rooms/{host.RoomId}/stream" }.Uri;
            using var viewer = await Open(uri, origin, guest.Token, ct);
            var initial = await Read<RoomView>(viewer, ct);
            using (var first = room.OpenSubscription(host.Token))
            using (var second = room.OpenSubscription(host.Token))
            {
                first.Dispose();
                clock.Advance(300);
                var live = await client.Read(guest, ct);
                Require(live.Version == initial.Version && !live.Seats[host.Seat].CanRelease &&
                    !(await client.Edit(guest, new(live.Version, "seat:release", host.Seat), ct)).Accepted,
                    "A live socket lost its seat after a second connection closed.");
            }
            clock.Advance(119);
            var almost = await client.Read(guest, ct);
            Require(almost.Version == initial.Version && !almost.Seats[host.Seat].CanRelease,
                "Disconnect grace was not counted from the last socket close.");
            clock.Advance(1);
            // No HTTP polling here. The subscribed room must publish eligibility independently.
            var expired = await Read<RoomView>(viewer, ct);
            Require(expired.Seats[host.Seat].CanRelease && expired.Room.Humans == 2 &&
                expired.Version > initial.Version, "Presence did not publish an actionable but occupied seat.");
            await client.Read(host, ct);
            var restored = await Read<RoomView>(viewer, ct);
            Require(!restored.Seats[host.Seat].CanRelease && restored.Version > expired.Version &&
                !(await client.Edit(guest, new(expired.Version, "seat:release", host.Seat), ct)).Accepted &&
                !(await client.Edit(guest, new(restored.Version, "seat:release", guest.Seat), ct)).Accepted,
                "A stale release displaced a reconnected seat or allowed self-removal.");
            clock.Advance(119);
            await client.Read(host, ct);
            clock.Advance(119);
            Require((await client.Read(guest, ct)).Version == restored.Version, "HTTP heartbeats churned room versions.");
            clock.Advance(1);
            var next = await client.Read(guest, ct);
            var promoted = await client.Edit(guest, new(next.Version, "seat:release", host.Seat), ct);
            Require(promoted.Accepted && promoted.View.IsHost && promoted.View.Seats[host.Seat].Kind == RoomSeatKind.Empty,
                "A guest could not explicitly release the offline host.");
            var replacement = await client.Join(host.RoomId, new("新成员", host.Seat), ct);
            try { await client.Read(host, ct); throw new Exception("Old credential inherited the replacement's seat."); }
            catch (RoomException error) when (error.StatusCode == 401) { }
            Require(!(await client.Edit(guest, new(next.Version, "seat:release", host.Seat), ct)).Accepted &&
                replacement.Connection.Token != host.Token, "Duplicate release displaced a new member.");

            var gameHost = (await client.Create(new("断线接管", "房主", "identity:lan-5"), ct)).Connection;
            var peer = await client.Join(gameHost.RoomId, new("队友"), ct);
            var ready = await client.Edit(peer.Connection, new(peer.View.Version, "ready", Ready: true), ct);
            var filled = await client.Edit(gameHost, new(ready.View.Version, "ai:fill"), ct);
            var started = await client.Edit(gameHost, new(filled.View.Version, "start"), ct);
            var (absent, present) = started.View.Actions.Count > 0 ? (gameHost, peer.Connection) : (peer.Connection, gameHost);
            clock.Advance(120);
            var frozen = await client.Read(present, ct);
            Require(frozen.Seats[absent.Seat].CanRelease && frozen.Game!.Revision == started.View.Game!.Revision &&
                frozen.Actions.Count == 0, "The server automatically took over a pending private decision.");
            var resumed = await client.Edit(present, new(frozen.Version, "seat:release", absent.Seat), ct);
            Require(resumed.Accepted && resumed.View.Room.Ai == 4 && resumed.View.Seats[absent.Seat].Kind == RoomSeatKind.Ai &&
                resumed.View.Game?.PendingDecision?.PlayerSeat == present.Seat, "Offline drafter still blocked the game.");
        }
        finally { await app.StopAsync(); }
    }

    private static async Task CheckDirectory()
    {
        var clock = new ManualClock();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        var rooms = new RoomDirectory(() =>
        {
            entered.SetResult();
            if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException("Quick match blocked directory access.");
            throw new InvalidOperationException("Injected setup failure");
        }, clock);
        var request = new CreateRoomRequest("测试房", "玩家", "identity:lan-5");
        var pending = Task.Run(() => rooms.Create(request, quick: true));
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        JoinRoomResult hosted;
        try
        {
            hosted = rooms.Create(request);
            Require(rooms.List().Single().Id == hosted.Connection.RoomId, "Partial quick match became visible.");
        }
        finally { release.Set(); }
        try { await pending; throw new Exception("Broken quick match was published."); }
        catch (InvalidOperationException error) when (error.Message == "Injected setup failure") { }
        for (var i = 1; i < 64; i++) rooms.Create(request);
        Require(rooms.List().Count == 64, "Failed setup leaked a capacity reservation.");
        var seat = hosted.Connection;
        var active = rooms.Get(seat.RoomId);
        using var stream = active.OpenSubscription(seat.Token);
        using var subscription = new CancellationTokenSource();
        var waiting = active.WaitForChangeAsync(seat.Token, hosted.View.Version, subscription.Token);
        clock.Advance();
        Require(rooms.List().Single().Id == seat.RoomId, "Idle retirement removed a connected room or kept abandoned rooms.");
        subscription.Cancel();
        try { await waiting; } catch (OperationCanceledException) { }
        stream.Dispose();
        clock.Advance();
        Require(rooms.List().Count == 0, "Disconnected waiting room leaked.");
        try { active.Join("迟到的玩家"); throw new Exception("Stale room reference resurrected a closed room."); }
        catch (RoomException error) when (error.StatusCode == 404) { }
    }

    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
