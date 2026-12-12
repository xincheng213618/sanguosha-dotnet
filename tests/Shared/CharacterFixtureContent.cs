using System.Collections.Concurrent;
using System.IO;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;

/// <summary>Loads only the requested character manifests for small behavior fixtures.</summary>
internal static partial class CharacterFixtureContent
{
    private const string ResourcePrefix = "CardGame.Content.Standard.Characters.";
    private static readonly Assembly ContentAssembly = typeof(StandardContentPackage).Assembly;
    private static readonly Type CatalogType = ContentAssembly.GetType("CardGame.Content.Standard.CharacterContentCatalog", true)!;
    private static readonly MethodInfo LoadCatalog = CatalogType.GetMethod("Load", BindingFlags.Static | BindingFlags.NonPublic)!;
    private static readonly MethodInfo RegisterCatalog = CatalogType.GetMethod("Register", BindingFlags.Instance | BindingFlags.NonPublic)!;
    private static readonly MethodInfo ProgramBundleCatalog = ContentAssembly.GetType("CardGame.Content.Standard.EmbeddedSkillProgramCatalog", true)!
        .GetMethod("Catalog", BindingFlags.Static | BindingFlags.NonPublic)!;
    private static readonly ConcurrentDictionary<string, Lazy<Selection>> Selections = new(StringComparer.Ordinal);

    internal static SkillProgramCatalog EmbeddedProgramBundle(string bundle) =>
        (SkillProgramCatalog)Invoke(ProgramBundleCatalog, null, [bundle])!;

    internal static void Register(IContentRegistryBuilder builder, params string[] generalIds)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(generalIds);
        if (generalIds.Length == 0 || generalIds.Any(id => string.IsNullOrWhiteSpace(id) || !id.Contains(':')))
            throw new ArgumentException("A fixture must select explicit general ids.", nameof(generalIds));
        var ids = generalIds.Distinct(StringComparer.Ordinal).OrderBy(id => id, StringComparer.Ordinal).ToArray();
        var key = string.Join('\n', ids);
        var selection = Selections.GetOrAdd(key, _ => new Lazy<Selection>(() => Load(ids),
            LazyThreadSafetyMode.ExecutionAndPublication)).Value;
        foreach (var packageId in selection.PackageIds)
            Invoke(RegisterCatalog, selection.Catalog, [builder, packageId]);
    }

    private static Selection Load(IReadOnlyList<string> generalIds)
    {
        var sources = new List<(string Name, string Json)>();
        var packageIds = new HashSet<string>(StringComparer.Ordinal);
        var shared = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["clan:xun-chen-daojie"] = "clan-xun-daojie",
            ["clan:zelie"] = "clan-lu-zelie"
        };
        var required = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in generalIds) AddManifest(id.Replace(':', '-'), id);
        foreach (var resource in required.Order(StringComparer.Ordinal)) AddManifest(resource);
        return new Selection(Invoke(LoadCatalog, null, [sources])!,
            Array.AsReadOnly(packageIds.OrderBy(id => id, StringComparer.Ordinal).ToArray()));

        void AddManifest(string resource, string? id = null)
        {
            var name = ResourcePrefix + resource + ".character.json";
            using var stream = ContentAssembly.GetManifestResourceStream(name) ??
                throw new InvalidOperationException($"No embedded character manifest exists for fixture '{id ?? resource}'.");
            using var reader = new StreamReader(stream);
            var json = reader.ReadToEnd();
            using var document = JsonDocument.Parse(json);
            if (id is not null)
            {
                var definition = document.RootElement.GetProperty("generals").EnumerateArray()
                    .Select(general => general.GetProperty("definition"))
                    .SingleOrDefault(general => general.GetProperty("id").GetString() == id);
                if (definition.ValueKind == JsonValueKind.Undefined)
                    throw new InvalidOperationException($"Character fixture resource '{name}' does not declare '{id}'.");
                if (definition.TryGetProperty("skillId", out var primary)) Include(primary);
                if (definition.TryGetProperty("additionalSkillIds", out var additional) && additional.ValueKind == JsonValueKind.Array)
                    foreach (var skill in additional.EnumerateArray()) Include(skill);

                void Include(JsonElement skill)
                {
                    if (skill.GetString() is { } key && shared.TryGetValue(key, out var bundle)) required.Add(bundle);
                }
            }
            packageIds.Add(document.RootElement.GetProperty("packageId").GetString()!);
            sources.Add((name, json));
        }
    }

    private static object? Invoke(MethodInfo method, object? target, object?[] arguments)
    {
        try { return method.Invoke(target, arguments); }
        catch (TargetInvocationException exception) when (exception.InnerException is not null)
        { ExceptionDispatchInfo.Capture(exception.InnerException).Throw(); throw; }
    }

    private sealed record Selection(object Catalog, IReadOnlyList<string> PackageIds);
}
