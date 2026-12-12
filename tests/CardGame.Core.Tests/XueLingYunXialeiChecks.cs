using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class XueLingYunXialeiChecks
{
    private const string Hero = "card:xue-ling-yun", Skill = "card:xialei", Mode = "identity:classic-xialei";
    private static readonly string[] Generals = [Hero, "fixture:xialei-next", "fixture:xialei-other", "fixture:xialei-last"];

    internal static void Run()
    {
        // After the deal, seven Draw Twos and three Xialei gains exhaust exactly seventeen cards.
        var stock = Enumerable.Range(0, 49).Select(i => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, i % 13 + 1)).ToArray();
        var (probe, _) = Start(stock);
        var opening = Hand(probe, 0);
        var slash = Hand(probe, 1)[0];
        stock[slash - 1] = new("standard:slash", Suit.Club, 7);
        stock[opening[0] - 1] = new("standard:dismantlement", Suit.Spade, 3);
        for (var i = 1; i < opening.Length; i++)
            stock[opening[i] - 1] = new("standard:draw_two", i is 1 or 7 ? Suit.Club : Suit.Heart, 7);

        var (game, registry) = Start(stock);
        Require(registry.Generals[Hero] is { FactionId: "wei", Gender: GeneralGender.Female, BaseHp: 3 } hero &&
            hero.SkillIds.SequenceEqual([Skill, "card:anzhi"]), "Xue Lingyun carries Xialei and Anzhi.");
        var peerHand = Hand(game, 2);
        Accept(game, new PlayCardCommand(0, opening[0], [2], game.Revision, P(game)!.PromptId));
        Require(Next(game) is { Kind: DecisionKind.SelectTargetCard, TargetSeat: 2 }, "Dismantlement targets another player's red hand.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("slot-index") == "0");
        Require(Next(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 } &&
            game.CardMovements.Any(move => peerHand.Contains(move.CardId) && move.To == CardLocation.DiscardPile),
            "Neither someone else's red Dodge nor the owner's black Dismantlement offers Xialei.");
        DrawTwo(game, opening[1], offer: false);
        DrawTwo(game, opening[2]);
        Skip(game);
        Require(Next(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 } && game.CreateSnapshot(0).DrawPileCount == 13,
            "Declining does not take a card or consume an activation.");

        DrawTwo(game, opening[3]);
        var first = ViewTop(game, 3);
        game = Cold(game, registry);
        var rest = new[] { first[0], first[2] };
        var placement = Choose(game, first[1]);
        Require(placement.Choices.Single(c => End(c) == "top").Cards.SequenceEqual(rest) &&
            placement.Choices.Count(c => End(c) == "bottom") == 2 &&
            placement.Choices.All(c => c.Cards.Order().SequenceEqual(rest.Order())),
            "The two remaining cards stay together, with one original top order and both bottom permutations.");
        CheckPrivate(game);
        var keep = Cold(game, registry);
        Answer(keep, c => End(c) == "top");
        Require(Next(keep) is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 } &&
            DrawTwo(keep, opening[4]).SequenceEqual(rest), "Leaving the pair on top preserves the exact draw order.");

        game = Cold(game, registry);
        Answer(game, c => End(c) == "bottom" && c.Cards.SequenceEqual(rest));
        Require(Next(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 } &&
            !DrawTwo(game, opening[4]).Intersect(rest).Any(), "Both cards can instead be sent to the bottom.");
        var second = ViewTop(game, 2);
        Require(Choose(game, second[0]).Choices.Select(End).Order().SequenceEqual(["bottom", "top"]),
            "Even a single remaining card has a top or bottom choice.");
        Answer(game, c => End(c) == "top");
        Require(Next(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 } && DrawTwo(game, opening[5])[0] == second[1],
            "The sole remaining top card is drawn first.");
        var third = ViewTop(game, 1);
        Require(Choose(game, third[0]) is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 } &&
            game.CreateSnapshot(0) is { DrawPileCount: 4, PrivateRevealedCards: null or { Count: 0 } },
            "The third gain has no cards to order and closes the private view.");
        CheckNextTurn(Cold(game, registry), slash);
        DrawTwo(game, opening[6], offer: false);
        Require(game.CreateSnapshot(0).DrawPileCount == 2 &&
            DrawTwo(game, opening[7], offer: false).SequenceEqual(rest.Reverse()),
            "The fourth red use gets no offer despite a nonempty deck. The final draws verify the chosen bottom-up order.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void AiDiscardChoices()
    {
        var stock = Enumerable.Range(0, 96).Select(i => new ContentDeckPhysicalCard(
            "standard:slash", i % 3 == 0 ? Suit.Heart : Suit.Club, i % 13 + 1)).ToArray();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, 4));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = -1, HumanRole = null, ModeId = Mode,
            AiPolicyVersion = AiDecisionPolicy.CurrentVersion, UseInteractiveSetup = true,
            AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        bool TookPrivateCard() => game.Events.Any(item => item.Payload is ProgramBindingResolvedEvent
            { SkillId: Skill, Activated: true, Completed: true });
        for (var step = 0; step < 500 && game.State.Winner == Winner.None; ++step)
        {
            if (TookPrivateCard() && game.CardMovements.Any(move => move.From == CardLocation.DiscardPile && move.To.Zone == CardZoneKind.Hand))
                break;
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        }
        Require(TookPrivateCard(), "AI must accept Xialei and complete the private deck choice.");
        var gains = game.CardMovements.Where(move => move.From == CardLocation.DiscardPile &&
            move.To.Zone == CardZoneKind.Hand).ToArray();
        Require(gains.Length >= 2 && gains[0].To == gains[1].To && gains[0].CardId != gains[1].CardId,
            "AI must route a black judgment, recipient and both public cards.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void CheckNextTurn(GameEngine game, int slash)
    {
        Accept(game, new EndPlayPhaseCommand(0, game.Revision, P(game)!.PromptId));
        Require(Next(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: 1 }, "The limit also covers the owner's real discard phase.");
        Accept(game, new PlayCardCommand(1, slash, [0], game.Revision, P(game)!.PromptId));
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 0 }, "The owner may answer the next seat's Slash.");
        Answer(game, c => c.Cards.Count == 1);
        Require(Next(game).SkillPrompt?.SkillId == Skill, "A red Dodge starts a new allowance on another player's actual turn.");
        var cards = ViewTop(game, 3);
        Choose(game, cards[0]);
        Answer(game, c => End(c) == "top");
        Require(Next(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: 1 }, "Xialei returns to the actual turn owner.");
    }

    private static int[] DrawTwo(GameEngine game, int id, bool offer = true)
    {
        var start = game.CardMovements.Count;
        var play = game.GetLegalActions(0).Single(a => a.CardId == id && a.Kind == LegalActionKind.DrawTwo);
        Accept(game, new PlayCardCommand(0, id, play.TargetSeats, game.Revision, P(game)!.PromptId));
        var next = Next(game);
        var moves = game.CardMovements.Skip(start).ToArray();
        var drawn = moves.Where(m => m.From == CardLocation.DrawPile && m.To == CardLocation.Hand(0)).Select(m => m.CardId).ToArray();
        Require(drawn.Length == 2 && moves.Any(m => m.CardId == id && m.To == CardLocation.DiscardPile) &&
            next.PlayerSeat == 0 && (offer ? next.SkillPrompt?.SkillId == Skill : next.Kind == DecisionKind.PlayCard) &&
            game.CreateSnapshot(0).PrivateRevealedCards is null or { Count: 0 },
            $"Draw Two #{id} must resolve and enter discard before the optional private look (offer={offer}).");
        return drawn;
    }

    private static int[] ViewTop(GameEngine game, int count)
    {
        Activate(game);
        var pick = Next(game);
        var ids = (game.CreateSnapshot(0).PrivateRevealedCards ?? []).Select(c => c.Id).ToArray();
        Require(ids.Length == count && pick.ValidCardIds.SequenceEqual(ids) && pick.Choices.Count == count &&
            pick.Choices.All(c => c.Parameters.GetValueOrDefault("program-action") == "select-subset" && c.Cards.Count == 1) &&
            pick.Choices.Select(c => c.Cards.Single()).ToHashSet().SetEquals(ids),
            $"The owner sees exactly {count} cards with a compulsory choice of one.");
        CheckPrivate(game);
        return ids;
    }

    private static void CheckPrivate(GameEngine game) => Require(game.CreateSnapshot(0) is
        { PendingDecision.IsPrivate: true, PublicRevealedCards.Count: 0 } &&
        Enumerable.Range(1, 3).All(seat => game.CreateSnapshot(seat) is
            { PendingDecision: null, PublicRevealedCards.Count: 0, PrivateRevealedCards: null or { Count: 0 } }),
        "Neither private choices nor viewed cards leak to the other three seats.");

    private static PendingDecision Choose(GameEngine game, int id)
    {
        var before = Hand(game, 0);
        Answer(game, c => c.Cards.SequenceEqual([id]));
        var next = Next(game);
        Require(Hand(game, 0).Order().SequenceEqual(before.Append(id).Order()), "Only the selected physical card joins the hand.");
        return next;
    }

    private static string? End(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action") == "order-bound-cards"
        ? choice.Parameters.GetValueOrDefault("pile-end") : null;
    internal static int[] Hand(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat].Hand.Select(c => c.Id).ToArray();
    internal static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }

    internal static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var copy = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Same(game, copy);
        return copy;
    }

    internal static void Same(GameEngine game, GameEngine copy) => Require(game.CardMovements.SequenceEqual(copy.CardMovements) &&
        Enumerable.Range(0, 4).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(copy.CreateSnapshot(seat))),
        "Cold recovery and replay preserve physical movements and all four views.");

    internal static (GameEngine, ContentRegistry) Start(ContentDeckPhysicalCard[] stock, int handSize = 8)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, handSize));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        Settle(game);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, int handSize) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-xialei", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            foreach (var peer in Generals.Skip(1))
                builder.AddGeneral(new(peer, peer, "", "standard:none", "qun", 8));
            const string deck = "fixture:xialei-deck";
            builder.AddDeck(new(deck, "霞泪实牌", handSize, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "霞泪", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
