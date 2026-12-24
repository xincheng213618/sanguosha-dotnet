using CardGame.Core;

namespace CardGame.Content.Standard;

/// <summary>The original 25 printed classic editions and decks, without unrelated expansions.</summary>
public sealed class StandardOriginalGeneralPackage : IGameContentPackage
{
    public static IReadOnlyList<string> GeneralIds => IdentityGeneralDraftPools.Original;
    public PackageManifest Manifest { get; } = new("standard-original-generals", new Version(1, 0, 0),
        [new PackageDependency("standard-rescue-skills", new Version(1, 0, 0))]);

    public void Register(IContentRegistryBuilder builder)
    {
        StandardClassicGeneralPackage.RegisterCardsAndDecks(builder);
        CharacterContentCatalog.Default.RegisterRoster(builder, "standard-classic-generals", GeneralIds);
    }
}
