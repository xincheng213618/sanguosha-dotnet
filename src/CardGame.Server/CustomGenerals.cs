using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;
using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Lan;

namespace CardGame.Server;

internal static class CustomGenerals
{
    private const int Limit = 4 * 1024 * 1024;
    private static readonly object[] Gates = Enumerable.Range(0, 64).Select(_ => new object()).ToArray();
    private static readonly JsonSerializerOptions Json = CustomGeneralLibraryStorage.JsonOptions;
    private static readonly Lazy<object> Choices = new(() => new
    {
        Skills = CustomGeneralContent.SelectableSkills(WebGallery.Showcase)
            .Select(skill => new { skill.Id, skill.Name, skill.Description }).ToArray(),
        Portraits = WebGallery.Showcase.Generals.Values.Where(g => GeneralArt.HasPortrait(g.Id) || GeneralGalleryCatalog.IsVisible(g.Id))
            .Select(g => new { g.Id, g.Name, g.FactionId }).OrderBy(g => g.Name).ToArray()
    });

    public static void MapCustomGenerals(this WebApplication app)
    {
        app.MapGet("/api/custom/choices", () => Choices.Value);
        app.MapGet("/api/custom", (HttpContext context) => WithStore(context, store => Reply(store.Read())));
        app.MapGet("/api/custom/gallery", (HttpContext context) => WithStore(context, store =>
        {
            var library = store.Read();
            if (!library.Generals.Any(g => g.Enabled)) return Array.Empty<object>();
            var registry = CustomGeneralContent.CreateRegistry(WebGallery.Showcase, library);
            return library.Generals.Where(g => g.Enabled).Select(g => WebGallery.Detail(registry, g.Id)).ToArray();
        }));
        app.MapPost("/api/custom/{action}", async (string action, HttpContext context) =>
        {
            if (action is not ("save" or "preview")) throw new RoomException("未知的武将库操作。");
            if (!context.Request.HasJsonContentType()) throw new RoomException("请提交 JSON 格式的武将库。", 415);
            if (context.Request.ContentLength is not (> 0 and <= Limit)) throw new RoomException("武将库必须在 4 MB 以内。", 413);
            if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
                limit.MaxRequestBodySize = Limit;
            CustomGeneralLibrary library;
            try
            {
                library = await JsonSerializer.DeserializeAsync<CustomGeneralLibrary>(
                    context.Request.Body, Json, context.RequestAborted) ?? throw new JsonException();
            }
            catch (JsonException error) { throw new RoomException($"无法识别武将库格式，请检查 {error.Path ?? "文件内容"}。"); }
            return WithStore(context, store =>
            {
                var snapshot = CustomGeneralContent.Snapshot(library);
                _ = CustomGeneralContent.CreateRegistry(WebGallery.Showcase, snapshot);
                if (action == "save")
                {
                    var current = store.Read();
                    if (context.Request.Headers.IfMatch.ToString() != $"\"{Revision(current)}\"")
                        throw new RoomException("武将库已在其他页面修改，请先导出当前草稿，再重新载入。", 409);
                    store.Write(snapshot);
                }
                return Reply(snapshot);
            });
        });
    }

    public static ContentRegistry? ForMatch(HttpContext context, CreateRoomRequest request)
    {
        if (!request.UseCustomGenerals) return null;
        if (LanContent.GetMode(request.ModeId).GroupId is not ("classic" or "boundary"))
            throw new RoomException("自定义武将仅适用于单人正式身份或界限突破。");
        return WithStore(context, store =>
        {
            var library = store.Read();
            if (!library.Generals.Any(g => g.Enabled))
                throw new RoomException("请先创建并启用至少一名自定义武将。");
            return CustomGeneralContent.CreateRegistry(WebGallery.Showcase, library);
        });
    }

    private static T WithStore<T>(HttpContext context, Func<FileCustomGeneralLibraryStore, T> handler)
    {
        try
        {
            var root = PlayerStorage.For(context);
            lock (Gates[StringComparer.Ordinal.GetHashCode(root) & (Gates.Length - 1)])
                return handler(new(root));
        }
        catch (InvalidDataException error) { throw new RoomException(error.Message); }
        catch (ArgumentException error) { throw new RoomException(error.Message.Split(" (Parameter '")[0]); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { throw new RoomException("读写武将库失败，原文件已保留。", 503); }
    }

    private static string Revision(CustomGeneralLibrary library) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(library, Json)));

    private static IResult Reply(CustomGeneralLibrary library) => Results.Json(new
    {
        Library = library, Revision = Revision(library),
        Skills = library.Generals.SelectMany(g => g.CustomSkills).Select(skill =>
        {
            var compiled = CustomGeneralContent.CompileSkill(skill);
            return new { compiled.Id, compiled.Name, compiled.Description };
        }).ToArray()
    }, Json);
}
