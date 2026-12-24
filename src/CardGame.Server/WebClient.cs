using CardGame.Core;
using CardGame.Lan;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;

namespace CardGame.Server;

internal static class WebClient
{
    // Serve only the compiled client. A headless server can omit the web root.
    public static void MapWebClient(this WebApplication app)
    {
        app.MapGet("/api/generals", () =>
        {
            var content = LanContent.Content;
            return LanContent.QuickModes.SelectMany(mode => content.Modes[mode.ContentModeId].GeneralPoolIds ?? [])
                .Distinct(StringComparer.Ordinal)
                .Select(id => LanActions.DescribeGeneral(content, id)).ToArray();
        });
        app.MapGet("/api/cards", () =>
        {
            var content = LanContent.Content;
            return LanContent.QuickModes.Select(mode => mode.DeckId).Distinct()
                .SelectMany(id => content.Decks[id].PhysicalCards ?? [])
                .Select(card => content.Cards[card.CardDefinitionId].LegacyKind).OfType<CardKind>().Distinct()
                .Select(CardCatalog.Get).Select(card => new
                {
                    card.Kind, card.DisplayName, card.CategoryName, card.Description
                }).ToArray();
        });
        // Resolve the project's existing art once, without building or launching WPF.
        // Do not expose source manifests, sound libraries or the repository as static content.
        var artRoot = Path.GetFullPath(app.Configuration["CardArtRoot"] ?? "../CardGame.Wpf/Assets",
            app.Environment.ContentRootPath);
        app.MapWebGallery(artRoot);
        app.MapShanhe(artRoot);
        if (Directory.Exists(artRoot))
        {
            var art = new PhysicalFileProvider(artRoot);
            app.Lifetime.ApplicationStopped.Register(art.Dispose);
            app.UseStaticFiles(new StaticFileOptions
            {
                RequestPath = "/art",
                FileProvider = art,
                ContentTypeProvider = new FileExtensionContentTypeProvider(
                    new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    {
                        [".png"] = "image/png", [".jpg"] = "image/jpeg", [".webp"] = "image/webp"
                    }),
                OnPrepareResponse = response => response.Context.Response.Headers.CacheControl = "private, no-cache"
            });
        }
        var configured = app.Configuration["WebClientRoot"];
        var root = Path.GetFullPath(configured ?? "../CardGame.Web/dist", app.Environment.ContentRootPath);
        if (!File.Exists(Path.Combine(root, "index.html")))
        {
            if (configured is not null) throw new DirectoryNotFoundException($"Missing web client in {root}.");
            return;
        }
        var files = new PhysicalFileProvider(root);
        app.Lifetime.ApplicationStopped.Register(files.Dispose);
        app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = files,
            OnPrepareResponse = response =>
            {
                var headers = response.Context.Response.Headers;
                headers["Referrer-Policy"] = "no-referrer";
                headers["X-Content-Type-Options"] = "nosniff";
                headers["Content-Security-Policy"] = "default-src 'self'; object-src 'none'; frame-ancestors 'none'; " +
                    "base-uri 'none'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; " +
                    "media-src 'self' blob:; worker-src 'self' blob:; connect-src 'self' data: blob:";
                headers.CacheControl = response.Context.Request.Path.StartsWithSegments("/assets")
                    ? "public, max-age=31536000, immutable" : "no-cache";
            }
        });
    }
}
