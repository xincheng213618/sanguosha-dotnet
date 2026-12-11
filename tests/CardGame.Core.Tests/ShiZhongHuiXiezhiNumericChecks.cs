using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using static BoundaryLiDianChecks;

internal static class ShiZhongHuiXiezhiNumericChecks
{
    private const string MobileHero = "mobile:shi-zhong-hui", SpringAutumnHero = "card:spring-autumn-shi-zhong-hui";
    private const string SpringAutumnXiezhi = "card:spring-autumn-shi-xiezhi", SpringAutumnSizi = "card:spring-autumn-shi-sizi";
    private const string Driver = "fixture:xiezhi-health";
    private const string Peer = "fixture:xiezhi-peer", Deck = "fixture:xiezhi-deck";

    internal static void OneOverflowFundsTwoSlashesAndARealHandLimitCold() =>
        CheckNumericLimits(MobileHero, expectedBonus: 1);

    internal static void OverflowFromPartialChargeUsesFullHealthChangeForBothLimitsCold()
    {
        var registered = StandardContentRegistry.CreateWithClassicGenerals();
        Require(registered.Generals[SpringAutumnHero] is { FactionId: "wei", BaseHp: 4 } edition &&
            edition.SkillIds.Contains(SpringAutumnXiezhi) &&
            registered.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(SpringAutumnHero),
            "The Spring Autumn Zhong Hui has a separate Xiezhi and is selectable in the eight-player pool.");

        CheckNumericLimits(SpringAutumnHero, expectedBonus: 3);
    }

