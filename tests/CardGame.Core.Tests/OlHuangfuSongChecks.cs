using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlHuangfuSongChecks
{
    private const string Hero = "ol:huangfu-song", Yanjing = "ol:yanjing", Fenyue = "ol:fenyue";
    private const string Mode = "identity:classic-ol-huangfu-song";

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
        Require(replay.State.Winner == game.State.Winner, "Huangfu Song's replay preserves the winner.");
        Same(game, replay);
    }

    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(e => e.Payload).OfType<T>();
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static ContentDeckPhysicalCard[] Stock() =>
        Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 80).ToArray();
    private static string[] Seats() => [Hero, "fixture:huangfu-song-1", "fixture:huangfu-song-2", "fixture:huangfu-song-3"];

    private static (GameEngine Game, ContentRegistry Registry) Opening(ContentDeckPhysicalCard[] stock, int hand = 4,
        int draw = 0, int targetHp = 4)
    {
        var generals = Seats();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, generals, hand, draw, targetHp));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        Require(P(game) is { PlayerSeat: 0, SkillPrompt.SkillId: Yanjing } offer &&
            offer.Choices.Select(c => c.Parameters["program-action"]).Order().SequenceEqual(["activate", "skip"]),
            "Huangfu Song may activate or decline Yanjing during his first Preparation.");
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, string[] generals, int hand, int draw, int targetHp = 4)
        : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-huangfu-song", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            foreach (var id in generals.Where(id => id != Hero))
                builder.AddGeneral(new(id, id, "", "standard:none", "wei", id == generals[1] ? targetHp : 4));
            const string deck = "fixture:ol-huangfu-song-deck";
            builder.AddDeck(new(deck, "焰靖实牌", hand, draw, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "OL皇甫嵩", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }
}
