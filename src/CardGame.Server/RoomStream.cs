using System.Net.WebSockets;
using System.Text.Json;
using CardGame.Lan;

namespace CardGame.Server;

/// <summary>Read-only transport. Mutations always go through the same authenticated HTTP command handlers.</summary>
internal static class RoomStream
{
    private sealed record Greeting(string? Token);

    public static async Task Connect(string id, HttpContext context, RoomDirectory rooms, IHostApplicationLifetime lifetime)
    {
        var request = context.Request;
        if (!context.WebSockets.IsWebSocketRequest || request.QueryString.HasValue)
            throw new RoomException("请使用 WebSocket 连接房间，凭证只能在连接后发送。");
        if (!string.Equals(request.Headers.Origin, $"{request.Scheme}://{request.Host}", StringComparison.OrdinalIgnoreCase))
            throw new RoomException("仅允许从同源客户端订阅房间。", 403);

        var room = rooms.Get(id);
        using var socket = await context.WebSockets.AcceptWebSocketAsync();
        using var lifetimeToken = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, lifetime.ApplicationStopping);
        var ct = lifetimeToken.Token;
        try
        {
            try
            {
                var token = await ReadGreeting(socket, ct);
                if (token is null)
                {
                    await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, ct);
                    return;
                }
                await PushViews(socket, room, token, ct);
            }
            catch (RoomException error)
            {
                if (socket.State != WebSocketState.Open) return;
                await Send(socket, new LanError(error.Message), ct);
                await socket.CloseOutputAsync(WebSocketCloseStatus.PolicyViolation, null, ct);
            }
            catch (GameFaultException incident)
            {
                if (socket.State != WebSocketState.Open) return;
                await Send(socket, new LanError(incident.Message), ct);
                await socket.CloseOutputAsync(WebSocketCloseStatus.InternalServerError, null, ct);
            }
        }
        catch (OperationCanceledException) { /* Disconnected, authentication/send timeout, or server shutdown. */ }
        catch (WebSocketException) { /* Reconnect with the existing seat token. */ }
    }

    private static async Task<string?> ReadGreeting(WebSocket socket, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(8));
        var bytes = new byte[256];
        var count = 0;
        while (true)
        {
            var part = await socket.ReceiveAsync(bytes.AsMemory(count), deadline.Token);
            if (part.MessageType == WebSocketMessageType.Close) return null;
            if (part.MessageType != WebSocketMessageType.Text) break;
            count += part.Count;
            if (part.EndOfMessage)
            {
                try
                {
                    if (JsonSerializer.Deserialize<Greeting>(bytes.AsSpan(0, count), LanProtocol.Json)?.Token is { Length: 64 } token)
                        return token;
                }
                catch (JsonException) { /* Respond without reflecting credentials or parser diagnostics. */ }
                break;
            }
            if (count == bytes.Length) break;
        }
        throw new RoomException("房间订阅需要有效的座位凭证。", 401);
    }

    private static async Task PushViews(WebSocket socket, GameRoom room, string token, CancellationToken ct)
    {
        using var subscription = room.OpenSubscription(token);
        var view = room.Read(token);
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(ct);
        // Only the greeting is client data. Keep one receive pending so closing an idle tab
        // immediately releases its waiter without polling or queuing snapshots per client.
        var peer = ReceivePeer(socket, ct);
        try
        {
            while (true)
            {
                await Send(socket, view, ct);
                var changed = room.WaitForChangeAsync(token, view.Version, waiting.Token);
                if (await Task.WhenAny(peer, changed) == peer)
                {
                    waiting.Cancel();
                    var result = await peer;
                    if (result is null) return;
                    if (result != WebSocketMessageType.Close)
                        throw new RoomException("房间订阅仅用于接收动态，请通过 HTTP 提交操作。");
                    await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, ct);
                    return;
                }
                await changed;
                view = room.Read(token); // Re-authenticate under the room lock before every update.
            }
        }
        finally { waiting.Cancel(); }
    }

    // Token revocation or a failed send can dispose the socket while a receive is still in flight.
    private static async Task<WebSocketMessageType?> ReceivePeer(WebSocket socket, CancellationToken ct)
    {
        try { return (await socket.ReceiveAsync(new byte[1].AsMemory(), ct)).MessageType; }
        catch (Exception error) when (error is WebSocketException or OperationCanceledException or ObjectDisposedException)
        { return null; }
    }

    private static async Task Send<T>(WebSocket socket, T payload, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        var bytes = JsonSerializer.SerializeToUtf8Bytes(payload, LanProtocol.Json);
        await socket.SendAsync(bytes.AsMemory(), WebSocketMessageType.Text, true, deadline.Token);
    }
}
