using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class CardSpTaishiCiChecks
{
    private const string Mode = "identity:classic-jixu", Low = "fixture:jixu-wounded";
    private static string Hero(bool jie) => jie ? "card:jie-sp-taishi-ci" : "card:sp-taishi-ci";
    private static string Skill(bool jie) => jie ? "card:jie-sp-jixu" : "card:sp-jixu";

    internal static void Rules()
    {
        foreach (bool jie in new[] { false, true })
        {
            NoSlash(jie);
            WithSlash(jie);
        }
        var (low, _) = Open(true, false, wounded: true);
        Require(low.CreateSnapshot(0).Players[0].Hp == 2 && Ability(low, true) is { MaxTargetCount: 2 },
            $"Boundary Jixu must use current HP. Actual HP {low.CreateSnapshot(0).Players[0].Hp}, cap {Ability(low, true)?.MaxTargetCount}.");
        Reject(low, true, [1, 2, 3]);
        Accept(low, Command(low, true, [1, 2]));
        Require(Next(low).PlayerSeat == 1, "Boundary Jixu can mix players with different HP.");
    }

    private static LegalAction? Ability(GameEngine game, bool jie) =>
        game.GetLegalActions(0).SingleOrDefault(a => a.ProgramSkillId == Skill(jie) && a.ProgramActivationId == "guess");

    private static UseProgramSkillCommand Command(GameEngine game, bool jie, int[] targets) =>
        new(0, Skill(jie), "guess", [], targets, game.Revision, Next(game).PromptId);

    private static void Reject(GameEngine game, bool jie, int[] targets)
    {
        var revision = game.Revision;
        Require(!game.Submit(Command(game, jie, targets)).Accepted && game.Revision == revision &&
            Ability(game, jie) is not null, "Illegal voters cannot spend Jixu or open an election.");
    }

    private static void Vote(GameEngine game, int seat, bool hasSlash)
    {
        var prompt = Next(game);
        Require(prompt.PlayerSeat == seat && prompt.IsPrivate && prompt.Choices.Count == 2 &&
            Enumerable.Range(0, 4).Where(s => s != seat).All(s => game.CreateSnapshot(s).PendingDecision is null),
            "Each voter alone receives the two alternatives.");
        Answer(game, c => c.Parameters.GetValueOrDefault("guess") == (hasSlash ? "yes" : "no"));
    }

    private static void NoSlash(bool jie)
    {
        var (game, registry) = Open(jie, false);
        var action = Ability(game, jie);
        Require(action is { MinTargetCount: 1 } && !action.SelectableTargetSeats.Contains(0),
            $"A Jixu offer needs other voters. Got {action?.MinTargetCount}..{action?.MaxTargetCount}, candidates [{string.Join(",", action?.SelectableTargetSeats ?? [])}].");
        Reject(game, jie, [0]);
        if (!jie)
        {
            Require(action is { MaxTargetCount: 2, SelectableTargetSequences: { } groups } &&
                groups.Any(g => g.SequenceEqual([2, 3])) && !groups.Any(g => g.Contains(1) && g.Count > 1),
                $"Original selection count {action?.MaxTargetCount}, groups {action?.SelectableTargetSequences?.Count}, HP [{string.Join(",", game.CreateSnapshot(0).Players.Select(p => p.Hp))}].");
            Reject(game, jie, [1, 2]);
        }

        int[] hands = Enumerable.Range(0, 4).Select(i => Hand(game, i).Length).ToArray();
        Accept(game, Command(game, jie, [2, 3]));
        var prompt = Next(game);
        var revision = game.Revision;
        Require(!game.Submit(new AnswerPromptCommand(3, prompt.PromptId, prompt.Choices[0].Id, revision)).Accepted &&
            game.Revision == revision, "A later voter cannot answer the first voter's question.");

        var correct = Cold(game, registry);
        Vote(correct, 2, false);
        Vote(game, 2, true);
        Next(correct);
        Next(game);
        Require(new[] { 0, 1, 3 }.All(seat =>
            SnapshotJson.Serialize(correct.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Before the last ballot the previous answer is indistinguishable to the owner, bystander and next voter.");

        Vote(correct, 3, false);
        AtPlay(correct, jie ? 0 : 1);
        Require(!jie || Hand(correct, 0).Length == hands[0] && Ability(correct, true) is null,
            "With all guesses correct only the original edition ends Play, and the boundary edition draws nothing.");
        Replay(correct, registry);

        game = Cold(game, registry);
        Vote(game, 3, true);
        for (int i = 0; i < 2; i++)
        {
            Require(Next(game) is { PlayerSeat: 0, IsPrivate: true } discard && discard.Choices.Count > 0 &&
                Hand(game, 0).Length == hands[0], "Each mistaken voter loses one card before the reward draw.");
            if (i == 1) game = Cold(game, registry);
            var choiceId = Next(game).Choices[0].Id;
            Answer(game, c => c.Id == choiceId);
        }
        AtPlay(game, 0);
        Require(Hand(game, 0).Length == hands[0] + 2 && Hand(game, 1).Length == hands[1] &&
            Hand(game, 2).Length == hands[2] - 1 && Hand(game, 3).Length == hands[3] - 1 &&
            Ability(game, jie) is null, "Without Slash, each wrong voter pays once, then Taishi Ci draws twice.");
        Replay(game, registry);
    }

    private static void WithSlash(bool jie)
    {
        var (game, registry) = Open(jie, true);
        var hand = Hand(game, 0).Length;
        Require(game.GetCombatDistance(0, 2) == 2 &&
            !game.GetLegalActions(0).Any(a => a.Kind == LegalActionKind.Slash && a.TargetSeats.Contains(2)),
            "Seat two is outside the normal range.");
        Accept(game, Command(game, jie, [2, 3]));
        Vote(game, 2, false);
        Vote(game, 3, false);
        AtPlay(game, 0);
        Require(Hand(game, 0).Length == hand + 2 && Ability(game, jie) is null &&
            game.CreateSnapshot(1).Players[0].ActiveEffects?.Any(e => e.SkillId == Skill(jie) &&
                e.Expiry == ActivePlayerEffectExpiry.PlayPhaseEnd) == true,
            "With Slash, wrong answers fund exactly one draw per voter.");
        game = Cold(game, registry);
        if (jie)
        {
            var decline = Cold(game, registry);
            Slash(decline, registry, choose: false, expected: [1]);
            Replay(decline, registry);
        }
        Slash(game, registry, choose: jie ? true : null, expected: [1, 2, 3]);
        if (jie)
        {
            Slash(game, registry, choose: false, expected: [1]);
            Slash(game, registry, choose: true, expected: [1, 2, 3]);
        }
        Require(!game.GetLegalActions(0).Any(a => a.Kind == LegalActionKind.Slash) &&
            game.CreateSnapshot(0).Players[0].Hand.Any(c => c.Kind == CardKind.Slash),
            "Only the boundary edition increases the ordinary Slash quota by the number of mistaken voters.");
        for (int seat = 0; seat < 4; seat++)
        {
            AtPlay(game, seat);
            Accept(game, new EndPlayPhaseCommand(seat, game.Revision, Next(game).PromptId));
        }
        AtPlay(game, 0);
        Require(Ability(game, jie) is not null &&
            game.CreateSnapshot(1).Players[0].ActiveEffects?.Any(e => e.SkillId == Skill(jie)) != true,
            "Jixu is usable in the next Play without retaining old phase grants.");
        Slash(game, registry, choose: null, expected: [1]);
        Require(!game.GetLegalActions(0).Any(a => a.Kind == LegalActionKind.Slash),
            "The previous phase's targets and extra uses have expired.");
        Replay(game, registry);
    }

    private static void Slash(GameEngine game, ContentRegistry registry, bool? choose, int[] expected)
    {
        var action = game.GetLegalActions(0).First(a => a.Kind == LegalActionKind.Slash && a.TargetSeats.SequenceEqual([1]));
        var before = game.Events.Count;
        Accept(game, new PlayCardCommand(0, action.CardId!.Value, [1], game.Revision, Next(game).PromptId, action.PlayedCardKind));
        if (choose is { } add)
        {
            Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: "card:jie-sp-jixu" },
                "Boundary Jixu asks before adding the mistaken voters.");
            Cold(game, registry);
            if (add) Activate(game); else Skip(game);
        }
        while (Next(game) is { Kind: DecisionKind.RespondDodge })
            Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, 0);
        var damaged = game.Events.Skip(before).Select(e => e.Payload).OfType<DamageAppliedEvent>()
            .Where(d => d.SourceSeat == 0).Select(d => d.TargetSeat).Order().ToArray();
        Require(damaged.SequenceEqual(expected),
            $"Slash damaged [{string.Join(',', damaged)}], expected [{string.Join(',', expected)}].");
    }

    private static void Replay(GameEngine game, ContentRegistry registry) =>
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

    private static (GameEngine, ContentRegistry) Open(bool jie, bool hasSlash, bool wounded = false)
    {
        string[] seats = [wounded ? Low : Hero(jie), "fixture:jixu-one", "fixture:jixu-two", "fixture:jixu-three"];
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(seats, jie, hasSlash));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } select)
            Accept(game, new SelectGeneralCommand(select.PlayerSeat, seats[select.PlayerSeat], game.Revision, select.PromptId));
        AtPlay(game, 0);
        return (game, registry);
    }

    private sealed class Fixture(string[] seats, bool jie, bool hasSlash) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-jixu", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero(jie));
            if (seats[0] == Low)
                // The Lord receives one additional initial and maximum HP.
                builder.AddGeneral(new(Low, "受伤角色", "", Skill(jie), "qun", 4) { InitialHp = 1 });
            for (var i = 1; i < seats.Length; i++)
                builder.AddGeneral(new(seats[i], "猜测者", "", "standard:none", "wei", i == 1 ? 7 : 5));
            const string deck = "fixture:jixu-deck";
            builder.AddDeck(new(deck, "击虚牌堆", 4, 0, [new(hasSlash ? "standard:slash" : "standard:dodge", 72)]));
            builder.AddMode(new(Mode, "击虚", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: seats));
        }
    }
}
