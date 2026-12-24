using System.Text.Json.Serialization;
using CardGame.Lan;

namespace CardGame.Server;

public static class LanServer
{
    public static WebApplication Build(string[] args, RoomDirectory? directory = null)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 32 * 1024);
        builder.Services.ConfigureHttpJsonOptions(options =>
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
        builder.Services.AddDataProtection();
        var reports = new FileGameExceptionReportStore(PrivateRoot(builder, "CardReportsRoot",
            Path.Combine("Logs", "Exceptions"), "Private game reports"));
        builder.Services.AddSingleton(new PlayerStorageRoot(
            PrivateRoot(builder, "CardPlayerRoot", "WebPlayers", "Private player data")));
        builder.Services.AddSingleton<IGameExceptionReportStore>(reports);
        builder.Services.AddSingleton(directory ?? new RoomDirectory(reports: reports));
        var app = builder.Build();
        app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(20) });
        app.Use(async (context, next) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            try { await next(); }
            catch (RoomException error)
            {
                context.Response.StatusCode = error.StatusCode;
                await context.Response.WriteAsJsonAsync(new LanError(error.Message));
            }
            catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
            {
                context.Abort();
            }
            catch (BadHttpRequestException error) when (!context.Response.HasStarted)
            {
                context.Response.StatusCode = error.StatusCode;
                await context.Response.WriteAsJsonAsync(new LanError("请求格式不正确或超出大小限制。"));
            }
            catch (Exception error)
            {
                // Only route templates belong in diagnostics. Raw URLs, session headers and
                // client request bodies can contain credentials or private player data.
                var operation = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "HTTP";
                var incident = GameDiagnostics.Capture(error, operation, reports);
                app.Logger.LogError(error, "Game error on {Operation}, report {ReportId}", operation, incident.ReportId);
                if (context.Response.HasStarted) throw;
                context.Response.StatusCode = 500;
                await context.Response.WriteAsJsonAsync(new LanError(incident.Message));
            }
        });
        app.UsePlayerStorage();
        app.MapGet("/health", () => new { status = "ok", protocolVersion = LanProtocol.Version });
        app.MapGet("/api/modes", () => LanContent.Modes);
        app.MapGet("/api/rooms", (string? modeId, RoomDirectory rooms) => rooms.List(modeId));
        app.MapPost("/api/rooms", (CreateRoomRequest request, RoomDirectory rooms) => rooms.Create(request));
        app.MapPost("/api/rooms/quick", (CreateRoomRequest request, HttpContext context, RoomDirectory rooms) =>
            rooms.Create(request, quick: true, customContent: CustomGenerals.ForMatch(context, request)));
        app.MapPost("/api/rooms/{id}/join", (string id, JoinRoomRequest request, RoomDirectory rooms) =>
        {
            RoomDirectory.CheckProtocol(request.ProtocolVersion);
            return rooms.Get(id).Join(request.PlayerName, request.Seat);
        });
        app.MapGet("/api/rooms/{id}", (string id, HttpContext context, RoomDirectory rooms) => rooms.Get(id).Read(Token(context)));
        app.MapGet("/api/rooms/{id}/advice", (string id, HttpContext context, RoomDirectory rooms) => rooms.Get(id).Advice(Token(context)));
        app.MapGet("/api/rooms/{id}/cues", (string id, long after, long through, HttpContext context, RoomDirectory rooms) =>
            rooms.Get(id).ReadCues(Token(context), after, through));
        app.MapMethods("/api/rooms/{id}/stream", [HttpMethods.Get, HttpMethods.Connect], RoomStream.Connect);
        app.MapPost("/api/rooms/{id}/edit", (string id, RoomEditRequest request, HttpContext context, RoomDirectory rooms) =>
            rooms.Get(id).Edit(Token(context), request));
        app.MapPost("/api/rooms/{id}/input", (string id, RoomInput request, HttpContext context, RoomDirectory rooms) =>
            rooms.Get(id).Submit(Token(context), request));
        app.MapDelete("/api/rooms/{id}/member", (string id, HttpContext context, RoomDirectory rooms) =>
        { rooms.Get(id).Leave(Token(context)); return Results.NoContent(); });
        app.MapModeCatalog();
        app.MapTutorial();
        app.MapCustomGenerals();
        app.MapWebClient();
        return app;
    }

    private static string PrivateRoot(WebApplicationBuilder builder, string setting, string folder, string description)
    {
        var content = builder.Environment.ContentRootPath;
        var config = builder.Configuration;
        var path = Path.GetFullPath(config[setting] ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CardGame", folder), content);
        foreach (var root in new[] { config["WebClientRoot"] ?? "../CardGame.Web/dist",
                     config["CardArtRoot"] ?? "../CardGame.Wpf/Assets", builder.Environment.WebRootPath })
        {
            if (string.IsNullOrWhiteSpace(root)) continue;
            var relative = Path.GetRelativePath(Path.GetFullPath(root, content), path);
            if (!Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                throw new InvalidOperationException($"{description} must be stored outside the public web and art directories.");
        }
        return path;
    }
    private static string Token(HttpContext context)
    {
        var value = context.Request.Headers.Authorization.ToString();
        if (!value.StartsWith("Bearer ", StringComparison.Ordinal) || value.Length != 71)
            throw new RoomException("请先加入房间。", 401);
        return value[7..];
    }
}
