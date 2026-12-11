using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class QicaiBoneChecks
{
    private const string Gujing = "happy:gujing", Qicai = "mou-mobile:qicai", Yueying = "mou:huang-yueying-mobile";
    private const string BoneOwner = "fixture:qicai-bone-gujing", Recipient = "fixture:qicai-bone-recipient", Peer = "fixture:qicai-bone-peer";
    private const string Watch = "fixture:qicai-bone-watch", Activation = "place-equipment";
    private const string Mode = "identity:classic-qicai-bone", Deck = "fixture:qicai-bone-deck";
    private const int SourceSeat = 0, ActorSeat = 1, RecipientSeat = 2;
    private static readonly string[] Generals = [BoneOwner, Yueying, Recipient, Peer];

    public static void QicaiReplacesBoneInItsActualArmorSlotCold()
    {
        var (game, registry, bone, armor) = Start();
        Accept(game, new UseProgramSkillCommand(SourceSeat, Gujing, "bone-path", [], [RecipientSeat], game.Revision, P(game)!.PromptId));
        foreach (var option in new[] { $"card:{bone}", "slot:Armor", "finish" })
        {
            Reach(game, prompt => prompt.SkillPrompt?.SkillId == Gujing &&
                prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option") == option));
            Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option);
        }
        Settle(game);
        Require(Events<HappyWeiYanBonePlacedEvent>(game).Single() is { Holder: RecipientSeat, Slot: EquipmentSlot.Armor } &&
            game.CreateSnapshot(SourceSeat).Players[RecipientSeat].Equipment is [{ Kind: CardKind.Dodge, IsBone: true }] &&
            game.CreateSnapshot(ActorSeat).Players[RecipientSeat].Equipment is
                [{ Kind: CardSnapshot.UndisclosedKind, IsBone: true, OccupiedEquipmentSlot: EquipmentSlot.Armor }],
            "A genuine Gujing bone printed as Dodge is occupying the recipient's Armor slot.");
        Accept(game, new EndPlayPhaseCommand(SourceSeat, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { PlayerSeat: ActorSeat, Kind: DecisionKind.PlayCard });
        var turn = game.State.TurnNumber;
        var action = game.GetLegalActions(ActorSeat).Single(item => item.ProgramSkillId == Qicai && item.ProgramActivationId == Activation);
        Require(action.SelectableTargetSeats.Contains(RecipientSeat), "Stock Qicai keeps the occupied Armor recipient selectable for replacement.");
        Accept(game, new UseProgramSkillCommand(ActorSeat, Qicai, Activation, [], [RecipientSeat], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { PlayerSeat: ActorSeat, SkillPrompt.SkillId: Qicai } && prompt.Choices.Any(IsPlacement));
        var frame = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(item => item.SkillId == Qicai);
        var reserved = Events<MouHuangYueyingQicaiReservedEvent>(game).Single();
        Require(reserved.FrameId == frame.Id && reserved.Source.OwnerSeat == ActorSeat && reserved.RecipientSeat == RecipientSeat &&
            reserved.Phase.Kind == ActualDiscardRecoveryPhaseKind.Play && reserved.Phase.TurnNumber == turn &&
            frame.MouHuangYueyingMobile is { Stage: MouHuangYueyingMobileStage.Choosing, Paid: false },
            "The genuine Qicai choice stays on its original once-per-Play reservation.");
        var place = P(game)!.Choices.Single(choice => IsPlacement(choice) && choice.Cards.SequenceEqual([armor]) &&
            choice.Targets.SequenceEqual([RecipientSeat]) && choice.Parameters.GetValueOrDefault("source-zone") == "Hand").Id;
        game = Cold(game, registry);
        Require(P(game)!.Choices.Any(choice => choice.Id == place), "Cold replay retains the original hand Bagua choice.");
        Answer(game, choice => choice.Id == place);
        Reach(game, prompt => prompt is { PlayerSeat: RecipientSeat, SkillPrompt.SkillId: Watch });

        var replacement = game.CardMovements.Single(move => move.CardId == bone && move.Reason == CardMoveReasons.EquipmentReplace);
        var arrival = game.CardMovements.Single(move => move.CardId == armor && move.Reason == CardMoveReasons.EquipmentEnter);
        Require(replacement.From == CardLocation.Equipment(RecipientSeat) && replacement.To == CardLocation.DiscardPile &&
            arrival.From == CardLocation.Hand(ActorSeat) && arrival.To == CardLocation.Equipment(RecipientSeat) &&
            replacement.Sequence < arrival.Sequence && game.CreateSnapshot(ActorSeat).Players[RecipientSeat].Equipment is
                [{ Id: var installed, Kind: CardKind.BaguaFormation, IsBone: false }] && installed == armor,
            "The occupied Armor loses the exact Dodge bone once, then receives the real Bagua.");
        Require(Events<EquipmentChangedEvent>(game).Single(fact => fact.ResolutionId == frame.Id) ==
                new EquipmentChangedEvent(frame.Id, RecipientSeat, EquipmentSlot.Armor, armor, CardKind.BaguaFormation, bone) &&
            Events<MouHuangYueyingQicaiEquipmentPlacedEvent>(game).Single() ==
                new MouHuangYueyingQicaiEquipmentPlacedEvent(frame.Id, reserved.Source, reserved.GameplayHash, RecipientSeat,
                    armor, arrival.From, arrival.To, arrival.Sequence, bone) &&
            Events<MouHuangYueyingQiGrantedEvent>(game).Single() ==
                new MouHuangYueyingQiGrantedEvent(frame.Id, reserved.Source, reserved.GameplayHash, RecipientSeat, arrival.Sequence, null),
            "The original Qicai reports the actual matching-slot replacement and grants Qi after the committed entry.");
        game = Cold(game, registry);
        var observer = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(item => item.Batch.Id == replacement.BatchId);
        Require(observer.Batch.ParentFrameId == frame.Id && observer.Batch.AwaitingProgramFrameId == frame.Id &&
            observer.Batch.Movements.SequenceEqual([replacement]) && !Events<MouHuangYueyingMobileCompletedEvent>(game).Any(fact => fact.FrameId == frame.Id),
            "Cold replay retains the original replacement observer before finishing Qicai.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        Reach(game, prompt => prompt is { PlayerSeat: ActorSeat, Kind: DecisionKind.PlayCard });
        Require(game.State.TurnNumber == turn && Events<MouHuangYueyingMobileCompletedEvent>(game).Count(fact => fact.FrameId == frame.Id && fact.Paid) == 1 &&
            game.CardMovements.Count(move => move.CardId == bone && move.Reason == CardMoveReasons.EquipmentReplace) == 1 &&
            game.CardMovements.Count(move => move.CardId == armor && move.Reason == CardMoveReasons.EquipmentEnter) == 1 &&
            game.GetLegalActions(ActorSeat).All(item => item.ProgramSkillId != Qicai || item.ProgramActivationId != Activation),
            "The same Play resumes after one paid replacement and the used Qicai is no longer offered.");
        _ = Cold(game, registry);
    }

    private static bool IsPlacement(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action") == "mou-huang-yueying-qicai";
    private static IEnumerable<T> Events<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(Enumerable.Range(0, game.PlayerCount).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) ==
            SnapshotJson.Serialize(restored.CreateSnapshot(seat))), "Every original seat view survives cold command replay.");
        return restored;
    }

    private static (GameEngine Game, ContentRegistry Registry, int Bone, int Armor) Start()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        for (var seed = 7; seed <= 16; seed++)
        {
            var game = GameEngine.CreateStandard(new GameOptions { Seed = seed, PlayerCount = 4, HumanSeat = SourceSeat,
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
            var bone = game.CreateSnapshot(SourceSeat).Players[SourceSeat].Hand.FirstOrDefault(card => card.Kind == CardKind.Dodge);
            var armor = game.CreateSnapshot(ActorSeat).Players[ActorSeat].Hand.FirstOrDefault(card => card.Kind == CardKind.BaguaFormation);
            if (bone is not null && armor is not null)
                return (game, registry, bone.Id, armor.Id);
        }
        throw new InvalidOperationException("The bounded Qicai deal has no physical Dodge and Bagua in the required hands.");
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-qicai-bone", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, "happy:shen-wei-yan", Yueying);
            var catalog = SkillProgramCatalog.Load($$"""
                {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[{"id":"{{Watch}}","revision":1,"triggers":[
                  {"id":"bone-replaced","window":"cardsMoved","subject":"owner","sourceZones":["equipment"],
                   "movementReasons":["{{CardMoveReasons.EquipmentReplace.Value}}"],"movementOccurrence":"perOwnerBatch","optional":false,
                   "effects":[{"op":"chooseOption","target":"owner","resultBind":"returned","options":[{"id":"continue"}]}]}]}]}
                """, $$"""
                {"schemaVersion":{{SkillProgramCatalog.PresentationSchemaVersion}},"skills":{"{{Watch}}":{
                 "name":"奇才替换","description":"等待原防具栏的牌被替换。","optionLabels":{"continue":"继续"} } } }
                """);
            builder.AddSkill(new(Watch, "奇才替换", "等待原防具栏的牌被替换。")
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            builder.AddGeneral(new(BoneOwner, "骨径场景", "", Gujing, "shu", 4));
            builder.AddGeneral(new(Recipient, "奇才接受者", "", Watch, "qun", 4));
            builder.AddGeneral(new(Peer, "其他角色", "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "奇才骨钉测试牌堆", 4, 0, []) { PhysicalCards = Enumerable.Range(0, 32)
                .Select(index => new ContentDeckPhysicalCard(index % 2 == 0 ? "standard:dodge" : "standard:bagua",
                    Suit.Club, index % 13 + 1)).ToArray() });
            builder.AddMode(new(Mode, "奇才骨钉场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
