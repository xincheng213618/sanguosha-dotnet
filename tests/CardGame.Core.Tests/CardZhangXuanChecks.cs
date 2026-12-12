using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class CardZhangXuanChecks
{
    private const string Hero = "card:zhang-xuan", Tongli = "card:tongli", Shezang = "card:shezang";
    private const string Mode = "identity:classic-zhang-xuan", Chain = "standard:iron_chain", Duel = "standard:duel";
    private static readonly string[] Seats = [Hero, "fixture:zx-one", "fixture:zx-two", "fixture:zx-three"];

    internal static void Rules()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard(Chain, Suit.Club, 6), 56).ToArray();
        var (probe, content) = Open(stock);
        Require(content.Generals[Hero] is { BaseHp: 4, FactionId: "wu" } hero &&
            hero.SkillIds.SequenceEqual([Tongli, Shezang]), "Zhang Xuan has the two classic abilities in order.");
        var hand = Hand(probe, 0);
        var pile = Pile(probe);
        stock[hand[0] - 1] = new(Chain, Suit.Spade, 5);
        var (game, registry) = Open(stock);
        var pair = game.GetLegalActions(0).Single(a => a.CardId == hand[0] && a.TargetSeats.SequenceEqual([1, 2]));
        Accept(game, new PlayCardCommand(0, hand[0], pair.TargetSeats, game.Revision, Next(game).PromptId, pair.PlayedCardKind));
        Offer(game, Tongli);
        var pass = Cold(game, registry);
        Skip(pass);
        AtPlay(pass, 0);
        Require(pass.CreateSnapshot(0).Players[1].IsChained && pass.CreateSnapshot(0).Players[2].IsChained,
            "Declining resolves the single original chain on both targets.");
        Activate(game);
        AtPlay(game, 0);
        Require(!game.CreateSnapshot(0).Players[1].IsChained && !game.CreateSnapshot(0).Players[2].IsChained &&
            game.Events.Select(e => e.Payload).OfType<NativeCardEffectEpisodeIssuedEvent>().Single().Episode is
                { OriginalTargets: [1, 2], Issue.Spec.Count: 1 },
            "One remaining suit gives one whole-use copy, never a choice per target.");
        ReplayFourViews(game, registry);

        stock[hand[1] - 1] = new("standard:draw_two", Suit.Diamond, 9);
        stock[hand[2] - 1] = new(Chain, Suit.Heart, 7);
        (game, registry) = Open(stock);
        Play(game, 0, hand[0], 1);
        AtPlay(game, 0);
        game = Cold(game, registry);
        Play(game, 0, hand[1]);
        Offer(game, Tongli);
        Activate(game);
        AtPlay(game, 0);
        Require(Hand(game, 0).Length == hand.Length - 2 + 6 && Pile(game).SequenceEqual(pile.Skip(6)) &&
            game.Events.Select(e => e.Payload).OfType<NativeCardEffectEpisodeCompletedEvent>().Count(e => e.Executed) == 2,
            "The second card with two remaining suits draws six. Its copies cannot invoke Tongli again.");
        ReplayFourViews(game, registry);
        var slashes = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:slash", Suit.Spade, 6), 56).ToArray();
        var dodge = Hand(probe, 3)[0];
        slashes[dodge - 1] = new("standard:dodge", Suit.Heart, 2);
        (game, registry) = Open(slashes);
        Play(game, 0, hand[0], 3);
        Offer(game, Tongli);
        Activate(game);
        Require(Next(game).Kind == DecisionKind.RespondDodge, "The original Slash still permits a normal Dodge.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.Count == 0);
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 3 } &&
            game.State.Players[3].Hp == 7, "The extra Slash effect opens a separate response.");
        Answer(game, c => c.Cards.SequenceEqual([dodge]));
        AtPlay(game, 0);
        Require(game.State.Players[3].Hp == 7 && !game.GetLegalActions(0).Any(a => a.Kind == LegalActionKind.Slash),
            "The second response prevents only its own damage and the original Slash use is still spent.");
        ReplayFourViews(game, registry);
        DyingEntry(hand, pile);
    }

    private static void DyingEntry(int[] hand, int[] pile)
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard(Duel, Suit.Club, 6), 56).ToArray();
        stock[hand[2] - 1] = new("standard:peach", Suit.Heart, 7);
        stock[pile[^1] - 1] = new("standard:peach", Suit.Heart, 2);
        stock[pile[^2] - 1] = new(Duel, Suit.Heart, 3);
        stock[pile[^3] - 1] = new(Duel, Suit.Spade, 4);
        stock[pile[^5] - 1] = new(Duel, Suit.Diamond, 5);
        var (game, registry) = Open(stock);
        DuelHit(game, 0, hand[0], 1);
        Offer(game, Shezang);
        game = Cold(game, registry);
        Activate(game);
        Require(Next(game) is { Kind: DecisionKind.RescueDying, PlayerSeat: 0 },
            "The new Peach participates in the ordinary rescue window.");
        var gains = game.CardMovements.Where(m => m.Reason.Value == "skill-program.card:shezang.obtain").ToArray();
        Require(gains.Select(m => m.CardId).SequenceEqual([pile[^1], pile[^3], pile[^4], pile[^5]]) &&
            gains.Select(m => m.BatchId).Distinct().Count() == 4 &&
            gains.All(m => m.From == CardLocation.DrawPile && m.To == CardLocation.Hand(0)) &&
            Pile(game).SequenceEqual(pile.Except(gains.Select(m => m.CardId))) &&
            game.CreateSnapshot(1).Players[0].Hand.Count == 0 && game.CreateSnapshot(1).PrivateRevealedCards is null,
            "Each suit is obtained privately in bottom order, preserving every skipped card.");
        Answer(game, c => c.Cards.SequenceEqual([pile[^1]]));
        AtPlay(game, 0);
        DuelHit(game, 0, hand[1], 1);
        Require(Next(game) is { Kind: DecisionKind.RescueDying, PlayerSeat: 0 },
            "A second dying entry in this round cannot offer Shezang again.");
        Answer(game, c => c.Cards.SequenceEqual([hand[2]]));
        AtPlay(game, 0);
        ReplayFourViews(game, registry);

        // On someone else's turn only Zhang Xuan's own dying entry qualifies.
        (game, registry) = Open(stock);
        Accept(game, new EndPlayPhaseCommand(0, game.Revision, Next(game).PromptId));
        AtPlay(game, 1);
        int hp = game.State.Players[0].Hp;
        for (int i = 0; i < hp; i++)
        {
            DuelHit(game, 1, Hand(game, 1)[0], 0);
            if (i + 1 < hp) AtPlay(game, 1);
        }
        Offer(game, Shezang);
        Activate(game);
        Require(Next(game) is { Kind: DecisionKind.RescueDying, PlayerSeat: 0 }, "An off-turn self rescue retains the bottom Peach.");
        Answer(game, c => c.Cards.SequenceEqual([pile[^1]]));
        AtPlay(game, 1);
        Require(game.State.Players[0].Hp == 1, "Zhang Xuan survived the real dying window.");
        ReplayFourViews(game, registry);
    }

    private static void DuelHit(GameEngine game, int seat, int id, int target)
    {
        Play(game, seat, id, target);
        if (Next(game).Kind == DecisionKind.RespondSlash) Answer(game, c => c.Cards.Count == 0);
    }

    private static void Offer(GameEngine game, string skill) =>
        Require(Next(game) is { PlayerSeat: 0 } offer && offer.SkillPrompt?.SkillId == skill,
            $"Expected {skill}, saw {Next(game).Prompt}.");

    private static (GameEngine, ContentRegistry) Open(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } select)
            Accept(game, new SelectGeneralCommand(select.PlayerSeat, Seats[select.PlayerSeat], game.Revision, select.PromptId));
        AtPlay(game, 0);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-zhang-xuan", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            foreach (var id in Seats[1..])
                builder.AddGeneral(new(id, id, "", "standard:none", "wei", id == Seats[1] ? 1 : 8));
            const string deck = "fixture:zhang-xuan-deck";
            builder.AddDeck(new(deck, "张嫙牌堆", 6, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "张嫙", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Seats));
        }
    }
}
