using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlJieXinXianyingChecks
{
    private const string Mode = "identity:classic-ol-jie-xin-xianying", Hero = "card:ol-jie-xin-xianying",
        Caishi = "card:ol-jie-caishi", Zhongjian = "card:ol-jie-zhongjian";
    private static readonly string[] Seats = [Hero, "fixture:xin-first", "fixture:xin-second", "fixture:xin-last"];

    private static ContentDeckPhysicalCard[] Stock() =>
        Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 72).ToArray();

    private static (GameEngine Game, ContentRegistry Registry) Opening(ContentDeckPhysicalCard[] stock, int hand = 4,
        int otherHp = 3, bool wounded = false)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, hand, otherHp, wounded));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Seats[selection.PlayerSeat], game.Revision, selection.PromptId));
        AtPlay(game, 0);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, int hand, int otherHp, bool wounded, int draw = 0)
        : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-jie-xin", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            for (int seat = 1; seat < Seats.Length; seat++)
                builder.AddGeneral(new(Seats[seat], Seats[seat], "", "standard:none", "wei", otherHp)
                    { InitialHp = wounded && seat == 1 ? otherHp - 1 : null });
            const string deck = "fixture:ol-jie-xin-deck";
            builder.AddDeck(new(deck, "界辛宪英实牌", hand, draw, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "界辛宪英", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Seats));
        }
    }

    private static void Pass(GameEngine game, int seat)
    {
        AtPlay(game, seat);
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
    }

    private static void NextRound(GameEngine game)
    {
        for (int seat = 0; seat < Seats.Length; seat++) Pass(game, seat);
        AtPlay(game, 0);
    }

    private static PlayerSnapshot Owner(GameEngine game) => game.CreateSnapshot(0).Players[0];

    internal static void Loader()
    {
        const string bundle = "card-ol-jie-xin-xianying";
        SkillBundleChecks.RejectChanges(bundle, 0,
            s => s["triggers"]![0]!["includeResponseUses"] = false,
            s => s["triggers"]![0]!["effects"]![2]!["amount"] = 2,
            s => s["triggers"]![0]!["effects"]![1]!["declineEndsBinding"] = false);
        SkillBundleChecks.RejectChanges(bundle, 1,
            s => s["activations"]![0]!["usesPerPhase"] = 2,
            s => s["activations"]![0]!["targetKind"] = "anyLiving",
            s => s["activations"]![0]!["effects"]![1]!["amount"] = 2);
    }

    internal static void Ai()
    {
        var stock = Enumerable.Range(0, 108).Select(i => new ContentDeckPhysicalCard(
            i % 5 == 0 ? "standard:dodge" : "standard:slash", i % 3 == 0 ? Suit.Heart : Suit.Spade, i % 13 + 1)).ToArray();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, 4, 4, false, 2));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = -1, HumanRole = null, ModeId = Mode,
            AiPolicyVersion = AiDecisionPolicy.CurrentVersion, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
        }, registry);
        var result = game.Submit(new StartGameCommand(game.Revision));
        Require(result.Accepted && result.Status == EngineStatus.Completed && game.State.Winner != Winner.None,
            result.Error?.Message ?? "Xin Xianying's AI fixture must finish.");
        Require(game.Events.Any(e => e.Payload is ProgramBindingResolvedEvent { SkillId: Caishi }) &&
            game.Events.Any(e => e.Payload is ProgramSkillResolvedEvent { SkillId: Zhongjian, Completed: true }),
            "The fixture must actually play both skills.");
        var replay = GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry);
        Require(replay.State.Winner == game.State.Winner, "The AI winner survives command replay.");
        Same(game, replay);
    }
}
