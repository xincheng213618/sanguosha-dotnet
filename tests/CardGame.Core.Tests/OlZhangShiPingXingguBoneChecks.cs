using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.EngineOwners;
using static BoundaryLiDianChecks;

internal static class OlZhangShiPingXingguBoneChecks
{
    private const string WeiYan = "happy:shen-wei-yan", Gujing = "happy:gujing";
    private const string Zhang = "ol:zhang-shi-ping", Hongji = "ol:hongji", Xinggu = "ol:xinggu";
    private const string Recipient = "fixture:xinggu-bone-recipient", Peer = "fixture:xinggu-bone-peer", Watch = "fixture:xinggu-bone-watch";
    private const string Mode = "identity:classic-xinggu-bone", Deck = "fixture:xinggu-bone-deck";
    private const string StoreReason = "skill-program.zhang-shi-ping.xinggu.initial", DiamondReason = "skill-program.zhang-shi-ping.xinggu.diamond";
    private const int SourceSeat = 0, ActorSeat = 1, RecipientSeat = 2;
    private static readonly string[] Generals = [WeiYan, Zhang, Recipient, Peer];

    public static void XingguReplacesBoneInActualMountSlotCold()
    {
        var (game, registry, bone) = Start();
        var initialization = Events<ZhangShiPingXingGuStartedEvent>(game).Single(fact => fact.Initial);
        var stored = game.CardMovements.Where(move => move.Reason.Value == StoreReason).OrderBy(move => move.CardId).ToArray();
        Require(initialization.Source.OwnerSeat == ActorSeat && initialization.PileLocation.Zone == CardZoneKind.PublicPersistentPile &&
            stored.Length == 3 && stored.Select(move => move.CardId).Distinct().Count() == 3 && stored.All(move =>
                move.CardKind == CardKind.DefensiveHorse && move.From == CardLocation.DrawPile && move.To == initialization.PileLocation) &&
            Events<ZhangShiPingXingGuCardStoredEvent>(game).Count(fact => fact.FrameId == initialization.FrameId) == 3,
            "Stock Xinggu initializes its original three public physical mounts from the actual draw pile.");
        var mount = stored[0].CardId;
        Accept(game, new UseProgramSkillCommand(SourceSeat, Gujing, "bone-path", [], [RecipientSeat], game.Revision, P(game)!.PromptId));
        foreach (var option in new[] { $"card:{bone}", "slot:DefensiveHorse", "finish" })
        {
            Reach(game, prompt => prompt.SkillPrompt?.SkillId == Gujing &&
                prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option") == option));
            Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option);
        }
        Settle(game);
        Require(Events<HappyWeiYanBonePlacedEvent>(game).Single() is { Holder: RecipientSeat, Slot: EquipmentSlot.DefensiveHorse },
            "The original Gujing actually puts a physical non-equipment card in the defensive mount slot.");
        AssertBoneViews(game, bone);
        Accept(game, new EndPlayPhaseCommand(SourceSeat, game.Revision, P(game)!.PromptId));
        ReachPlay(game, ActorSeat);
        var turn = game.State.TurnNumber;
        var handBefore = game.CreateSnapshot(ActorSeat).Players[ActorSeat].HandCount;
        Accept(game, new EndPlayPhaseCommand(ActorSeat, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { PlayerSeat: ActorSeat, SkillPrompt.SkillId: Xinggu } &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate"));
        Activate(game);
        Reach(game, prompt => prompt is { PlayerSeat: ActorSeat, SkillPrompt.SkillId: Xinggu } && prompt.Choices.Any(IsPlacement));
        var producer = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Xinggu);
        var receipt = producer.ZhangShiPingXingGu!;
        Require(receipt is { Stage: XingGuStage.Choose, Source.OwnerSeat: ActorSeat } && receipt.PileLocation == initialization.PileLocation &&
            receipt.ActualTurn == turn && game.ResolutionStack.OfType<TurnEndingBoundaryFrame>().Any(frame => frame.Id == receipt.ParentWindowId && frame.OwnerSeat == ActorSeat),
            "The stock ending placement stays on the exact original turn and public mount pile.");
        var chosen = P(game)!.Choices.Single(choice => IsPlacement(choice) && choice.Cards.SequenceEqual([mount]) &&
            choice.Targets.SequenceEqual([RecipientSeat]) && !choice.Label.Contains("闪", StringComparison.Ordinal)).Id;
        var aiState = game;
        game = Cold(game, registry);
        AssertBoneViews(game, bone);
        Require(P(game)!.Choices.Any(choice => choice.Id == chosen), "The original real mount and its bone-occupied recipient remain selectable after cold replay.");
        Answer(game, choice => choice.Id == chosen);
        Reach(game, prompt => prompt is { PlayerSeat: RecipientSeat, SkillPrompt.SkillId: Watch });
        var replacement = game.CardMovements.Single(move => move.Reason == CardMoveReasons.EquipmentReplace);
        var placement = game.CardMovements.Single(move => move.CardId == mount && move.Reason == CardMoveReasons.EquipmentEnter);
        Require(replacement.CardId == bone && replacement.From == CardLocation.Equipment(RecipientSeat) && replacement.To == CardLocation.DiscardPile &&
            placement.From == initialization.PileLocation && placement.To == replacement.From && replacement.Sequence < placement.Sequence &&
            game.CreateSnapshot(RecipientSeat).Players[RecipientSeat].Equipment is [{ Id: var equipped, Kind: CardKind.DefensiveHorse, IsBone: false }] && equipped == mount &&
            Events<EquipmentChangedEvent>(game).Single(fact => fact.ResolutionId == producer.Id) ==
                new EquipmentChangedEvent(producer.Id, RecipientSeat, EquipmentSlot.DefensiveHorse, mount, CardKind.DefensiveHorse, bone),
            "The selected genuine mount replaces the original matching-slot bone before the public placement event.");
        game = Cold(game, registry);
        var child = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Batch.Id == replacement.BatchId);
        Require(child.Batch.ParentFrameId == producer.Id && child.ResumeProgramFrameId == producer.Id && child.Batch.Movements.SequenceEqual([replacement]) &&
            game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == producer.Id).ZhangShiPingXingGu is
                { Stage: XingGuStage.PlacementChildren, CardId: var placed, RecipientSeat: RecipientSeat } && placed == mount &&
            !Events<ZhangShiPingXingGuDiamondIssuedEvent>(game).Any(fact => fact.FrameId == producer.Id),
            "Cold replay resumes the exact original replacement observer before Xinggu issues any reward.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        ReachPlay(game, RecipientSeat);
        var diamond = game.CardMovements.Single(move => move.Reason.Value == DiamondReason);
        Require(diamond.From == CardLocation.DrawPile && diamond.To == CardLocation.Hand(ActorSeat) && diamond.Sequence > placement.Sequence &&
            game.CreateSnapshot(ActorSeat).Players[ActorSeat].Hand is { } hand && hand.Count == handBefore + 1 &&
            hand.Any(card => card.Id == diamond.CardId && card.Suit == Suit.Diamond) &&
            Events<ZhangShiPingXingGuDiamondIssuedEvent>(game).Count(fact => fact.FrameId == producer.Id && fact.CardId == diamond.CardId) == 1 &&
            Events<ProgramBindingResolvedEvent>(game).Count(fact => fact.FrameId == producer.Id && fact.SkillId == Xinggu &&
                fact.BindingId == "ending-mount-placement" && fact.Activated && fact.Completed) == 1 &&
            game.State.TurnNumber == turn + 1 && !game.ResolutionStack.Any(frame => frame.Id == receipt.ParentWindowId),
            "The same stock ending pays one physical Diamond after placement and advances once to the next turn.");
        _ = Cold(game, registry);
        var aiPrompt = P(aiState)!;
        var aiChoice = aiState.GetRuntimeModule<CharacterZhangShiPingOlRuntime>().AiXingGu(aiPrompt, producer);
        Require(aiPrompt.Choices.Any(choice => choice.Id == aiChoice.Id),
            "The registered Xinggu AI evaluates the same bone-occupied recipient and selects a published choice.");
    }

