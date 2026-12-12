using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class CardWuPuChecks
{
    private const string Hero = "card:wu-pu", Mode = "identity:classic-wu-pu", Shicao = "card:shicao";
    private const int Owner = 1;
    private static readonly string[] Seats = ["fixture:wp-lord", Hero, "fixture:wp-peer", "fixture:wp-other"];

    internal static void Rules()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:draw_two", Suit.Heart, 5), 80).ToArray();
        var (probe, _) = Open(stock);
        Declarations(stock.ToArray(), Pile(probe));
        var lord = Hand(probe, 0);
        var own = Hand(probe, Owner);
        stock[lord[0] - 1] = new("standard:slash", Suit.Club, 7);
        stock[lord[1] - 1] = new("standard:duel", Suit.Spade, 1);
        stock[own[0] - 1] = new("standard:dodge", Suit.Diamond, 2);
        stock[own[1] - 1] = new("standard:slash", Suit.Spade, 6);
        var duel = Hand(probe, 2)[0];
        var response = Pile(probe)[3];
        stock[duel - 1] = new("standard:duel", Suit.Spade, 1);
        stock[response - 1] = new("standard:slash", Suit.Spade, 9);
        var (game, registry) = Open(stock);
        Require(registry.Generals[Hero].SkillIds.SequenceEqual(["card:duanti", Shicao]),
            "Wu Pu has the two classic abilities.");
        Play(game, 0, lord[0], Owner);
        Require(Next(game).Kind == DecisionKind.RespondDodge, "Dodge must use the native response path.");
        Answer(game, c => c.Cards.SequenceEqual([own[0]]));
        AtPlay(game, 0);
        Play(game, 0, lord[1], Owner);
        Require(Next(game).Kind == DecisionKind.RespondSlash, "Responding to Duel counts as playing one card.");
        Answer(game, c => c.Cards.SequenceEqual([own[1]]));
        if (Next(game).Kind == DecisionKind.RespondSlash) Answer(game, c => c.Cards.Count == 0);
        End(game, 0);

        // The Dodge use shares its completion with a response. Counting both would grow on card four.
        for (int count = 3; count <= 30; count++)
        {
            if (count is 5 or 26) game = Cold(game, registry);
            Play(game, Owner, Hand(game, Owner).First(id => id != response));
            AtPlay(game, Owner);
            var owner = game.State.Players[Owner];
            int cycles = count / 5;
            Require(owner.MaxHp == 4 + Math.Min(5, cycles) && owner.Hp == 4 + Math.Max(0, cycles - 1),
                $"After card {count}, Duanti must heal before growth and continue healing after five increases. " +
                $"Observed {owner.Hp}/{owner.MaxHp}.");
            if (count == 4)
            {
                var duringDuel = Cold(game, registry);
                End(duringDuel, Owner);
                Play(duringDuel, 2, duel, Owner);
                Require(Next(duringDuel).Kind == DecisionKind.RespondSlash, "Fifth card offered during an opponent's turn.");
                Answer(duringDuel, c => c.Cards.SequenceEqual([response]));
                if (Next(duringDuel).Kind == DecisionKind.RespondSlash) Answer(duringDuel, c => c.Cards.Count == 0);
                AtPlay(duringDuel, 2);
                Require(duringDuel.State.Players[Owner] is { Hp: 4, MaxHp: 5 },
                    "An off-turn response grants the same fifth-card benefit.");
                ReplayFourViews(duringDuel, registry);
            }
        }
        ReplayFourViews(game, registry);
    }

    private static void Declarations(ContentDeckPhysicalCard[] stock, int[] pile)
    {
        stock[pile[0] - 1] = new("standard:slash", Suit.Club, 7);
        stock[pile[1] - 1] = new("standard:indulgence", Suit.Heart, 6);
        stock[pile[^1] - 1] = new("standard:crossbow", Suit.Club, 1);
        var (game, registry) = Open(stock);
        End(game, 0);
        Declare(game, "basic", "top");
        AtPlay(game, Owner);
        Declare(game, "equipment", "bottom");
        AtPlay(game, Owner);
        Declare(game, "trick", "top");
        AtPlay(game, Owner);
        Require(new[] { pile[0], pile[^1], pile[1] }.All(Hand(game, Owner).Contains) &&
            Pile(game).SequenceEqual(pile[2..^1]), "Matching declarations draw the chosen end and allow another declaration.");
        foreach (bool bottom in new[] { true, false })
        {
            var miss = Cold(game, registry);
            Declare(miss, "basic", bottom ? "bottom" : "top");
            var pending = Next(miss);
            var rest = bottom ? pile[2..^2] : pile[3..^1];
            var viewed = bottom ? rest.Take(2) : rest.Reverse().Take(2);
            Require(pending is { IsPrivate: true, PlayerSeat: Owner, SkillPrompt.SkillId: Shicao } &&
                miss.CreateSnapshot(Owner).PrivateRevealedCards!.Select(card => card.Id).SequenceEqual(viewed) &&
                new[] { 0, 2, 3 }.All(seat => miss.CreateSnapshot(seat) is { PendingDecision: null, PrivateRevealedCards: null }),
                "Only Wu Pu may see the opposite end in drawing order.");
            Require(!miss.Submit(new AnswerPromptCommand(0, pending.PromptId, pending.Choices[0].Id, miss.Revision)).Accepted,
                "A different seat may not acknowledge the inspection.");
            miss = Cold(miss, registry);
            Answer(miss, c => c.Parameters.GetValueOrDefault("program-action") == "shicao-view");
            AtPlay(miss, Owner);
            Require(Pile(miss).SequenceEqual(rest) && miss.CreateSnapshot(Owner).PrivateRevealedCards is null &&
                !CanDeclare(miss) && !miss.Submit(Command(miss)).Accepted,
                "Inspection preserves order. A miss blocks the menu and direct activation for this turn.");
            foreach (var seat in new[] { Owner, 2, 3, 0 }) End(miss, seat);
            Require(CanDeclare(miss), "The restriction expires at turn cleanup.");
            ReplayFourViews(miss, registry);
        }
    }

    private static bool CanDeclare(GameEngine game) => game.GetLegalActions(Owner).Any(a => a.ProgramSkillId == Shicao);
    private static UseProgramSkillCommand Command(GameEngine game) =>
        new(Owner, Shicao, "declare", [], [], game.Revision, Next(game).PromptId);

    private static void Declare(GameEngine game, string category, string end)
    {
        Require(CanDeclare(game), "Shicao must be available until a miss.");
        Accept(game, Command(game));
        foreach (var option in new[] { category, end })
        {
            Require(Next(game).PlayerSeat == Owner, "Wu Pu chooses category and pile end.");
            Answer(game, c => c.Parameters.GetValueOrDefault("option-id") == option);
        }
    }

    private static void End(GameEngine game, int seat)
    {
        AtPlay(game, seat);
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, Next(game).PromptId));
        AtPlay(game, (seat + 1) % 4);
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
        public PackageManifest Manifest { get; } = new("fixture-wu-pu", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            foreach (var id in Seats.Where(id => id != Hero))
                builder.AddGeneral(new(id, id, "", "standard:none", "wei", 4));
            const string deck = "fixture:wu-pu-deck";
            builder.AddDeck(new(deck, "识草实牌", 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "吴普", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Seats));
        }
    }
}
