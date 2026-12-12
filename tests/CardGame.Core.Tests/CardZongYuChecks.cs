using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class CardZongYuChecks
{
    private const string Hero = "card:zong-yu", Qiao = "card:qiao", Chengshang = "card:chengshang";
    private const string Mode = "identity:classic-zong-yu", Chain = "standard:iron_chain";
    private static readonly string[] Seats = [Hero, "fixture:zy-one", "fixture:zy-two", "fixture:zy-three"];

    internal static void Rules()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard(Chain, Suit.Club, 6), 48).ToArray();
        var (probe, cards) = Open(stock);
        Require(cards.Generals[Hero] is { BaseHp: 3, FactionId: "shu" } hero &&
            hero.SkillIds.SequenceEqual([Qiao, Chengshang]), "Zong Yu has his two classic skills.");
        var hand = Hand(probe, 0);
        var pile = Pile(probe);
        Discards(probe, cards);

        stock[hand[0] - 1] = new("standard:duel", Suit.Heart, 11);
        stock[hand[1] - 1] = new(Chain, Suit.Club, 3);
        stock[hand[2] - 1] = new(Chain, Suit.Spade, 7);
        stock[hand[3] - 1] = new(Chain, Suit.Diamond, 9);
        stock[hand[4] - 1] = new(Chain, Suit.Heart, 11);
        stock[pile[0] - 1] = new("standard:dodge", Suit.Diamond, 9);
        stock[pile[2] - 1] = new("standard:peach", Suit.Diamond, 9);
        stock[pile[3] - 1] = new(Chain, Suit.Heart, 9);
        stock[pile[4] - 1] = new(Chain, Suit.Diamond, 10);
        stock[pile[5] - 1] = new(Chain, Suit.Heart, 11);
        var (game, registry) = Open(stock);

        Play(game, 0, hand[0], 1);
        if (Next(game).Kind == DecisionKind.RespondSlash) Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, 0);
        Require(game.State.Players[1].Hp == 7, "A damaging Duel cannot offer Chengshang.");
        Play(game, 0, hand[1], 0);
        AtPlay(game, 0);
        Play(game, 0, hand[2], 1);
        Offer(game, Chengshang);
        Activate(game);
        AtPlay(game, 0);
        Require(Pile(game).SequenceEqual(pile), "An unmatched use must neither move cards nor shuffle the stock.");

        var pair = game.GetLegalActions(0).Single(a => a.CardId == hand[3] && a.TargetSeats.SequenceEqual([1, 2]));
        Accept(game, new PlayCardCommand(0, hand[3], pair.TargetSeats, game.Revision, Next(game).PromptId, pair.PlayedCardKind));
        Offer(game, Chengshang);
        Require(game.CreateSnapshot(0).Players[1].IsChained == false && game.CreateSnapshot(0).Players[2].IsChained,
            "A multi-target use offers Chengshang only after both targets settle.");
        var declined = Cold(game, registry);
        Skip(declined);
        AtPlay(declined, 0);
        Play(declined, 0, hand[4], 2);
        Offer(declined, Chengshang);
        Activate(declined);
        AtPlay(declined, 0);
        Require(Hand(declined, 0).Contains(pile[5]), "Declining did not consume the phase use.");
        ReplayFourViews(declined, registry);

        Activate(game);
        AtPlay(game, 0);
        var gained = game.CardMovements.Where(m => m.From == CardLocation.DrawPile && m.To == CardLocation.Hand(0) &&
            m.Reason.Value == "skill-program.card:chengshang.obtain").ToArray();
        Require(gained.Select(m => m.CardId).ToHashSet().SetEquals([pile[0], pile[2]]) && gained.Length == 2 &&
            gained[0].BatchId == gained[1].BatchId && gained.All(m => Hand(game, 0).Contains(m.CardId)),
            "All matching physical cards enter Zong Yu's hand together.");
        Require(game.CreateSnapshot(1).Players[0].Hand.Count == 0 && game.CreateSnapshot(1).PrivateRevealedCards is null,
            "Retrieving the matches never reveals those hand cards to a peer.");
        Require(Pile(game).SequenceEqual(pile.Except([pile[0], pile[2]])),
            "Other ranks, other suits and stock order are preserved.");
        game = Cold(game, registry);
        Play(game, 0, hand[4], 2);
        AtPlay(game, 0);
        Require(Pile(game).Contains(pile[5]), "One successful acquisition consumes Chengshang for this Play phase.");
        ReplayFourViews(game, registry);
    }

    private static void Discards(GameEngine game, ContentRegistry registry)
    {
        End(game, 0);
        var empty = Cold(game, registry);
        foreach (var id in Hand(empty, 1).Skip(1))
        {
            Play(empty, 1, id, 2);
            AtPlay(empty, 1);
        }
        Play(empty, 1, Hand(empty, 1).Single(), 0);
        AtPlay(empty, 1);
        Require(Hand(empty, 1).Length == 0, "A user with no remaining cards offers no discard.");

        for (var i = 0; i < 2; i++)
        {
            var actorHand = Hand(game, 1);
            var ownHand = Hand(game, 0);
            Play(game, 1, actorHand[0], 0);
            Offer(game, Qiao);
            Activate(game);
            var foreign = Next(game);
            Require(foreign.PlayerSeat == 0 && foreign.Choices.Count == actorHand.Length - 1 &&
                foreign.Choices.All(c => c.Cards.Count == 0 && c.Parameters["card-owner-seat"] == "1") &&
                !game.Submit(new AnswerPromptCommand(1, foreign.PromptId, foreign.Choices[0].Id, game.Revision)).Accepted,
                "Only Zong Yu picks the attacker's opaque hand slot.");
            Answer(game, _ => true);
            Require(Next(game).Choices.Any(c => c.Cards.SequenceEqual([ownHand[0]])) &&
                Hand(game, 1).Length == actorHand.Length - 2 && Hand(game, 0).Length == ownHand.Length,
                "The actor's card is discarded before Zong Yu's choice.");
            game = Cold(game, registry);
            Answer(game, c => c.Cards.SequenceEqual([ownHand[0]]));
            AtPlay(game, 1);
            Require(!Hand(game, 0).Contains(ownHand[0]), "The return discards the owner's chosen card.");
        }
        Play(game, 1, Hand(game, 1)[0], 0);
        AtPlay(game, 1);
        Require(Hand(game, 1).Length > 0, "A third target with cards still available cannot trigger Qiao.");
        End(game, 1);
        Play(game, 2, Hand(game, 2)[0], 0);
        Offer(game, Qiao);
        Skip(game);
        AtPlay(game, 2);
        ReplayFourViews(game, registry);
    }

    private static void Offer(GameEngine game, string skill) =>
        Require(Next(game) is { PlayerSeat: 0 } offer && offer.SkillPrompt?.SkillId == skill,
            $"Expected {skill}, saw {Next(game).Prompt}.");

    private static void End(GameEngine game, int seat)
    {
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, Next(game).PromptId));
        AtPlay(game, seat + 1);
    }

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
        public PackageManifest Manifest { get; } = new("fixture-zong-yu", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            foreach (var id in Seats[1..])
                builder.AddGeneral(new(id, id, "", "standard:none", "wei", 8));
            const string deck = "fixture:zong-yu-deck";
            builder.AddDeck(new(deck, "宗预牌堆", 6, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "宗预", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Seats));
        }
    }
}
