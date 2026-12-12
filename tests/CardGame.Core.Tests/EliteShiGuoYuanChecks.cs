using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class EliteShiGuoYuanChecks
{
    private const string Mode = "identity:classic-elite-shi-xiugeng";
    private const int Owner = 0, Short = 1, Ahead = 2, Unrecorded = 3;

    internal static void RecordCapsDeficitAndEqualHandsCold()
    {
        Check("i", cap: 2, equalDraw: 0, deficitDraw: 3);
        Check("ii", cap: 3, equalDraw: 0, deficitDraw: 3);
        Check("iii", cap: 3, equalDraw: 2, deficitDraw: 2);
    }

    private static void Check(string edition, int cap, int equalDraw, int deficitDraw)
    {
        var hero = $"card:elite-{edition}-shi-guo-yuan";
        var skill = $"card:elite-{edition}-shi-xiugeng";
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 7), 40).ToArray();
        var (probe, _) = Start(hero, stock);
        var opening = Hand(probe, Owner);
        foreach (var id in opening.Take(4))
            stock[id - 1] = new("standard:dismantlement", Suit.Spade, 3);
        stock[opening[4] - 1] = new("standard:five_grains", Suit.Heart, 3);

        var (game, registry) = Start(hero, stock);
        var initial = Enumerable.Range(0, 4).Select(seat => View(game, seat)).ToArray();
        Require(initial.All(player => player.HandCount == 5) &&
            P(game) is { PlayerSeat: Owner } offer && offer.SkillPrompt?.SkillId == skill &&
            offer.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "skip"),
            $"{skill} offers its own optional record before the first turn.");
        Activate(game);
        for (var seat = 0; seat < cap; seat++)
        {
            var prompt = Next(game);
            Require(prompt.IsPrivate && prompt.SkillPrompt?.SkillId == skill && prompt.Choices.Any(c => Branch(c) == "finish") &&
                prompt.Choices.Where(c => Branch(c) == "record").SelectMany(c => c.Targets).Order()
                    .SequenceEqual(Enumerable.Range(seat, 4 - seat)),
                $"{skill} permits every remaining player once, including Guo Yuan.");
            Answer(game, choice => Branch(choice) == "record" && choice.Targets.SequenceEqual([seat]));
        }
        Require(Next(game).Choices is [var finish] && Branch(finish) == "finish",
            $"{skill} closes the selection at exactly {cap} different players.");
        game = Cold(game, registry);
        var start = game.CardMovements.Count;
        Answer(game, choice => Branch(choice) == "finish");
        Settle(game);
        CheckDraw(game, Owner, start, initial[Owner].Hand.Select(card => card.Id).ToArray(), equalDraw);
        Require(View(game, Owner).HandLimit == initial[Owner].Hp + 1,
            $"{skill} grants the limit increase on equality, even if two cards were also drawn.");

        // Four real discards followed by one public harvest leave one target three short and two ahead by one.
        foreach (var id in opening.Take(4))
        {
            Accept(game, new PlayCardCommand(Owner, id, [Short], game.Revision, P(game)!.PromptId));
            Require(Next(game) is { Kind: DecisionKind.SelectTargetCard, TargetSeat: Short },
                "Dismantlement offers the recorded player's actual hand.");
            Answer(game, choice => choice.Parameters.GetValueOrDefault("slot-index") == "0");
            Settle(game);
        }
        var harvest = game.GetLegalActions(Owner).Single(action => action.Kind == LegalActionKind.FiveGrains);
        Accept(game, new PlayCardCommand(Owner, opening[4], harvest.TargetSeats, game.Revision, P(game)!.PromptId));
        while (Next(game).Kind == DecisionKind.SelectHarvestCard)
            Answer(game, choice => choice.Cards.Count == 1);
        Settle(game);
        Require(Hand(game, Short).Length == 2 && Hand(game, Ahead).Length == 6 && Hand(game, Unrecorded).Length == 6,
            "The live hand counts are 2, 6 and 6 against an initial five cards each.");
        game = Cold(game, registry);

        for (var seat = Short; seat <= Unrecorded; seat++)
        {
            var before = Hand(game, seat);
            start = game.CardMovements.Count;
            Accept(game, new EndPlayPhaseCommand(seat - 1, game.Revision, P(game)!.PromptId));
            Require(Next(game) is { Kind: DecisionKind.PlayCard } play && play.PlayerSeat == seat,
                "The next actual Draw phase finishes before its player's Play prompt.");
            CheckDraw(game, seat, start, before, seat == Short ? deficitDraw : 0);
            var bonus = seat == Ahead && cap == 3 ? 1 : 0;
            Require(View(game, seat).HandLimit == initial[seat].Hp + bonus,
                $"{skill} raises only the recorded over-count player's limit among Guo Yuan's peers.");
            if (seat == Short)
                game = Cold(game, registry);
        }
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void CheckDraw(GameEngine game, int seat, int start, int[] before, int expected)
    {
        var draws = game.CardMovements.Skip(start)
            .Where(move => move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(seat))
            .Select(move => move.CardId).ToArray();
        Require(draws.Length == expected && draws.Distinct().Count() == expected &&
            Hand(game, seat).SequenceEqual(before.Concat(draws).Order()),
            $"With normal draws disabled, seat {seat} must gain exactly {expected} real cards through Xiugeng.");
    }

    private static string? Branch(PromptChoice choice) => choice.Parameters.GetValueOrDefault("branch");
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static int[] Hand(GameEngine game, int seat) => View(game, seat).Hand.Select(card => card.Id).Order().ToArray();

    private static PendingDecision Next(GameEngine game)
    {
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.Nullification })
        {
            Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "pass");
            Reach(game, _ => true);
        }
        return P(game)!;
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var copy = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, copy);
        return copy;
    }

    private static void AssertSame(GameEngine game, GameEngine copy) => Require(game.CardMovements.SequenceEqual(copy.CardMovements) &&
        Enumerable.Range(0, 4).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(copy.CreateSnapshot(seat))),
        "Recovery and replay preserve Xiugeng's choices, hand limits and every actual card in all four views.");

    private static (GameEngine, ContentRegistry) Start(string hero, ContentDeckPhysicalCard[] stock)
    {
        string[] generals = [hero, "fixture:xiugeng-short", "fixture:xiugeng-ahead", "fixture:xiugeng-none"];
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(generals, stock));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        return (game, registry);
    }

    private sealed class Fixture(string[] generals, ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-elite-shi-xiugeng", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, "mobile:shi-guo-yuan", "card:elite-i-shi-guo-yuan",
                "card:elite-ii-shi-guo-yuan", "card:elite-iii-shi-guo-yuan");
            foreach (var peer in generals.Skip(1))
                builder.AddGeneral(new(peer, peer, "", "standard:none", "qun", 8));
            const string deck = "fixture:elite-shi-xiugeng-deck";
            builder.AddDeck(new(deck, "修耕实牌", 5, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "修耕记录与摸牌", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }
}