    private static void AssertBoneViews(GameEngine game, int bone)
    {
        var known = game.CreateSnapshot(SourceSeat).Players[RecipientSeat].Equipment.Single();
        Require(known.Id == bone && known is { Kind: CardKind.Dodge, Suit: Suit.Diamond, IsBone: true } &&
            Enumerable.Range(1, game.PlayerCount - 1).All(viewer => game.CreateSnapshot(viewer).Players[RecipientSeat].Equipment.Single() is
                { Id: var id, Kind: CardSnapshot.UndisclosedKind, IsBone: true, OccupiedEquipmentSlot: EquipmentSlot.DefensiveHorse } && id == bone),
            "The real physical Dodge remains hidden as a defensive mount bone in every other seat view.");
    }

    private static void ReachPlay(GameEngine game, int seat)
    {
        Reach(game, AtPlayOrHongji);
        while (P(game)?.SkillPrompt?.SkillId == Hongji)
        {
            Skip(game);
            Reach(game, AtPlayOrHongji);
        }

        bool AtPlayOrHongji(PendingDecision prompt) => prompt.SkillPrompt?.SkillId == Hongji ||
            prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat;
    }

    private static bool IsPlacement(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action") == "zhang-shi-ping-xinggu";
    private static IEnumerable<T> Events<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(Enumerable.Range(0, game.PlayerCount).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) ==
            SnapshotJson.Serialize(restored.CreateSnapshot(seat))), "Every original seat view survives cold command replay.");
        return restored;
    }

    private static (GameEngine Game, ContentRegistry Registry, int Bone) Start()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        for (var seed = 7; seed <= 16; seed++)
        {
            var game = GameEngine.CreateStandard(new GameOptions { Seed = seed, PlayerCount = 4, HumanSeat = SourceSeat,
                HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
                UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 8 }, registry);
            Accept(game, new StartGameCommand());
            Reach(game, _ => true);
            while (P(game) is { Kind: DecisionKind.SelectGeneral or DecisionKind.SelectFaction } selection)
            {
                if (selection.Kind == DecisionKind.SelectFaction)
                    Answer(game, choice => choice.Parameters.GetValueOrDefault("faction-id") == "shu");
                else
                    Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
                Reach(game, _ => true);
            }
            ReachPlay(game, SourceSeat);
            var bone = game.CreateSnapshot(SourceSeat).Players[SourceSeat].Hand.FirstOrDefault(card => card.Kind == CardKind.Dodge);
            if (bone is not null)
                return (game, registry, bone.Id);
        }
        throw new InvalidOperationException("The deterministic Xinggu opening did not deal a physical Dodge to the Gujing source.");
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-xinggu-bone", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, WeiYan, Zhang);
            var catalog = SkillProgramCatalog.Load($$"""
                {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[{"id":"{{Watch}}","revision":1,"triggers":[
                  {"id":"mount-replacement","window":"cardsMoved","subject":"owner","sourceZones":["equipment"],
                   "movementReasons":["{{CardMoveReasons.EquipmentReplace.Value}}"],"movementOccurrence":"perOwnerBatch","optional":false,
                   "effects":[{"op":"chooseOption","target":"owner","resultBind":"returned","options":[{"id":"continue"}]}]}]}]}
                """, $$"""
                {"schemaVersion":{{SkillProgramCatalog.PresentationSchemaVersion}},"skills":{"{{Watch}}":{
                 "name":"行贾替换","description":"等待原坐骑栏的牌被替换。","optionLabels":{"continue":"继续"} } } }
                """);
            builder.AddSkill(new(Watch, "行贾替换", "等待原坐骑栏的牌被替换。")
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            builder.AddGeneral(new(Recipient, "行贾接受者", "", Watch, "qun", 4));
            builder.AddGeneral(new(Peer, "其他角色", "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "行贾骨钉测试牌堆", 3, 0, []) { PhysicalCards = Enumerable.Range(0, 52)
                .Select(index => new ContentDeckPhysicalCard(index % 3 == 0 ? "standard:defensive_horse" : "standard:dodge",
                    Suit.Diamond, index % 13 + 1)).ToArray() });
            builder.AddMode(new(Mode, "行贾骨钉场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
