using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlJieCaoJieChecks
{
    private const string Mode = "identity:classic-ol-jie-cao-jie", Hero = "card:ol-jie-cao-jie",
        Shouxi = "card:ol-jie-shouxi", Huimin = "card:ol-jie-huimin";
    private static readonly string[] Seats = [Hero, "fixture:cao-jie-equal", "fixture:cao-jie-full", "fixture:cao-jie-low"];

    private static ContentDeckPhysicalCard[] Stock() =>
        Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 68).ToArray();

    private static (GameEngine Game, ContentRegistry Registry) Opening(ContentDeckPhysicalCard[] stock, int attackerHp = 3)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, attackerHp));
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

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, int attackerHp, int draw = 0) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-jie-cao-jie", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            builder.AddGeneral(new(Seats[1], Seats[1], "", "standard:none", "qun", attackerHp));
            builder.AddGeneral(new(Seats[2], Seats[2], "", "standard:none", "qun", 2));
            builder.AddGeneral(new(Seats[3], Seats[3], "", "standard:none", "qun", 5));
            const string deck = "fixture:ol-jie-cao-jie-deck";
            builder.AddDeck(new(deck, "界曹节实牌", 3, draw, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "界曹节", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Seats));
        }
    }

    private static void Pass(GameEngine game, int seat)
    {
        AtPlay(game, seat);
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
    }

    private static UseProgramSkillCommand Share(GameEngine game, params int[] targets) =>
        new(0, Huimin, targets.Length == 0 ? "solo" : "share", [], targets, game.Revision, P(game)!.PromptId);

    internal static void Recipients()
    {
        var (game, registry) = Opening(Stock());
        Require(registry.Generals[Hero] is { FactionId: "qun", BaseHp: 3, Gender: GeneralGender.Female } general &&
            general.SkillIds.SequenceEqual([Shouxi, Huimin]), "The new edition owns both OL skills.");
        var offer = game.GetLegalActions(0).Single(a => a.ProgramSkillId == Huimin && a.ProgramActivationId == "share");
        Require(offer.SelectableTargetSeats.Order().SequenceEqual([1, 3]),
            $"Huimin at or below HP: [{string.Join(",", offer.SelectableTargetSeats)}] for " +
            string.Join(", ", game.CreateSnapshot(0).Players.Select(p => $"{p.HandCount}/{p.Hp}")));
        var before = game.Revision;
        foreach (int[] invalid in new int[][] { [0], [2], [1, 1], [1, 2] })
            Require(!game.Submit(Share(game, invalid)).Accepted && game.Revision == before,
                "Reject self, over-HP and duplicated targets without using the activation.");
        var hp = game.CreateSnapshot(0).Players[0].Hp;
        Accept(game, Share(game, 1, 3));
        AtPlay(game, 0);
        Require(Enumerable.Range(0, 4).Select(seat => Hand(game, seat).Length).SequenceEqual([4, 4, 3, 4]) &&
            game.CreateSnapshot(0).Players[0].HandLimit == hp + 2,
            "The owner draws once, then both chosen seats. X stays two when the first seat draws above HP.");
        Require(!game.GetLegalActions(0).Any(a => a.ProgramSkillId == Huimin) && !game.Submit(Share(game)).Accepted,
            "Sharing also consumes the solo option.");
        game = Cold(game, registry);
        Pass(game, 0);
        AtPlay(game, 1);
        Require(game.CreateSnapshot(1).Players[0].ActiveEffects?.Single(e => e.SkillId == Huimin) is
                { Expiry: ActivePlayerEffectExpiry.NextSourceTurnStart, SourceSeat: 0 } bonus &&
            bonus.Description.Contains("+2") && Hand(game, 0).Length == 4,
            "The bonus remains through Discard and the next player's turn.");
        for (int seat = 1; seat <= 3; seat++) Pass(game, seat);
        AtPlay(game, 0);
        var owner = game.CreateSnapshot(0).Players[0];
        Require(owner.HandLimit == hp && owner.ActiveEffects?.Any(e => e.SkillId == Huimin) != true &&
            game.GetLegalActions(0).Any(a => a.ProgramSkillId == Huimin),
            "The bonus expires at Cao Jie's next turn, and the new Play phase has a fresh quota.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void Solo()
    {
        var (game, registry) = Opening(Stock());
        var owner = game.CreateSnapshot(0).Players[0];
        Accept(game, Share(game));
        AtPlay(game, 0);
        Require(Enumerable.Range(0, 4).Select(seat => Hand(game, seat).Length).SequenceEqual([4, 3, 3, 3]) &&
            game.CreateSnapshot(0).Players[0].HandLimit == owner.HandLimit &&
            !game.GetLegalActions(0).Any(a => a.ProgramSkillId == Huimin) && !game.Submit(Share(game, 1)).Accepted,
            "Choosing no other recipient draws one with no hand bonus and consumes the shared phase use.");
        Cold(game, registry);
    }

    internal static void Ai()
    {
        var stock = Enumerable.Range(0, 108).Select(i => new ContentDeckPhysicalCard(
            i % 5 == 0 ? "standard:dodge" : "standard:slash", i % 3 == 0 ? Suit.Heart : Suit.Spade, i % 13 + 1)).ToArray();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, 4, 2));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = -1, HumanRole = null, ModeId = Mode,
            AiPolicyVersion = AiDecisionPolicy.CurrentVersion, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
        }, registry);
        var result = game.Submit(new StartGameCommand(game.Revision));
        Require(result.Accepted && result.Status == EngineStatus.Completed && game.State.Winner != Winner.None,
            result.Error?.Message ?? "The Cao Jie AI match must finish normally.");
        Require(game.Events.Any(e => e.Payload is ProgramBindingResolvedEvent { SkillId: Shouxi, Completed: true }) &&
            game.Events.Any(e => e.Payload is ProgramSkillResolvedEvent { SkillId: Huimin, Completed: true }),
            "AI players must actually pay for a retaliation and use Huimin.");
        var replay = GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry);
        Require(replay.State.Winner == game.State.Winner, "The winner survives replay.");
        Same(game, replay);
    }

    internal static void Loader()
    {
        const string bundle = "card-ol-jie-cao-jie";
        SkillBundleChecks.RejectChanges(bundle, 0,
            s => s["triggers"]![0]!["usageLimit"] = 2,
            s => s["triggers"]![0]!["effects"]![1]!["amount"] = 2,
            s => s["triggers"]![1]!["optional"] = true);
        SkillBundleChecks.RejectChanges(bundle, 1,
            s => s["activations"]![0]!["effects"]![1]!["amount"] = 2,
            s => s["activations"]![0]!["targetKind"] = "anyLiving",
            s => s["activations"]![1]!["usageGroup"] = "different");
    }
}
