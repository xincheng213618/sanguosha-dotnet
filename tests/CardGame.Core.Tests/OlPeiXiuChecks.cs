using System.Reflection;
using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlPeiXiuChecks
{
    private const string Mode = "identity:classic-ol-pei-xiu", Hero = "ol:pei-xiu",
        Maozhu = "ol:maozhu", Jinlan = "ol:jinlan", CaifengId = "ol:caifeng";
    private const string Wounded = "fixture:pei-wounded";
    private static readonly string[] Seats = [Hero, "fixture:pei-one", "fixture:pei-two", "fixture:pei-three"];

    private static ContentDeckPhysicalCard[] Stock() => Enumerable.Range(0, 96)
        .Select(i => new ContentDeckPhysicalCard("standard:dodge", (Suit)(i % 4), i % 13 + 1)).ToArray();

    private static (GameEngine Game, ContentRegistry Registry) Opening(ContentDeckPhysicalCard[] stock,
        int hand = 4, int draw = 0, int seed = 7)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, hand, draw));
        return (Start(registry, seed), registry);
    }

    private static GameEngine Start(ContentRegistry registry, int seed, string hero = Hero)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = seed, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat,
                selection.PlayerSeat == 0 ? hero : Seats[selection.PlayerSeat], game.Revision, selection.PromptId));
        AtPlay(game, 0);
        return game;
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, int hand, int draw, bool wounded = false,
        string? printedSkill = null) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-pei-xiu", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            var bow = EquipmentCatalog.Get(CardKind.QilinBow);
            builder.AddCard(new("fixture:pei-xiu-bow", bow.DisplayName, "装备牌", bow.Description, bow.Kind));
            if (wounded)
                builder.AddGeneral(new(Wounded, "裴秀", "", Maozhu, "wei", 4,
                    printedSkill == null ? [Jinlan, CaifengId] : [Jinlan, CaifengId, printedSkill]) { InitialHp = 1 });
            foreach (var other in Seats.Skip(1))
                builder.AddGeneral(new(other, other, "", "standard:none", "qun", 4));
            const string deck = "fixture:ol-pei-xiu-deck";
            builder.AddDeck(new(deck, "裴秀实牌", hand, draw, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "裴秀", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: wounded ? [Wounded, .. Seats.Skip(1)] : Seats));
        }
    }

    private static CharacterState Holder(GameEngine game) =>
        ((IReadOnlyList<CharacterState>)FixtureRuntimeAccess.Engine.GetField("_players",
            BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(game)!)[0];

    private static PeiXiuJourney Journey(GameEngine game) => Holder(game).PeiXiuJourney
            ?? throw new InvalidOperationException("Maozhu did not open a map.");

    private static void Pass(GameEngine game, int seat)
    {
        AtPlay(game, seat);
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
    }

    private static void NextRound(GameEngine game)
    {
        Pass(game, 0);
        PassJingzhou(game);
        for (int seat = 1; seat < 4; seat++) Pass(game, seat);
        AtPlay(game, 0);
    }

    private static void PassJingzhou(GameEngine game)
    {
        Require(Next(game).SkillPrompt?.SkillId == Maozhu, "The open province belongs to the finished turn.");
        Answer(game, c => c.Parameters.GetValueOrDefault("map-skill") == "ol:map-jingzhou");
        Require(Next(game).SkillPrompt?.SkillId == "ol:map-jingzhou", "The holder may decline the gift.");
        Answer(game, c => c.Parameters.GetValueOrDefault("program-action") == "map-hand-cancel");
    }

    internal static void OpenMap()
    {
        var stock = Stock();
        Array.Fill(stock, new("standard:dodge", Suit.Heart, 2));
        var (probe, _) = Opening(stock);
        var original = Hand(probe, 0);
        var deck = Pile(probe);
        Require(original.Length == 4 && Journey(probe).Number == 1, "One suit available still opens a map.");
        stock[deck[1] - 1] = new("standard:dodge", Suit.Club, 4);
        stock[deck[2] - 1] = new("standard:dodge", Suit.Club, 7);
        stock[deck[6] - 1] = new("standard:dodge", Suit.Spade, 6);
        stock[deck[7] - 1] = new("standard:dodge", Suit.Diamond, 8);
        var (game, registry) = Opening(stock);
        var map = Journey(game);
        Require(registry.Generals[Hero] is { FactionId: "wei", BaseHp: 4 } general &&
            general.SkillIds.SequenceEqual([Maozhu, Jinlan, CaifengId]) &&
            map is { Number: 1, Visited: 0, Exchanged: false } && map.Position == map.Map.Start,
            "The OL edition opens its first map before Play.");
        int[] taken = [deck[1], deck[6], deck[7]];
        Require(Hand(game, 0).SequenceEqual(original.Concat(taken)) && Pile(game).SequenceEqual(deck.Except(taken)) &&
            game.CardMovements.Where(m => taken.Contains(m.CardId) && m.To == CardLocation.Hand(0))
                .Count(m => m.From == CardLocation.DrawPile && m.Reason.Value == "skill-program.ol:maozhu.obtain") == 3 &&
            Enumerable.Range(1, 3).All(seat => game.CreateSnapshot(seat).Players[0].Hand.Count == 0),
            "Take the first card of each missing suit privately without changing the order of the other cards.");
        game = Cold(game, registry);
        Require(Journey(game).Map == map.Map, "The same map is open after checkpoint recovery.");
        NextRound(game);
        Require(Journey(game).Turn > map.Turn && Journey(game) is { Number: 1, Completed.Count: 0 },
            "A new actual turn starts a new journey.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void Responses()
    {
        var stock = Stock();
        Array.Fill(stock, new("standard:dodge", Suit.Heart, 2));
        var (probe, _) = Opening(stock);
        var hand = Hand(probe, 0);
        var attack = Hand(probe, 1)[0];
        stock[hand[0] - 1] = new("standard:draw_two", Suit.Heart, 3);
        stock[hand[1] - 1] = new("standard:nullification", Suit.Club, 4);
        stock[hand[2] - 1] = new("standard:dodge", Suit.Spade, 5);
        stock[hand[3] - 1] = new("standard:dodge", Suit.Diamond, 6);
        stock[attack - 1] = new("standard:slash", Suit.Heart, 7);

        var (game, registry) = Opening(stock);
        Play(game, 0, hand[0]);
        Require(Next(game) is { Kind: DecisionKind.Nullification, PlayerSeat: 0 }, "Owner can counter the trick.");
        Answer(game, choice => choice.Cards.SequenceEqual([hand[1]]));
        Require(Next(game).SkillPrompt?.SkillId == Jinlan, "A targetless response use can advance Jinlan.");
        game = Cold(game, registry);
        Activate(game);
        if (Next(game).SkillPrompt?.SkillId == Jinlan) Skip(game);
        AtPlay(game, 0);
        Require(Journey(game) is { Position: 18, Visited: 0 } && Hand(game, 0).Length == 2,
            "The counterspell travels south using its own club suit and cancels the draw.");
        Pass(game, 0);
        PassJingzhou(game);
        AtPlay(game, 1);
        Play(game, 1, attack, 0);
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 0 }, "A response on another turn.");
        Answer(game, choice => choice.Cards.SequenceEqual([hand[2]]));
        AtPlay(game, 1);
        Require(Journey(game) is { Position: 18, Visited: 0 } && Hand(game, 0).Length == 1,
            "Off-turn Dodge cannot light Jiangxia or grant its draw.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void Ai()
    {
        var stock = Enumerable.Range(0, 96).Select(i => new ContentDeckPhysicalCard(
            i % 7 == 0 ? "standard:dodge" : "standard:slash", (Suit)(i % 4), i % 13 + 1)).ToArray();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, 4, 2));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = -1, HumanRole = null, ModeId = Mode,
            AiPolicyVersion = AiDecisionPolicy.CurrentVersion, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
        }, registry);
        var result = game.Submit(new StartGameCommand(game.Revision));
        Require(result.Accepted && result.Status == EngineStatus.Completed && game.State.Winner != Winner.None,
            result.Error?.Message ?? "The AI match must finish normally.");
        var resolved = game.Events.Select(e => e.Payload).OfType<ProgramBindingResolvedEvent>()
            .Where(e => e.Activated && e.Completed).Select(e => e.SkillId).ToHashSet();
        Require(resolved.IsSupersetOf([Maozhu, Jinlan]) &&
            game.Events.Any(e => e.Payload is ProgramSkillResolvedEvent { SkillId: CaifengId, Completed: true }),
            $"The AI should actually play all three skills. Observed triggers {string.Join(", ", resolved)}.");
        var awards = game.Events.Select(e => e.Payload).OfType<SkillsAcquiredEvent>()
            .Where(e => e.SourceSkillId == Maozhu).Select(e => e.SkillIds.Single()).ToArray();
        Require(awards.Length > 0 && awards.All(id => id.StartsWith("ol:map-", StringComparison.Ordinal)),
            "The AI must reach the reward window and acquire a real map skill.");
        var replay = GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry);
        Require(replay.State.Winner == game.State.Winner &&
            replay.Events.Select(e => e.Payload).OfType<SkillsAcquiredEvent>().Where(e => e.SourceSkillId == Maozhu)
                .Select(e => e.SkillIds.Single()).SequenceEqual(awards), "Replay preserves the AI winner and map awards.");
        Same(game, replay);
    }

    internal static void Loader()
    {
        SkillBundleChecks.RejectChanges("ol-pei-xiu-passive", 1,
            s => s["triggers"]![0]!["subject"] = "damageSource",
            s => s["triggers"]![0]!["damageOccurrence"] = "perDamagePoint",
            s => s["triggers"]![0]!["optional"] = false);
        SkillBundleChecks.RejectChanges("ol-pei-xiu-passive", 2,
            s => s["cardPolicies"]![0]!["cardKinds"] = new System.Text.Json.Nodes.JsonArray("slash"));
        const string bundle = "ol-pei-xiu";
        SkillBundleChecks.RejectChanges(bundle, 0,
            s => s["triggers"]![0]!["optional"] = true,
            s => s["triggers"]![0]!["window"] = "gameStarting",
            s => s["triggers"]![1]!["window"] = "turnEnding",
            s => s["triggers"]![1]!["turnOwnerScope"] = "anyLiving",
            s => s["triggers"]![1]!["optional"] = true);
        SkillBundleChecks.RejectChanges(bundle, 1,
            s => s["triggers"]![0]!["optional"] = false,
            s => s["triggers"]![0]!["includeResponseUses"] = false);
        SkillBundleChecks.RejectChanges(bundle, 2,
            s => s["activations"]![0]!["minCards"] = 2,
            s => s["activations"]![0]!["usesPerTurn"] = 1);
    }
}
