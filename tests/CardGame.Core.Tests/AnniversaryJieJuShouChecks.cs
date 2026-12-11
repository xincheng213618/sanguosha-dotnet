using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class AnniversaryJieJuShouChecks
{
    private const string Hero = "card:anniversary-jie-ju-shou";
    private const string Jianying = "card:anniversary-jie-jianying";
    private const string Shibei = "card:anniversary-jie-shibei";
    private const string Mode = "identity:classic-anniversary-jie-ju-shou";
    private const string Deck = "fixture:anniversary-jie-ju-shou-deck";
    private const int Actor = 0, Owner = 1, Opponent = 2;
    private static readonly string[] Generals = ["fixture:ju-shou-actor", Hero, "fixture:ju-shou-opponent", "fixture:ju-shou-last"];

    internal static void JianyingComparesActualUsesAcrossTurnsCold()
    {
        var stock = CreateStock();
        var (probe, _) = Start(stock);
        var actor = Ids(probe, Actor);
        var owner = Ids(probe, Owner);
        stock[actor[1] - 1] = new("standard:slash", Suit.Spade, 5);
        stock[actor[2] - 1] = new("standard:duel", Suit.Diamond, 4);
        stock[actor[3] - 1] = new("standard:slash", Suit.Spade, 6);
        stock[owner[0] - 1] = new("standard:dodge", Suit.Club, 8);
        stock[owner[1] - 1] = new("standard:slash", Suit.Club, 9);
        stock[owner[2] - 1] = new("standard:dodge", Suit.Heart, 8);
        stock[owner[3] - 1] = new("standard:crossbow", Suit.Heart, 10);
        stock[owner[4] - 1] = new("standard:crossbow", Suit.Spade, 8);

        var (game, registry) = Start(stock);
        Require(registry.Generals[Hero] is { BaseHp: 3, FactionId: "qun" } general &&
            general.SkillIds.SequenceEqual([Jianying, Shibei]), "The three-HP Qun roster entry binds both anniversary skills.");
        Use(game, Actor, actor[0]);
        ReachPlay(game, Actor);
        Use(game, Actor, actor[1], Owner);
        Respond(game, Owner, DecisionKind.RespondDodge, owner[0]);
        ReachPlay(game, Actor);
        Use(game, Actor, actor[2], Owner);
        Respond(game, Owner, DecisionKind.RespondSlash, owner[1]);
        Reach(game, prompt => prompt is { Kind: DecisionKind.RespondSlash, PlayerSeat: Actor });
        Answer(game, choice => choice.Cards.Count == 0);
        ReachPlay(game, Actor);
        Require(Facts<CardActionAcceptedEvent>(game).Any(item => item.Action is
            { ActorSeat: Owner, Type: CardActionType.Response, EffectiveKind: CardKind.Slash } response &&
            response.PhysicalCards.Single().CardId == owner[1]) && !Facts<ProgramDrawCompletedEvent>(game).Any(),
            "The same-suit Slash in a Duel is played out and gives no Jianying draw.");

        game = Cold(game, registry);
        Use(game, Actor, actor[3], Owner);
        Respond(game, Owner, DecisionKind.RespondDodge, owner[2]);
        Reach(game, IsJianying);
        Require(Facts<ActualCardActionRecordedEvent>(game).Where(item => item.IsSelfNativeResponseUse &&
                item.Action.ActorSeat == Owner).Select(item => item.Action.PhysicalCards.Single().CardId)
                .SequenceEqual([owner[0], owner[2]]),
            "The two Slash-defense Dodges have the same rank and different suits, with only a played-out Slash in between.");
        game = Cold(game, registry);
        Activate(game);
        ReachPlay(game, Actor);
        Require(DrawCount(game) == 1 && Player(game, Owner).Hp == 3,
            "The second response use draws once and returns to the original Slash without injury.");

        EndActorTurn(game);
        game = Cold(game, registry);
        Use(game, Owner, owner[3]);
        Reach(game, IsJianying);
        Activate(game);
        ReachPlay(game, Owner);
        Require(DrawCount(game) == 2, "The first use on the next turn matches only the previous Dodge's suit.");
        Use(game, Owner, owner[4]);
        ReachPlay(game, Owner);
        Require(DrawCount(game) == 2, "An old matching rank cannot bypass the immediately preceding nonmatching equipment.");
        _ = Cold(game, registry);
    }

    internal static void JianyingMatchesNativeNullificationCold()
    {
        var stock = CreateStock();
        var (probe, _) = Start(stock);
        var actor = Ids(probe, Actor);
        var owner = Ids(probe, Owner);
        stock[actor[0] - 1] = new("standard:slash", Suit.Spade, 7);
        stock[actor[1] - 1] = new("standard:duel", Suit.Diamond, 4);
        stock[owner[0] - 1] = new("standard:dodge", Suit.Heart, 8);
        stock[owner[1] - 1] = new("standard:nullification", Suit.Heart, 12);
        stock[owner[2] - 1] = new("standard:crossbow", Suit.Spade, 12);

        var (game, registry) = Start(stock);
        Use(game, Actor, actor[0], Owner);
        Respond(game, Owner, DecisionKind.RespondDodge, owner[0]);
        ReachPlay(game, Actor);
        Use(game, Actor, actor[1], Opponent);
        Respond(game, Owner, DecisionKind.Nullification, owner[1]);
        Reach(game, IsJianying);
        Require(Facts<ActualCardActionRecordedEvent>(game).Any(item => item is
            {
                IsSelfNativeResponseUse: true,
                Action: { ActorSeat: Owner, EffectiveKind: CardKind.Nullification, EffectiveDesignatedTargetSeats.Count: 0 } action
            } && action.PhysicalCards.Single().CardId == owner[1]),
            "The targetless Nullification matches the previous Dodge's suit and belongs to the counterspell user.");
        game = Cold(game, registry);
        Activate(game);
        ReachPlay(game, Actor);
        Require(DrawCount(game) == 1 && !Facts<DamageAppliedEvent>(game).Any() &&
            game.CardMovements.Count(move => move.CardId == owner[1] && move.To == CardLocation.DiscardPile) == 1,
            "A single Jianying draw returns to the paid Nullification and cancels the original Duel.");

        EndActorTurn(game);
        Use(game, Owner, owner[2]);
        Reach(game, IsJianying);
        Activate(game);
        ReachPlay(game, Owner);
        Require(DrawCount(game) == 2, "The next turn's equipment matches only the intervening Nullification's rank.");
        _ = Cold(game, registry);
    }

    internal static void ShibeiOnlyChangesFirstTwoInjuriesCold()
    {
        var stock = CreateStock();
        var (probe, _) = Start(stock);
        var actor = Ids(probe, Actor);
        var duel = Ids(probe, Owner)[0];
        var response = Ids(probe, Opponent)[0];
        foreach (var id in new[] { actor[0], actor[1], actor[3], duel })
            stock[id - 1] = new("standard:duel", Suit.Spade, 1);
        foreach (var id in new[] { actor[2], actor[4] })
            stock[id - 1] = new("standard:peach_garden", Suit.Heart, 7);
        stock[response - 1] = new("standard:slash", Suit.Club, 5);

        var (game, registry) = Start(stock);
        Use(game, Actor, actor[0], Owner);
        ReachPlay(game, Actor);
        Require(Facts<DamageAppliedEvent>(game).Single() is { TargetSeat: Owner, Amount: 1, RemainingHp: 2 } &&
            Facts<RecoveryAppliedEvent>(game).Single() is { TargetSeat: Owner, Amount: 1 } && Player(game, Owner).Hp == 3,
            "Shibei recovers one after the actual first damage.");
        game = Cold(game, registry);
        Use(game, Actor, actor[1], Owner);
        ReachPlay(game, Actor);
        Require(Player(game, Owner).Hp == 1 && Facts<ProgramSkillHpLostEvent>(game).Single() is
            { SkillId: Shibei, TargetSeat: Owner, Amount: 1, RemainingHp: 1 },
            "The second damage costs one additional HP.");

        Use(game, Actor, actor[2]);
        ReachPlay(game, Actor);
        Require(Player(game, Owner).Hp == 2, "A genuine Peach Garden lets Ju Shou survive another injury.");
        game = Cold(game, registry);
        Use(game, Actor, actor[3], Owner);
        ReachPlay(game, Actor);
        Require(Facts<DamageAppliedEvent>(game).Count() == 3 && Player(game, Owner).Hp == 1 &&
            Facts<ProgramSkillHpLostEvent>(game).Count() == 1 && !Facts<DyingResolvedEvent>(game).Any(),
            "The third injury neither recovers nor loses another HP.");

        Use(game, Actor, actor[4]);
        ReachPlay(game, Actor);
        EndActorTurn(game);
        Use(game, Owner, duel, Opponent);
        Respond(game, Opponent, DecisionKind.RespondSlash, response);
        ReachPlay(game, Owner);
        Require(Facts<DamageAppliedEvent>(game).Last() is { TargetSeat: Owner, RemainingHp: 1 } &&
            Player(game, Owner).Hp == 2 && Facts<ProgramSkillHpLostEvent>(game).Count() == 1,
            "A new actual turn resets the count and the first injury once again recovers one.");
        _ = Cold(game, registry);
    }

    private static bool IsJianying(PendingDecision prompt) => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Jianying };
    private static int DrawCount(GameEngine game) => Facts<ProgramDrawCompletedEvent>(game).Count(item =>
        item is { RecipientSeat: Owner, RequestedCount: 1, ActualDrawCount: 1 });
    private static PlayerSnapshot Player(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static int[] Ids(GameEngine game, int seat) => Player(game, seat).Hand.Select(card => card.Id).ToArray();
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();
    private static ContentDeckPhysicalCard[] CreateStock() => Enumerable.Range(0, 40)
        .Select(index => new ContentDeckPhysicalCard("standard:crossbow", Suit.Club, index % 13 + 1)).ToArray();

    private static void Use(GameEngine game, int seat, int card, int? target = null)
    {
        var action = game.GetLegalActions(seat).Single(item => item.CardId == card &&
            (target is null || item.TargetSeats.SequenceEqual([target.Value])));
        Accept(game, new PlayCardCommand(seat, card, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
    }

    private static void Respond(GameEngine game, int seat, DecisionKind kind, int card)
    {
        Reach(game, prompt => prompt.PlayerSeat == seat && prompt.Kind == kind);
        Answer(game, choice => choice.Cards.SequenceEqual([card]));
    }

    private static void EndActorTurn(GameEngine game)
    {
        Accept(game, new EndPlayPhaseCommand(Actor, game.Revision, P(game)!.PromptId));
        ReachPlay(game, Owner);
    }

    private static void ReachPlay(GameEngine game, int seat) =>
        Reach(game, prompt => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat);

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "The accepted prefix restores all seat views, private prompts and payments.");
        return restored;
    }

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 47, PlayerCount = 4, HumanSeat = Actor, HumanSeats = [0, 1, 2, 3],
            HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, prompt => prompt.Kind is DecisionKind.SelectGeneral or DecisionKind.PlayCard);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } setup)
        {
            Accept(game, new SelectGeneralCommand(setup.PlayerSeat, Generals[setup.PlayerSeat], game.Revision, setup.PromptId));
            Reach(game, prompt => prompt.Kind is DecisionKind.SelectGeneral or DecisionKind.PlayCard);
        }
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-jie-ju-shou", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            foreach (var seat in new[] { Actor, Opponent, 3 })
                builder.AddGeneral(new(Generals[seat], $"测试座位{seat}", "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "界沮授固定牌堆", 5, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "界沮授回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
