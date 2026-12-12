using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MouZhangRangChecks
{
    private const string Hero = "mou:zhang-rang", Lucun = "mou:lucun", Tuisheng = "mou:tuisheng";
    private const string Mode = "identity:classic-mou-zhang-rang";

    internal static void Loader()
    {
        SkillBundleChecks.RejectChanges("mou-zhang-rang", 0,
            skill => skill["activations"]![0]!["effects"]!.AsArray().RemoveAt(0),
            skill => skill["triggers"]![0]!["effects"]!.AsArray().RemoveAt(1),
            skill => skill["triggers"]![1]!["isSkillInvocation"] = true,
            skill => skill["triggers"]![2]!["turnOwnerScope"] = "own",
            skill => skill["triggers"]![2]!["effects"]![1]!["amount"] = 2);
        SkillBundleChecks.RejectChanges("mou-zhang-rang", 1,
            skill => skill["triggers"]![0]!["namedUsageGroup"] = "another",
            skill => skill["triggers"]![1]!["usageScope"] = "turn",
            skill => skill["triggers"]![1]!["effects"]![1]!["amount"] = 2);
    }

    private static PendingDecision? P(GameEngine game) => BoundaryLiDianChecks.P(game);
    private static PendingDecision Next(GameEngine game) => BianXiDunxiChecks.Next(game);
    private static void Answer(GameEngine game, Func<PromptChoice, bool> select)
    {
        var p = Next(game);
        var choice = p.Choices.FirstOrDefault(select) ?? throw new InvalidOperationException(
            $"Expected a different {p.Kind} choice for seat {p.PlayerSeat}, available: {string.Join(", ", p.Choices.Select(c => c.Id.Value))}.");
        Accept(game, new AnswerPromptCommand(p.PlayerSeat, p.PromptId, choice.Id, game.Revision));
    }

    private static void Choose(GameEngine game, string action, Func<PromptChoice, bool>? predicate = null) =>
        Answer(game, c => c.Parameters.GetValueOrDefault("program-action") == action && (predicate?.Invoke(c) ?? true));

    private static PendingDecision OpenLucun(GameEngine game, int owner = 0)
    {
        AtPlay(game, owner);
        var action = game.GetLegalActions(owner).Single(a => a.ProgramSkillId == Lucun && a.ProgramActivationId == "use");
        Accept(game, new UseProgramSkillCommand(owner, Lucun, action.ProgramActivationId!, [], [], game.Revision, P(game)!.PromptId));
        var menu = Next(game);
        Require(menu is { SkillPrompt.SkillId: Lucun, IsPrivate: true } && menu.PlayerSeat == owner &&
            Enumerable.Range(0, 4).Where(s => s != owner).All(s => game.CreateSnapshot(s).PendingDecision is null),
            "Only the issuer sees the choices of Lucun names and targets.");
        return menu;
    }

    private static bool LucunName(PromptChoice choice, CardKind kind) =>
        choice.Parameters.GetValueOrDefault("program-action") == "lucun-use" &&
        choice.Parameters.GetValueOrDefault("kind") == kind.ToString();

    private static void UseLucun(GameEngine game, CardKind kind, int? target = null, int owner = 0)
    {
        OpenLucun(game, owner);
        Answer(game, c => LucunName(c, kind) && (target is null || c.Targets.SequenceEqual([target.Value])));
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry registry) => BianXiDunxiChecks.Cold(game, registry);
    private static void EndToNext(GameEngine game, int seat)
    {
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
        Next(game);
    }

    private static void ReplayAll(GameEngine game, ContentRegistry registry)
    {
        var replay = GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry);
        Require(replay.State.Winner == game.State.Winner, "Mou Zhang Rang's replay preserves the winner.");
        Same(game, replay);
    }

    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(e => e.Payload).OfType<T>();
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static ContentDeckPhysicalCard[] Stock() =>
        Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 80).ToArray();
    private static string[] Seats(int owner = 0) => Enumerable.Range(0, 4)
        .Select(seat => seat == owner ? Hero : $"fixture:zhang-rang-{seat}").ToArray();

    private static (GameEngine Game, ContentRegistry Registry) Opening(ContentDeckPhysicalCard[] stock, int hand = 4,
        int draw = 0, string[]? seats = null, int hp = 4, int owner = 0, string faction = "qun",
        bool stopBeforeTuisheng = false)
    {
        var generals = seats ?? Seats(owner);
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, generals, hand, draw, hp, faction));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        if (stopBeforeTuisheng)
        {
            Require(Next(game).SkillPrompt?.SkillId == Tuisheng, "The opening stops at Tuisheng during Preparation.");
            return (game, registry);
        }
        if (Next(game).SkillPrompt?.SkillId == Tuisheng) Skip(game);
        AtPlay(game, 0);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, string[] generals, int hand, int draw, int hp = 4,
        string faction = "qun")
        : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-mou-zhang-rang", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            var characters = generals.Where(id => !id.StartsWith("fixture:", StringComparison.Ordinal)).ToArray();
            CharacterFixtureContent.Register(builder, characters);
            builder.AddCard(new("fixture:borrowed-sword", "借刀杀人", "锦囊牌", "请求持械者使用杀", CardKind.BorrowedSword));
            builder.AddCard(new("fixture:qinglong", "青龙偃月刀", "装备牌", "杀被闪抵消后可追杀", CardKind.QinglongCrescentBlade));
            foreach (var id in generals.Except(characters))
                builder.AddGeneral(new(id, id, "", "standard:none", faction, hp));
            const string deck = "fixture:mou-zhang-rang-deck";
            builder.AddDeck(new(deck, "谋张让实牌", hand, draw, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "谋张让", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }
}
