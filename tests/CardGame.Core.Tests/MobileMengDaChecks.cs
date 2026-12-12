using System.Text.Json.Nodes;
using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MobileMengDaChecks
{
    internal static void Loader()
    {
        static string Read(string suffix)
        {
            var assembly = typeof(StandardContentPackage).Assembly;
            var resource = assembly.GetManifestResourceNames().Single(n =>
                n.EndsWith("mobile-meng-da." + suffix + ".json", StringComparison.Ordinal));
            using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
            return reader.ReadToEnd();
        }

        var rules = JsonNode.Parse(SkillProgramTestJson.VersionedEmbeddedRules(Read("rules")))!;
        var presentation = Read("presentation");
        _ = SkillProgramCatalog.Load(rules.ToJsonString(), presentation);
        Reject(0, skill => skill["triggers"]![0]!["effects"]![0]!["amount"] = 3);
        Reject(0, skill => skill["triggers"]![1]!["isSkillInvocation"] = true);
        Reject(0, skill => skill["triggers"]![1]!["effects"]![0]!["amount"] = 5);
        Reject(0, skill => skill["triggers"]!.AsArray().RemoveAt(1));
        Reject(1, skill => skill["triggers"]![0]!["optional"] = true);
        Reject(1, skill => skill["triggers"]![0]!["movementOccurrence"] = "perOwnerCardsObtained");

        void Reject(int index, Action<JsonNode> mutate)
        {
            var copy = rules.DeepClone();
            mutate(copy["skills"]![index]!);
            try { _ = SkillProgramCatalog.Load(copy.ToJsonString(), presentation); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException($"Invalid mobile Meng Da binding accepted for skill {index}.");
        }
    }

    private const string Hero = "mobile:meng-da", Jili = "mobile:jili", Shishu = "mobile:shishu";
    private const string Mode = "identity:classic-mobile-meng-da";

    private static void Predict(GameEngine game, string number)
    {
        Activate(game);
        Answer(game, c => c.Parameters.GetValueOrDefault("number") == number);
        AtPlay(game, 0);
    }

    internal static void JiliDraw()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock);
        var card = Hand(probe, 0)[0];
        stock[card - 1] = new("standard:duel", Suit.Spade, 1);
        var (game, registry) = Opening(stock, start: true);
        Require(registry.Generals[Hero] is { BaseHp: 4, Gender: GeneralGender.Male, FactionId: "qun" },
            "The mobile edition is a four-HP Qun general.");
        Predict(game, "2");
        Play(game, 0, card, 1);
        AtPlay(game, 0);
        game = Cold(game, registry);
        var top = Pile(game);
        EndToNext(game, 0);
        AtPlay(game, 1);
        Require(Hand(game, 1).Length == 6 && Pile(game).SequenceEqual(top.Skip(2)) && View(game, 1).Hp == 3,
            "One real use against a prediction of two pays 4−X cards after the duel.");
        ReplayAll(game, registry);
    }

    internal static void JiliGift()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock);
        var hand = Hand(probe, 0);
        foreach (var id in hand.Take(2)) stock[id - 1] = new("standard:duel", Suit.Spade, 1);
        stock[hand[2] - 1] = new("standard:crossbow", Suit.Club, 1);
        var (game, registry) = Opening(stock, start: true);
        Predict(game, "2");
        foreach (var id in hand.Take(2))
        {
            Play(game, 0, id, 1);
            AtPlay(game, 0);
        }
        EndToNext(game, 0);
        var given = Hand(game, 1).Take(2).ToArray();
        Require(P(game) is { PlayerSeat: 1, SkillPrompt.SkillId: Jili, IsPrivate: true },
            "An exact prediction lets Meng Da select both gifts.");
        Answer(game, c => c.Cards.SequenceEqual([given[0]]));
        game = Cold(game, registry);
        Require(Hand(game, 1).Contains(given[0]) && P(game)!.Choices.All(c => !c.Cards.Contains(given[0])),
            "Selection reserves a card without making a partial delivery.");
        Answer(game, c => c.Cards.SequenceEqual([given[1]]));
        var menu = CheckShishuChoices(game, given, [hand[2]]);
        Require(menu.PlayerSeat == 0 && given.All(Hand(game, 0).Contains), "Shishu sees one whole Jili delivery.");
        var discard = Cold(game, registry);
        Answer(discard, c => c.Parameters.GetValueOrDefault("program-action") == "received-discard");
        AtPlay(discard, 1);
        Require(!given.Any(Hand(discard, 0).Contains) && Hand(discard, 1).Length == 2,
            "The recipient can discard both received cards.");
        ReplayAll(discard, registry);
        Answer(game, c => c.Cards.SequenceEqual([hand[2]]));
        AtPlay(game, 1);
        Require(Hand(game, 1).Contains(hand[2]) && given.All(Hand(game, 0).Contains),
            "An equipment card of a different category pays for keeping both gifts.");
        ReplayAll(game, registry);
    }

    internal static void JiliShortGift()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: 2);
        var hand = Hand(probe, 0);
        stock[hand[0] - 1] = new("standard:slash", Suit.Spade, 8);
        stock[hand[1] - 1] = new("standard:duel", Suit.Spade, 1);
        var (game, registry) = Opening(stock, hand: 2, start: true);
        Predict(game, "2");
        Play(game, 0, hand[0], 1);
        Require(Next(game).Kind == DecisionKind.RespondDodge, "Jili does not change the incoming Slash.");
        Answer(game, c => c.Cards.Count == 1);
        AtPlay(game, 0);
        Play(game, 0, hand[1], 1);
        AtPlay(game, 0);
        var last = Hand(game, 1).Single();
        EndToNext(game, 0);
        Require(P(game) is { SkillPrompt.SkillId: Jili, Choices.Count: 1 },
            "Both designations count even when one was dodged. Only one card remains to pay.");
        Answer(game, c => c.Cards.SequenceEqual([last]));
        AtPlay(game, 1);
        Require(Hand(game, 1).Length == 0 && Hand(game, 0).Length == 0 &&
            game.CardMovements.Any(m => m.CardId == last && m.From == CardLocation.Hand(0) &&
                m.To == CardLocation.DiscardPile) &&
            game.Events.Count(e => e.Payload is NativeCardsGivenEvent { Giver: 1, Recipient: 0, Count: 1 }) == 1,
            "The actual one-card delivery is discarded when no other category can be returned.");
        ReplayAll(Cold(game, registry), registry);
    }

    internal static void JiliSlash()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: 2);
        var hand = Hand(probe, 0);
        stock[hand[0] - 1] = new("standard:duel", Suit.Spade, 1);
        stock[hand[1] - 1] = new("standard:defensive_horse", Suit.Heart, 5);
        var (game, registry) = Opening(stock, hand: 2, start: true);
        Predict(game, "0");
        Play(game, 0, hand[0], 1);
        AtPlay(game, 0);
        Play(game, 0, hand[1]);
        AtPlay(game, 0);
        var hp = View(game, 0).Hp;
        EndToNext(game, 0);
        Require(P(game) is { PlayerSeat: 1, SkillPrompt.SkillId: Jili } prompt &&
            prompt.Choices.Single(c => c.Parameters["program-action"] == "jili-slash").Targets.SequenceEqual([0]),
            "A late horse does not prevent the issued range-free Slash.");
        var decline = Cold(game, registry);
        Answer(decline, c => c.Parameters["program-action"] == "jili-decline");
        AtPlay(decline, 1);
        Require(View(decline, 0).Hp == hp, "Declining the optional Slash has no cost.");
        ReplayAll(decline, registry);
        Answer(game, c => c.Parameters["program-action"] == "jili-slash");
        AtPlay(game, 1);
        Require(View(game, 0).Hp == hp - 1 && Hand(game, 1).Length == 2, "Only the virtual attack deals damage.");
        ReplayAll(game, registry);
    }

    internal static void Ai()
    {
        var stock = Enumerable.Range(0, 80).Select(i => new ContentDeckPhysicalCard(
            (i % 6) switch { 0 => "standard:arrow_barrage", 1 => "standard:dodge", _ => "standard:slash" },
            i % 2 == 0 ? Suit.Heart : Suit.Spade, i % 13 + 1)).ToArray();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, Seats(1, 4), 4, 2));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = -1, HumanRole = null, ModeId = Mode,
            AiPolicyVersion = AiDecisionPolicy.CurrentVersion, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
        }, registry);
        var result = game.Submit(new StartGameCommand(game.Revision));
        Require(result.Accepted && result.Status == EngineStatus.Completed && game.State.Winner != Winner.None,
            "Meng Da's AI game should reach a normal victory.");
        ReplayAll(game, registry);
    }

    private static PendingDecision? P(GameEngine game) => game.PendingDecision ??
        Enumerable.Range(0, game.PlayerCount).Select(s => game.CreateSnapshot(s).PendingDecision).FirstOrDefault(p => p != null);

    private static PendingDecision Next(GameEngine game)
    {
        for (var i = 0; i < 100; ++i)
        {
            if (P(game) is { } decision) return decision;
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        }
        throw new InvalidOperationException("Meng Da did not reach a decision.");
    }

    private static void Answer(GameEngine game, Func<PromptChoice, bool> select)
    {
        var prompt = Next(game);
        Accept(game, new AnswerPromptCommand(prompt.PlayerSeat, prompt.PromptId, prompt.Choices.First(select).Id, game.Revision));
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Same(game, restored);
        return restored;
    }

    private static void Same(GameEngine game, GameEngine copy) =>
        Require(game.CardMovements.SequenceEqual(copy.CardMovements) &&
            Enumerable.Range(0, game.PlayerCount).All(seat =>
                SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(copy.CreateSnapshot(seat))),
            "Meng Da replay preserves physical movements and each private view.");

    private static void EndToNext(GameEngine game, int seat)
    {
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
        Next(game);
    }

    private static void ReplayAll(GameEngine game, ContentRegistry registry)
    {
        var replay = GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry);
        Require(game.State.Winner == replay.State.Winner, "Replay preserves the winner.");
        Same(game, replay);
    }

    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static ContentDeckPhysicalCard[] Stock() =>
        Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 80).ToArray();

    private static string[] Seats(int ownerSeat, int count) => Enumerable.Range(0, count)
        .Select(seat => seat == ownerSeat ? Hero : $"fixture:meng-da-peer-{seat}").ToArray();

    private static (GameEngine Game, ContentRegistry Registry) Opening(ContentDeckPhysicalCard[] stock, int hand = 4,
        int draw = 0, int ownerSeat = 1, bool start = false)
    {
        const int count = 4;
        var generals = Seats(ownerSeat, count);
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, generals, hand, draw));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = count, HumanSeat = 0, HumanSeats = Enumerable.Range(0, count).ToArray(), HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        if (!start)
        {
            if (P(game)?.SkillPrompt?.SkillId == Jili) Skip(game);
            AtPlay(game, 0);
        }
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, string[] generals, int hand, int draw) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-mobile-meng-da", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, [Hero]);
            foreach (var id in generals.Where(id => id != Hero))
                builder.AddGeneral(new(id, id, "", "standard:none", "qun", 4));
            const string deck = "fixture:mobile-meng-da-deck";
            builder.AddDeck(new(deck, "孟达实牌", hand, draw, []) { PhysicalCards = stock });
            var count = generals.Length;
            builder.AddMode(new(Mode, "孟达", count, count, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = count - 2 },
                deck, GeneralCandidateCount: count, GeneralPoolIds: generals));
        }
    }
}
