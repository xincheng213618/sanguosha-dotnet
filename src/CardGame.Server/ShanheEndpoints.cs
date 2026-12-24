using System.Text;
using System.Text.Json;
using CardGame.Lan;
using CardGame.Lan.Shanhe;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Caching.Memory;

namespace CardGame.Server;

internal static class ShanheEndpoints
{
    public static void MapShanhe(this WebApplication app, string? artRoot = null)
    {
        var sessions = new MemoryCache(new MemoryCacheOptions { SizeLimit = 128, CompactionPercentage = 0.1 });
        app.Lifetime.ApplicationStopped.Register(sessions.Dispose);
        var locks = Enumerable.Range(0, 64).Select(_ => new object()).ToArray();

        T InSession<T>(HttpContext context, Func<ShanhePlayer, T> operation)
        {
            try
            {
                var root = PlayerStorage.For(context);
                lock (locks[StringComparer.Ordinal.GetHashCode(root) & (locks.Length - 1)])
                {
                    if (!sessions.TryGetValue<ShanhePlayer>(root, out var player) || player is null)
                    {
                        player = new ShanhePlayer(root,
                            context.RequestServices.GetRequiredService<IGameExceptionReportStore>());
                        if (sessions.Count >= 128) sessions.Compact(.1);
                        sessions.Set(root, player, new MemoryCacheEntryOptions().SetSize(1)
                            .SetSlidingExpiration(TimeSpan.FromHours(2)));
                    }
                    return operation(player);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                app.Logger.LogWarning(error, "Failed to access private expedition storage.");
                throw new RoomException("暂时无法读写征程，请稍后重试，原进度已保留。", 503);
            }
            catch (Exception error) when (error is InvalidDataException or InvalidOperationException or ArgumentException
                or JsonException or NotSupportedException or OverflowException or FormatException)
            {
                app.Logger.LogWarning(error, "Rejected expedition or codex data.");
                throw new RoomException("山河图数据不符合当前规则，原存档已保留。请检查文件和版本。");
            }
        }

        var icons = new HashSet<int>();
        if (artRoot is not null && Directory.Exists(Path.Combine(artRoot, "Shanhe")))
            foreach (var path in Directory.EnumerateFiles(Path.Combine(artRoot, "Shanhe"), "*.png"))
                if (int.TryParse(Path.GetFileNameWithoutExtension(path), out var id)) icons.Add(id);
        var api = app.MapGroup("/api/shanhe");
        api.MapGet("", (HttpContext context) => InSession(context, p => p.View()));
        api.MapGet("/setup", () => ShanheCatalog.Setup(icons));
        api.MapGet("/available", (string edition, int difficulty) => ShanheCatalog.Available(edition, difficulty));
        api.MapGet("/preview", (HttpContext context, Guid version, string node) =>
            InSession(context, p => p.Preview(version, node)));
        api.MapPost("/command", (HttpContext context, ShanheInput input) =>
        {
            CheckOrigin(context);
            return InSession(context, p => p.Act(input));
        });
        api.MapGet("/export/{kind}", (HttpContext context, string kind) =>
            Results.File(InSession(context, p => p.Export(kind)), "application/json", $"shanhe-{kind}.json"));
        api.MapPost("/import/{kind}", async (HttpContext context, string kind, Guid version) =>
        {
            CheckOrigin(context);
            var limit = kind switch
            {
                "campaign" => 32 * 1024 * 1024,
                "codex" => 2 * 1024 * 1024,
                _ => throw new RoomException("不支持的存档类型。")
            };
            if (context.Request.ContentLength is not long size || size <= 0 || size > limit)
                throw new RoomException("文件为空或超过大小限制。");
            if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } feature)
                feature.MaxRequestBodySize = limit;
            using var reader = new StreamReader(context.Request.Body, Encoding.UTF8);
            var json = await reader.ReadToEndAsync(context.RequestAborted);
            return InSession(context, p => p.Import(version, kind, json));
        });
    }

    private static void CheckOrigin(HttpContext context)
    {
        if (context.Request.Headers["X-Card-Shanhe"] != "1" || !context.Request.HasJsonContentType())
            throw new RoomException("请从山河图页面发起操作。", 403);
    }
}
