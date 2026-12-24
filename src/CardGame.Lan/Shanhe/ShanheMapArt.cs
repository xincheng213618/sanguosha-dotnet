using System.Text.Json;

namespace CardGame.Lan.Shanhe;

internal static class ShanheMapArt
{
    private static readonly IReadOnlyList<ShanheNativeMapRegion> Regions = ReadRegions();
    internal static ShanheNativeMapRegion? Region(string? route) => Regions.FirstOrDefault(region => route == "source-region-" + region.RegionId);
    private static IReadOnlyList<ShanheNativeMapRegion> ReadRegions()
    {
        using var stream = typeof(ShanheMapArt).Assembly.GetManifestResourceStream("CardGame.ShanheMapLayouts.json")!;
        return JsonSerializer.Deserialize<Source>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!.Regions.AsReadOnly();
    }
    private sealed class Source { public List<ShanheNativeMapRegion> Regions { get; init; } = []; }
}

public sealed class ShanheNativeMapRegion
{
    public int RegionId { get; init; }
    public string Background { get; init; } = string.Empty;
    public IReadOnlyList<ShanheNativeMapLandmark> Cities { get; init; } = [];
    public ShanheNativeMapLandmark Arena { get; init; } = new();
}

public sealed class ShanheNativeMapLandmark
{
    public int CityId { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Image { get; init; } = string.Empty;
    public double X { get; init; }
    public double Y { get; init; }
    public double Width { get; init; }
    public double Height { get; init; }
}
