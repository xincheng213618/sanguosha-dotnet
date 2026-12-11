using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardOverseasShiSunJunChecks
{
    private const string Overseas = "card:overseas-shi-sun-jun", Mobile = "mobile:shi-sun-jun";
    private const string OverseasXiongtu = "card:overseas-shi-xiongtu", MobileXiongtu = "mobile:shi-xiongtu";
    private const string TestServer = "card:test-shi-sun-jun", TestXiongtu = "card:test-shi-xiongtu";
    private const string Mode = "identity:classic-fixture-overseas-shi-sun-jun", Deck = "fixture:overseas-shi-sun-jun-deck";
    private const int Owner = 0, Target = 1;
    private static readonly string[] Peers = ["fixture:xiongtu-target", "fixture:xiongtu-peer-a", "fixture:xiongtu-peer-b"];

    public static void RealDamagePaysEachEditionAndWidensPhaseLimitCold()
    {
        var classic = StandardContentRegistry.CreateWithClassicGenerals();
        var pool = classic.Modes["identity:classic-8"].GeneralSelectionPoolIds!;
        Require(pool.Contains(Overseas) && pool.Contains(Mobile) &&
            classic.Generals[Overseas] is { CharacterId: "character:sun-jun", SkillId: OverseasXiongtu, BaseHp: 3 } overseas &&
            overseas.SkillIds.Contains("card:overseas-shi-xianshuai") &&
            classic.Generals[Mobile].SkillId == MobileXiongtu,
            "The separate overseas and mobile Sun Jun entries and their exact skills are available in the normal classic roster.");

        CheckEdition(Overseas, OverseasXiongtu, drawCount: 2, repeatBeforeRearming: 0);
        CheckEdition(Mobile, MobileXiongtu, drawCount: 1, repeatBeforeRearming: 1);
    }

    public static void TestServerXiongtuKeepsOneUsePerPhaseCold()
    {
        var classic = StandardContentRegistry.CreateWithClassicGenerals();
        Require(classic.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(TestServer) &&
            classic.Generals[TestServer] is { CharacterId: "character:sun-jun", BaseHp: 3, FactionId: "wu" } general &&
            general.SkillIds.SequenceEqual([TestXiongtu, "mobile:shi-xianshuai"]),
            "The June test server entry shares mobile Xianshuai and has its own fixed-limit Xiongtu.");
        CheckEdition(TestServer, TestXiongtu, drawCount: 0, repeatBeforeRearming: 0);
    }

    private static void CheckEdition(string general, string skill, int drawCount, int repeatBeforeRearming)
    {
        var stock = Enumerable.Range(0, 36)
            .Select(index => new ContentDeckPhysicalCard("standard:peach", Suit.Heart, index % 13 + 1)).ToArray();
        var (probe, _) = Start(general, stock);
        var slashes = probe.CreateSnapshot(Owner).Players[Owner].Hand.Take(3).Select(card => card.Id).ToArray();
        Suit[] suits = [Suit.Club, Suit.Diamond, Suit.Spade];
        for (var i = 0; i < slashes.Length; i++)
            stock[slashes[i] - 1] = new("standard:slash", suits[i], 6);

        var (game, registry) = Start(general, stock);
        ActivateXiongtu();
        Reach(game, prompt => HasBranch(prompt, "hand"));
        Answer(game, choice => Branch(choice) == "hand");
        Reach(game, prompt => HasBranch(prompt, "damage"));
        RestoreCold();
        var damageBranchMovementStart = game.CardMovements.Count;
        Answer(game, choice => Branch(choice) == "damage");
        for (var i = 0; i < 4; i++)
        {
            Reach(game, prompt => HasBranch(prompt, "cost"));
            Answer(game, choice => Branch(choice) == "cost" && !choice.Cards.Any(slashes.Contains));
        }

        Settle(game);
        Require(Facts<DamageAppliedEvent>(game).Single() is { SourceSeat: Owner, TargetSeat: Target, Amount: 1, SourceCardUseResolutionId: null } &&
            RewardDrawsSince(damageBranchMovementStart) == 0 && !CanUseXiongtu(),
            "The native Xiongtu damage pays its original branch but does not award a draw or reset the phase quota.");

        PlaySlash(0, drawCount);
        if (skill == TestXiongtu)
            VerifyFixedLimit(used: 1);
        else
            Require(CanUseXiongtu(), "The first qualifying damage opens a second Xiongtu activation in the same phase.");
        RestoreCold();
        PlaySlash(1, repeatBeforeRearming);
        if (skill == TestXiongtu)
        {
            VerifyFixedLimit(used: 1);
            var revision = game.Revision;
            var rejected = game.Submit(new UseProgramSkillCommand(Owner, skill, "show-hand", [], [Target], revision, P(game)!.PromptId));
            Require(!rejected.Accepted && game.Revision == revision,
                "A second activation is rejected even after two real Slash damage events.");
            for (var seat = 0; seat < game.PlayerCount; seat++)
            {
                Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
                Reach(game, prompt => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == (seat + 1) % game.PlayerCount);
            }
            RestoreCold();
            VerifyFixedLimit(used: 0);
        }
        ActivateXiongtu();
        Reach(game, prompt => HasBranch(prompt, "hand"));
        Answer(game, choice => Branch(choice) == "hand");
        Reach(game, prompt => HasBranch(prompt, "discard"));
        Answer(game, choice => Branch(choice) == "discard");
        Settle(game);
        PlaySlash(2, drawCount);
        if (skill == TestXiongtu)
            VerifyFixedLimit(used: 1);
        else
            Require(!CanUseXiongtu(), "The second Xiongtu consumes the widened quota even when it arms a fresh qualifying draw.");
        RestoreCold();
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        void VerifyFixedLimit(int used)
        {
            var state = game.CreateSnapshot(Owner).Players[Owner].SkillRuntimeStates!.Single(item => item.SkillId == skill);
            var progress = state.PublicRuleStates!;
            Require(progress.Single(item => item.StateId == "show-hand") is { Value: 1, Scope: SkillUsageScope.Phase } limit &&
                limit.Used == used && CanUseXiongtu() == (used == 0) &&
                progress.Any(item => item.StateId == "xiongtu-cost") && progress.All(item => item.StateId != "xiongtu-armed") &&
                state.BooleanStates is not { Count: > 0 } && !Facts<ShiSunJunBenefitIssuedEvent>(game).Any(),
                "The test edition exposes its cost and one actual Play use with no pending reward or damage bonus.");
        }

        void PlaySlash(int index, int expectedDraw)
        {
            var card = slashes[index];
            var movementStart = game.CardMovements.Count;
            var action = game.GetLegalActions(Owner).Single(a => a.Kind == LegalActionKind.Slash && a.CardId == card &&
                a.ConversionSource is null && a.TargetSeats.SequenceEqual([Target]));
            Accept(game, new PlayCardCommand(Owner, card, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
            Reach(game, prompt => prompt is { Kind: DecisionKind.RespondDodge, PlayerSeat: Target } or { Kind: DecisionKind.PlayCard, PlayerSeat: Owner });
            if (P(game)!.Kind == DecisionKind.RespondDodge)
                Answer(game, choice => choice.Cards.Count == 0);
            Settle(game);

            var slashUse = Facts<CardUseFinishedEvent>(game).Single(e => e.CardId == card);
            var handUse = Facts<ShiSunJunHandUseEvent>(game).Single(e => e.UseId == slashUse.ResolutionId);
            Require(Facts<DamageAppliedEvent>(game).Any(e => e is { SourceSeat: Owner, TargetSeat: Target, Amount: 1 } &&
                        e.SourceCardUseResolutionId == slashUse.ResolutionId) &&
                    handUse is { First: true, Exempt: true } && handUse.Suit == suits[index] &&
                    RewardDrawsSince(movementStart) == expectedDraw,
                $"Native Slash {index + 1} first uses its suit through Xianshuai and applies damage with exactly {expectedDraw} physical reward draws.");
        }

        int RewardDrawsSince(int movementStart) => game.CardMovements.Skip(movementStart)
            .Count(movement => movement.From == CardLocation.DrawPile && movement.To == CardLocation.Hand(Owner));

        bool CanUseXiongtu() => game.GetLegalActions(Owner).Any(a => a.ProgramSkillId == skill &&
            a.ProgramActivationId == "show-hand" && a.SelectableTargetSeats.Contains(Target));

        void ActivateXiongtu()
        {
            Require(CanUseXiongtu(), "The exact edition publishes the current Xiongtu action.");
            Accept(game, new UseProgramSkillCommand(Owner, skill, "show-hand", [], [Target], game.Revision, P(game)!.PromptId));
        }

        void RestoreCold()
        {
            var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
            AssertSame(game, restored);
            game = restored;
        }
    }

    private static string? Branch(PromptChoice choice) => choice.Parameters.GetValueOrDefault("branch");
    private static bool HasBranch(PendingDecision prompt, string branch) => prompt.Choices.Any(choice => Branch(choice) == branch);
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(e => e.Payload).OfType<T>();
    private static void AssertSame(GameEngine expected, GameEngine actual) => Require(
        expected.CardMovements.SequenceEqual(actual.CardMovements) && Enumerable.Range(0, expected.PlayerCount).All(seat =>
            SnapshotJson.Serialize(expected.CreateSnapshot(seat)) == SnapshotJson.Serialize(actual.CreateSnapshot(seat))),
        "Cold restore and accepted-command replay reproduce the original physical movements and every seat's view.");

    private static (GameEngine Game, ContentRegistry Registry) Start(string general, ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(general, stock));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = Owner,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            var chosen = selection.PlayerSeat == Owner ? general : Peers[selection.PlayerSeat - 1];
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, chosen, game.Revision, selection.PromptId));
            Reach(game, _ => true);
        }
        Settle(game);
        return (game, registry);
    }

    private sealed class Fixture(string general, ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-overseas-shi-sun-jun", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            if (general == TestServer)
                CharacterFixtureContent.Register(builder, general, Mobile);
            else
                CharacterFixtureContent.Register(builder, general);
            foreach (var peer in Peers)
                builder.AddGeneral(new(peer, peer, "", "standard:none", "qun", 6));
            builder.AddDeck(new(Deck, "凶图回归牌堆", InitialHandSize: 7, DrawPerTurn: 0, Cards: []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "凶图回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: [general, .. Peers]));
        }
    }
}
