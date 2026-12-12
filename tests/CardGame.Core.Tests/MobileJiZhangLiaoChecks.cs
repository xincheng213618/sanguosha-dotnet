using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MobileJiZhangLiaoChecks
{
    private const string Hero = "mobile:ji-zhang-liao", Chonglei = "mobile:chonglei",
        Dangshi = "mobile:dangshi", Heyu = "mobile:ji-zhang-liao-heyu";
    private const string Mode = "identity:classic-mobile-ji-zhang-liao";
    private const string Borrowed = "fixture:ji-zhang-liao-borrowed-sword";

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
        Require(replay.State.Winner == game.State.Winner, "Ji Zhang Liao's replay preserves the winner.");
        Same(game, replay);
    }

    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static ContentDeckPhysicalCard[] Stock() =>
        Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 80).ToArray();
    private static string[] Seats() => [Hero, "fixture:zhang-liao-1", "fixture:zhang-liao-2", "fixture:zhang-liao-3"];

    private static (GameEngine Game, ContentRegistry Registry) Opening(ContentDeckPhysicalCard[] stock, int hand = 4,
        int draw = 0, string[]? seats = null, int loyalists = 1)
    {
        var generals = seats ?? Seats();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, generals, hand, draw, loyalists));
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

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, string[] generals, int hand, int draw, int loyalists = 1) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-mobile-ji-zhang-liao", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            var registered = generals.Where(id => id is Hero or "mobile:ji-li-dian" or "mobile:ji-yue-jin").ToArray();
            CharacterFixtureContent.Register(builder, registered);
            foreach (var id in generals.Except(registered))
                builder.AddGeneral(new(id, id, "", "standard:none", "wei", 4));
            builder.AddCard(new(Borrowed, "借刀杀人", "锦囊牌", "指定持有武器者使用杀。", LegacyKind: CardKind.BorrowedSword));
            const string deck = "fixture:mobile-ji-zhang-liao-deck";
            builder.AddDeck(new(deck, "冲垒实牌", hand, draw, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "骥张辽", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = loyalists, [nameof(Role.Rebel)] = 3 - loyalists },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }
}
