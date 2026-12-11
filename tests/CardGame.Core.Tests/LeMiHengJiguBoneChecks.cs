using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class LeMiHengJiguBoneChecks
{
    private const string WeiYan = "happy:shen-wei-yan", Gujing = "happy:gujing", MiHeng = "le:mi-heng", Jigu = "le:jigu";
    private const string BoneSource = "fixture:jigu-gujing", FirstPeer = "fixture:jigu-first-peer", SecondPeer = "fixture:jigu-second-peer";
    private const string Watch = "fixture:jigu-native-draw", DrawReason = "skill-program.mi-heng.jigu.draw";
    private const string Mode = "identity:classic-jigu-bone", Deck = "fixture:jigu-bone-deck";
    private const int SourceSeat = 0, MiHengSeat = 1;
    private static readonly string[] Generals = [BoneSource, MiHeng, FirstPeer, SecondPeer];

    public static void JiguCountsArmorBoneAndDrawsFourCold()
    {
        var stock = Enumerable.Range(0, 32).Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Club, index % 13 + 1)).ToArray();
        var opening = Start(stock).Game;
        var openerDraw = OpeningDraws(opening);
        Require(openerDraw.Length == 2, "The first turn must deal two physical draws in addition to the one-card starting hand.");
        var bone = openerDraw[0];
        var slash = openerDraw[1];
        stock[slash - 1] = new("standard:slash", Suit.Club, 7);
        var (game, registry) = Start(stock);
        Require(OpeningDraws(game).SequenceEqual(openerDraw) && game.CreateSnapshot(SourceSeat).Players[SourceSeat].Hand.Any(card =>
            card.Id == slash && card.Kind == CardKind.Slash), "Both physical materials come from the opening actor's actual two-card Draw.");
        var initial = game.CreateSnapshot(MiHengSeat).Players[MiHengSeat].Hand.Single();
        Require(initial is { Kind: CardKind.Dodge, SkillMarkLabel: "激鼓" }, "The stock game-start binding marked exactly Mi Heng's sole original hand card.");
        Accept(game, new UseProgramSkillCommand(SourceSeat, Gujing, "bone-path", [], [MiHengSeat], game.Revision, P(game)!.PromptId));
        foreach (var option in new[] { $"card:{bone}", "slot:Armor", "finish" })
        {
            Reach(game, prompt => prompt.SkillPrompt?.SkillId == Gujing &&
                prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option") == option));
            Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option);
        }
        Settle(game);
        Require(Events<HappyWeiYanBonePlacedEvent>(game).Single() is { Holder: MiHengSeat, Slot: EquipmentSlot.Armor } &&
            game.CreateSnapshot(SourceSeat).Players[MiHengSeat].Equipment is [{ Id: var id, Kind: CardKind.Dodge, IsBone: true }] && id == bone,
            "Stock Gujing actually puts the original non-equipment Dodge into Mi Heng's Armor slot.");
        AssertBoneAndMarkedHand(game, bone, initial.Id, expectedHandCount: 1);

        var attack = game.GetLegalActions(SourceSeat).Single(action => action.Kind == LegalActionKind.Slash && action.CardId == slash &&
            action.ConversionSource is null && action.TargetSeats.SequenceEqual([MiHengSeat]));
        Accept(game, new PlayCardCommand(SourceSeat, slash, attack.TargetSeats, game.Revision, P(game)!.PromptId, attack.PlayedCardKind));
        Reach(game, prompt => prompt is { PlayerSeat: MiHengSeat, Kind: DecisionKind.RespondDodge });
        var declaration = Events<CardUseDeclaredEvent>(game).Single(fact => fact.CardId == slash && fact.SourceSeat == SourceSeat);
        Require(P(game)!.Choices.Any(choice => choice.Cards.SequenceEqual([initial.Id])), "Mi Heng could pay the original marked Dodge, but may retain it by taking actual damage.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "take-damage");
        Reach(game, prompt => prompt is { PlayerSeat: MiHengSeat, SkillPrompt.SkillId: Watch });

        var paid = Events<JiguActivationPaidEvent>(game).Single();
        var native = AssertPendingDraw(game);
        Require(Events<DamageAppliedEvent>(game).Single() is { SourceSeat: SourceSeat, TargetSeat: MiHengSeat, Amount: 1 } &&
            game.ResolutionStack.OfType<DamageTriggerWindowFrame>().Any(frame => frame.Id == paid.DamageWindowId && frame.ParentFrameId == paid.DamageFrameId),
            "The actual Slash damage owns the one paid Jigu activation while its draw is pending.");
        game = Cold(game, registry);
        Require(AssertPendingDraw(game) == native, "The original paid draw request and its exact pending native observer survive cold replay.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        Settle(game);

        var delivered = game.CardMovements.Where(move => move.Reason.Value == DrawReason).ToArray();
        Require(delivered.Length == 4 && delivered.Select(move => move.CardId).Distinct().Count() == 4 && delivered.All(move =>
                move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(MiHengSeat)) &&
            Events<JiguActivationPaidEvent>(game).Single() == paid &&
            Events<NativeDrawAttemptDecidedEvent>(game).Count(fact => fact.AttemptFrameId == native.Id && fact.ParentFrameId == paid.FrameId &&
                fact.RecipientSeat == MiHengSeat && fact.RequestedCount == 4 && !fact.Replaced) == 1 &&
            Events<JiguDrawReturnedEvent>(game).Single() is { ActualCount: 4, ReplacementCount: 0 } returned &&
                returned.FrameId == paid.FrameId && returned.AttemptId == native.Id &&
            Events<JiguCompletedEvent>(game).Single() == new JiguCompletedEvent(paid.FrameId, paid.DamageFrameId) &&
            Events<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == declaration.ResolutionId) == 1,
            "The same Jigu pays four physical draw cards once and returns to the same Slash after its native draw observer.");
        AssertBoneAndMarkedHand(Cold(game, registry), bone, initial.Id, expectedHandCount: 5);

        NativeDrawAttemptFrame AssertPendingDraw(GameEngine state)
        {
            var producer = state.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Jigu);
            var attempt = state.ResolutionStack.OfType<NativeDrawAttemptFrame>().Single(frame => frame.Context.ParentFrameId == producer.Id);
            Require(paid is { MarkedHandCount: 1, EquipmentCount: 1, EmptySlotCount: 4, UseNumber: 1 } && paid.FrameId == producer.Id &&
                producer.Jigu is { Stage: JiguStage.Drawing, Paid: true, MarkedHandCount: 1, EquipmentCount: 1, EmptySlotCount: 4 } &&
                producer.NativeDraw?.ActiveAttemptId == attempt.Id && attempt.Context is { RecipientSeat: MiHengSeat, RequestedCount: 4 } &&
                attempt.Context.Reason.Value == DrawReason && attempt.Return.Kind == NativeDrawAttemptReturnKind.ProgramOperation &&
                !state.CardMovements.Any(move => move.Reason.Value == DrawReason),
                "The represented occupied Armor counts as one equipment and leaves exactly four native draws before any card moves.");
            AssertBoneAndMarkedHand(state, bone, initial.Id, expectedHandCount: 1);
            return attempt;
        }
    }

    private static int[] OpeningDraws(GameEngine game) => game.CardMovements.Where(move => move.Reason == CardMoveReasons.Draw &&
        move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(SourceSeat)).Select(move => move.CardId).ToArray();

    private static void AssertBoneAndMarkedHand(GameEngine game, int bone, int marked, int expectedHandCount)
    {
        var player = game.CreateSnapshot(MiHengSeat).Players[MiHengSeat];
        Require(player.Equipment is [{ Id: var id, IsBone: true, Kind: CardSnapshot.UndisclosedKind, OccupiedEquipmentSlot: EquipmentSlot.Armor }] && id == bone &&
            player.Hand.Count == expectedHandCount && player.Hand.Where(card => card.SkillMarkLabel == "激鼓").Select(card => card.Id).SequenceEqual([marked]),
            "The same concealed Armor bone and sole original marked hand entity are retained throughout.");
    }

    private static IEnumerable<T> Events<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(restored.CreateSnapshot(seat))),
            "Cold replay restores the original physical movements and every seat's view.");
        return restored;
    }

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = SourceSeat,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 8 }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, _ => true);
        }
        Settle(game);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-jigu-bone", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var catalog = SkillProgramCatalog.Load($$"""
                {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[{"id":"{{Watch}}","revision":1,"triggers":[
                  {"id":"jigu-native-draw","window":"nativeDrawStarting","subject":"owner","optional":false,"isSkillInvocation":false,
                   "effects":[{"op":"chooseOption","target":"owner","resultBind":"observed","options":[{"id":"continue"}]}]}]}]}
                """, $$"""
                {"schemaVersion":{{SkillProgramCatalog.PresentationSchemaVersion}},"skills":{"{{Watch}}":{
                 "name":"激鼓摸牌","description":"等待原生摸牌。","optionLabels":{"continue":"继续"} } } }
                """);
            builder.AddSkill(new(Watch, "激鼓摸牌", "等待原生摸牌。")
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            CharacterFixtureContent.Register(new DrawWatchBuilder(builder), WeiYan, MiHeng);
            builder.AddGeneral(new(BoneSource, "骨径场景", "", Gujing, "shu", 4));
            builder.AddGeneral(new(FirstPeer, "同桌甲", "", "standard:none", "qun", 4));
            builder.AddGeneral(new(SecondPeer, "同桌乙", "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "激鼓骨钉测试牌堆", 1, 2, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "激鼓骨钉场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class DrawWatchBuilder(IContentRegistryBuilder inner) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => inner.AddGeneral(general.Id == MiHeng
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Watch] } : general);
        public void AddSkill(ContentSkillDefinition skill) => inner.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => inner.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => inner.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => inner.AddMode(mode);
    }
}
