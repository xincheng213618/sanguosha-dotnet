using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class CardJiangQinChecks
{
    private const string Hero = "card:jiang-qin", Skill = "card:shangyi", Mode = "identity:classic-jiang-qin";
    private static readonly string[] Seats = [Hero, "fixture:jq-one", "fixture:jq-two", "card:jiang-wan-fei-yi"];

    internal static void Rules()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 48).ToArray();
        var (probe, _) = Open(stock);
        int[] own = Hand(probe, 0), other = Hand(probe, 1);
        stock[other[0] - 1] = new("standard:dodge", Suit.Club, 2);
        stock[other[1] - 1] = new("standard:dodge", Suit.Club, 3);
        stock[other[2] - 1] = new("standard:dodge", Suit.Spade, 7);
        stock[own[0] - 1] = new("standard:slash", Suit.Club, 5);
        stock[own[1] - 1] = new("standard:qinggang_sword", Suit.Spade, 6);
        stock[own[2] - 1] = new("standard:fire_slash", Suit.Heart, 4);
        var (game, registry) = Open(stock);
        Shangyi(Cold(game, registry), registry, own, other);
        Niaoxiang(Cold(game, registry), registry, own);
    }

    internal static void EmptyHandBatch()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Club, 2), 32).ToArray();
        var (probe, _) = Open(stock, 2);
        var other = Hand(probe, 1);
        stock[other[1] - 1] = new("standard:dodge", Suit.Spade, 7);
        var (game, registry) = Open(stock, 2);
        Accept(game, new UseProgramSkillCommand(0, Skill, "inspect", [], [1], game.Revision, Next(game).PromptId));
        Inspect(game, 1, Hand(game, 0));
        Answer(game, _ => true);
        foreach (var id in other)
        {
            Inspect(game, 0, other);
            Answer(game, choice => choice.Cards.Contains(id));
        }

        Require(Next(game) is { PlayerSeat: 3, SkillPrompt.SkillId: "card:shoucheng" } &&
            Hand(game, 1).Length == 0 && Enumerable.Range(0, 4).All(s => game.CreateSnapshot(s).PrivateRevealedCards is null),
            "The inspection closes before one batch empties the hand and offers Shoucheng.");
        var pass = Cold(game, registry);
        Skip(pass);
        AtPlay(pass, 0);
        Require(Hand(pass, 1).Length == 0, "Declining cannot open a second offer for the other discarded card.");
        Activate(game);
        AtPlay(game, 0);
        Require(Hand(game, 1).Length == 2 && !Hand(game, 1).Intersect(other).Any(),
            "One draw pays the original holder after both discards.");
        ReplayFourViews(game, registry);
    }

    private static PendingDecision Inspect(GameEngine game, int seat, int[] viewed)
    {
        var prompt = Next(game);
        Require(prompt is { SkillPrompt.SkillId: Skill, IsPrivate: true } && prompt.PlayerSeat == seat &&
            game.CreateSnapshot(seat).PrivateRevealedCards!.Select(c => c.Id).SequenceEqual(viewed) &&
            Enumerable.Range(0, 4).Where(s => s != seat).All(s =>
                game.CreateSnapshot(s) is { PendingDecision: null, PrivateRevealedCards: null, PublicRevealedCards.Count: 0 }),
            "Only the current viewer can see the other hand and the private inspection controls.");
        return prompt;
    }

    private static void Shangyi(GameEngine game, ContentRegistry registry, int[] own, int[] other)
    {
        UseProgramSkillCommand Use(GameEngine g, int seat) => new(0, Skill, "inspect", [], [seat], g.Revision, Next(g).PromptId);
        Require(!game.Submit(Use(game, 0)).Accepted, "Shangyi requires another player.");
        Accept(game, Use(game, 1));
        var first = Inspect(game, 1, own);
        Require(first.Choices.Count == 1 && !game.Submit(
            new AnswerPromptCommand(0, first.PromptId, first.Choices[0].Id, game.Revision)).Accepted,
            "The owner cannot inspect first or answer in place of the target.");
        game = Cold(game, registry);
        Answer(game, _ => true);
        var offer = Inspect(game, 0, other);
        Require(offer.Choices.SelectMany(c => c.Cards).Order().SequenceEqual(other[..3].Order()),
            "Red cards can be inspected but cannot be discarded.");
        var pass = Cold(game, registry);
        Answer(pass, c => c.Parameters["branch"] == "finish");
        AtPlay(pass, 0);
        Require(Hand(pass, 1).SequenceEqual(other) && !pass.Submit(Use(pass, 2)).Accepted,
            "Declining all discards still spends this phase's use.");

        Answer(game, c => c.Cards.Contains(other[0]));
        var remaining = Inspect(game, 0, other);
        var old = offer.Choices.Single(c => c.Cards.Contains(other[1]));
        Require(remaining.Choices.SelectMany(c => c.Cards).SequenceEqual([other[2]]) &&
            Hand(game, 1).SequenceEqual(other) &&
            !game.Submit(new AnswerPromptCommand(0, remaining.PromptId, old.Id, game.Revision)).Accepted,
            "A second club is invalid, and selecting the first card does not move it.");
        var one = Cold(game, registry);
        Answer(one, c => c.Parameters["branch"] == "finish");
        AtPlay(one, 0);
        Require(Hand(one, 1).SequenceEqual(other.Skip(1)), "One card can be discarded even when two are legal.");

        game = Cold(game, registry);
        Answer(game, c => c.Parameters["branch"] == "undo");
        Inspect(game, 0, other);
        Answer(game, c => c.Cards.Contains(other[1]));
        Inspect(game, 0, other);
        Answer(game, c => c.Cards.Contains(other[2]));
        AtPlay(game, 0);
        var discarded = game.CardMovements.Where(m => m.From == CardLocation.Hand(1) && m.To == CardLocation.DiscardPile).ToArray();
        Require(discarded.Length == 2 && discarded.Select(m => m.BatchId).Distinct().Count() == 1 &&
            Hand(game, 0).SequenceEqual(own) && Hand(game, 1).SequenceEqual([other[0], other[3]]) &&
            Enumerable.Range(0, 4).All(s => game.CreateSnapshot(s).PrivateRevealedCards is null) &&
            !game.GetLegalActions(0).Any(a => a.ProgramSkillId == Skill),
            "The two distinct suits move together, all private views close, and the phase use is spent.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void Niaoxiang(GameEngine near, ContentRegistry registry, int[] own)
    {
        static void Dodge(GameEngine g, int seat)
        {
            Require(Next(g).Kind == DecisionKind.RespondDodge && P(g)!.PlayerSeat == seat, "Expected the original Slash target.");
            Answer(g, c => c.Parameters.GetValueOrDefault("response") == "dodge" && c.Cards.Count == 1);
        }

        var far = Cold(near, registry);
        int hp = near.State.Players[1].Hp;
        Play(near, 0, own[2], 1);
        Dodge(near, 1);
        Require(Next(near).Kind == DecisionKind.RespondDodge && Hand(near, 1).Length == 3,
            "A neighboring target needs another Dodge against a fire Slash.");
        var decline = Cold(near, registry);
        Answer(decline, c => c.Cards.Count == 0);
        AtPlay(decline, 0);
        Require(decline.State.Players[1].Hp == hp - 1, "A single Dodge cannot cancel the enhanced Slash.");
        Dodge(near, 1);
        AtPlay(near, 0);
        Require(near.State.Players[1].Hp == hp && Hand(near, 1).Length == 2, "Two actual Dodge uses cancel the Slash.");
        Same(near, GameReplay.Replay(near.CreateCheckpoint().Options, near.AcceptedCommands, registry));

        Play(far, 0, own[1]);
        AtPlay(far, 0);
        Play(far, 0, own[0], 2);
        Dodge(far, 2);
        AtPlay(far, 0);
        Require(Hand(far, 2).Length == 3 && far.State.Players[2].Hp == 4,
            "Jiang Qin's weapon extends his reach only. The reverse range still excludes him.");
        Same(far, GameReplay.Replay(far.CreateCheckpoint().Options, far.AcceptedCommands, registry));
    }

    private static (GameEngine, ContentRegistry) Open(ContentDeckPhysicalCard[] stock, int opening = 4)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, opening));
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

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, int opening) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-jiang-qin", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero, Seats[3]);
            foreach (var other in Seats[1..3])
                builder.AddGeneral(new(other, other, "", "standard:none", "qun", 4));
            const string deck = "fixture:jq-deck";
            builder.AddDeck(new(deck, "蒋钦实牌", opening, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "蒋钦", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Seats));
        }
    }
}
