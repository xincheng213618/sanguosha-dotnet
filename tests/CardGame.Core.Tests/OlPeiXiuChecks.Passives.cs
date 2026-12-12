using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlPeiXiuChecks
{
    private const string PassiveHero = "fixture:pei-passive";

    // Hold only the relevant province and city skills. Award selection and
    // expiry are tested separately using the real general.
    private sealed class PassiveSetup(ContentDeckPhysicalCard[] stock, int hand, string[] names, bool redirect = false) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-map-passives", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            if (redirect) CharacterFixtureContent.Register(builder, "classic:da-qiao");
            var skills = names.Select(name => $"ol:map-{name}").ToArray();
            builder.AddGeneral(new(PassiveHero, "州城技能", "", skills[0], "wei", 4, skills[1..]) { InitialHp = 2 });
            foreach (var other in Seats.Skip(1))
                builder.AddGeneral(new(other, other, "", redirect && other == Seats[3] ? "classic:liuli" : "standard:none", "qun", 4));
            const string deck = "fixture:ol-map-passives";
            builder.AddDeck(new(deck, "州城实牌", hand, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "州城", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: [PassiveHero, .. Seats.Skip(1)]));
        }
    }

    private static (GameEngine Game, ContentRegistry Registry) WithMapSkills(ContentDeckPhysicalCard[] stock, int hand,
        params string[] names)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new PassiveSetup(stock, hand, names));
        return (Start(registry, 7, PassiveHero), registry);
    }

    internal static void Passives()
    {
        var stock = Stock();
        var (probe, _) = WithMapSkills(stock, 4, "wenxi");
        var ids = Hand(probe, 0);
        foreach (int id in ids[..2]) stock[id - 1] = new("standard:iron_chain", Suit.Club, 6);
        foreach (int id in ids[2..]) stock[id - 1] = new("standard:peach", Suit.Heart, 7);
        var (game, registry) = WithMapSkills(stock, 4, "wenxi", "chengdu", "yanzhou");
        foreach (var id in ids[..2])
        {
            Play(game, 0, id, 0);
            AtPlay(game, 0);
        }
        Require(Hand(game, 0).Length == 4 && Triggers("wenxi") == 1 && Triggers("chengdu") == 1,
            "Two self-targeted clubs earn one draw each for Wenxi and Chengdu in the same turn.");
        game = Cold(game, registry);
        foreach (var id in ids[2..])
        {
            Play(game, 0, id);
            AtPlay(game, 0);
        }
        Require(Hand(game, 0).Length == 4 && Triggers("wenxi") == 2 && Triggers("chengdu") == 1 &&
            Triggers("yanzhou") == 1, "Hearts earn a fresh Wenxi draw, but only the first recovery draws for Yanzhou.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        int Triggers(string name) => game.Events.Count(e =>
            e.Payload is ProgramBindingResolvedEvent { Activated: true, Completed: true } b && b.SkillId == $"ol:map-{name}");

        Array.Fill(stock, new("standard:crossbow", Suit.Club, 1));
        (game, registry) = WithMapSkills(stock, 1, "pingyuan");
        Play(game, 0, Hand(game, 0).Single());
        AtPlay(game, 0);
        Require(Hand(game, 0).Length == 1, "Losing the last hand card draws one.");
        Play(game, 0, Hand(game, 0).Single());
        AtPlay(game, 0);
        Require(Hand(game, 0).Length == 0 && Triggers("pingyuan") == 1, "Pingyuan cannot repeat this turn.");
        Cold(game, registry);
        MapSpadeLoss();
        MapNestedUse();
        MapRestrictions();
        MapDamage();
        MapSlash();
    }

    private static void MapSpadeLoss()
    {
        var stock = Stock();
        var (probe, _) = WithMapSkills(stock, 6, "julu");
        var ids = Hand(probe, 0);
        int[] ranks = [1, 10, 6, 2, 9];
        for (int i = 0; i < ranks.Length; i++)
            stock[ids[i] - 1] = new("standard:iron_chain", i == 2 ? Suit.Club : Suit.Spade, ranks[i]);
        stock[ids[5] - 1] = new("standard:dodge", Suit.Spade, 9);
        var slash = Hand(probe, 1)[0];
        stock[slash - 1] = new("standard:slash", Suit.Spade, 5);
        var (game, registry) = WithMapSkills(stock, 6, "julu");
        for (int i = 0; i < ranks.Length; i++)
        {
            Play(game, 0, ids[i], 0);
            AtPlay(game, 0);
            Require(Hand(game, 0).Length == 5 - i + (i >= 3 ? 1 : 0),
                "Only the spade two earns the first turn's draw, excluding ace, ten, club and repeated loss.");
        }
        Pass(game, 0);
        AtPlay(game, 1);
        Play(game, 1, slash, 0);
        Require(Next(game).Kind == DecisionKind.RespondDodge, "Another seat's spade loss does not draw for the owner.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([ids[5]]));
        AtPlay(game, 1);
        Require(Hand(game, 0).Length == 2 && game.Events.Count(e => e.Payload is ProgramBindingResolvedEvent
            { SkillId: "ol:map-julu", Activated: true, Completed: true }) == 2,
            "An off-turn spade nine earns another draw after the usage reset.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void MapNestedUse()
    {
        var stock = Stock();
        var (probe, _) = WithMapSkills(stock, 2, "wenxi");
        var ids = Hand(probe, 0);
        stock[ids[0] - 1] = new("standard:duel", Suit.Club, 1);
        stock[ids[1] - 1] = new("standard:nullification", Suit.Club, 6);
        var (game, registry) = WithMapSkills(stock, 2, "wenxi");
        Play(game, 0, ids[0], 1);
        Require(Next(game) is { Kind: DecisionKind.Nullification, PlayerSeat: 0 }, "Counter the owner's Duel.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([ids[1]]));
        AtPlay(game, 0);
        Require(Hand(game, 0).Length == 1 &&
            game.Events.Select(e => e.Payload).OfType<ProgramCardTriggerResolvedEvent>()
                .Where(e => e.SkillId == "ol:map-wenxi" && e.Activated)
                .Select(e => e.OpponentSeat).SequenceEqual([1]),
            "The Duel earned the club draw before the targetless counterspell finished.");
    }

    private static void MapSlash()
    {
        var stock = Stock();
        var (probe, _) = WithMapSkills(stock, 2, "jiuyuan");
        var slash = Hand(probe, 0)[0];
        stock[slash - 1] = new("standard:slash", Suit.Spade, 7);
        var (game, registry) = WithMapSkills(stock, 2, "jiuyuan", "dunhuang");
        var actions = game.GetLegalActions(0).Where(a => a.CardId == slash).ToArray();
        Require(actions.Any(a => a.TargetSeats.Count == 1) && actions.All(a => !a.TargetSeats.Contains(2)),
            "Jiuyuan permits a single target and does not extend attack range.");
        var action = actions.First(a => a.TargetSeats.SequenceEqual([1, 3]));
        Accept(game, new PlayCardCommand(0, slash, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
        Require(Next(game) is { PlayerSeat: 1, Kind: DecisionKind.RespondDodge }, "The first target may dodge.");
        Answer(game, choice => choice.Cards.Count == 1);
        Require(Next(game) is { PlayerSeat: 3, Kind: DecisionKind.RespondDodge } && Hand(game, 0).Length == 2,
            "Dunhuang immediately draws for the first cancelled target.");
        game = Cold(game, registry);
        Answer(game, choice => choice.Cards.Count == 0);
        AtPlay(game, 0);
        Require(Hand(game, 0).Length == 2 && game.State.Players[3].Hp == 3,
            "A hit on the second target adds no cancellation draw.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void MapRestrictions()
    {
        var stock = Stock();
        var (probe, _) = WithMapSkills(stock, 8, "chenliu");
        var ids = Hand(probe, 0);
        var other = Hand(probe, 1);
        stock[ids[0] - 1] = new("standard:slash", Suit.Spade, 7);
        stock[ids[1] - 1] = new("standard:fire_slash", Suit.Heart, 4);
        stock[ids[2] - 1] = new("standard:thunder_slash", Suit.Club, 5);
        stock[other[0] - 1] = new("standard:slash", Suit.Spade, 6);
        stock[other[1] - 1] = new("standard:indulgence", Suit.Heart, 6);
        var (game, registry) = WithMapSkills(stock, 8, "chenliu", "rencheng", "yizhou", "yinping");
        var owner = game.CreateSnapshot(0).Players[0];
        Require(owner.HandLimit == owner.Hp + 3, "Rencheng counts both elemental Slashes in addition to normal Slash.");
        Pass(game, 0);
        AtPlay(game, 1);
        Require(Hand(game, 0).Length == 8, "Chenliu skips even a required discard.");
        var actions = game.GetLegalActions(1);
        foreach (var id in other[..2])
            Require(actions.Any(a => a.CardId == id && a.TargetSeats.Contains(2)) &&
                !actions.Any(a => a.CardId == id && a.TargetSeats.Contains(0)),
                "Yinping blocks a distance-one Slash and Yizhou prevents Indulgence against the owner only.");
        Cold(game, registry);
    }

    private static void MapDamage()
    {
        var stock = Stock();
        Array.Fill(stock, new("standard:crossbow", Suit.Club, 1));
        var (probe, _) = WithMapSkills(stock, 2, "anding");
        var chain = Hand(probe, 0)[0];
        var slash = Hand(probe, 1)[0];
        stock[chain - 1] = new("standard:iron_chain", Suit.Club, 8);
        stock[slash - 1] = new("standard:fire_slash", Suit.Heart, 4);
        var (game, registry) = WithMapSkills(stock, 2, "anding", "qiaoxian");
        var hp = game.State.Players[0].Hp;
        var action = game.GetLegalActions(0).First(a => a.CardId == chain && a.TargetSeats.SequenceEqual([0, 2]));
        Accept(game, new PlayCardCommand(0, chain, action.TargetSeats, game.Revision, P(game)!.PromptId,
            action.PlayedCardKind, action.TargetCardId));
        Pass(game, 0);
        AtPlay(game, 1);
        var direct = Cold(game, registry);
        Play(game, 1, slash, 2);
        AtPlay(game, 1);
        Require(game.State.Players[0].Hp == hp && game.State.Players[2].Hp == 3 &&
            game.Events.Any(e => e.Payload is ProgramBindingResolvedEvent
                { SkillId: "ol:map-anding", Activated: true, Completed: true }),
            "Anding prevents the propagated segment and preserves the original damage.");
        Play(direct, 1, slash, 0);
        Require(Next(direct).SkillPrompt?.SkillId == "ol:map-qiaoxian" && direct.State.Players[0].Hp == hp - 1,
            "A direct elemental hit on a chained owner still deals damage and offers Qiaoxian.");
        direct = Cold(direct, registry);
        Activate(direct);
        AtPlay(direct, 1);
        Require(Hand(direct, 0).Length == 2, "Qiaoxian draws one card after the damage.");
        Same(direct, GameReplay.Replay(direct.CreateCheckpoint().Options, direct.AcceptedCommands, registry));
    }
}
