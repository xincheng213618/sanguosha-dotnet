using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class CardMaTengChecks
{
    private const string Hero = "card:ma-teng", Skill = "card:xiongyi", Mode = "identity:classic-ma-teng";
    private const int Owner = 1, Partner = 0, Rescuer = 3;
    private static readonly string[] Seats = ["fixture:mt-lord", Hero, "fixture:mt-rival", "fixture:mt-healer"];

    internal static void Rules()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:duel", Suit.Club, 5), 48).ToArray();
        var (probe, _) = Open(stock);
        foreach (var id in Hand(probe, Rescuer))
            stock[id - 1] = new("standard:peach", Suit.Heart, 3);

        var (tied, _) = Open(stock, rivalHp: 3);
        Duel(tied, 0);
        End(tied, 0);
        Share(tied, 3);

        var (game, registry) = Open(stock);
        Require(registry.Generals[Hero].SkillIds.SequenceEqual(["classic:mashu", Skill]) &&
            game.GetCombatDistance(Owner, Rescuer) == 1 && game.GetCombatDistance(Rescuer, Owner) == 2,
            "Ma Teng reuses Mashu. It reduces only his own outgoing distance.");
        for (var i = 0; i < 3; i++) Duel(game, 0);
        Require(Hp(game) == 1, "Ma Teng is the unique lowest living player.");

        var unused = Cold(game, registry);
        Duel(unused, 0, rescue: true);
        End(unused, 0);
        Require(!Revised(unused) && Resets(unused) == 0, "A rescue before using Xiongyi cannot remove its healing.");
        Share(unused, 2);

        End(game, 0);
        Require(!game.Submit(Command(game, Owner)).Accepted, "Xiongyi requires another living character.");
        Share(game, 2);
        End(game, Owner);
        var other = Cold(game, registry);
        for (var hp = other.State.Players[Rescuer].Hp; hp > 0; hp--)
            Duel(other, 2, rescue: hp == 1, target: Rescuer);
        Require(other.State.Players[Rescuer].Hp == 1 && Resets(other) == 0 && Used(other) == 1 && !Revised(other),
            "A different character leaving dying cannot restore Ma Teng's limited use.");
        Duel(game, 2);
        Require(Resets(game) == 0 && !Revised(game), "Surviving ordinary damage cannot refresh a spent limited skill.");
        Duel(game, 2, rescue: true);
        Require(Resets(game) == 1 && Revised(game) && Used(game) == 0,
            "A real dying exit resets the limited use and removes future healing.");
        game = Cold(game, registry);
        for (var seat = 2; seat != Owner; seat = (seat + 1) % 4) End(game, seat);
        Share(game, 1);
        End(game, Owner);
        Duel(game, 2, rescue: true);
        Require(Resets(game) == 2 && Revised(game) && Used(game) == 0,
            "Surviving again restores the same limited skill without restoring the recovery clause.");
        ReplayFourViews(game, registry);
    }

    private static int Hp(GameEngine game) => game.CreateSnapshot(Owner).Players[Owner].Hp;
    private static bool Revised(GameEngine game)
    {
        var state = game.CreateSnapshot(0).Players[Owner].SkillRuntimeStates!
            .Single(s => s.SkillId == Skill).BooleanStates!.Single(s => s.StateId == "recovery-removed");
        Require(state.Text == (state.Value ? "已移除回复效果" : "体力值唯一最小时回复1点体力"),
            "All seats see the current recovery clause of Xiongyi.");
        return state.Value;
    }

    private static int? Used(GameEngine game) => game.CreateSnapshot(0).Players[Owner].SkillRuntimeStates!
        .Single(s => s.SkillId == Skill).PublicRuleStates!.Single(s => s.StateId == "share" && s.Scope == SkillUsageScope.Game).Used;
    private static int Resets(GameEngine game) => game.Events.Count(e => e.Payload is
        SkillResetEvent { SkillOwnerSeat: Owner, SkillId: Skill, PreviousUsageCount: 1 });

    private static UseProgramSkillCommand Command(GameEngine game, int partner) =>
        new(Owner, Skill, "share", [], [partner], game.Revision, Next(game).PromptId);

    private static void Share(GameEngine game, int expectedHp)
    {
        AtPlay(game, Owner);
        var own = Hand(game, Owner).Length;
        var other = Hand(game, Partner).Length;
        Accept(game, Command(game, Partner));
        AtPlay(game, Owner);
        Require(Hand(game, Owner).Length == own + 3 && Hand(game, Partner).Length == other + 3 &&
            Hp(game) == expectedHp, $"The two holders draw three each. Expected {expectedHp} HP, got {Hp(game)}.");
        Require(Used(game) == 1 && !game.GetLegalActions(Owner).Any(a => a.ProgramSkillId == Skill) &&
            !game.Submit(Command(game, 2)).Accepted, "The game limit covers every partner and command path.");
    }

    private static void Duel(GameEngine game, int actor, bool rescue = false, int target = Owner)
    {
        AtPlay(game, actor);
        Play(game, actor, Hand(game, actor)[0], target);
        if (Next(game).Kind == DecisionKind.RespondSlash)
            Answer(game, choice => choice.Cards.Count == 0);
        if (rescue)
        {
            Reach(game, prompt => prompt is { Kind: DecisionKind.RescueDying, PlayerSeat: Rescuer });
            Require(game.State.Players[target].Hp == 0, "A rescue must start at zero HP in this setup.");
            Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "peach");
        }
        AtPlay(game, actor);
    }

    private static void End(GameEngine game, int seat)
    {
        AtPlay(game, seat);
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, Next(game).PromptId));
        AtPlay(game, (seat + 1) % 4);
    }

    private static (GameEngine, ContentRegistry) Open(ContentDeckPhysicalCard[] stock, int rivalHp = 4)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, rivalHp));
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

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, int rivalHp) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ma-teng", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero, "classic:ma-chao");
            foreach (var seat in new[] { 0, 2, 3 })
                builder.AddGeneral(new(Seats[seat], Seats[seat], "", "standard:none", "wei", 4)
                    { InitialHp = seat == 2 ? rivalHp : 4 });
            const string deck = "fixture:ma-teng-deck";
            builder.AddDeck(new(deck, "雄异牌堆", 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "马腾", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Seats));
        }
    }
}
