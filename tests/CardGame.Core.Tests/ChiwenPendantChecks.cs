using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class ChiwenPendantChecks
{
    private const string Mode = "identity:classic-chiwen-pendant", Pendant = "fixture:chiwen-pendant";
    private static readonly string[] Seats = ["fixture:pendant-owner", "fixture:pendant-a", "fixture:pendant-b", "fixture:pendant-c"];

    internal static void Equipment()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 80).ToArray();
        var ids = Hand(Start(stock).Game, 0);
        stock[ids[0] - 1] = new(Pendant, Suit.Heart, 5);
        stock[ids[1] - 1] = new("standard:jade_seal", Suit.Spade, 1);
        var (game, registry) = Start(stock);
        var initial = game.State.Players[0].Hp;
        var maximum = game.State.Players[0].MaxHp;
        Require(maximum - initial == 2, "The holder starts two HP below maximum, including the lord bonus.");
        Play(game, 0, ids[0]);
        AtPlay(game, 0);
        Require(game.CreateSnapshot(0).Players[0].Equipment.Single().Id == ids[0] &&
            game.State.Players[0].Hp == initial, "Equipping the pendant grants no immediate recovery.");

        var replaced = Cold(game, registry);
        Play(replaced, 0, ids[1]);
        Pass(replaced, 0);
        AtPlay(replaced, 1);
        Require(replaced.State.Players[0].Hp == initial &&
            replaced.CardMovements.Any(m => m.CardId == ids[0] && m.From == CardLocation.Equipment(0) &&
                m.To == CardLocation.DiscardPile), "Replacing the treasure removes the old skill before Play ends.");

        for (int hp = initial + 1; hp <= maximum; hp++)
        {
            Pass(game, 0);
            AtPlay(game, 1);
            Require(game.State.Players[0].Hp == hp, "Each Play ending restores one HP to the holder.");
            var before = Hand(game, 0).Length;
            for (int seat = 1; seat <= 3; seat++) Pass(game, seat);
            AtPlay(game, 0);
            Require(Hand(game, 0).Length == before + (hp == maximum ? 4 : 2),
                "The pendant adds two to normal Draw only when the holder is unwounded.");
        }
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void Pass(GameEngine game, int seat)
    {
        AtPlay(game, seat);
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
    }

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Seats[selection.PlayerSeat],
                game.Revision, selection.PromptId));
        AtPlay(game, 0);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-chiwen-pendant", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var pendant = EquipmentCatalog.Get(CardKind.ChiwenPendant);
            builder.AddCard(new(Pendant, pendant.DisplayName, "装备牌", pendant.Description, pendant.Kind));
            foreach (var seat in Seats)
                builder.AddGeneral(new(seat, seat, "", "standard:none", "qun", 4) { InitialHp = seat == Seats[0] ? 2 : 4 });
            const string deck = "fixture:chiwen-deck";
            builder.AddDeck(new(deck, "螭纹玉佩", 3, 2, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "螭纹玉佩", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Seats));
        }
    }
}
