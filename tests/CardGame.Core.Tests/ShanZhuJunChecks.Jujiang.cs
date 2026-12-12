using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class ShanZhuJunChecks
{
    private const string Mode = "identity:classic-shan-zhu-jun";

    internal static void JujiangGifts()
    {
        string[] seats = ["classic:liu-bei", "shan:zhu-jun", "fixture:shan-2", "fixture:shan-3"];
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 64).ToArray();
        var (probe, _) = Opening(stock, hand: 8, seats: seats);
        var cards = Hand(probe, 0);
        foreach (var id in cards.Take(5)) stock[id - 1] = new("standard:slash", Suit.Spade, 7);
        var drawTwo = Hand(probe, 1)[0];
        stock[drawTwo - 1] = new("standard:draw_two", Suit.Heart, 7);
        var (game, registry) = Opening(stock, hand: 8, seats: seats);
        var initial = Hand(game, 1);

        Slash(cards[0]);
        Require(!HasSlash(), "Liu Bei has spent his one ordinary Slash.");
        Give(cards[5..7]);
        JujiangOffer(game, 1);
        game = Cold(game, registry);
        Activate(game);
        AtPlay(game, 0);
        Require(Hand(game, 1).SequenceEqual(initial) && cards[5..7].All(id =>
            game.CardMovements.Count(m => m.CardId == id && m.From == CardLocation.Hand(1) &&
                m.To == CardLocation.DiscardPile) == 1),
            "Jujiang discards exactly the two physical cards received in the same Rende gift.");
        Give([cards[7]]);
        AtPlay(game, 0);
        Require(Hand(game, 1).Contains(cards[7]), "The same turn's second gift is retained without another offer.");
        game = Cold(game, registry);
        Slash(cards[1]);
        Slash(cards[2]);
        Require(!HasSlash(), "The actual turn owner gets exactly two extra Slashes after two discards.");

        Accept(game, new EndPlayPhaseCommand(0, game.Revision, Next(game).PromptId));
        AtPlay(game, 1);
        Play(game, 1, drawTwo);
        JujiangOffer(game, 1);
        Skip(game);
        for (var seat = 1; seat <= 3; seat++)
        {
            AtPlay(game, seat);
            Accept(game, new EndPlayPhaseCommand(seat, game.Revision, Next(game).PromptId));
        }
        AtPlay(game, 0);
        Slash(cards[3]);
        Require(Hand(game, 0).Contains(cards[4]) && !HasSlash(), "The previous turn's bonus has expired.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        void Give(int[] gift) => Accept(game, new UseProgramSkillCommand(0, "classic:rende",
            "give-and-heal-after-two", gift, [1], game.Revision, Next(game).PromptId));
        bool HasSlash() => game.GetLegalActions(0).Any(a => a.Kind == LegalActionKind.Slash);
        void Slash(int id)
        {
            Play(game, 0, id, 3);
            Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 3 },
                "The adjacent target can answer Liu Bei's real Slash.");
            Answer(game, c => c.Cards.Count == 0);
            AtPlay(game, 0);
        }
    }

    internal static void JujiangDraws()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:draw_two", Suit.Heart, 7), 64).ToArray();
        var (game, registry) = Opening(stock, hand: 3, draw: 2);
        var original = Hand(game, 0);
        Require(original.Length == 5, "The opening deal and two normal Draw-phase cards reach Play without Jujiang.");
        Play(game, 0, original[0]);
        JujiangOffer(game, 0);
        Skip(game);
        AtPlay(game, 0);
        var retained = Hand(game, 0);
        Require(retained.Length == 6, "Declining Jujiang retains both cards and leaves its turn use available.");
        Play(game, 0, original[1]);
        JujiangOffer(game, 0);
        var gained = Hand(game, 0).Except(retained).ToArray();
        game = Cold(game, registry);
        Activate(game);
        AtPlay(game, 0);
        Require(gained.Length == 2 && gained.All(id => game.CardMovements.Last(m => m.CardId == id).To == CardLocation.DiscardPile) &&
            Hand(game, 0).ToHashSet().SetEquals(retained.Except([original[1]])),
            "Only the accepted Ex Nihilo batch is discarded, leaving the earlier draws intact.");
        Play(game, 0, original[2]);
        AtPlay(game, 0);
        Require(Hand(game, 0).Length == 6, "A further Ex Nihilo cannot trigger Jujiang again in this turn.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void JujiangOffer(GameEngine game, int seat) =>
        Require(Next(game) is { SkillPrompt.SkillId: "shan:jujiang" } offer && offer.PlayerSeat == seat,
            "The gain opens a Jujiang choice for Shan Zhu Jun.");

    private static (GameEngine Game, ContentRegistry Registry) Opening(ContentDeckPhysicalCard[] stock,
        int hand = 4, int draw = 0, string[]? seats = null, int hp = 8)
    {
        var generals = seats ?? ["shan:zhu-jun", "fixture:shan-1", "fixture:shan-2", "fixture:shan-3"];
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, generals, hand, draw, hp));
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

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, string[] generals, int hand, int draw, int hp = 8)
        : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-shan-zhu-jun", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            var characters = generals.Where(id => !id.StartsWith("fixture:", StringComparison.Ordinal)).ToArray();
            if (generals.Contains(Double))
            {
                CharacterFixtureContent.Register(builder, [.. characters, Hero, "classic:lu-bu"]);
                builder.AddGeneral(new(Double, "双闪验证", "", Fendi, "qun", 4, ["classic:wushuang", "shan:jujiang"]));
            }
            else CharacterFixtureContent.Register(builder, characters);
            foreach (var id in generals.Except(characters).Where(id => id != Double))
                builder.AddGeneral(new(id, id, "", "standard:none", "qun", hp));
            var weapon = CardCatalog.Get(CardKind.FangtianHalberd);
            builder.AddCard(new(Fangtian, weapon.DisplayName, weapon.CategoryName, weapon.Description, CardKind.FangtianHalberd));
            const string deck = "fixture:shan-zhu-jun-deck";
            builder.AddDeck(new(deck, "闪朱儁实牌", hand, draw, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "闪朱儁", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }
}
