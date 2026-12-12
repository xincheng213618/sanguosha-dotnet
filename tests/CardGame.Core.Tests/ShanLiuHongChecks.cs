using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class ShanLiuHongChecks
{
    private const string Mode = "identity:classic-shan-liu-hong", Hero = "shan:liu-hong",
        Chaozheng = "shan:chaozheng", Shenchong = "shan:shenchong", Julian = "shan:julian",
        Feiyang = "shan:feiyang", Bahu = "shan:bahu";

    private static string[] Seats() => [Hero, "fixture:shan-1", "fixture:shan-2", "fixture:shan-3"];

    private static (GameEngine Game, ContentRegistry Registry) Opening(ContentDeckPhysicalCard[] stock,
        int hand = 4, int draw = 0, string[]? seats = null, int hp = 6, Role role = Role.Lord)
    {
        var generals = seats ?? Seats();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, generals, hand, draw, hp));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = role,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        while (Next(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: not 0 } play)
            Accept(game, new EndPlayPhaseCommand(play.PlayerSeat, game.Revision, play.PromptId));
        Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: Shenchong }, "The first Preparation offers Shenchong.");
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, string[] generals, int hand, int draw, int hp)
        : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-shan-liu-hong", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            var characters = generals.Where(id => !id.StartsWith("fixture:", StringComparison.Ordinal)).ToArray();
            CharacterFixtureContent.Register(builder, characters);
            foreach (var id in generals.Except(characters))
                builder.AddGeneral(new(id, id, "", "standard:none", "qun", hp));
            const string deck = "fixture:shan-liu-hong-deck";
            builder.AddDeck(new(deck, "闪刘宏实牌", hand, draw, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "闪刘宏", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }
}
