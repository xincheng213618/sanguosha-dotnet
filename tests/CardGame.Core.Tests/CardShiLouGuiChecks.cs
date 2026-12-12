using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class CardShiLouGuiChecks
{
    private const string Test = "card:test-shi-lou-gui", Elite = "card:elite-i-shi-lou-gui",
        Mobile = "mobile:shi-lou-gui", GuanSha = "mobile:shi-guansha", Mode = "identity:classic-shi-lou-gui";
    private static readonly string[] Others = ["fixture:lou-a", "fixture:lou-b", "fixture:lou-c"];

    internal static void Variants()
    {
        foreach (var (name, expected) in new[] { (Test, 4), (Elite, 2), (Mobile, 3) })
            Verify(name, expected);
    }

    private static void Verify(string name, int expected)
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 96).ToArray();
        var (probe, _) = Begin(stock, name);
        var costs = Hand(probe, 0);
        var remaining = Enumerable.Range(1, stock.Length).Except(Enumerable.Range(0, 4).SelectMany(s => Hand(probe, s))).ToArray();
        for (int i = 0; i < 16; i++)
            stock[remaining[i] - 1] = i % 2 == 0 ? new("standard:iron_chain", Suit.Club, 9) : new("standard:crossbow", Suit.Club, 1);

        var (game, registry) = Begin(stock, name);
        var skill = name.Replace("lou-gui", "jiyu");
        Require(registry.Generals[name].SkillIds.SequenceEqual([GuanSha, skill]),
            "All three editions share Guansha with one distinct Jiyu allowance.");
        bool Available(GameEngine g) => g.GetLegalActions(0).Any(action => action.ProgramSkillId == skill);
        UseProgramSkillCommand Issue(GameEngine g) => new(0, skill, "jiyu-use", [], [], g.Revision, P(g)!.PromptId);
        for (int use = 1; use <= expected; use++)
        {
            Require(Available(game), $"{name} permits activation {use} in this Play phase.");
            Accept(game, Issue(game));
            Require(Next(game) is { PlayerSeat: 0, IsPrivate: true } ask && ask.SkillPrompt?.SkillId == skill &&
                game.CreateSnapshot(1).PendingDecision is null, "Only the owner chooses a hand card.");
            if (use == 1) game = Cold(game, registry);
            Answer(game, c => c.Cards.SequenceEqual([costs[use - 1]]));
            AtPlay(game, 0);
            var gained = game.CardMovements.Where(m => m.Reason.Value == $"skill-program.{skill}.gain").ToArray();
            Require(gained.Length == use * 2 && !Available(game), "Jiyu gives exactly one card of each missing category.");
            int trick = gained[^2].CardId, equip = gained[^1].CardId;
            Play(game, 0, equip);
            AtPlay(game, 0);
            Require(!Available(game), "One remaining Jiyu card prevents another activation.");
            if (use == 1)
            {
                var recast = Cold(game, registry);
                Accept(recast, new RecastCardCommand(0, trick, recast.Revision, P(recast)!.PromptId));
                AtPlay(recast, 0);
                Require(!Available(recast) && !recast.Submit(Issue(recast)).Accepted,
                    "Removing the last card by recast cannot refresh Jiyu.");
                game = Cold(game, registry);
            }
            Play(game, 0, trick, 1);
            AtPlay(game, 0);
        }
        Require(Available(game) == (name == Test), "Only the original test edition still offers a fifth use.");
        if (name != Test)
        {
            long revision = game.Revision;
            Require(!game.Submit(Issue(game)).Accepted && revision == game.Revision,
                "The command gate rejects an activation above the edition's allowance.");
        }

        int? limit = game.CreateSnapshot(0).Players[0].HandLimit;
        Accept(game, new EndPlayPhaseCommand(0, game.Revision, P(game)!.PromptId));
        Require(Next(game).SkillPrompt?.SkillId == GuanSha, "Each edition uses the same Play-ending Guansha.");
        if (name == Test)
        {
            var skipped = Cold(game, registry);
            Answer(skipped, c => c.Parameters["program-action"] == "skip");
            NextTurn(skipped);
            Accept(skipped, new EndPlayPhaseCommand(0, skipped.Revision, P(skipped)!.PromptId));
            Require(Next(skipped).SkillPrompt?.SkillId == GuanSha, "Declining Guansha preserves the limited use.");
        }
        Answer(game, c => c.Parameters["program-action"] == "activate");
        Require(game.CreateSnapshot(0).Players[0].HandLimit == limit + 1,
            "Replacing hand and equipment with one basic name grants one hand-limit point.");
        AtPlay(game, 1);
        NextTurn(game);
        Require(game.CreateSnapshot(0).Players[0].HandLimit == limit, "The hand-limit bonus ends with the actual turn.");
        Require(Available(game), "The next Play phase has its own initial use.");
        Accept(game, new EndPlayPhaseCommand(0, game.Revision, P(game)!.PromptId));
        AtPlay(game, 1);
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void NextTurn(GameEngine game)
    {
        for (int seat = 1; seat < 4; seat++)
        {
            AtPlay(game, seat);
            Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
        }
        AtPlay(game, 0);
    }

    private static (GameEngine, ContentRegistry) Begin(ContentDeckPhysicalCard[] stock, string hero)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, hero));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 19, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat,
                selection.PlayerSeat == 0 ? hero : Others[selection.PlayerSeat - 1], game.Revision, selection.PromptId));
        AtPlay(game, 0);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, string hero) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-shi-lou-gui", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Mobile, Test, Elite);
            foreach (var other in Others) builder.AddGeneral(new(other, other, "", "standard:none", "qun", 4));
            const string deck = "fixture:shi-lou-gui-deck";
            builder.AddDeck(new(deck, "急御实牌", 5, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "势娄圭", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: [hero, .. Others]));
        }
    }
}
