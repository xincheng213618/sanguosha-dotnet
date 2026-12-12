using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class CardWeiWenZhugeZhiChecks
{
    private const string Hero = "card:wei-wen-zhuge-zhi", Skill = "card:fuhai", Mode = "identity:classic-fuhai";
    private static readonly string[] Seats = [Hero, "fixture:fh-one", "fixture:fh-two", "fixture:fh-three"];

    private static UseProgramSkillCommand Show(GameEngine game, int card, int target) =>
        new(0, Skill, "show", [card], [target], game.Revision, Next(game).PromptId);

    internal static void Rules()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Diamond, 6), 48).ToArray();
        var (probe, original) = Open(stock.ToArray());
        var own = Hand(probe, 0);
        var second = Hand(probe, 2);
        stock[own[1] - 1] = new("standard:dodge", Suit.Heart, 3);
        stock[second[0] - 1] = new("standard:dodge", Suit.Heart, 11);
        var (game, registry) = Open(stock);
        Neighbors(game);
        Require(!game.Submit(Show(game, own[0], 0)).Accepted && !game.Submit(Show(game, own[0], 2)).Accepted &&
            !game.Submit(Show(game, second[0], 1)).Accepted, "Fuhai rejects self, a non-neighbor, and another hand.");
        Accept(game, Show(game, own[0], 1));
        var pending = Next(game);
        Require(pending is { PlayerSeat: 1, IsPrivate: true, SkillPrompt.SkillId: Skill } &&
            new[] { 0, 2, 3 }.All(s => game.CreateSnapshot(s).PendingDecision is null &&
                game.CreateSnapshot(s).PublicRevealedCards.Select(c => c.Id).SequenceEqual([own[0]])) &&
            !game.Submit(new AnswerPromptCommand(0, pending.PromptId, pending.Choices[0].Id, game.Revision)).Accepted,
            "Only the neighbor selects a card. The first shown card is public.");
        game = Cold(game, registry);
        var first = Hand(game, 1)[0];
        Select(game, 1, first);
        Require(!Hand(game, 0).Contains(own[0]) && Hand(game, 1).Contains(first),
            "On equality only the initiating player discards their own shown card.");
        Select(game, 0, own[1]);
        game = Cold(game, registry);
        Select(game, 2, second[0]);
        AtPlay(game, 0);
        Require(Hand(game, 0).Length == own.Length + 1 && Hand(game, 0).Contains(own[1]) &&
            Hand(game, 2).Length == second.Length + 1 && !Hand(game, 2).Contains(second[0]) &&
            game.Events.Select(e => e.Payload).OfType<ProgramCardsRevealedEvent>()
                .Where(e => e.SkillId == Skill).SelectMany(e => e.Cards).Select(c => c.Id)
                .SequenceEqual([own[0], first, own[1], second[0]]),
            "The second neighbor loses their shown card. Both recipients draw the paid count plus one.");
        Require(game.CreateSnapshot(3).PublicRevealedCards.Count == 0 &&
            !game.GetLegalActions(0).Any(a => a.ProgramSkillId == Skill) &&
            !game.Submit(Show(game, own[1], 3)).Accepted, "A loss also closes the unvisited direction for this phase.");
        for (int seat = 0; seat < 4; seat++)
        {
            AtPlay(game, seat);
            Accept(game, new EndPlayPhaseCommand(seat, game.Revision, Next(game).PromptId));
        }
        Neighbors(game);
        ReplayFourViews(game, registry);
        Reverse(probe, original, own);
        BlockedRoute(stock, second, own);
    }

    private static void BlockedRoute(ContentDeckPhysicalCard[] stock, int[] second, int[] own)
    {
        // Empty the far seat through actual equipment uses before the next Play.
        foreach (var id in second) stock[id - 1] = new("standard:crossbow", Suit.Club, 1);
        var (game, registry) = Open(stock);
        for (var seat = 0; seat < 4; seat++)
        {
            AtPlay(game, seat);
            if (seat == 2)
                foreach (var id in second)
                {
                    Play(game, seat, id);
                    AtPlay(game, seat);
                }
            Accept(game, new EndPlayPhaseCommand(seat, game.Revision, Next(game).PromptId));
        }
        Neighbors(game);
        Accept(game, Show(game, own[0], 1));
        Select(game, 1, Hand(game, 1)[0]);
        AtPlay(game, 0);
        Require(Hand(game, 2).Length == 0 && game.GetLegalActions(0).Single(a => a.ProgramSkillId == Skill)
            .SelectableTargetSeats.SequenceEqual([3]) && !game.Submit(Show(game, own[1], 1)).Accepted,
            "An empty hand stops the route. Only the unvisited neighbor can start another comparison.");
        game = Cold(game, registry);
        var left = Hand(game, 3);
        Accept(game, Show(game, own[1], 3));
        Select(game, 3, left[0]);
        AtPlay(game, 0);
        Require(Hand(game, 3).Length == left.Length + 1 && Hand(game, 0).Length == own.Length + 1,
            "After restarting, the earlier discard still raises both draws to two.");
        ReplayFourViews(game, registry);
    }

    private static void Reverse(GameEngine game, ContentRegistry registry, int[] own)
    {
        Accept(game, Show(game, own[0], 3));
        for (var next = 3; next >= 1; next--)
        {
            if (next != 3) Select(game, 0, own[3 - next]);
            Select(game, next, Hand(game, next)[0]);
        }
        AtPlay(game, 0);
        Require(Hand(game, 0).SequenceEqual(own.Skip(3)) &&
            !game.GetLegalActions(0).Any(a => a.ProgramSkillId == Skill) &&
            !game.Submit(Show(game, own[3], 1)).Accepted, "The route stops before looping back to the owner.");
        ReplayFourViews(game, registry);
    }

    private static void Select(GameEngine game, int seat, int card)
    {
        var prompt = Next(game);
        Require(prompt is { IsPrivate: true, SkillPrompt.SkillId: Skill } && prompt.PlayerSeat == seat,
            $"Expected a private show for seat {seat}, received {prompt.Kind} for {prompt.PlayerSeat}.");
        Answer(game, c => c.Cards.SequenceEqual([card]));
    }

    private static void Neighbors(GameEngine game)
    {
        AtPlay(game, 0);
        Require(game.GetLegalActions(0).Single(a => a.ProgramSkillId == Skill).SelectableTargetSeats
            .ToHashSet().SetEquals([1, 3]), "Both adjacent living players start eligible.");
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
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } prompt)
            Accept(game, new SelectGeneralCommand(prompt.PlayerSeat, Seats[prompt.PlayerSeat], game.Revision, prompt.PromptId));
        AtPlay(game, 0);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-fuhai", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            foreach (var id in Seats.Skip(1))
                builder.AddGeneral(new(id, id, "", "standard:none", "wei", 4));
            const string deck = "fixture:fh-deck";
            builder.AddDeck(new(deck, "浮海牌堆", 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "浮海", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Seats));
        }
    }
}
