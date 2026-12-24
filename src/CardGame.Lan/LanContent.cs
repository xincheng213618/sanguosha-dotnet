using CardGame.Content.Standard;
using CardGame.Core;

namespace CardGame.Lan;

public static class LanContent
{
    public static IReadOnlyList<LanMode> QuickModes { get; } = Array.AsReadOnly(new[]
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
    // Lobby discovery and the original quick matches must not eagerly compile every
    // activity, character and tactic. These are the same registries as the local game.
    public static IReadOnlyList<LanMode> Modes { get; } =
        Array.AsReadOnly(QuickModes.Concat(LanModeCatalog.Expanded()).ToArray());
    public static LanMode GetMode(string id) => Modes.SingleOrDefault(mode => mode.Id == id)
        ?? throw new RoomException("当前服务器不支持这个模式。");
    public static ContentRegistry ForMode(LanMode mode) => mode.Id == WushuangMode.ModeId
        ? Wushuang.Value : mode.GroupId == "quick" ? Content : Showcase.Value;
    private static readonly Lazy<ContentRegistry> Showcase = new(() =>
        ComposedSkillContentRegistry.CreateShowcase(includeActivities: true, includeBossActivities: true,
            includeHulaoActivities: true, includeShenwuActivities: true, includeNianActivities: true,
            includeHellActivities: true, includeWenheActivities: true, includeDragonBoatActivities: true,
            includeGuanduActivities: true, includeGuandu2026Activity: true));
    // The duel package imports selected activity skills under their original IDs.
    // Keeping its registry separate avoids duplicate registrations and preserves its fingerprint.
    private static readonly Lazy<ContentRegistry> Wushuang = new(StandardWushuangContentRegistry.Create);
    private static readonly Lazy<ContentRegistry> Registry = new(() =>
        ContentRegistry.Build(new StandardContentPackage(),
            new StandardActiveSkillExpansionPackage(includeJijiu: true), new StandardRescueSkillExpansionPackage(),
            new StandardOriginalGeneralPackage(), new LanPackage()));
    public static ContentRegistry Content => Registry.Value;

    internal static string ResolveDeckId(LanMode mode, string? id)
    {
        if (id is null || id == mode.DeckId) return mode.DeckId;
        if (mode.DeckChoices?.Any(d => d.Id == id) != true) throw new RoomException("牌堆与当前模式不匹配。");
        return id;
    }

    // Use the installed mode's deterministic transformation for catalogues, including
    // replacement and removed cards. No match, shuffled order or seat data is required.
    public static IReadOnlyList<CardKind> CardKinds(LanMode mode, string? deckId = null)
    {
        var id = ResolveDeckId(mode, deckId);
        var content = ForMode(mode);
        var deck = content.Decks[id];
        if (deck.PhysicalCards is not { Count: > 0 } recipe)
            return deck.Cards.Select(card => content.Cards[card.CardDefinitionId].LegacyKind)
                .OfType<CardKind>().Distinct().ToArray();
        var cards = recipe.Select((card, index) => new Card(index + 1,
            content.Cards[card.CardDefinitionId].LegacyKind!.Value, card.Suit, card.Rank)).ToArray();
        if (mode.Category != "activity") return cards.Select(c => c.Kind).Distinct().ToArray();
        var definition = content.Modes[mode.ContentModeId];
        var options = new GameOptions { ModeId = definition.Id, DeckId = id, PlayerCount = mode.PlayerCount, HumanRole = null };
        var hosts = new ModeHostRegistry().Register<IModeSetupRandom>(() => new CatalogueRandom());
        var factories = content.ModeFeatureFactories.OfType<IGameModeSetupFeatureFactory>().ToArray();
        var factory = factories.SingleOrDefault(f => f.ModeId == definition.Id) ??
            factories.Single(f => f.ModeId == ModeFeatureTargets.AllModes);
        var setup = (IMatchModeSetupFeature)factory.Create(new(options, definition, content, hosts));
        var kinds = setup.ProjectDeckCardNames(cards).Select(card => card.Kind);
        // Public optional equipment and round transformations are not part of a fixed deck.
        if (definition.HulaoActivity is not null)
            kinds = kinds.Concat(content.Cards.Values.Where(c => c.Id.StartsWith("hulao:", StringComparison.Ordinal))
                .Select(c => c.LegacyKind).OfType<CardKind>());
        if (definition.WenheActivity is not null) kinds = kinds.Append(CardKind.Poison);
        return kinds.Distinct().ToArray();
    }

    private sealed class CatalogueRandom : IModeSetupRandom
    {
        public int Next(int exclusiveMax) => throw new InvalidOperationException("A public catalogue cannot roll a match.");
        public void Shuffle<T>(IList<T> values) => throw new InvalidOperationException("A public catalogue cannot shuffle a deck.");
    }

    private sealed class LanPackage : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("lan-prototype", new Version(1, 0, 0),
            [new PackageDependency("standard-original-generals", new Version(1, 0, 0))]);
        public void Register(IContentRegistryBuilder builder)
        {
            foreach (var mode in QuickModes)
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
