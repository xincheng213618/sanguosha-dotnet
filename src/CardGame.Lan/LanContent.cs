using CardGame.Content.Standard;
using CardGame.Core;

namespace CardGame.Lan;

public static class LanContent
{
    public static IReadOnlyList<LanMode> Modes { get; } = Array.AsReadOnly(new[]
    {
        new LanMode("identity:lan-5", "五人标准身份", 5)
            { ContentModeId = "identity:classic-lan-standard-5" },
        new LanMode("identity:lan-8", "八人标准身份", 8)
            { ContentModeId = "identity:classic-lan-standard-8" },
        new LanMode("identity:lan-military-5", "五人军争身份", 5, "classic:standard-deck")
            { ContentModeId = "identity:classic-lan-military-5" },
        new LanMode("identity:lan-military-8", "八人军争身份", 8, "classic:standard-deck")
            { ContentModeId = "identity:classic-lan-military-8" }
    });
    private static readonly Lazy<ContentRegistry> Registry = new(() =>
        ContentRegistry.Build(new StandardContentPackage(),
            new StandardActiveSkillExpansionPackage(includeJijiu: true), new StandardRescueSkillExpansionPackage(),
            new StandardOriginalGeneralPackage(), new LanPackage()));
    public static ContentRegistry Content => Registry.Value;

    private sealed class LanPackage : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("lan-prototype", new Version(1, 0, 0),
            [new PackageDependency("standard-original-generals", new Version(1, 0, 0))]);
        public void Register(IContentRegistryBuilder builder)
        {
            foreach (var mode in Modes)
            {
                var setup = StandardContentPackage.CreateIdentityMode(mode.PlayerCount);
                builder.AddMode(setup with
                {
                    Id = mode.ContentModeId, Name = mode.Name, DeckId = mode.DeckId,
                    GeneralPoolIds = StandardOriginalGeneralPackage.GeneralIds
                });
            }
        }
    }
}
