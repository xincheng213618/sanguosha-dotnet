using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class ClanLuYuShengChecks
{
    private const string Hero = "clan:lu-yu-sheng", Shixi = "clan:shixi", Jianbai = "clan:jianbai", Zelie = "clan:zelie";
    private const string Mode = "identity:classic-clan-lu-yu-sheng";

    private static PendingDecision? P(GameEngine game) => BoundaryLiDianChecks.P(game);
    private static PendingDecision Next(GameEngine game) => BianXiDunxiChecks.Next(game);
    private static void Answer(GameEngine game, Func<PromptChoice, bool> select)
    {
        var p = Next(game);
        Accept(game, new AnswerPromptCommand(p.PlayerSeat, p.PromptId, p.Choices.First(select).Id, game.Revision));
    }

    private static void Choose(GameEngine game, string action, Func<PromptChoice, bool>? predicate = null) =>
        Answer(game, c => c.Parameters.GetValueOrDefault("program-action") == action && (predicate?.Invoke(c) ?? true));

    private static GameEngine Cold(GameEngine game, ContentRegistry registry) => BianXiDunxiChecks.Cold(game, registry);
    private static void EndToNext(GameEngine game, int seat)
    {
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
        Next(game);
    }

    private static void ReplayAll(GameEngine game, ContentRegistry registry)
    {
        var replay = GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry);
        Require(replay.State.Winner == game.State.Winner, "Clan Lu Yusheng's replay preserves the winner.");
        Same(game, replay);
    }

    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(e => e.Payload).OfType<T>();
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static ContentDeckPhysicalCard[] Stock() =>
        Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 80).ToArray();
    private static string[] Seats(int owner = 0) => Enumerable.Range(0, 4)
        .Select(seat => seat == owner ? Hero : $"fixture:lu-yu-sheng-{seat}").ToArray();

    private static (GameEngine Game, ContentRegistry Registry) Opening(ContentDeckPhysicalCard[] stock, int hand = 4,
        int draw = 0, string[]? seats = null, int hp = 4, int owner = 0, string faction = "wu")
    {
        var generals = seats ?? Seats(owner);
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, generals, hand, draw, hp, faction));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        AtPlay(game, 0);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, string[] generals, int hand, int draw, int hp = 4,
        string faction = "wu")
        : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-clan-lu-yu-sheng", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            var characters = generals.Where(id => !id.StartsWith("fixture:", StringComparison.Ordinal)).ToArray();
            CharacterFixtureContent.Register(builder, characters);
            builder.AddCard(new("fixture:cold-slash", "冰杀", "基本牌", CardCatalog.Get(CardKind.ColdSlash).Description, CardKind.ColdSlash));
            foreach (var id in generals.Except(characters))
                builder.AddGeneral(new(id, id, "", "standard:none", faction, hp));
            const string deck = "fixture:clan-lu-yu-sheng-deck";
            builder.AddDeck(new(deck, "族陆郁生实牌", hand, draw, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "族陆郁生", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }
}
