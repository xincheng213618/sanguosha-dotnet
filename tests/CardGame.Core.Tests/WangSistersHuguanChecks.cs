using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class WangSistersHuguanChecks
{
    private const string Tao = "card:wang-tao", Yue = "card:wang-yue", Huguan = "card:huguan";
    private const string Mode = "identity:classic-huguan";
    private static readonly string[] Generals = [Tao, Yue, "fixture:huguan-next", "fixture:huguan-last"];

    internal static void IndependentFirstRedSuitGrantsAndTurnExpiryCold()
    {
        // Every harvest pick will be a club. The only opening diamond stays in the actor's hand.
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Club, 7), 48).ToArray();
        var opening = Hand(Start(stock).Game).Select(card => card.Id).ToArray();
        foreach (var id in opening)
            stock[id - 1] = new("standard:dodge", Suit.Spade, 3);
        stock[opening[0] - 1] = new("standard:five_grains", Suit.Heart, 3);
        stock[opening[1] - 1] = new("standard:crossbow", Suit.Spade, 1);
        stock[opening[2] - 1] = new("standard:dodge", Suit.Diamond, 2);

        var (game, registry) = Start(stock);
        Require(registry.Generals[Tao].SkillIds.First() == Huguan && registry.Generals[Yue].SkillIds.First() == Huguan &&
            Hand(game).All(card => card.Suit != Suit.Club), "Both sisters share Huguan before any club is in the actor's hand.");

        var blackFirst = Cold(game, registry);
        Use(blackFirst, opening[1]);
        Require(Next(blackFirst) is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 }, "A black opening card offers no Huguan.");
        Use(blackFirst, opening[0]);
        Harvest(blackFirst);
        CheckDiscard(blackFirst, []);
        ReplayAll(blackFirst, registry);

        Use(game, opening[0]);
        RequireOffer(game, 0);
        var skip = Cold(game, registry);
        Skip(skip);
        RequireOffer(skip, 1);
        ChooseSuit(skip, 1, "club");
        Harvest(skip);
        CheckDiscard(skip, [Suit.Club]);
        ReplayAll(skip, registry);

        ChooseSuit(game, 0, "diamond");
        RequireOffer(game, 1);
        game = Cold(game, registry);
        ChooseSuit(game, 1, "club");
        Harvest(game);
        var gained = Hand(game).Single(card => card.Suit == Suit.Club).Id;
        Require(!opening.Contains(gained) && Hand(game).Any(card => card.Id == opening[2]),
            "The newly gained club and the original diamond are both in hand after the multi-target card resolves.");

        var discard = CheckDiscard(game, [Suit.Club, Suit.Diamond]);
        game = Cold(game, registry);
        Require(!game.Submit(new DiscardCardsCommand(0, [gained], discard.PromptId, game.Revision)).Accepted &&
            P(game)?.PromptId == discard.PromptId, "The hand-limit payment rejects a club gained after the suit declaration.");
        Pay(game, discard);
        for (var seat = 1; seat < 4; seat++)
        {
            var play = Next(game);
            Require(play.Kind == DecisionKind.PlayCard && play.PlayerSeat == seat,
                "The next actual turn reaches that player's Play prompt.");
            Accept(game, new EndPlayPhaseCommand(seat, game.Revision, play.PromptId));
            if (Next(game) is { Kind: DecisionKind.DiscardCards } peerDiscard)
                Pay(game, peerDiscard);
        }
        Require(Next(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 }, "The original actor starts a new turn.");
        var expired = CheckDiscard(game, []);
        Require(expired.RequiredCardCount == 2 && expired.ValidCardIds.Contains(gained) && expired.ValidCardIds.Contains(opening[2]),
            "Neither the existing diamond nor the later club remains exempt in the next turn.");
        ReplayAll(game, registry);
    }

    private static void RequireOffer(GameEngine game, int seat)
    {
        var offer = Next(game);
        Require(offer.PlayerSeat == seat && offer.SkillPrompt?.SkillId == Huguan &&
            offer.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate") &&
            offer.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "skip"),
            $"The first red card gives seat {seat} an independent optional Huguan offer.");
    }

    private static void ChooseSuit(GameEngine game, int seat, string suit)
    {
        Activate(game);
        var prompt = Next(game);
        Require(prompt.PlayerSeat == seat && prompt.SkillPrompt?.SkillId == Huguan &&
            game.ResolutionStack.OfType<ProgramSkillFrame>().Last() is { SkillId: Huguan, TriggerId: "huguan-first-red" } &&
            prompt.Choices.Select(choice => choice.Parameters.GetValueOrDefault("option-id")).Order()
                .SequenceEqual(["club", "diamond", "heart", "spade"]),
            "The triggering sister can declare any of the four suits.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == suit);
    }

    private static void Harvest(GameEngine game)
    {
        for (var index = 0; index < 4; index++)
        {
            Require(Next(game).Kind == DecisionKind.SelectHarvestCard,
                "Five Grains proceeds to each real recipient without repeating either Huguan offer.");
            Answer(game, choice => choice.Cards.Count == 1);
        }
        Require(Next(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 }, "Five Grains resolves once.");
    }

    private static PendingDecision CheckDiscard(GameEngine game, Suit[] exempt)
    {
        var actor = game.CreateSnapshot(0).Players[0];
        var counted = actor.Hand.Where(card => !exempt.Contains(card.Suit)).Select(card => card.Id).Order().ToArray();
        Accept(game, new EndPlayPhaseCommand(0, game.Revision, P(game)!.PromptId));
        var discard = Next(game);
        Require(actor.HandLimit == actor.Hp && discard is { Kind: DecisionKind.DiscardCards, PlayerSeat: 0 } &&
            discard.ValidCardIds.Order().SequenceEqual(counted) && discard.RequiredCardCount == counted.Length - actor.Hp,
            "The discard obligation counts only non-exempt suits and keeps the original HP-based limit.");
        return discard;
    }

    private static void Pay(GameEngine game, PendingDecision discard) =>
        Accept(game, new DiscardCardsCommand(discard.PlayerSeat, discard.ValidCardIds.Take(discard.RequiredCardCount).ToArray(),
            discard.PromptId, game.Revision));

    private static void Use(GameEngine game, int id)
    {
        var action = game.GetLegalActions(0).Single(item => item.CardId == id && item.ConversionSource == null);
        Accept(game, new PlayCardCommand(0, id, action.TargetSeats, game.Revision, P(game)!.PromptId));
    }

    private static IReadOnlyList<CardSnapshot> Hand(GameEngine game) => game.CreateSnapshot(0).Players[0].Hand;
    private static PendingDecision Next(GameEngine game)
    {
        Reach(game, _ => true);
        return P(game)!;
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var copy = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, copy);
        return copy;
    }

    private static void ReplayAll(GameEngine game, ContentRegistry registry) =>
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

    private static void AssertSame(GameEngine game, GameEngine copy) => Require(game.CardMovements.SequenceEqual(copy.CardMovements) &&
        Enumerable.Range(0, 4).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(copy.CreateSnapshot(seat))),
        "Cold recovery and replay preserve both sisters' choices, suit grants and physical payments across four views.");

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = true, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        Settle(game);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-wang-sisters-huguan", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Tao, Yue);
            foreach (var peer in Generals.Skip(2))
                builder.AddGeneral(new(peer, peer, "", "standard:none", "qun", 8));
            const string deck = "fixture:huguan-deck";
            builder.AddDeck(new(deck, "护关实牌", 7, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "护关首牌与花色", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
