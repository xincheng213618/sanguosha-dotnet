using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class CardJieCaiYongChecks
{
    private const string Hero = "card:jie-cai-yong", Bizhuan = "card:jie-bizhuan",
        Tongbo = "card:jie-tongbo", Mode = "identity:classic-jie-cai-yong";
    private static readonly string[] Seats = [Hero, "fixture:book-one", "fixture:book-two", "fixture:book-three"];

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-jie-cai-yong", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            foreach (var id in Seats.Skip(1))
                builder.AddGeneral(new(id, id, "", "standard:none", "qun", 4));
            const string deck = "fixture:jie-cai-yong-deck";
            builder.AddDeck(new(deck, "界蔡邕实牌", 4, 2, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "界蔡邕", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Seats));
        }
    }

    private static (GameEngine, ContentRegistry) Opening(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Seats[selection.PlayerSeat], game.Revision, selection.PromptId));
        AtPlay(game, 0);
        return (game, registry);
    }

    private static IReadOnlyList<CardSnapshot> Books(GameEngine game, int seat = 1) =>
        game.CreateSnapshot(seat).Players[0].PublicPersistentPileCards ?? [];

    private static void End(GameEngine game, int seat)
    {
        AtPlay(game, seat);
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
    }

    private static void Deposit(GameEngine game)
    {
        AtPlay(game, 0);
        int top = Pile(game)[0];
        int count = Books(game).Count;
        var card = game.CreateSnapshot(0).Players[0].Hand.First(c => c.Kind == CardKind.DrawTwo && c.Suit == Suit.Spade);
        Play(game, 0, card.Id);
        Require(Next(game).SkillPrompt?.SkillId == Bizhuan, "An actual spade use can store the top card.");
        Activate(game);
        AtPlay(game, 0);
        Require(Books(game).Count == count + 1 && Enumerable.Range(0, 4).All(s => Books(game, s).Any(c => c.Id == top)),
            "Every seat sees the single top card stored before the trick draws its two cards.");
    }

    private static int Exchange(GameEngine game, int take)
    {
        Require(Next(game).SkillPrompt?.SkillId == Tongbo, "Tongbo is offered after the owner's Draw.");
        Activate(game);
        int pay = game.CreateSnapshot(0).Players[0].Hand.First(c => c.Suit == Suit.Spade).Id;
        Require(Next(game) is { PlayerSeat: 0, IsPrivate: true } decision &&
            decision.Choices.All(c => c.Cards.Count == 1) && game.CreateSnapshot(1).PendingDecision is null,
            "A committed Tongbo exchange requires one private payment.");
        Answer(game, c => c.Cards.SequenceEqual([pay]));
        Next(game);
        Answer(game, c => c.Parameters.GetValueOrDefault("token") == "finish");
        Next(game);
        Answer(game, c => c.Cards.SequenceEqual([take]));
        Require(Next(game).Choices.Any(c => c.Cards.Count == 0) && Hand(game, 0).Contains(take) &&
            Books(game).Any(c => c.Id == pay) && !Hand(game, 0).Contains(pay),
            "Gifts are optional only after the equal exchange settles.");
        return pay;
    }

    private static void Distribute(GameEngine game, IReadOnlyCollection<int> chosen)
    {
        var ids = chosen.ToHashSet();
        foreach (int seat in new[] { 1, 2, 1, 3 })
        {
            var prompt = Next(game);
            Require(prompt.Choices.All(c => c.Cards.Count == 1 && ids.Contains(c.Cards[0]) && c.Targets is [> 0]),
                "Only the four selected books can go to other living characters.");
            int card = prompt.Choices.First(c => c.Targets.Contains(seat)).Cards.Single();
            Answer(game, c => c.Cards.Contains(card) && c.Targets.Contains(seat));
            ids.Remove(card);
            Next(game);
            Require(Hand(game, seat).Contains(card), "A selected book must actually reach its chosen recipient.");
        }
        AtPlay(game, 0);
    }

    private static void InvalidMinimum(int value)
    {
        var rules = $$$"""
            {"schemaVersion":{{{SkillProgramCatalog.RulesSchemaVersion}}},"skills":[
              {"id":"fixture:book-exchange","revision":1,"triggers":[
                {"id":"swap","window":"drawPhaseEnded","subject":"owner","optional":true,
                 "effects":[{"op":"exchangePublicPile","target":"owner","skillIds":["classic:bizhuan"],
                    "minimumCards":{{{value}}},"amount":4}]}]}]}
            """;
        var presentation = $$$"""
            {"schemaVersion":{{{SkillProgramCatalog.PresentationSchemaVersion}}},"skills":{
              "fixture:book-exchange":{"name":"换书","description":"测试换入下限"}
            }}
            """;
        try { _ = SkillProgramCatalog.Load(rules, presentation); }
        catch (InvalidOperationException error) when (error.Message.Contains("minimum payment", StringComparison.Ordinal)) { return; }
        throw new InvalidOperationException("Unsupported minimum payment must fail when the program is loaded.");
    }

    internal static void Rules()
    {
        InvalidMinimum(-1);
        InvalidMinimum(2);
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:draw_two", Suit.Spade, 6), 112).ToArray();
        var (probe, _) = Opening(stock);
        int slash = Hand(probe, 1)[0];
        stock[slash - 1] = new("standard:slash", Suit.Spade, 2);
        var deck = Pile(probe);
        stock[deck[0] - 1] = new("standard:draw_two", Suit.Heart, 1);
        stock[deck[3] - 1] = new("standard:draw_two", Suit.Club, 2);
        stock[deck[6] - 1] = new("standard:draw_two", Suit.Diamond, 3);
        var (game, registry) = Opening(stock);
        int hp = game.State.Players[0].Hp;
        int? limit = game.CreateSnapshot(0).Players[0].HandLimit;
        for (int i = 0; i < 3; i++) Deposit(game);
        Require(limit is not null && game.CreateSnapshot(0).Players[0].HandLimit == limit + 3,
            "Each book adds one to hand size.");
        var capped = Cold(game, registry);
        Deposit(capped);
        Play(capped, 0, Hand(capped, 0)[0]);
        AtPlay(capped, 0);
        Require(Books(capped).Count == 4, "The unmodified limit denies the fifth book.");

        End(game, 0);
        AtPlay(game, 1);
        Play(game, 1, slash, 0);
        Require(Next(game).SkillPrompt?.SkillId == Bizhuan, "An incoming spade target can store a book.");
        Activate(game);
        if (Next(game).Kind == DecisionKind.RespondDodge) Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, 1);
        Require(game.State.Players[0].Hp == hp - 1 && Books(game).Select(c => c.Suit).Distinct().Count() == 4,
            "Incoming and own spade uses share one public pile.");
        for (int seat = 1; seat <= 3; seat++) End(game, seat);

        var mixed = Cold(game, registry);
        Exchange(mixed, Books(mixed).Single(c => c.Suit == Suit.Heart).Id);
        var duplicate = Books(mixed).Select(c => c.Id).ToArray();
        Answer(mixed, c => c.Cards.Count == 4);
        Distribute(mixed, duplicate);
        Require(mixed.State.Players[0].Hp == hp - 1 && Books(mixed).Count == 0,
            "Four books of only three suits can be given but earn no heal.");

        Exchange(game, Books(game).Single(c => c.Suit == Suit.Spade).Id);
        var keep = Cold(game, registry);
        Answer(keep, c => c.Cards.Count == 0);
        AtPlay(keep, 0);
        Require(Books(keep).Count == 4 && keep.State.Players[0].Hp == hp - 1, "Keeping all four gives no reward.");
        var first = Books(game).Select(c => c.Id).ToArray();
        Answer(game, c => c.Cards.Count == 4);
        game = Cold(game, registry);
        Distribute(game, first);
        Require(game.State.Players[0].Hp == hp && Books(game).Count == 0 &&
            game.CreateSnapshot(1).Players[0].ActiveEffects?.Any(e => e.SkillId == Bizhuan && e.Description.Contains("5张")) == true,
            "Four delivered suits restore HP and publicly raise the book limit.");
        game = Cold(game, registry);
        for (int i = 0; i < 5; i++) Deposit(game);
        for (int seat = 0; seat <= 3; seat++) End(game, seat);
        int pay = Exchange(game, Books(game)[0].Id);
        var subset = Books(game).Select(c => c.Id).Where(id => id != pay).ToArray();
        Require(subset.Length == 4, "The owner may keep one of five books.");
        foreach (int id in subset)
        {
            Answer(game, c => c.Cards.SequenceEqual([id]));
            Next(game);
        }
        Distribute(game, subset);
        Require(Books(game).Single().Id == pay, "The fifth book stays with the issuer.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }
}
