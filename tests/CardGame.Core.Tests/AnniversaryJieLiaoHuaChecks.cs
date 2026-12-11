using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using static BoundaryLiDianChecks;

internal static class AnniversaryJieLiaoHuaChecks
{
    private const string Hero = "card:anniversary-jie-liao-hua";
    private const string Dangxian = "card:anniversary-jie-dangxian";
    private const string Fuli = "card:anniversary-jie-fuli";
    private const string SeedDiscard = "fixture:jieliao-hua-seed";
    private const string Driver = "fixture:jieliao-hua-fatal";
    private const string WeiPeer = "fixture:jieliao-hua-wei";
    private const string WuPeer = "fixture:jieliao-hua-wu";
    private const string Deck = "fixture:jieliao-hua-deck";
    private const int Owner = 0;

    internal static void FuliMakesOnlyTheExtraPlayPaymentOptionalCold()
    {
        var (game, content) = Start();
        var turn = game.CreateSnapshot(Owner).TurnNumber;
        var seeded = game.CardMovements.Where(move => move.CardKind == CardKind.Slash &&
            move.From == CardLocation.Hand(Owner) && move.To == CardLocation.DiscardPile).ToArray();
        var gained = SlashGains(game).Single();
        var loss = Facts<ProgramSkillHpLostEvent>(game).Single(item => item.SkillId == Dangxian);
        var extraPlay = game.Events.Single(entry => entry.Payload is ProgramPhaseScheduledEvent
            { SkillId: Dangxian, OwnerSeat: Owner, Phase: TurnPhase.Play, Started: true });
        var phaseEntered = game.Events.Single(entry => entry.Payload is PhaseChangedEvent { Phase: TurnPhase.Play, ActorSeat: Owner });
        var lossEvent = game.Events.Single(entry => entry.Payload is ProgramSkillHpLostEvent item && item == loss);
        var gainEvent = game.Events.Single(entry => entry.Payload is CardMovedEvent move && move.CardId == gained.CardId &&
            move.From == gained.From && move.To == gained.To);
        Require(seeded.Length == 2 && seeded.Any(move => move.CardId == gained.CardId && move.Sequence < gained.Sequence) &&
            loss is { TargetSeat: Owner, Amount: 1, RemainingHp: 1 } && extraPlay.Sequence < phaseEntered.Sequence &&
            phaseEntered.Sequence < lossEvent.Sequence && lossEvent.Sequence < gainEvent.Sequence &&
            View(game) is { Hp: 1, HandCount: 1, IsFaceDown: false },
            "The first actual extra Play starts, pays one mandatory HP and acquires an original discarded Slash in that order.");
        var nextSlash = seeded.Single(move => move.CardId != gained.CardId).CardId;

        game = Cold(game, content);
        EndPlay(game);
        Settle(game);
        Require(game.CreateSnapshot(Owner).TurnNumber == turn && View(game).Hp == 1 && SlashGains(game).Length == 1 &&
            Facts<PhaseChangedEvent>(game).Count(item => item is { Phase: TurnPhase.Play, ActorSeat: Owner }) == 2,
            "The normal Play phase still follows in the same turn without another payment.");

        Accept(game, new UseProgramSkillCommand(Owner, Driver, "lose-one-hp", [], [], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { Kind: DecisionKind.RescueDying, PlayerSeat: Owner });
        Require(View(game) is { Hp: 0, HandCount: 1, IsFaceDown: false } && P(game)!.Choices.Any(IsFuli),
            "The genuine self-dying window offers the limited Fuli before any recovery or draw.");
        game = Cold(game, content);
        Answer(game, IsFuli);
        Settle(game);
        var rescue = Facts<ProgramBindingResolvedEvent>(game).Single(item => item.SkillId == Fuli && item.BindingId == "dying");
        Require(rescue is { OwnerSeat: Owner, Window: SkillProgramTriggerWindow.SelfDyingResponse, Activated: true, Completed: true } &&
            Facts<DyingResolvedEvent>(game).Count(item => item.VictimSeat == Owner && item.Survived) == 1 &&
            View(game) is { Hp: 3, HandCount: 3, IsFaceDown: true } &&
            View(game).Hand.Any(card => card.Id == gained.CardId) && Location(game, nextSlash) == CardLocation.DiscardPile,
            "Fuli survives Dying, fills health and hand to three living factions, and turns the owner face down.");

        AdvanceToOptionalPayment(game);
        var optionalTurn = game.CreateSnapshot(Owner).TurnNumber;
        Require(optionalTurn == turn + 2 * game.PlayerCount &&
            View(game) is { Hp: 3, HandCount: 3, IsFaceDown: false } &&
            Facts<ProgramPhaseScheduledEvent>(game).Count(item => item is { SkillId: Dangxian, Started: true }) == 2 &&
            Facts<PhaseChangedEvent>(game).Count(item => item is { Phase: TurnPhase.Play, ActorSeat: Owner }) == 3 &&
            Facts<ProgramSkillHpLostEvent>(game).Count(item => item.SkillId == Dangxian) == 1 && SlashGains(game).Length == 1 &&
            P(game)!.Choices.Any(choice => ProgramAction(choice) == "skip"),
            "The face-down turn ends without Dangxian, then the first playable turn already starts its extra Play before offering payment.");

        var declined = Cold(game, content);
        Skip(declined);
        Settle(declined);
        Require(declined.CreateSnapshot(Owner).TurnNumber == optionalTurn && View(declined) is { Hp: 3, HandCount: 3 } &&
            SlashGains(declined).Length == 1 && Location(declined, nextSlash) == CardLocation.DiscardPile &&
            Facts<ProgramPhaseScheduledEvent>(declined).Count(item => item is { SkillId: Dangxian, Started: true }) == 2,
            "Declining keeps the same extra Play and leaves both HP and the original discard unchanged.");

        game = Cold(game, content);
        Activate(game);
        Settle(game);
        var lastGain = SlashGains(game)[^1];
        Require(game.CreateSnapshot(Owner).TurnNumber == optionalTurn && View(game) is { Hp: 2, HandCount: 4 } &&
            Facts<ProgramSkillHpLostEvent>(game).Count(item => item.SkillId == Dangxian) == 2 &&
            SlashGains(game).Length == 2 && lastGain.CardId == nextSlash && lastGain.TurnNumber == optionalTurn &&
            Facts<ProgramBindingResolvedEvent>(game).Count(item => item.SkillId == Dangxian &&
                item.BindingId == "pay-optional" && item.Activated && item.Completed) == 1 &&
            Facts<ProgramPhaseScheduledEvent>(game).Count(item => item is { SkillId: Dangxian, Started: true }) == 2,
            "Accepting pays one HP and takes the remaining real Slash once without starting an additional phase.");
        _ = Cold(game, content);
        _ = Cold(declined, content);
    }

    internal static void MandatoryDangxianResumesAfterFuliWithoutRepayingCold()
    {
        var (game, content) = Start(startingHp: 1);
        var turn = game.State.TurnNumber;
        var payment = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Dangxian);
        var dying = game.ResolutionStack.OfType<DyingFrame>().Single();
        var discardedSlashes = game.CardMovements.Where(move => move.CardKind == CardKind.Slash &&
            move.From == CardLocation.Hand(Owner) && move.To == CardLocation.DiscardPile).ToArray();
        Require(payment.TriggerId == "pay" && dying.ParentFrameId == payment.Id && dying.VictimSeat == Owner &&
            View(game) is { Hp: 0, HandCount: 0, IsFaceDown: false } && P(game)!.Choices.Any(IsFuli) &&
            Facts<ProgramSkillHpLostEvent>(game).Single(item => item.SkillId == Dangxian) is
                { TargetSeat: Owner, Amount: 1, RemainingHp: 0 } &&
            discardedSlashes.Length == 2 && SlashGains(game).Length == 0,
            "The original mandatory payment enters native Dying before it can obtain either discarded Slash.");

        game = Cold(game, content);
        Answer(game, IsFuli);
        Settle(game);
        var gain = SlashGains(game).Single();
        var draws = game.CardMovements.Where(move => move.Reason.Value == "program.frozen-faction-recovery.draw").ToArray();
        Require(game.State.TurnNumber == turn && View(game) is { Hp: 3, HandCount: 4, IsFaceDown: true } &&
            Facts<DyingResolvedEvent>(game).Count(item => item.ResolutionId == dying.Id && item.Survived) == 1 &&
            draws.Length == 3 && draws.All(move => move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(Owner) &&
                move.Sequence < gain.Sequence) && discardedSlashes.Any(move => move.CardId == gain.CardId) &&
            Facts<ProgramBindingResolvedEvent>(game).Count(item => item.SkillId == Dangxian && item.BindingId == "pay" &&
                item.Activated && item.Completed) == 1 &&
            !Facts<ProgramBindingResolvedEvent>(game).Any(item => item.SkillId == Dangxian && item.BindingId == "pay-optional") &&
            Facts<ProgramSkillHpLostEvent>(game).Count(item => item.SkillId == Dangxian) == 1 &&
            Facts<PhaseChangedEvent>(game).Count(item => item is { Phase: TurnPhase.Play, ActorSeat: Owner }) == 1,
            "Fuli fills the hand and flips first. The paid Dangxian then acquires a Slash and returns to the same extra Play once.");
        _ = Cold(game, content);
    }

