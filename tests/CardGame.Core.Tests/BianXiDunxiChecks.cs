using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class BianXiDunxiChecks
{
    private const string Hero = "card:bian-xi", Skill = "card:dunxi", Mode = "identity:classic-dunxi";
    private const int Owner = 0, Marked = 1;
    private static readonly string[] Generals = [Hero, "fixture:dunxi-user", "fixture:dunxi-near", "fixture:dunxi-far"];

    internal static void Run()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 40).ToArray();
        var (probe, _) = Start(stock);
        var owner = Hand(probe, Owner);
        var user = Hand(probe, Marked);
        foreach (var id in new[] { owner[4], user[0], Hand(probe, 2)[0], Hand(probe, 3)[0] })
            stock[id - 1] = new("standard:slash", Suit.Spade, 7);
        foreach (var id in new[] { owner[0], user[1] })
            stock[id - 1] = new("standard:duel", Suit.Club, 1);
        foreach (var id in new[] { owner[1], owner[2], user[2] })
            stock[id - 1] = new("standard:barbarian_assault", Suit.Spade, 7);
        stock[user[3] - 1] = new("standard:crossbow", Suit.Club, 1);

        var (game, registry) = Start(stock);
        Require(registry.Generals[Hero] is { FactionId: "wei", BaseHp: 4, Gender: GeneralGender.Male } hero &&
            hero.SkillIds.SequenceEqual([Skill]), "Bian Xi has Dunxi as his only skill.");
        Play(game, Owner, owner[0], Marked);
        Offer(game);
        Skip(game);
        Require(Next(game) is { Kind: DecisionKind.RespondSlash, PlayerSeat: Marked },
            "Skipping Dunxi continues the original Duel.");
        DeclineResponse(game);
        AtPlay(game, Owner);
        CheckMarks(game, Marked, 0);

        for (var count = 1; count <= 2; count++)
        {
            Play(game, Owner, owner[count]);
            Offer(game);
            Activate(game);
            var target = Next(game);
            Require(target.PlayerSeat == Owner && target.Choices.Count == 3 &&
                target.Choices.All(c => c.Targets.Count == 1) &&
                target.Choices.Select(c => c.Targets.Single()).Order().SequenceEqual([1, 2, 3]),
                "One Barbarian Assault offers exactly one mark among its three other targets.");
            if (count == 1)
            {
                var last = Cold(game, registry);
                Answer(last, c => c.Targets.SequenceEqual([3]));
                ResolveGroup(last, Owner, 3, 1);
            }
            Answer(game, c => c.Targets.SequenceEqual([Marked]));
            ResolveGroup(game, Owner, Marked, count);
        }
        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, P(game)!.PromptId));
        AtPlay(game, Marked);
        Play(game, Marked, user[3]);
        AtPlay(game, Marked);
        CheckMarks(game, Marked, 2);
        Play(game, Marked, user[2]);
        ResolveGroup(game, Marked, Marked, 2);

        // Both commands start with the same random state and the same two legal Slash targets.
        var adjacent = game.GetLegalActions(Marked).Where(a => a.CardId == user[0] && a.Kind == LegalActionKind.Slash)
            .SelectMany(a => a.TargetSeats).Distinct().Order().ToArray();
        Require(adjacent.SequenceEqual([0, 2]), "The opposite player and the user are outside the Slash candidate set.");
        var resolved = new List<int>();
        foreach (var original in adjacent)
        {
            var branch = Cold(game, registry);
            var actual = ResolveSingle(ref branch, registry, user[0], original, DecisionKind.RespondDodge, 1);
            resolved.Add(actual);
            if (actual != original)
                ResolveSingle(ref branch, registry, user[1], 3, DecisionKind.RespondSlash, 0);
            Same(branch, GameReplay.Replay(branch.CreateCheckpoint().Options, branch.AcceptedCommands, registry));
        }
        Require(resolved[0] == resolved[1] && adjacent.Contains(resolved[0]),
            "The same seeded choice retains one original Slash target and redirects the other.");
    }

    internal static void AiSelection()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:slash", Suit.Spade, 7), 112).ToArray();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, 5));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, ModeId = Mode, PlayerCount = 4, HumanSeat = -1, HumanRole = null,
            AiPolicyVersion = AiDecisionPolicy.CurrentVersion, UseInteractiveSetup = true,
            AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        bool Rolled() => game.Events.Any(e => e.Payload is SoleTargetAssignment { SkillId: Skill });
        for (var step = 0; step < 600 && game.State.Winner == Winner.None && !Rolled(); ++step)
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        Require(Rolled(), "AI must mark an actual damage target and process its next single-target use.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static int ResolveSingle(ref GameEngine game, ContentRegistry registry, int id, int original,
        DecisionKind responseKind, int remaining)
    {
        var hp = game.CreateSnapshot(Marked).Players.Select(p => p.Hp).ToArray();
        var start = game.Events.Count;
        Play(game, Marked, id, original);
        var response = Next(game);
        var actual = response.PlayerSeat;
        var unchanged = actual == original;
        Require(response.Kind == responseKind && actual != Marked &&
            (responseKind != DecisionKind.RespondDodge || actual is 0 or 2),
            "Only a legal target of the actual card receives its response window.");
        CheckMarks(game, Marked, remaining);
        Require(game.CreateSnapshot(Marked).Players[Marked].Hp == hp[Marked] - (unchanged ? 1 : 0) &&
            game.CreateSnapshot(actual).Players[actual].Hp == hp[actual],
            "An unchanged target costs the user one HP before the card resolves. A replacement costs none.");
        game = Cold(game, registry);
        DeclineResponse(game);
        AtPlay(game, unchanged ? 2 : Marked);
        hp[actual]--;
        if (unchanged) hp[Marked]--;
        var events = game.Events.Skip(start).Select(e => e.Payload).ToArray();
        Require(game.CreateSnapshot(Marked).Players.Select(p => p.Hp).SequenceEqual(hp) &&
            events.OfType<DamageAppliedEvent>().Single() is { SourceSeat: Marked, Amount: 1 } wound &&
            wound.TargetSeat == actual && events.OfType<CardUseFinishedEvent>().Count(e => e.CardId == id) == 1 &&
            game.CardMovements.Count(m => m.CardId == id && m.To == CardLocation.DiscardPile) == 1,
            "The in-flight card finishes exactly once, damaging its final target even when Play ends. HP loss is not damage.");
        CheckMarks(game, Marked, remaining);
        return actual;
    }

    internal static void ResolveGroup(GameEngine game, int actor, int recipient, int count)
    {
        var responders = new List<int>();
        while (Next(game) is { Kind: DecisionKind.RespondSlash } reply)
        {
            CheckMarks(game, recipient, count);
            responders.Add(reply.PlayerSeat);
            DeclineResponse(game);
        }
        AtPlay(game, actor);
        Require(responders.Order().SequenceEqual(Enumerable.Range(0, 4).Where(seat => seat != actor)),
            "All three real targets answer exactly once, with no extra Dunxi choice.");
        CheckMarks(game, recipient, count);
    }

    internal static void CheckMarks(GameEngine game, int recipient, int count)
    {
        foreach (var viewer in Enumerable.Range(0, 4))
            Require(game.CreateSnapshot(viewer).Players.All(player =>
                (player.Markers?.SingleOrDefault(m => m.Kind == PlayerMarkerKind.Dun)?.Count ?? 0) ==
                (player.Seat == recipient ? count : 0)), $"Every viewer sees exactly {count} Dun on seat {recipient} and none elsewhere.");
    }

    internal static void Offer(GameEngine game) => Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Skill } offer &&
        offer.Choices.Any(c => c.Parameters.GetValueOrDefault("program-action") == "activate") &&
        offer.Choices.Any(c => c.Parameters.GetValueOrDefault("program-action") == "skip"),
        "Bian Xi may mark a target or skip before the damaging card resolves.");
    private static void DeclineResponse(GameEngine game) => Answer(game, c => c.Cards.Count == 0);
    internal static int[] Hand(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat].Hand.Select(c => c.Id).ToArray();
    internal static void Play(GameEngine game, int seat, int card, int? target = null)
    {
        var action = game.GetLegalActions(seat).Single(a => a.CardId == card &&
            (target is null || a.TargetSeats.SequenceEqual([target.Value])));
        Accept(game, new PlayCardCommand(seat, card, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
    }

    internal static void AtPlay(GameEngine game, int seat) => Require(Next(game) is { Kind: DecisionKind.PlayCard } play &&
        play.PlayerSeat == seat, $"Expected seat {seat}'s next Play decision.");
    internal static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }
    internal static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var copy = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Same(game, copy);
        return copy;
    }

    internal static void Same(GameEngine game, GameEngine copy) => Require(game.CardMovements.SequenceEqual(copy.CardMovements) &&
        Enumerable.Range(0, 4).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(copy.CreateSnapshot(seat))),
        "Cold recovery and command replay preserve all physical movements, response targets and four player views.");

    internal static (GameEngine, ContentRegistry) Start(ContentDeckPhysicalCard[] stock, int markedHp = 8)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, markedHp));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        AtPlay(game, Owner);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, int markedHp) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-dunxi", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            foreach (var peer in Generals.Skip(1))
                builder.AddGeneral(new(peer, peer, "", "standard:none", "qun", peer == Generals[Marked] ? markedHp : 8));
            const string deck = "fixture:dunxi-deck";
            builder.AddDeck(new(deck, "钝袭实牌", 5, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "钝袭", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
