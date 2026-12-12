using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class CardJieDuJiAndongChecks
{
    private const string Hero = "card:jie-du-ji", Skill = "card:jie-andong", Mode = "identity:classic-andong";
    private const int Owner = 1;
    private static readonly string[] Seats = ["fixture:andong-user", Hero, "fixture:andong-two", "fixture:andong-three"];

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, int count) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-jie-andong", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            foreach (var other in Seats.Where(s => s != Hero))
                builder.AddGeneral(new(other, other, "", "standard:none", "qun", 4));
            const string deck = "fixture:jie-andong";
            builder.AddDeck(new(deck, "安东实牌", count, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "安东", 4, 4, new Dictionary<string, int>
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
        AtPlay(game, 0);
        return (game, registry);
    }

    private static (GameEngine Game, ContentRegistry Registry) Open(int count, int hearts)
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Diamond, 2), 96).ToArray();
        var (probe, _) = Start(stock, count);
        foreach (int seat in new[] { 0, 2, 3 })
        {
            var ids = Hand(probe, seat);
            stock[ids[0] - 1] = new("standard:duel", Suit.Club, 1);
            foreach (var id in ids.Skip(1).Take(hearts)) stock[id - 1] = new("standard:dodge", Suit.Heart, 3);
        }
        return Start(stock, count);
    }

    private static void End(GameEngine game, int seat)
    {
        AtPlay(game, seat);
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
        if (Next(game).SkillPrompt?.SkillId == "card:jie-yingshi") Skip(game);
        AtPlay(game, (seat + 1) % 4);
    }

    private static void Damage(GameEngine game, int seat)
    {
        Play(game, seat, Hand(game, seat)[0], Owner);
        if (Next(game).Kind == DecisionKind.RespondSlash) Answer(game, c => c.Cards.Count == 0);
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Skill },
            "Only the damage target receives the optional invocation.");
    }

    private static void Choose(GameEngine game, int seat, string branch)
    {
        Require(Next(game) is { IsPrivate: true, SkillPrompt.SkillId: Skill } pending && pending.PlayerSeat == seat &&
            Enumerable.Range(0, 4).Where(s => s != seat).All(s => game.CreateSnapshot(s).PendingDecision is null),
            $"Only seat {seat} can answer the {branch} decision.");
        Answer(game, c => c.Parameters.GetValueOrDefault("branch") == branch);
    }

    internal static void Rules()
    {
        var (game, registry) = Open(8, 2);
        var sourceCards = Hand(game, 0);
        var hearts = sourceCards.Skip(1).Take(2).ToArray();
        int hp = game.State.Players[Owner].Hp;
        Damage(game, 0);
        var decline = Cold(game, registry);
        Skip(decline);
        AtPlay(decline, 0);
        Require(decline.State.Players[Owner].Hp == hp - 1 && Hand(decline, 0).Length == 7,
            "Declining does not inspect, prevent or remove cards.");
        Activate(game);
        var initial = Next(game);
        Require(initial.PlayerSeat == 0 && initial.Choices.Count == 2 && initial.ValidCardIds.Count == 0 &&
            Enumerable.Range(0, 4).All(s => game.CreateSnapshot(s).PrivateRevealedCards is null),
            "The attacker chooses before anyone inspects the hand.");
        var protect = Cold(game, registry);
        Choose(protect, 0, "prevent");
        AtPlay(protect, 0);
        Require(protect.State.Players[Owner].Hp == hp && protect.Events.Count(e => e.Payload is
            ProgramDamagePreventedEvent { SkillId: Skill, SourceSeat: 0, TargetSeat: Owner }) == 1,
            "Prevention applies to this exact Duel damage.");
        int cap = protect.State.Players[0].Hp;
        End(protect, 0);
        Require(Hand(protect, 0).Length == cap + 2 && hearts.All(Hand(protect, 0).Contains),
            "Only hearts are exempt from this turn's discard.");
        foreach (int seat in new[] { 1, 2, 3, 0 }) End(protect, seat);
        Require(Hand(protect, 0).Length == cap, "The previous exemption expires before the next turn's discard.");
        Same(protect, GameReplay.Replay(protect.CreateCheckpoint().Options, protect.AcceptedCommands, registry));

        Choose(game, 0, "inspect");
        Require(Next(game) is { PlayerSeat: Owner, Choices.Count: 1 } &&
            game.CreateSnapshot(Owner).PrivateRevealedCards!.Select(c => c.Id).SequenceEqual(sourceCards.Skip(1)) &&
            new[] { 0, 2, 3 }.All(s => game.CreateSnapshot(s) is { PendingDecision: null, PrivateRevealedCards: null }),
            "Only Du Ji sees the entire remaining hand, including the non-hearts.");
        game = Cold(game, registry);
        long revision = game.Revision;
        Require(!game.Submit(new AnswerPromptCommand(0, initial.PromptId, initial.Choices[0].Id, revision)).Accepted &&
            game.Revision == revision, "An attacker cannot replace the accepted branch after inspection.");
        Choose(game, Owner, "confirm");
        AtPlay(game, 0);
        Require(game.State.Players[Owner].Hp == hp - 1 && Hand(game, Owner).Length == 10 &&
            hearts.All(Hand(game, Owner).Contains) && Hand(game, 0).SequenceEqual(sourceCards.Skip(3)) &&
            game.CreateSnapshot(Owner).PrivateRevealedCards is null,
            "Inspection transfers exactly the hearts before the original damage continues.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
        EmptySource();
    }

    private static void EmptySource()
    {
        var (game, registry) = Open(1, 0);
        Damage(game, 0);
        Activate(game);
        Choose(game, 0, "inspect");
        End(game, 0);
        End(game, 1);
        Damage(game, 2);
        var pass = Cold(game, registry);
        Skip(pass);
        End(pass, 2);
        Damage(pass, 3);
        Activate(pass);
        Choose(pass, Owner, "prevent");
        AtPlay(pass, 3);
        Require(pass.State.Players[Owner].Hp == 1, "Skipping the next opportunity preserves Du Ji's choice.");

        Activate(game);
        Next(game);
        game = Cold(game, registry);
        Choose(game, Owner, "inspect");
        End(game, 2);
        Damage(game, 3);
        Activate(game);
        Choose(game, 3, "prevent");
        AtPlay(game, 3);
        Require(game.State.Players[Owner].Hp == 1,
            "An empty-hand inspection chosen by the owner does not grant another choice.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }
}