    private static void AdvanceToOptionalPayment(GameEngine game)
    {
        for (var step = 0; step < 220; step++)
        {
            var prompt = P(game);
            if (prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Dangxian } &&
                prompt.Choices.Any(choice => ProgramAction(choice) == "activate"))
                return;
            if (prompt is { PlayerSeat: Owner, Kind: DecisionKind.PlayCard })
            {
                EndPlay(game);
                continue;
            }

            Require(prompt?.PlayerSeat != Owner && game.State.Winner == Winner.None,
                "The quiet table reaches the next playable owner turn without any intervening human prompt.");
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        }

        throw new InvalidOperationException("The next playable owner turn must offer modified Dangxian within the bounded command sequence.");
    }

    private static bool IsFuli(PromptChoice choice) => choice.Parameters.GetValueOrDefault("response") == "program-trigger" &&
        choice.Parameters.GetValueOrDefault("skill-id") == Fuli;
    private static string? ProgramAction(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action");
    private static void EndPlay(GameEngine game) => Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, P(game)!.PromptId));
    private static PlayerSnapshot View(GameEngine game) => game.CreateSnapshot(Owner).Players[Owner];
    private static CardLocation Location(GameEngine game, int cardId) =>
        game.CreateCardZoneDiagnostics().Single(card => card.CardId == cardId).Location;
    private static CardMovementRecord[] SlashGains(GameEngine game) => game.CardMovements.Where(move =>
        move.CardKind == CardKind.Slash && move.From == CardLocation.DiscardPile && move.To == CardLocation.Hand(Owner)).ToArray();
    private static IEnumerable<T> Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(item => item.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(restored.CreateSnapshot(seat))),
            "Cold replay keeps the extra phases, recovery, and all seat projections unchanged.");
        return restored;
    }

    private static (GameEngine Game, ContentRegistry Content) Start(int startingHp = 2)
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var setup = new ShanheBattleSetup(52, 1, "anniversary-jie-liao-hua", Hero, startingHp, 0, 0, 0, 0, [SeedDiscard, Driver],
            [new(CardKind.Slash, Suit.Heart, 7), new(CardKind.Slash, Suit.Spade, 8)], [],
            [new(WeiPeer, Hp: 4) { StartingHand = [] }, new(WuPeer, Hp: 4) { StartingHand = [] }],
            [new(WeiPeer, Hp: 4) { StartingHand = [] }], new string('e', 64));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = Owner, HumanRole = null,
            HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId,
            ShanheBattle = setup, UseInteractiveSetup = false, ConfirmOpeningHand = false,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 12
        }, content);
        Accept(game, new StartGameCommand());
        Reach(game, prompt => prompt.PlayerSeat == Owner &&
            prompt.Kind == (startingHp == 1 ? DecisionKind.RescueDying : DecisionKind.PlayCard));
        return (game, content);
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-jie-liao-hua", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            var rules = $$"""
                {"skills":[
                  {"id":"{{SeedDiscard}}","revision":1,"triggers":[{"id":"discard-opening-hand","window":"gameStarting",
                    "subject":"owner","optional":false,"effects":[{"op":"discardOwnedZoneCards","target":"owner","zones":["hand"]}]}]},
                  {"id":"{{Driver}}","revision":1,"activations":[{"id":"lose-one-hp","minCards":0,"maxCards":0,
                    "minTargets":0,"maxTargets":0,"targetKind":"anyLiving","usesPerTurn":null,
                    "effects":[{"op":"loseHp","target":"owner","amount":1}]}]}
                ]}
                """;
            var presentation = JsonSerializer.Serialize(new
            {
                schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                skills = new Dictionary<string, object>
                {
                    [SeedDiscard] = new { name = "当先弃牌准备", description = "开局弃置实体手牌。" },
                    [Driver] = new { name = "伏枥濒死准备", description = "令当前出牌阶段角色失去一点体力。" }
                }
            });
            var catalog = SkillProgramCatalog.LoadCurrent(rules, presentation);
            foreach (var (id, program) in catalog.Programs)
                builder.AddSkill(new(id, catalog.Presentations[id].Name, catalog.Presentations[id].Description)
                    { Program = program, ProgramPresentation = catalog.Presentations[id] });
            builder.AddGeneral(new(WeiPeer, "魏势力角色", "supporter", "standard:none", "wei", 4));
            builder.AddGeneral(new(WuPeer, "吴势力角色", "supporter", "standard:none", "wu", 4));
            builder.AddDeck(new(Deck, "当先伏枥回归牌堆", 0, 0, [])
            {
                PhysicalCards = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Club, 2), 24).ToArray()
            });
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "界廖化当先与伏枥", 4, 4, new Dictionary<string, int>(), Deck,
                GeneralPoolIds: [Hero, WeiPeer, WuPeer], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 2, [ShanheBattleSetup.EnemyTeamId] = 2 }));
        }
    }
}
