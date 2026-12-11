using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardJieZhugeDanChecks
{
    private const string General = "card:jie-zhuge-dan";
    private const string Gongao = "card:jie-gongao", Juyi = "card:jie-juyi";
    private const string Benghuai = "classic:benghuai", Weizhong = "card:jie-weizhong";
    private const string Buqu = "classic:buqu";
    private const string Driver = "fixture:jie-zhuge-dan-driver";
    private const string Mode = "identity:classic-card-jie-zhuge-dan", Deck = "fixture:jie-zhuge-dan-deck";
    private const int Actor = 0, Owner = 1, First = 2, Second = 3;
    private static readonly string[] Generals =
        ["fixture:jie-zhuge-dan-actor", General, "fixture:jie-zhuge-dan-first", "fixture:jie-zhuge-dan-second"];

    public static void GongaoRewardsEachOtherSeatOnlyOnItsFirstActualDying()
    {
        var standard = StandardContentRegistry.CreateWithClassicGenerals();
        Require(standard.Generals[General] is { BaseHp: 4, FactionId: "wei" } general &&
            general.SkillIds.SequenceEqual([Gongao, Juyi]) &&
            standard.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(General),
            "The Wei edition with Gongao and Juyi is part of the normal eight-player pool.");

        var (game, registry) = Start();
        var maximum = View(game, Owner).MaxHp;
        var self = OpenDying(game, "lose-four", Owner, killer: null);
        Require(View(game, Owner).MaxHp == maximum && GongaoRewards(game) == 0,
            "The owner's real dying entry offers rescue without invoking Gongao.");
        Save(game, self);

        var first = OpenDying(game, "damage-one", First, killer: Actor);
        Require(View(game, Owner) is { Hp: 2 } grown && grown.MaxHp == maximum + 1 && GongaoRewards(game) == 1,
            "Another seat's first actual damage-led dying grows and heals the owner before any rescue.");
        game = Cold(game, registry);
        Save(game, first);
        game = Cold(game, registry);

        var repeated = OpenDying(game, "lose-one", First, killer: null);
        Require(repeated.ResolutionId != first.ResolutionId && View(game, Owner).MaxHp == maximum + 1 && GongaoRewards(game) == 1,
            "A separate dying after save and restore cannot qualify the same seat twice, even with a different producer.");
        Save(game, repeated);

        var other = OpenDying(game, "lose-one", Second, killer: null);
        Require(View(game, Owner) is { Hp: 3 } final && final.MaxHp == maximum + 2 && GongaoRewards(game) == 2,
            "A different seat's first actual dying from HP loss qualifies with no damage source.");
        Save(game, other);
        Require(Facts<PlayerDiedEvent>(game).Count() == 0 && View(game, First).IsAlive && View(game, Second).IsAlive,
            "Both rewards were committed on entry and neither depended on a death.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    public static void GongaoKeepsFirstDyingThroughMandatoryBuquRescue()
    {
        var (game, registry) = Start(withBuqu: true);
        Use(game, "damage-one", First);
        ReachPlay(game, Actor);

        var entering = Facts<PlayerDyingEvent>(game).Single();
        var wound = Facts<ProgramUniqueRankDyingResolvedEvent>(game).Single();
        var growth = game.Events.Single(e => e.Payload is MaximumHpChangedEvent { PlayerSeat: Owner, SkillId: Gongao });
        var result = game.Events.Single(e => e.Payload is DyingResolvedEvent resolved &&
            resolved.ResolutionId == entering.ResolutionId && resolved.Survived);
        Require(wound is { SkillId: Buqu, OwnerSeat: First, RankWasUnique: true } &&
            wound.DyingFrameId == entering.ResolutionId && View(game, First) is { Hp: 1, IsAlive: true } &&
            GongaoRewards(game) == 1 && growth.Sequence < result.Sequence && !Facts<DyingResponseEvent>(game).Any(),
            "Mandatory Buqu rescues the actual first dying, so Gongao still settles once before that dying returns without a Peach.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    public static void JuyiFillsHandBeforeGrantingWeizhongForBothMaximumHpDirections()
    {
        var (game, registry) = Start();
        Use(game, "lose-one", Owner);
        ReachPlay(game, Actor);
        Save(game, OpenDying(game, "damage-one", First, killer: Actor));
        var before = View(game, Owner);
        var movementStart = game.CardMovements.Count;
        var eventStart = game.Events.Count;
        Require(before.Hp < before.MaxHp && before.MaxHp > game.PlayerCount && before.HandCount < before.MaxHp &&
            !Facts<SkillAwakenedEvent>(game).Any(e => e.SkillId == Juyi),
            "The wounded owner crosses the living-seat threshold outside their preparation phase.");
        EndPlay(game, Actor);
        ReachPlay(game, Owner);

        var filled = View(game, Owner);
        var newEvents = game.Events.Skip(eventStart).ToArray();
        var draw = newEvents.Single(e => e.Payload is CardsDrawnEvent { PlayerSeat: Owner });
        var acquire = newEvents.Single(e => e.Payload is SkillsAcquiredEvent { PlayerSeat: Owner, SourceSkillId: Juyi });
        var awakening = Facts<SkillAwakenedEvent>(game).Single(e => e.SkillId == Juyi);
        Require(filled.HandCount == before.MaxHp && DrawnByOwner(game, movementStart) == before.MaxHp - before.HandCount &&
            draw.Sequence < acquire.Sequence &&
            awakening.PlayerSeat == Owner && awakening.MaximumHp == before.MaxHp &&
            awakening.AcquiredSkillIds.Order().SequenceEqual(new[] { Benghuai, Weizhong }.Order()) &&
            filled.Skills!.Select(skill => skill.ContentId).Intersect([Benghuai, Weizhong]).Count() == 2,
            "The real next preparation draws to the current maximum and grants Benghuai and the edition's Weizhong once.");

        EndPlay(game, Owner);
        Reach(game, prompt => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Benghuai });
        game = Cold(game, registry);
        movementStart = game.CardMovements.Count;
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "reduce-max-hp");
        ReachPlay(game, First);
        Require(Facts<MaximumHpChangedEvent>(game).Last(e => e.PlayerSeat == Owner) is { Delta: -1, SkillId: Benghuai } &&
            DrawnByOwner(game, movementStart) == 2 && WeizhongRewards(game) == 1,
            "The granted Benghuai's actual maximum-HP decrease invokes Weizhong once for two cards.");

        EndPlay(game, First);
        ReachPlay(game, Second);
        EndPlay(game, Second);
        ReachPlay(game, Actor);
        movementStart = game.CardMovements.Count;
        var sourceLess = OpenDying(game, "lose-one", Second, killer: null);
        Require(Facts<MaximumHpChangedEvent>(game).Last(e => e.PlayerSeat == Owner) is { Delta: 1, SkillId: Gongao } &&
            DrawnByOwner(game, movementStart) == 2 && WeizhongRewards(game) == 2,
            "The next real Gongao increase invokes Weizhong once for two more cards before ordinary rescue.");
        Save(game, sourceLess);
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static PlayerDyingEvent OpenDying(GameEngine game, string activation, int target, int? killer)
    {
        Use(game, activation, target);
        Reach(game, prompt => prompt is { Kind: DecisionKind.RescueDying, PlayerSeat: var seat } && seat == target);
        var frame = game.ResolutionStack.OfType<DyingFrame>().Single();
        var entering = Facts<PlayerDyingEvent>(game).Single(e => e.ResolutionId == frame.Id);
        Require(entering.VictimSeat == target && entering.KillerSeat == killer && View(game, target).Hp == 0,
            "The fixture reached the exact native dying and its expected cause.");
        return entering;
    }

    private static void Save(GameEngine game, PlayerDyingEvent entering)
    {
        Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "peach");
        ReachPlay(game, Actor);
        Require(Facts<DyingResolvedEvent>(game).Count(e => e.ResolutionId == entering.ResolutionId && e.Survived) == 1 &&
            View(game, entering.VictimSeat).Hp == 1, "A physical Peach rescued exactly the original dying frame.");
    }

    private static void Use(GameEngine game, string activation, int target) =>
        Accept(game, new UseProgramSkillCommand(Actor, Driver, activation, [], [target], game.Revision, P(game)!.PromptId));

    private static void ReachPlay(GameEngine game, int seat) =>
        Reach(game, prompt => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat);

    private static void EndPlay(GameEngine game, int seat) =>
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));

    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(record => record.Payload).OfType<T>();
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static int GongaoRewards(GameEngine game) => Facts<MaximumHpChangedEvent>(game).Count(e => e.PlayerSeat == Owner && e.SkillId == Gongao && e.Delta == 1);
    private static int WeizhongRewards(GameEngine game) => Facts<ProgramBindingResolvedEvent>(game).Count(e => e.OwnerSeat == Owner && e.SkillId == Weizhong && e.Completed);
    private static int DrawnByOwner(GameEngine game, int start) => game.CardMovements.Skip(start).Count(move =>
        move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(Owner));

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, restored);
        return restored;
    }

    private static void AssertSame(GameEngine game, GameEngine replay) => Require(game.CardMovements.SequenceEqual(replay.CardMovements) &&
        Facts<PlayerDyingEvent>(game).SequenceEqual(Facts<PlayerDyingEvent>(replay)) &&
        Facts<MaximumHpChangedEvent>(game).SequenceEqual(Facts<MaximumHpChangedEvent>(replay)) &&
        Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(replay.CreateSnapshot(seat))),
        "Accepted-command reconstruction keeps every viewer's state, health changes, and physical movements.");

    private static (GameEngine Game, ContentRegistry Registry) Start(bool withBuqu = false)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(withBuqu));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 13, PlayerCount = 4, HumanSeat = Actor, HumanSeats = [Actor, Owner, First, Second],
            HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, _ => true);
        }
        ReachPlay(game, Actor);
        Require(View(game, Owner) is { Hp: 4, MaxHp: 4 } && View(game, First).Hp == 1 && View(game, Second).Hp == 1,
            "The deterministic fixture starts with the printed owner and two one-HP peers.");
        return (game, registry);
    }

    private sealed class Fixture(bool withBuqu) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-jie-zhuge-dan", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var characters = withBuqu ? new[] { General, "classic:dong-zhuo", "classic:zhou-tai" } : [General, "classic:dong-zhuo"];
            CharacterFixtureContent.Register(builder, characters);
            var catalog = SkillProgramCatalog.Load($$"""
                {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[
                  {"id":"{{Driver}}","revision":1,"activations":[
                    {"id":"lose-one","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving","usesPerTurn":null,
                     "effects":[{"op":"loseHp","target":"selectedTarget","amount":1}]},
                    {"id":"lose-four","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving","usesPerTurn":null,
                     "effects":[{"op":"loseHp","target":"selectedTarget","amount":4}]},
                    {"id":"damage-one","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving","usesPerTurn":null,
                     "effects":[{"op":"damage","target":"selectedTarget","amount":1}]}
                  ]}
                ]}
                """, $$"""
                {"schemaVersion":{{SkillProgramCatalog.PresentationSchemaVersion}},"skills":{
                  "{{Driver}}":{"name":"濒死验证","description":"发起原生体力流失或伤害。"}
                }
                }
                """);
            builder.AddSkill(new(Driver, "濒死验证", "发起原生体力流失或伤害。")
                { Program = catalog.Programs[Driver], ProgramPresentation = catalog.Presentations[Driver] });
            builder.AddGeneral(new(Generals[Actor], "验证驱动", "", Driver, "qun", 4));
            builder.AddGeneral(new(Generals[First], "验证同桌一", "", withBuqu ? Buqu : "standard:none", "qun", 1));
            builder.AddGeneral(new(Generals[Second], "验证同桌二", "", "standard:none", "qun", 1));
            builder.AddDeck(new(Deck, "固定救援牌堆", 3, 0, [new("standard:peach", 40)]));
            builder.AddMode(new(Mode, "界诸葛诞回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
