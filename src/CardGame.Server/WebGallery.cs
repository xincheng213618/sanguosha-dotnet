using System.Net;
using CardGame.Core;
using CardGame.Content.Standard;
using CardGame.Lan;

namespace CardGame.Server;

internal static class WebGallery
{
    private static readonly Lazy<object> Artwork = new(GeneralArt.CreateIndex);
    private static readonly Lazy<object> Gallery = new(() =>
    {
        var registry = Showcase;
        return new
        {
            GeneralGalleryCatalog.Series, GeneralGalleryCatalog.Groups,
            Entries = registry.Generals.Values.Where(g => GeneralGalleryCatalog.IsVisible(g.Id))
                .Select(g => Detail(registry, g.Id)).ToArray()
        };
    });

    public static ContentRegistry Showcase => LanContent.ForMode(LanContent.GetMode("identity:classic-8"));

    public static object Detail(ContentRegistry registry, string id)
    {
        var general = registry.Generals[id];
        var group = GeneralGalleryCatalog.Classify(id);
        var info = LanActions.DescribeGeneral(registry, id);
        return new
        {
            info.Id, Name = GodGeneralRulesCatalog.DisplayName(id, info.Name),
            Variant = GodGeneralRulesCatalog.VariantLabel(id), Difference = GodGeneralRulesCatalog.Difference(id),
            FactionId = info.FactionId ?? (group.SeriesId == "god" ? "god" : ""),
            info.BaseHp, general.InitialHp, info.PortraitKey, info.CharacterId,
            Skills = info.Skills.Select(description =>
            {
                var skill = registry.GetSkill(description.Id);
                return new { description.Id, description.Name, description.Description,
                    skill.Tags, skill.ExecutionForms, skill.ActionForms,
                    RelatedSkills = DirectGrants(registry, skill)
                        .Select(s => new { s.Id, s.Name, s.Description }).ToArray() };
            }).ToArray(),
            GroupId = group.Id, group.SeriesId, Playable = registry.IsGeneralPlayable(id)
        };
    }

    // Show what the printed skill can grant. Follow one explicit reference only,
    // so cyclic grants cannot expand a general's entry or cross editions by name.
    private static IEnumerable<ContentSkillDefinition> DirectGrants(ContentRegistry registry, ContentSkillDefinition skill)
    {
        if (skill.Program is not { } program) return [];
        return program.Triggers.SelectMany(t => t.Effects)
            .Concat(program.Activations.SelectMany(a => a.Effects))
            .Where(e => e.Op is SkillProgramEffectOp.GrantSkills or SkillProgramEffectOp.GrantTurnSkills
                or SkillProgramEffectOp.GrantPlayPhaseSkills)
            .SelectMany(e => e.SkillIds)
            .Where(id => id != skill.Id && registry.Skills.ContainsKey(id))
            .Distinct(StringComparer.Ordinal)
            .Select(id => registry.GetSkill(id));
    }

    public static void MapWebGallery(this WebApplication app, string artRoot)
    {
        app.MapGet("/api/gallery", () => Gallery.Value);
        app.MapGet("/api/artwork", () => Artwork.Value);
        app.MapGet("/api/card-index", () => CardCatalog.ImplementedCards.Select(card =>
        {
            var equipment = EquipmentCatalog.IsEquipment(card.Kind) ? EquipmentCatalog.Get(card.Kind) : null;
            return new
            {
                card.Kind, card.DisplayName, card.CategoryName, card.Description,
                Slot = equipment is null ? null : EquipmentCatalog.GetSlotName(equipment.Slot),
                Range = equipment?.WeaponAttackRange
            };
        }).ToArray());

        // A request can only select an existing, locally verified voice binding by opaque asset id.
        var voices = GameAudioCatalog.Voices;
        var voiceFiles = voices.Select(v => v.Asset).DistinctBy(a => a.Id)
            .Where(a => a.LocalPath.StartsWith("src/CardGame.Wpf/Assets/Audio/Official/", StringComparison.Ordinal)
                && !a.LocalPath.Contains("..") && a.LocalPath.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase))
            .ToDictionary(a => a.Id, a => Path.Combine(artRoot, a.LocalPath["src/CardGame.Wpf/Assets/".Length..]));
        app.MapGet("/api/voices", () => voices.Where(v => voiceFiles.TryGetValue(v.Asset.Id, out var file) && File.Exists(file))
            .OrderBy(v => v.Asset.LocalPath, StringComparer.Ordinal)
            .Select(v => new { v.Asset.Id, v.Binding.GeneralId, v.Binding.GeneralKey, v.Binding.SkinId, v.SkinName, v.SkillName,
                v.Binding.SkillId, v.Binding.Role, v.Binding.LineText }).ToArray());
        app.MapGet("/api/voices/{id}", (string id) =>
            voiceFiles.TryGetValue(id, out var path) && File.Exists(path)
                ? Results.File(path, "audio/mpeg", enableRangeProcessing: true) : Results.NotFound());

        // Reuse the desktop library on its own machine. Never serve a client-supplied
        // path, catalogue URL, or an unassigned track to a room participant.
        var music = GameAudioCatalog.Assets
            .Where(a => a.AssignmentStatus == "verified" && a.Role is "lobby" or "battle" &&
                a.LocalPath.StartsWith("src/CardGame.Wpf/Assets/Audio/Official/OL/bgm/", StringComparison.Ordinal) &&
                !a.LocalPath.Contains("..") && a.LocalPath.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase))
            .GroupBy(a => a.Role)
            .ToDictionary(g => g.Key, g => Path.Combine(artRoot, g.First().LocalPath["src/CardGame.Wpf/Assets/".Length..]));
        app.MapGet("/api/music", (HttpContext context) => LocalMusicRequest(context)
            ? music.Where(pair => File.Exists(pair.Value)).ToDictionary(pair => pair.Key, pair => Path.GetFileName(pair.Value))
            : []);
        app.MapGet("/api/music/{scene}", (HttpContext context, string scene) =>
            LocalMusicRequest(context) && music.TryGetValue(scene, out var path) && File.Exists(path)
                ? Results.File(path, "audio/mpeg", enableRangeProcessing: true) : Results.NotFound());
    }

    private static bool LocalMusicRequest(HttpContext context)
    {
        context.Response.Headers.CacheControl = "private, no-store";
        context.Response.Headers["Cross-Origin-Resource-Policy"] = "same-origin";
        var address = context.Connection.RemoteIpAddress;
        var host = context.Request.Host.Host;
        return address is not null && IPAddress.IsLoopback(address) &&
            (host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
             IPAddress.TryParse(host, out var ip) && IPAddress.IsLoopback(ip)) &&
            !context.Request.Headers.ContainsKey("Forwarded") &&
            !context.Request.Headers.ContainsKey("X-Forwarded-For") &&
            PlayerStorage.IsPlayerRequest(context.Request);
    }
}
