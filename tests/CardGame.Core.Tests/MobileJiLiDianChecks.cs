using System.Text.Json.Nodes;
using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MobileJiLiDianChecks
{
    private const string Hero = "mobile:ji-li-dian", Kaigong = "mobile:kaigong";

    internal static void Loader()
    {
        static string Read(string suffix)
        {
            var assembly = typeof(StandardContentPackage).Assembly;
            var resource = assembly.GetManifestResourceNames().Single(n =>
                n.EndsWith("mobile-ji-li-dian." + suffix + ".json", StringComparison.Ordinal));
            using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
            return reader.ReadToEnd();
        }

        var rules = JsonNode.Parse(SkillProgramTestJson.VersionedEmbeddedRules(Read("rules")))!;
        var presentation = Read("presentation");
        _ = SkillProgramCatalog.Load(rules.ToJsonString(), presentation);
        Reject(0, triggers => triggers[0]!["includeResponseUses"] = false);
        Reject(0, triggers => triggers[0]!["cardCategories"]![0] = "trick");
        Reject(1, triggers => triggers[0]!["namedUsageGroup"] = "independent");
        Reject(1, triggers => triggers[1]!["optional"] = false);
        Reject(1, triggers => triggers[1]!["damageOccurrence"] = "perDamagePoint");
        Reject(1, triggers => triggers.AsArray().RemoveAt(0));

        void Reject(int index, Action<JsonNode> mutate)
        {
            var copy = rules.DeepClone();
            mutate(copy["skills"]![index]!["triggers"]!);
            try { _ = SkillProgramCatalog.Load(copy.ToJsonString(), presentation); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException($"Invalid Ji Li Dian binding accepted for skill {index}.");
        }
    }

    private static ContentDeckPhysicalCard[] Stock() =>
        Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 80).ToArray();

    private static void ReplayAll(GameEngine game, ContentRegistry registry)
    {
        var replay = GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry);
        Require(game.State.Winner == replay.State.Winner, "Ji Li Dian preserves the winner on replay.");
        Same(game, replay);
    }

    internal static void KaigongForeign()
    {
        var stock = Stock();
        var (probe, _) = AllianceFixture.Open(stock, 1);
        var own = Hand(probe, 0);
        var theirs = Hand(probe, 1);
        var bottom = Pile(probe).Reverse().Take(2).ToArray();
        stock[own[0] - 1] = stock[own[1] - 1] = new("standard:duel", Suit.Spade, 1);
        stock[theirs[0] - 1] = new("standard:slash", Suit.Spade, 8);
        stock[theirs[1] - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[theirs[2] - 1] = new("standard:dodge", Suit.Diamond, 6);
        stock[bottom[0] - 1] = new("standard:draw_two", Suit.Heart, 7);
        var (game, registry) = AllianceFixture.Open(stock, 1);
        Require(registry.Generals[Hero] is { BaseHp: 3, FactionId: "wei", Gender: GeneralGender.Male } hero &&
            hero.SkillIds.SequenceEqual(["mobile:duanjin", Kaigong, "mobile:ji-li-dian-heyu"]),
            "Ji Li Dian keeps his three mobile skills in declaration order.");
        Play(game, 0, own[0], 1);
        Require(Next(game) is { Kind: DecisionKind.RespondSlash, PlayerSeat: 1 }, "The other player wins this Duel.");
        Answer(game, c => c.Cards.SequenceEqual([theirs[0]]));
        Require(Next(game) is { SkillPrompt.SkillId: Kaigong, PlayerSeat: 0 },
            "Damage from the opponent gives the incoming opportunity.");
        Activate(game);
        AllianceFixture.Choose(game, "kaigong-holder", c => c.Targets.SequenceEqual([1]));
        for (var i = 0; i < 2; i++)
        {
            var p = Next(game);
            Require(p.IsPrivate && p.Choices.All(c => c.Cards.Count == 0) &&
                p.Choices.Count(c => c.Parameters["program-action"] == "kaigong-card") == 3 - i &&
                new[] { -1, 1, 2, 3 }.All(seat => game.CreateSnapshot(seat).PendingDecision is null),
                "Foreign hand choices expose only unselected slots and do not reveal cards before payment.");
            game = Cold(game, registry);
            AllianceFixture.Choose(game, "kaigong-card", c => c.Parameters["slot-index"] == i.ToString());
        }
        var offer = Next(game);
        var given = theirs[1..3];
        var moves = game.CardMovements.Where(m => m.Reason.Value == "skill-program.mobile:kaigong.exchange").ToArray();
        Require(moves.Length == 4 && given.SequenceEqual(Pile(game).Reverse().Take(2)) &&
            bottom.All(Hand(game, 1).Contains) && game.Events.Any(e => e.Payload is CardsRevealedEvent show &&
                show.Cards.Select(c => c.Id).SequenceEqual(given)) &&
            offer.Choices.Any(c => c.Cards.SequenceEqual([given[0]])) &&
            offer.Choices.Any(c => c.Cards.SequenceEqual([bottom[0]])),
            "The original two slots are shown, both directions are paid, and both zones offer their real cards.");
        var decline = Cold(game, registry);
        AllianceFixture.Choose(decline, "material-use-skip", _ => true);
        AtPlay(decline, 0);
        Require(Pile(decline).Reverse().Take(2).SequenceEqual(given), "Declining leaves the exchange intact.");
        ReplayAll(decline, registry);

        var equip = Cold(game, registry);
        AllianceFixture.Choose(equip, "material-use", c => c.Cards.SequenceEqual([given[0]]));
        AtPlay(equip, 0);
        Require(AllianceFixture.View(equip, 0).Equipment.Single().Id == given[0] &&
            Pile(equip)[^1] == given[1], "The original card at the bottom is equipped without an intervening draw.");
        ReplayAll(equip, registry);

        var top = Pile(game);
        AllianceFixture.Choose(game, "material-use", c => c.Cards.SequenceEqual([bottom[0]]));
        AtPlay(game, 0);
        Require(!Hand(game, 1).Contains(bottom[0]) && top.Take(2).All(Hand(game, 0).Contains) &&
            game.CardMovements.Any(m => m.CardId == bottom[0] && m.From == CardLocation.Hand(1) && m.To == CardLocation.Processing),
            "The opponent supplies the exchanged Draw Two. Ji Li Dian performs the use and receives the cards.");
        Play(game, 0, own[1], 2);
        AtPlay(game, 0);
        Require(AllianceFixture.View(game, 2).Hp == 3 &&
            game.Events.Count(e => e.Payload is ProgramBindingStartedEvent { SkillId: Kaigong }) == 1,
            "The outgoing side cannot activate again in the same turn.");
        ReplayAll(game, registry);
    }

    internal static void KaigongOffTurn()
    {
        var stock = Stock();
        var (probe, _) = AllianceFixture.Open(stock, 2, owner: 1);
        var duel = Hand(probe, 0)[0];
        var cards = Hand(probe, 1);
        var peach = Pile(probe)[^1];
        stock[duel - 1] = new("standard:duel", Suit.Spade, 1);
        stock[cards[1] - 1] = new("standard:dodge", Suit.Diamond, 4);
        stock[peach - 1] = new("standard:peach", Suit.Heart, 5);
        stock[Pile(probe)[^2] - 1] = new("standard:dodge", Suit.Club, 2);
        var (game, registry) = AllianceFixture.Open(stock, 2, owner: 1);
        Play(game, 0, duel, 1);
        Require(Next(game) is { SkillPrompt.SkillId: Kaigong, PlayerSeat: 1 } &&
            AllianceFixture.View(game, 1).Hp == 2, "An off-turn damage target can initiate the exchange.");
        Activate(game);
        AllianceFixture.Choose(game, "kaigong-holder", c => c.Targets.SequenceEqual([1]));
        foreach (var id in cards.Take(2))
            AllianceFixture.Choose(game, "kaigong-card", c => c.Cards.SequenceEqual([id]));
        game = Cold(game, registry);
        AllianceFixture.Choose(game, "material-use", c => c.Cards.SequenceEqual([peach]));
        AllianceFixture.ReturnToPlay(game);
        Require(AllianceFixture.View(game, 1).Hp == 3 &&
            game.CardMovements.Count(m => m.CardId == peach && m.From == CardLocation.Hand(1) &&
                m.To == CardLocation.Processing) == 1 &&
            game.CardMovements.Count(m => m.CardId == duel && m.To == CardLocation.DiscardPile) == 1,
            "The off-turn Peach heals the damage recipient and returns exactly once to the original Duel.");
        ReplayAll(game, registry);
    }

    internal static void KaigongPastLimit()
    {
        var stock = Stock();
        var (probe, _) = AllianceFixture.Open(stock, 1);
        var own = Hand(probe, 0);
        var slash = Pile(probe)[^1];
        stock[own[0] - 1] = new("standard:slash", Suit.Spade, 5);
        stock[own[1] - 1] = new("standard:duel", Suit.Spade, 1);
        stock[own[3] - 1] = new("standard:dodge", Suit.Diamond, 4);
        stock[slash - 1] = new("standard:slash", Suit.Club, 8);
        var (game, registry) = AllianceFixture.Open(stock, 1);
        Play(game, 0, own[0], 1);
        Next(game);
        Answer(game, c => c.Cards.Count == 1);
        AllianceFixture.ReturnToPlay(game);
        Play(game, 0, own[1], 1);
        Next(game);
        Activate(game);
        AllianceFixture.Choose(game, "kaigong-holder", c => c.Targets.SequenceEqual([0]));
        foreach (var id in own.Skip(2))
            AllianceFixture.Choose(game, "kaigong-card", c => c.Cards.SequenceEqual([id]));
        var options = Next(game).Choices.Where(c => c.Cards.SequenceEqual([slash])).ToArray();
        Require(options.Any(c => c.Targets.SequenceEqual([3])) && !options.Any(c => c.Targets.Contains(2)),
            "Even after spending the Slash quota, only targets in attack range are available.");
        AllianceFixture.Choose(game, "material-use", c => c.Cards.SequenceEqual([slash]) && c.Targets.SequenceEqual([3]));
        if (Next(game).Kind == DecisionKind.RespondDodge) Answer(game, c => c.Cards.Count == 0);
        AllianceFixture.ReturnToPlay(game);
        Require(AllianceFixture.View(game, 3).Hp == 3, "The second Slash actually resolves.");
        ReplayAll(game, registry);
    }

    internal static void KaigongSmall()
    {
        var stock = Stock();
        var (probe, _) = AllianceFixture.Open(stock, 1);
        var own = Hand(probe, 0);
        stock[own[0] - 1] = new("standard:duel", Suit.Spade, 1);
        var (game, registry) = AllianceFixture.Open(stock, 1);
        var bottom = Pile(game)[^1];
        Play(game, 0, own[0], 1);
        Next(game);
        Activate(game);
        AllianceFixture.Choose(game, "kaigong-holder", c => c.Targets.SequenceEqual([0]));
        AllianceFixture.Choose(game, "kaigong-card", c => c.Cards.SequenceEqual([own[1]]));
        var two = Cold(game, registry);
        AllianceFixture.Choose(game, "kaigong-done", _ => true);
        AtPlay(game, 0);
        Require(Pile(game)[^1] == own[1] && Hand(game, 0).Contains(bottom) && Hand(game, 0).Contains(own[2]),
            "Stopping at one exchanges exactly one hand card without granting a use.");
        ReplayAll(game, registry);
        AllianceFixture.Choose(two, "kaigong-card", c => c.Cards.SequenceEqual([own[2]]));
        AtPlay(two, 0);
        Require(Pile(two).Reverse().Take(2).SequenceEqual(own[1..3]),
            "Four exchanged cards of the same suit never issue an extra use.");
        ReplayAll(two, registry);
    }

    internal static void Ai()
    {
        var stock = Enumerable.Range(0, 80).Select(i => new ContentDeckPhysicalCard(
            (i % 5) switch { 0 => "standard:duel", 1 => "standard:dodge", _ => "standard:slash" },
            new[] { Suit.Spade, Suit.Club, Suit.Heart, Suit.Diamond }[i % 4], i % 13 + 1)).ToArray();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new AllianceFixture(stock, 2));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = -1, HumanRole = null, ModeId = AllianceFixture.Mode,
            AiPolicyVersion = AiDecisionPolicy.CurrentVersion, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
        }, registry);
        var result = game.Submit(new StartGameCommand(game.Revision));
        Require(result.Accepted && result.Status == EngineStatus.Completed && game.State.Winner != Winner.None &&
            game.Events.Any(e => e.Payload is ProgramBindingStartedEvent { SkillId: Kaigong }),
            "AI must exercise the exchange and reach a normal victory.");
        ReplayAll(game, registry);
    }
}