    private static void CheckNumericLimits(string hero, int expectedBonus)
    {
        var springAutumn = hero == SpringAutumnHero;
        var slashLimit = 1 + expectedBonus;
        var handLimit = 4 + expectedBonus;
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture(hero));
        ShanheStartingCard[] opening = [new(CardKind.Slash, Suit.Spade, 3), new(CardKind.Slash, Suit.Club, 4),
            new(CardKind.Slash, Suit.Heart, 5), new(CardKind.Dodge, Suit.Heart, 6), new(CardKind.Dodge, Suit.Club, 7)];
        if (springAutumn)
            opening = [..opening, new(CardKind.Slash, Suit.Diamond, 8), new(CardKind.Slash, Suit.Spade, 9),
                new(CardKind.Dodge, Suit.Heart, 10), new(CardKind.Dodge, Suit.Club, 11)];
        var setup = new ShanheBattleSetup(617, 1, "xiezhi-overflow-numeric", hero, 4, 0, 0, 0, 0,
            [Driver], opening, [], [new(Peer) { StartingHand = [] }], [], new string('a', 64));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 2, HumanSeat = 0, HumanRole = null, HumanTeamId = ShanheBattleSetup.PlayerTeamId,
            ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup, UseInteractiveSetup = false,
            UseInteractiveDiscard = true, AdvanceAfterHumanCommands = false, MaxTurns = 3
        }, content);
        Accept(game, new StartGameCommand());
        Settle(game);
        var turn = Facts<TurnStartedEvent>(game).Single().TurnNumber;
        var slashes = game.CreateSnapshot(0).Players[0].Hand.Where(card => card.Kind == CardKind.Slash).Select(card => card.Id).ToArray();
        var start = game.CreateSnapshot(0).Players[0];
        Require(slashes.Length == slashLimit + 1 && start.GeneralId == hero && start.Hp == 4 &&
            start.HandCount == handLimit + slashLimit,
            "The chosen Zhong Hui begins with enough physical Slashes to exceed the expected cap.");

        if (springAutumn)
        {
            Accept(game, new UseProgramSkillCommand(0, SpringAutumnSizi, "burn-charge", [], [], game.Revision, P(game)!.PromptId));
            Reach(game, prompt => prompt.SkillPrompt?.SkillId == SpringAutumnSizi);
            Require(P(game)!.Choices.Select(choice => choice.Parameters.GetValueOrDefault("count")).SequenceEqual(["1", "2", "3", "4"]),
                "Spring Autumn Sizi publishes all four opening charge points on its first own Play phase.");
            Answer(game, choice => choice.Parameters.GetValueOrDefault("count") == "4");
            Settle(game);
            Require(Facts<ShiZhHuiSiziActivatedEvent>(game).Single() is { Source.SkillId: SpringAutumnSizi, Consumed: 4 } &&
                ReadChargeChanges().Last() == 0,
                "A native Sizi activation spends the four starting charges before the health changes.");
        }
        var previousChargeChanges = ReadChargeChanges().Count();

        UseHealth("lose");
        Require(Facts<ProgramSkillHpLostEvent>(game).Single() is { SkillId: Driver, TargetSeat: 0, Amount: 3, RemainingHp: 1 } &&
            !Facts<ShiZhHuiXiezhiOverflowEvent>(game).Any() && !Facts<ShiZhHuiWeightedXiezhiOverflowEvent>(game).Any(),
            "The original loss of three HP fills only three charge points and issues no bonus.");
        UseHealth("recover");
        var legacyOverflows = Facts<ShiZhHuiXiezhiOverflowEvent>(game).ToArray();
        var weightedOverflows = Facts<ShiZhHuiWeightedXiezhiOverflowEvent>(game).ToArray();
        var matchingOverflow = springAutumn
            ? legacyOverflows.Length == 0 && weightedOverflows is
                [{ Source: { SkillId: SpringAutumnXiezhi, OwnerSeat: 0 }, HpChangeId: > 0, Excess: 2, Amount: 3, Total: 3 }]
            : weightedOverflows.Length == 0 && legacyOverflows is [{ OwnerSeat: 0, Excess: 2, Total: 1 }];
        Require(Facts<RecoveryAppliedEvent>(game).Single() == new RecoveryAppliedEvent(0, 0, 3, 4) &&
            matchingOverflow &&
            ReadChargeChanges().Skip(previousChargeChanges).SequenceEqual([3, 4]),
            "Recovering three real HP from partial charge overflows by two and grants the selected edition's bonus.");

        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        RequireSameReplay(game, restored);
        game = restored;
        foreach (var id in slashes.Take(slashLimit))
        {
            Require(game.GetLegalActions(0).Any(action => action.CardId == id && action.Kind == LegalActionKind.Slash &&
                action.ConversionSource is null && action.TargetSeats.SequenceEqual([1])), "The next physical Slash has an ordinary legal action.");
            Accept(game, new PlayCardCommand(0, id, [1], game.Revision, P(game)!.PromptId, CardKind.Slash));
            Settle(game);
            var use = Facts<CardUseDeclaredEvent>(game).Single(fact => fact.SourceSeat == 0 && fact.CardId == id);
            Require(game.CardMovements.Count(move => move.CardId == id && move.From == CardLocation.Hand(0) &&
                move.To == CardLocation.Processing && move.Reason == CardMoveReasons.Use) == 1 &&
                Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == use.ResolutionId && fact.CardId == id && fact.CardKind == CardKind.Slash) == 1,
                "Each allowed physical Slash pays its original entity and completes in the native use.");
        }

        var held = game.CreateSnapshot(0).Players[0].Hand.Select(card => card.Id).Order().ToArray();
        var revision = game.Revision;
        var movementCount = game.CardMovements.Count;
        var extraSlash = slashes[slashLimit];
        var rejected = game.Submit(new PlayCardCommand(0, extraSlash, [1], revision, P(game)!.PromptId, CardKind.Slash));
        Require(!rejected.Accepted && game.Revision == revision && game.CardMovements.Count == movementCount &&
            held.Length == handLimit && held.Contains(extraSlash) && !game.GetLegalActions(0).Any(action => action.CardId == extraSlash) &&
            Facts<CardUseDebitRecordedEvent>(game).Count(fact => fact.Debit is { ActorSeat: 0, Query: SkillRuleQuery.SlashLimit, Phase: TurnPhase.Play } &&
                fact.Debit.TurnNumber == turn) == slashLimit, "The extra Slash is rejected without paying its physical material.");

        Accept(game, new EndPlayPhaseCommand(0, game.Revision, P(game)!.PromptId));
        bool TurnEnded() => Facts<TurnEndedEvent>(game).Contains(new(turn, 0));
        for (var step = 0; step < 35 && !TurnEnded() && P(game) is not { PlayerSeat: 0, Kind: DecisionKind.DiscardCards }; step++)
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        var hand = game.CreateSnapshot(0).Players[0];
        Require(TurnEnded() && Facts<PhaseChangedEvent>(game).Any(fact => fact is { ActorSeat: 0, Phase: TurnPhase.Discard }) &&
            held.All(id => hand.Hand.Any(card => card.Id == id)) &&
            !game.CardMovements.Skip(movementCount).Any(move => move.From == CardLocation.Hand(0) && move.Reason == CardMoveReasons.HandLimitDiscard) &&
            Facts<ShiZhHuiXiezhiOverflowEvent>(game).SequenceEqual(legacyOverflows) &&
            Facts<ShiZhHuiWeightedXiezhiOverflowEvent>(game).Take(weightedOverflows.Length).SequenceEqual(weightedOverflows),
            "The actual Discard at four HP keeps the precise hand size funded by the original overflow.");
        if (!springAutumn)
            Require(hand.Hp == 4 && hand.Hand.Count == handLimit && !Facts<ShiZhHuiSiziActivatedEvent>(game).Any(),
                "The mobile comparison reaches the original hand size without Sizi ending effects.");

        RequireSameReplay(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, content));

        IEnumerable<int> ReadChargeChanges() => Facts<PlayerMarkerChangedEvent>(game)
            .Where(fact => fact is { PlayerSeat: 0, Marker: PlayerMarkerKind.ShiZhHuiCharge })
            .Select(fact => fact.Count);

        void UseHealth(string activation)
        {
            Accept(game, new UseProgramSkillCommand(0, Driver, activation, [], [], game.Revision, P(game)!.PromptId));
            Settle(game);
        }
    }

    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>();

    private static void RequireSameReplay(GameEngine game, GameEngine replay) =>
        Require(game.CardMovements.SequenceEqual(replay.CardMovements) && Facts<ShiZhHuiXiezhiOverflowEvent>(game).SequenceEqual(Facts<ShiZhHuiXiezhiOverflowEvent>(replay)) &&
            Facts<ShiZhHuiWeightedXiezhiOverflowEvent>(game).SequenceEqual(Facts<ShiZhHuiWeightedXiezhiOverflowEvent>(replay)) &&
            Enumerable.Range(0, game.PlayerCount).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(replay.CreateSnapshot(seat))),
            "Replay reproduces the original overflow, its physical effects and each seat's state.");

    private sealed class Fixture(string hero) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-shi-zhong-hui-xiezhi-numeric", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, hero);
            var catalog = SkillProgramCatalog.Load($$"""
                {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[{"id":"{{Driver}}","revision":1,"activations":[
                  {"id":"lose","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,"targetKind":"anyLiving","usesPerTurn":1,
                   "effects":[{"op":"loseHp","target":"owner","amount":3}]},
                  {"id":"recover","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,"targetKind":"anyLiving","usesPerTurn":1,
                   "effects":[{"op":"recover","target":"owner","amount":3}]}]}]}
                """, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object> { [Driver] = new { name = "实变体力", description = "失去或回复3点体力。" } } }));
            builder.AddSkill(new(Driver, catalog.Presentations[Driver].Name, catalog.Presentations[Driver].Description)
                { Program = catalog.Programs[Driver], ProgramPresentation = catalog.Presentations[Driver] });
            builder.AddGeneral(new(Peer, "无技能同桌", "supporter", "standard:none", "wei", hero == SpringAutumnHero ? 10 : 6));
            builder.AddDeck(new(Deck, "挟志固定实体", 0, 2, [])
            { PhysicalCards = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Club, 7), 24).ToArray() });
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "挟志溢出", 2, 2, new Dictionary<string, int>(), Deck,
                GeneralPoolIds: [hero, Peer], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 1, [ShanheBattleSetup.EnemyTeamId] = 1 }));
        }
    }
}
