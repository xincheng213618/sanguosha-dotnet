using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class JieZhugeZhanChecks
{
    private const string Hero = "card:jie-zhuge-zhan", Zuilun = "card:jie-zuilun", Fuyin = "card:jie-fuyin";
    private const string Mode = "identity:classic-jie-zhuge-zhan";
    private static readonly string[] Seats = [Hero, "fixture:zhan-one", "fixture:zhan-two", "fixture:zhan-three"];

    private static ContentDeckPhysicalCard[] Stock() =>
        Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 96).ToArray();

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, int count) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-jie-zhuge-zhan", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero, "boundary:wolong-zhuge-liang-mobile", "classic:wolong-zhuge-liang");
            foreach (var other in Seats.Skip(1))
                builder.AddGeneral(new(other, other, "", "standard:none", "qun", 4));
            const string deck = "fixture:jie-zhuge-zhan";
            builder.AddDeck(new(deck, "界诸葛瞻实牌", count, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "界诸葛瞻", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Seats));
        }
    }

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock, int count)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, count));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Seats[selection.PlayerSeat], game.Revision, selection.PromptId));
        Require(P(game)?.SkillPrompt?.SkillId == Zuilun, "Preparation offers the optional Zuilun draw.");
        return (game, registry);
    }

    private static void End(GameEngine game) =>
        Accept(game, new EndPlayPhaseCommand(0, game.Revision, P(game)!.PromptId));

    internal static void Rules()
    {
        var (game, registry) = Start(Stock(), 2);
        Require(registry.Generals[Hero] is { BaseHp: 3, FactionId: "shu", SkillId: Zuilun } hero &&
            hero.AdditionalSkillIds!.SequenceEqual([Fuyin]), "The physical Lei Ji edition has three HP and two named skills.");

        var skipped = Cold(game, registry);
        Skip(skipped);
        AtPlay(skipped, 0);
        Require(Hand(skipped, 0).Length == 2, "Skipping the optional draw leaves the opening hand alone.");
        End(skipped);
        Require(Next(skipped) is { SkillPrompt.SkillId: Zuilun, ValidCardIds.Count: 2 },
            "After declining, the ending still returns one card. A tied smallest hand satisfies the criterion.");
        int first = Hand(skipped, 0)[0];
        Answer(skipped, c => c.Cards.SequenceEqual([first]));
        AtPlay(skipped, 1);
        Require(Pile(skipped)[0] == first && Hand(skipped, 0).Length == 1, "Only the no-damage criterion failed.");
        Same(skipped, GameReplay.Replay(skipped.CreateCheckpoint().Options, skipped.AcceptedCommands, registry));

        int hp = game.State.Players[0].Hp;
        Activate(game);
        AtPlay(game, 0);
        Require(Hand(game, 0).Length == 5, "Zuilun draws three during preparation.");
        End(game);
        var pending = Next(game);
        var order = Hand(game, 0).Reverse().Take(3).ToArray();
        Require(pending is { PlayerSeat: 0, IsPrivate: true, SkillPrompt.SkillId: Zuilun } &&
            order.Length == 3 && Enumerable.Range(1, 3).All(seat => game.CreateSnapshot(seat).PendingDecision is null),
            "The larger remaining hand after an actual discard misses all criteria and stays private.");
        var old = pending.Choices.First(c => c.Cards.SequenceEqual([order[0]]));
        Answer(game, c => c.Id == old.Id);
        Next(game);
        game = Cold(game, registry);
        var revision = game.Revision;
        Require(!game.Submit(new AnswerPromptCommand(0, pending.PromptId, old.Id, revision)).Accepted &&
            game.Revision == revision && !P(game)!.ValidCardIds.Contains(order[0]), "A previously selected card cannot be reused.");
        foreach (int card in order.Skip(1))
        {
            Next(game);
            Answer(game, c => c.Cards.SequenceEqual([card]));
        }
        Require(Next(game).ValidTargetSeats.Order().SequenceEqual([1, 2, 3]) && Pile(game).Take(3).SequenceEqual(order),
            "The first card selected becomes the next draw before the other loss target is chosen.");
        game = Cold(game, registry);
        Answer(game, c => c.Targets.SequenceEqual([2]));
        AtPlay(game, 1);
        Require(game.State.Players[0].Hp == hp - 1 && game.State.Players[2].Hp == 3,
            "The all-failed penalty affects exactly the holder and chosen participant.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
        Defense();
        HandComparison();
    }

    private static void HandComparison()
    {
        var stock = Stock();
        int[] actor = Hand(Start(stock, 2).Game, 1);
        stock[actor[0] - 1] = new("standard:slash", Suit.Spade, 7);
        stock[actor[1] - 1] = new("standard:duel", Suit.Club, 1);
        var (game, registry) = Start(stock, 2);
        Skip(game);
        AtPlay(game, 0);
        End(game);
        Next(game);
        Answer(game, c => c.Cards.Count == 1);
        AtPlay(game, 1);
        int hp = game.State.Players[0].Hp;
        Play(game, 1, actor[0], 0);
        AtPlay(game, 1);
        Require(Hand(game, 0).Length == 1 && Hand(game, 1).Length == 1 && game.State.Players[0].Hp == hp,
            "Fuyin protects on equality after the Slash has left the user's hand.");
        Play(game, 1, actor[1], 0);
        if (Next(game).Kind == DecisionKind.RespondSlash) Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, 1);
        Require(game.State.Players[0].Hp == hp - 1, "An empty-handed user's Duel bypasses Fuyin.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void Defense()
    {
        var stock = Stock();
        int[] actor = Hand(Start(stock, 6).Game, 1);
        stock[actor[0] - 1] = new("standard:slash", Suit.Spade, 7);
        stock[actor[1] - 1] = new("standard:duel", Suit.Club, 1);
        stock[actor[2] - 1] = new("standard:barbarian_assault", Suit.Spade, 7);
        var (game, registry) = Start(stock, 6);
        bool Has(string skill) => game.CreateSnapshot(0).Players[0].Skills?.Any(s => s.ContentId == skill) == true;
        Skip(game);
        AtPlay(game, 0);
        Require(Has("boundary:huoji-mobile") && Has("boundary:kanpo-mobile") &&
            game.GetLegalActions(0).Any(a => a.PlayedCardKind == CardKind.FireAttack),
            "While unwounded Fuyin grants the shared conversions, including a real playable Fire Attack.");
        int hp = game.State.Players[0].Hp;
        End(game);
        while (Next(game).SkillPrompt?.SkillId == Zuilun) Answer(game, c => c.Cards.Count == 1);
        AtPlay(game, 1);
        foreach (int id in actor[..2])
        {
            Play(game, 1, id, 0);
            AtPlay(game, 1);
            game = Cold(game, registry);
        }
        Require(game.State.Players[0].Hp == hp && game.Events.Count(e => e.Payload is
            CardEffectSkippedEvent { TargetSeat: 0, Reason: CardEffectSkipReason.SkillNullified }) == 2,
            "Both Slash and Duel fail in the same turn when their user's hand is no smaller.");
        Play(game, 1, actor[2]);
        while (Next(game).Kind == DecisionKind.RespondSlash) Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, 1);
        Require(game.State.Players[0].Hp == hp - 1 && !Has("boundary:huoji-mobile") && !Has("boundary:kanpo-mobile"),
            "An unrelated injury removes both conditional grants.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }
}
