using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class MouDongZhaoYishiBoneChecks
{
    private const string Gujing = "happy:gujing", Yishi = "mou-ol:yishi", DongZhao = "mou:dong-zhao-ol";
    private const string BoneOwner = "fixture:yishi-bone-gujing", Holder = "fixture:yishi-bone-holder", Recipient = "fixture:yishi-bone-recipient";
    private const string Watch = "fixture:yishi-bone-watch", FieldMove = "skill-program.mou-ol:yishi.field";
    private const string Mode = "identity:classic-yishi-bone", Deck = "fixture:yishi-bone-deck";
    private static readonly string[] Generals = [BoneOwner, DongZhao, Holder, Recipient];

    public static void YishiMovesOtherOwnersBoneAndGrantsItsSuitCold()
    {
        const int source = 0, actor = 1, holder = 2, recipient = 3;
        var (game, registry) = Start();
        var bone = game.CreateSnapshot(source).Players[source].Hand.Single().Id;
        var kept = game.CreateSnapshot(actor).Players[actor].Hand.Single().Id;
        Accept(game, new UseProgramSkillCommand(source, Gujing, "bone-path", [], [holder], game.Revision, P(game)!.PromptId));
        foreach (var option in new[] { $"card:{bone}", "slot:Armor", "finish" })
        {
            Reach(game, prompt => prompt.SkillPrompt?.SkillId == Gujing &&
                prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option") == option));
            Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option);
        }
        Settle(game);
        Require(Events<HappyWeiYanBonePlacedEvent>(game).Single() is { Holder: holder, Slot: EquipmentSlot.Armor } &&
            game.CreateCardZoneDiagnostics().Where(card => card.Location.Zone is CardZoneKind.Equipment or CardZoneKind.Judgment)
                .Select(card => card.CardId).SequenceEqual([bone]),
            "Real Gujing establishes the sole field material, a physical Club Dodge occupying Armor as a bone.");
        AssertBoneViews(game, holder);
        Accept(game, new EndPlayPhaseCommand(source, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: actor });

        Require(game.GetLegalActions(actor).Any(action => action.ProgramSkillId == Yishi && action.ProgramActivationId == "keep-suits-and-move"),
            "Stock Yishi can start with only a non-equipment printed bone on the field.");
        Accept(game, new UseProgramSkillCommand(actor, Yishi, "keep-suits-and-move", [], [], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { PlayerSeat: actor, SkillPrompt.SkillId: Yishi } &&
            prompt.Choices.Any(choice => Verb(choice) == "keep-toggle"));
        Answer(game, choice => Verb(choice) == "keep-toggle" && choice.Cards.SequenceEqual([kept]));
        Answer(game, choice => Verb(choice) == "keep-confirm");
        Reach(game, prompt => prompt is { PlayerSeat: actor, SkillPrompt.SkillId: Yishi } &&
            prompt.Choices.Any(choice => Verb(choice) == "field"));
        var owner = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Yishi);
        var start = Events<MouDongZhaoYishiStartedEvent>(game).Single();
        Require(start.FrameId == owner.Id && start.HandCount == 1 && start.Phase.ActorSeat == actor &&
            owner.MouDongZhao is { Stage: MouDongZhaoStage.ChoosingMove, LostHand: false } &&
            Events<CardsRevealedEvent>(game).Single(fact => fact.ResolutionId == owner.Id).Cards
                .Select(card => card.Id).SequenceEqual([kept]),
            "The real Yishi retains exactly the sole original hand entity without losing a card.");
        var choiceId = AssertFieldChoices(game);
        game = Cold(game, registry);
        Require(AssertFieldChoices(game) == choiceId, "Cold replay preserves the original masked physical choice.");
        AssertBoneViews(game, holder);
        Answer(game, choice => choice.Id == choiceId);
        Reach(game, prompt => prompt is { PlayerSeat: holder, SkillPrompt.SkillId: Watch });
        var delivery = AssertPaidMove(game);
        var child = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Batch.Id == delivery.BatchId);
        Require(child.Batch.ParentFrameId == owner.Id && child.Batch.Movements.SequenceEqual([delivery]),
            "The Yishi owner waits for the actual delivery's original movement observer.");
        game = Cold(game, registry);
        Require(AssertPaidMove(game) == delivery &&
            game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Id == child.Id).Batch.Movements.SequenceEqual([delivery]),
            "Cold replay preserves the paid delivery and the original movement observer.");
        AssertBoneViews(game, recipient);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: actor });

        var grant = Events<MouDongZhaoYishiGrantedEvent>(game).Single();
        Require(grant.FrameId == owner.Id && grant.Source.OwnerSeat == actor && grant.Source.SkillId == Yishi &&
            grant.Suit == Suit.Club && grant.MovementSequence == delivery.Sequence &&
            game.CreateSnapshot(actor).Players[actor].Hand.Single().Id == kept &&
            !game.CardMovements.Any(move => move.CardId == kept && move.From == CardLocation.Hand(actor)),
            "The exact Club entitlement belongs to the original Yishi use after its real delivery and no hand loss.");
        Require(Events<MouDongZhaoCompletedEvent>(game).Count(fact => fact.FrameId == owner.Id) == 1 &&
            game.CardMovements.Count(move => move.Reason.Value == FieldMove) == 1 &&
            game.GetLegalActions(actor).All(action => action.ProgramSkillId != Yishi),
            "One original field movement spends exactly one actual Play use.");
        AssertBoneViews(Cold(game, registry), recipient);

        ChoiceId AssertFieldChoices(GameEngine state)
        {
            var choices = P(state)!.Choices.Where(choice => Verb(choice) == "field").ToArray();
            Require(choices.Length > 0 && choices.All(choice => choice.Cards.SequenceEqual([bone]) &&
                    choice.Label.Contains("骨", StringComparison.Ordinal) && !choice.Label.Contains("闪", StringComparison.Ordinal)) &&
                state.CreateSnapshot(holder).PendingDecision is null && state.CreateSnapshot(recipient).PendingDecision is null,
                "The actual Yishi owner chooses the real bone without seeing its printed Dodge name.");
            return choices.Single(choice => choice.Targets.SequenceEqual([recipient])).Id;
        }

        CardMovementRecord AssertPaidMove(GameEngine state)
        {
            var move = state.CardMovements.Single(item => item.Reason.Value == FieldMove);
            var receipt = state.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == owner.Id).MouDongZhao!;
            Require(move.CardId == bone && move.From == CardLocation.Equipment(holder) && move.To == CardLocation.Equipment(recipient) &&
                receipt is { Stage: MouDongZhaoStage.MoveChildren, FieldMoved: true, LostHand: false, MovedSuit: Suit.Club } &&
                receipt.MovedCardId == bone && receipt.After == move.Sequence &&
                Events<MouDongZhaoFieldMovedEvent>(state).Single() ==
                    new MouDongZhaoFieldMovedEvent(owner.Id, bone, Suit.Club, move.From, move.To, move.Sequence) &&
                !Events<MouDongZhaoYishiGrantedEvent>(state).Any(),
                "The original Yishi signs its exact successful delivery before it can grant the suit.");
            return move;
        }

        void AssertBoneViews(GameEngine state, int seat)
        {
            var known = state.CreateSnapshot(source).Players[seat].Equipment.Single();
            var hidden = state.CreateSnapshot(actor).Players[seat].Equipment.Single();
            var holderView = state.CreateSnapshot(seat).Players[seat].Equipment.Single();
            Require(known.Id == bone && known is { Kind: CardKind.Dodge, Suit: Suit.Club, IsBone: true } &&
                hidden.Id == bone && holderView.Id == bone &&
                hidden is { Kind: CardSnapshot.UndisclosedKind, Suit: Suit.Club, IsBone: true, OccupiedEquipmentSlot: EquipmentSlot.Armor } &&
                holderView is { Kind: CardSnapshot.UndisclosedKind, Suit: Suit.Club, IsBone: true, OccupiedEquipmentSlot: EquipmentSlot.Armor },
                "Dong Zhao and the current holder see the public Club suit and occupied Armor slot while the printed name is concealed.");
        }
    }

    private static string? Verb(PromptChoice choice) => choice.Parameters.GetValueOrDefault("verb");
    private static IEnumerable<T> Events<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(Enumerable.Range(0, game.PlayerCount).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) ==
            SnapshotJson.Serialize(restored.CreateSnapshot(seat))), "Every original private view survives cold command replay.");
        return restored;
    }

    private static (GameEngine Game, ContentRegistry Registry) Start()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = 0,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 8 }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision,
                selection.PromptId));
            Reach(game, _ => true);
        }
        Settle(game);
        return (game, registry);
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-yishi-bone", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, "happy:shen-wei-yan", DongZhao);
            var catalog = SkillProgramCatalog.Load($$"""
                {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[{"id":"{{Watch}}","revision":1,"triggers":[
                  {"id":"bone-move","window":"cardsMoved","subject":"owner","sourceZones":["equipment"],"movementReasons":["{{FieldMove}}"],
                   "movementOccurrence":"perOwnerBatch","optional":false,
                   "effects":[{"op":"chooseOption","target":"owner","resultBind":"returned","options":[{"id":"continue"}]}]}]}]}
                """, $$"""
                {"schemaVersion":{{SkillProgramCatalog.PresentationSchemaVersion}},"skills":{"{{Watch}}":{
                 "name":"异士移动","description":"等待场上牌移动结算。","optionLabels":{"continue":"继续"} } } }
                """);
            builder.AddSkill(new(Watch, "异士移动", "等待场上牌移动结算。")
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            builder.AddGeneral(new(BoneOwner, "骨径场景", "", Gujing, "shu", 4));
            builder.AddGeneral(new(Holder, "场上牌持有人", "", Watch, "qun", 4));
            builder.AddGeneral(new(Recipient, "异士移动目标", "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "异士骨钉测试牌堆", 1, 0, []) { PhysicalCards = Enumerable.Range(0, 32)
                .Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Club, index % 13 + 1)).ToArray() });
            builder.AddMode(new(Mode, "异士骨钉场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
