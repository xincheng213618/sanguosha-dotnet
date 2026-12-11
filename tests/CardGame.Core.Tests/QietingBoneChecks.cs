using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class QietingBoneChecks
{
    private const string Gujing = "happy:gujing", WeiYan = "happy:shen-wei-yan";
    private const string Ordinary = "ol:qieting", Mobile = "boundary:qieting-mobile";
    private const string OrdinaryCai = "ol:cai-fu-ren", MobileCai = "boundary:cai-fu-ren-mobile";
    private const string Boundary = "boundary:qieting-current", BoundaryCai = "boundary:cai-fu-ren";
    private const string Donor = "fixture:qieting-bone-donor", Peer = "fixture:qieting-bone-peer";
    private const string Watch = "fixture:qieting-bone-movement", MoveReason = "skill-program.cai-fu-ren.qieting.move";
    private const string BoundaryMoveReason = "program.actual-ended-turn.equipment", BoundaryDrawReason = "program.actual-ended-turn.draw";
    private const string Mode = "identity:classic-qieting-bone", Deck = "fixture:qieting-bone-deck";
    private const int SourceSeat = 0, ActorSeat = 1, DonorSeat = 2, NextSeat = 3;

    public static void QietingMovesHiddenBonesWithEditionSlotRulesCold()
    {
        var stock = DodgeStock();
        Exercise(OrdinaryCai, Ordinary, stock, null);
        var (mobileDeck, bagua) = WithBagua(MobileCai, stock);
        Exercise(MobileCai, Mobile, mobileDeck, bagua);
    }

    public static void BoundaryQietingMovesHiddenBoneAndDrawsOnceCold()
    {
        var (stock, bagua) = WithBagua(BoundaryCai, DodgeStock());
        var (game, registry, bone, turn) = BeginDonorQieting(BoundaryCai, Boundary, stock, bagua);
        Reach(game, prompt => prompt is { PlayerSeat: ActorSeat, SkillPrompt.SkillId: Boundary } && prompt.Choices.Any(choice => IsOption(choice, "draw")));
        var producer = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Boundary);
        var receipt = producer.ActualEndedEquipment!;
        Require(receipt is { Stage: ActualEndedTurnEquipmentStage.Offering,
                Qualification: { TurnOwnerSeat: DonorSeat, MaximumDistinctOptions: 2, UsedOnAnother: false, DamagedAnother: false } } &&
            receipt.Qualification.TurnNumber == turn && game.ResolutionStack.OfType<DeferredTurnEndFrame>().Any(frame => frame.Id == receipt.ParentFrameId) &&
            Events<TurnEndedEvent>(game).Count(fact => fact.ActorSeat == DonorSeat && fact.TurnNumber == turn) == 1,
            "The stock OL Boundary skill freezes both distinct benefits on the original quiet donor's ended turn.");

        var choice = BoneChoice(game);
        game = Cold(game, registry);
        Require(BoneChoice(game) == choice, "Cold replay retains the same projected bone option for every seat.");
        AssertBoneViews(game, DonorSeat, bone);
        Answer(game, item => item.Id == choice);
        Reach(game, prompt => prompt is { PlayerSeat: DonorSeat, SkillPrompt.SkillId: Watch });
        var entry = game.CardMovements.Single(move => move.Reason.Value == BoundaryMoveReason);
        var departure = game.CardMovements.Single(move => move.Reason == CardMoveReasons.EquipmentReplace);
        Require(entry.CardId == bone && entry.From == CardLocation.Equipment(DonorSeat) && entry.To == CardLocation.Equipment(ActorSeat) &&
            departure.CardId == bagua && departure.From == entry.To && departure.To == CardLocation.DiscardPile && departure.Sequence < entry.Sequence &&
            !Events<EquipmentChangedEvent>(game).Any(fact => fact.ResolutionId == producer.Id && fact.CardId == bone && fact.CardKind == CardKind.Dodge),
            "Boundary Qieting replaces the real Bagua and moves the original bone to Armor without publishing a Dodge placement.");
        AssertBoneViews(game, ActorSeat, bone);
        game = Cold(game, registry);
        var child = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Batch.Id == entry.BatchId);
        Require(child.Batch.ParentFrameId == producer.Id && child.Batch.AwaitingProgramFrameId == producer.Id &&
            child.Batch.Movements.SequenceEqual([entry]) && game.ResolutionStack.Any(frame => frame.Id == receipt.ParentFrameId) &&
            !game.CardMovements.Any(move => move.Reason.Value == BoundaryDrawReason),
            "The exact cold movement observer returns to its original turn-end invocation before any draw is issued.");
        Answer(game, item => item.Parameters.GetValueOrDefault("option-id") == "continue");
        Reach(game, prompt => prompt is { PlayerSeat: ActorSeat, SkillPrompt.SkillId: Boundary } && prompt.Choices.Any(item => IsOption(item, "draw")));
        Require(P(game)!.Choices is [var drawChoice] && IsOption(drawChoice, "draw") &&
            game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == producer.Id).ActualEndedEquipment is
                { Stage: ActualEndedTurnEquipmentStage.Offering, EquipmentIssued: true, DrawIssued: false },
            "The same invocation offers only its remaining draw after the matching-slot replacement returns.");
        var handBefore = game.CreateSnapshot(ActorSeat).Players[ActorSeat].HandCount;
        Answer(game, item => IsOption(item, "draw"));
        Reach(game, prompt => prompt is { PlayerSeat: NextSeat, Kind: DecisionKind.PlayCard });
        var options = Events<ActualEndedTurnEquipmentOptionIssuedEvent>(game).Where(fact => fact.ProgramFrameId == producer.Id).ToArray();
        Require(options is [{ Option: "equipment", EquipmentCardId: var delivered, ReplacedEquipmentCardId: var replaced },
                    { Option: "draw", ActualDrawCount: 1 }] && delivered == bone && replaced == bagua &&
            game.CardMovements.Count(move => move.Reason.Value == BoundaryDrawReason && move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(ActorSeat)) == 1 &&
            game.CreateSnapshot(ActorSeat).Players[ActorSeat].HandCount == handBefore + 1 &&
            game.CardMovements.Count(move => move.Reason.Value == BoundaryMoveReason) == 1 &&
            Events<ProgramBindingResolvedEvent>(game).Count(fact => fact.FrameId == producer.Id && fact.SkillId == Boundary && fact.Activated && fact.Completed) == 1 &&
            game.State.TurnNumber == turn + 1 && !game.ResolutionStack.Any(frame => frame.Id == receipt.ParentFrameId),
            "The exact equipment and draw options each pay once, then the original ended turn returns normally.");
        AssertBoneViews(Cold(game, registry), ActorSeat, bone);

        ChoiceId BoneChoice(GameEngine state)
        {
            var choices = P(state)!.Choices;
            Require(choices.Count == 2 && choices.Any(item => IsOption(item, "draw")) &&
                choices.Any(item => IsOption(item, "equipment") && item.Cards.SequenceEqual([bone]) && item.Targets.SequenceEqual([ActorSeat]) &&
                    item.Label.Contains("骨", StringComparison.Ordinal) && !item.Label.Contains("闪", StringComparison.Ordinal)) &&
                Enumerable.Range(0, state.PlayerCount).All(seat => state.CreateSnapshot(seat).PendingDecision?.Choices
                    .All(item => !item.Label.Contains("闪", StringComparison.Ordinal)) != false),
                "The OL Boundary choice offers the real Armor bone under its public name without exposing its printed Dodge.");
            return choices.Single(item => IsOption(item, "equipment")).Id;
        }
    }

    public static void BoundaryQietingDrawsThenReplacesOwnHiddenBoneCold()
    {
        var (stock, bagua) = WithBagua(BoundaryCai, DodgeStock(), DonorSeat);
        var (game, registry, bone, turn) = BeginDonorQieting(BoundaryCai, Boundary, stock, bagua,
            armorSeat: DonorSeat, boneHolderSeat: ActorSeat);
        Reach(game, prompt => prompt is { PlayerSeat: ActorSeat, SkillPrompt.SkillId: Boundary } && prompt.Choices.Any(item => IsOption(item, "draw")));
        var producer = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Boundary);
        var receipt = producer.ActualEndedEquipment!;
        Require(receipt.Qualification is { TurnOwnerSeat: DonorSeat, MaximumDistinctOptions: 2, UsedOnAnother: false } &&
            receipt.Qualification.TurnNumber == turn && P(game)!.Choices.Count == 2 &&
            P(game)!.Choices.Any(item => IsOption(item, "equipment") && item.Cards.SequenceEqual([bagua])),
            "A donor who actually equipped the Bagua on themselves still offers both stock Boundary Qieting benefits.");
        AssertBoneViews(game, ActorSeat, bone);
        var handBefore = game.CreateSnapshot(ActorSeat).Players[ActorSeat].HandCount;
        Answer(game, item => IsOption(item, "draw"));
        Reach(game, prompt => prompt is { PlayerSeat: ActorSeat, SkillPrompt.SkillId: Boundary } && prompt.Choices.Any(item => IsOption(item, "equipment")));
        var draw = game.CardMovements.Single(move => move.Reason.Value == BoundaryDrawReason);
        game = Cold(game, registry);
        Require(P(game)!.Choices is [var equipment] && IsOption(equipment, "equipment") && equipment.Cards.SequenceEqual([bagua]) &&
            draw.From == CardLocation.DrawPile && draw.To == CardLocation.Hand(ActorSeat) &&
            game.CreateSnapshot(ActorSeat).Players[ActorSeat].HandCount == handBefore + 1 &&
            game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == producer.Id).ActualEndedEquipment is
                { Stage: ActualEndedTurnEquipmentStage.Offering, EquipmentIssued: false, DrawIssued: true },
            "Cold replay retains the first real draw and the exact remaining Bagua option on the same Qieting frame.");
        AssertBoneViews(game, ActorSeat, bone);
        Answer(game, item => IsOption(item, "equipment") && item.Cards.SequenceEqual([bagua]));
        Reach(game, prompt => prompt is { PlayerSeat: DonorSeat, SkillPrompt.SkillId: Watch });
        var departure = game.CardMovements.Single(move => move.Reason == CardMoveReasons.EquipmentReplace);
        var entry = game.CardMovements.Single(move => move.Reason.Value == BoundaryMoveReason);
        Require(departure.CardId == bone && departure.From == CardLocation.Equipment(ActorSeat) && departure.To == CardLocation.DiscardPile &&
            entry.CardId == bagua && entry.From == CardLocation.Equipment(DonorSeat) && entry.To == departure.From &&
            draw.Sequence < departure.Sequence && departure.Sequence < entry.Sequence &&
            game.CreateSnapshot(ActorSeat).Players[ActorSeat].Equipment is [{ Id: var installed, Kind: CardKind.BaguaFormation, IsBone: false }] && installed == bagua,
            "The offered real Bagua replaces the exact non-equipment bone in the original Armor slot after the draw.");
        game = Cold(game, registry);
        var child = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Batch.Id == entry.BatchId);
        Require(child.Batch.ParentFrameId == producer.Id && child.Batch.AwaitingProgramFrameId == producer.Id &&
            child.Batch.Movements.SequenceEqual([entry]) && game.ResolutionStack.Any(frame => frame.Id == receipt.ParentFrameId),
            "The original Qieting turn keeps the exact real Bagua delivery observer after cold replay.");
        Answer(game, item => item.Parameters.GetValueOrDefault("option-id") == "continue");
        Reach(game, prompt => prompt is { PlayerSeat: NextSeat, Kind: DecisionKind.PlayCard });
        var options = Events<ActualEndedTurnEquipmentOptionIssuedEvent>(game).Where(fact => fact.ProgramFrameId == producer.Id).ToArray();
        Require(options is [{ Option: "draw", ActualDrawCount: 1 },
                    { Option: "equipment", EquipmentCardId: var delivered, ReplacedEquipmentCardId: var replaced }] &&
            delivered == bagua && replaced == bone && game.State.TurnNumber == turn + 1 &&
            !game.ResolutionStack.Any(frame => frame.Id == receipt.ParentFrameId) &&
            Events<ProgramBindingResolvedEvent>(game).Count(fact => fact.FrameId == producer.Id && fact.SkillId == Boundary && fact.Activated && fact.Completed) == 1,
            "The original boundary resolves the paid draw, bone replacement and turn return once in order.");
        _ = Cold(game, registry);
    }

    private static void Exercise(string general, string skill, ContentDeckPhysicalCard[] stock, int? existingArmor)
    {
        var (game, registry, bone, turn) = BeginDonorQieting(general, skill, stock, existingArmor);
        Reach(game, prompt => prompt.PlayerSeat == ActorSeat && prompt.SkillPrompt?.SkillId == skill &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "ordinary-qieting"));
        var producer = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == skill);
        var start = Events<OrdinaryQietingStartedEvent>(game).Single();
        Require(start.FrameId == producer.Id && start.Qualification.TurnOwnerSeat == DonorSeat && start.Qualification.ActualTurn == turn &&
            game.ResolutionStack.OfType<DeferredTurnEndFrame>().Any(frame => frame.Id == start.WindowId) &&
            producer.OrdinaryQieting is { Stage: OrdinaryQietingStage.Choice, Paid: false } &&
            (existingArmor is not null || game.CreateSnapshot(ActorSeat).Players[ActorSeat].Equipment.Count == 0),
            "The original quiet donor's actual turn owns Qieting, with the OL recipient's Armor free.");
        var choiceId = BoneChoice(game);
        game = Cold(game, registry);
        Require(BoneChoice(game) == choiceId, "Cold replay preserves the original masked equipment choice.");
        Answer(game, choice => choice.Id == choiceId);
        Reach(game, prompt => prompt is { PlayerSeat: DonorSeat, SkillPrompt.SkillId: Watch });
        var entry = game.CardMovements.Single(move => move.Reason.Value == MoveReason);
        var departures = game.CardMovements.Where(move => move.Reason == CardMoveReasons.EquipmentReplace).ToArray();
        Require(entry.CardId == bone && entry.From == CardLocation.Equipment(DonorSeat) && entry.To == CardLocation.Equipment(ActorSeat) &&
            Events<OrdinaryQietingEquipmentMovedEvent>(game).Count(fact => fact.FrameId == producer.Id && fact.CardId == bone &&
                fact.From == entry.From && fact.To == entry.To && fact.MovementSequence == entry.Sequence) == 1 &&
            !Events<EquipmentChangedEvent>(game).Any(fact => fact.ResolutionId == producer.Id && fact.CardId == bone && fact.CardKind == CardKind.Dodge),
            "Qieting records the exact matching-slot delivery without a public placement event claiming a printed Dodge.");
        Require(existingArmor is { } replaced
                ? departures is [var departure] && departure.CardId == replaced && departure.From == entry.To &&
                    departure.To == CardLocation.DiscardPile && departure.Sequence < entry.Sequence
                : departures.Length == 0,
            "Only Mobile Qieting replaces the original occupant, before the same physical bone arrives.");
        AssertBoneViews(game, ActorSeat, bone);
        game = Cold(game, registry);
        var child = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Batch.Id == entry.BatchId);
        Require(child.Batch.ParentFrameId == producer.Id && child.Batch.AwaitingProgramFrameId == producer.Id &&
            child.Batch.Movements.SequenceEqual([entry]) && game.ResolutionStack.Any(frame => frame.Id == start.WindowId) &&
            !Events<OrdinaryQietingCompletedEvent>(game).Any(fact => fact.FrameId == producer.Id),
            "The same original deferred turn end waits for the exact delivered bone's cold observer.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        Reach(game, prompt => prompt is { PlayerSeat: NextSeat, Kind: DecisionKind.PlayCard });
        Require(Events<OrdinaryQietingCompletedEvent>(game).Count(fact => fact.FrameId == producer.Id && fact.Paid) == 1 &&
            game.CardMovements.Count(move => move.Reason.Value == MoveReason) == 1 &&
            game.State.TurnNumber == turn + 1 && !game.ResolutionStack.Any(frame => frame.Id == start.WindowId),
            "The original Qieting and actual turn end both return once before the next player reaches Play.");
        AssertBoneViews(Cold(game, registry), ActorSeat, bone);

        ChoiceId BoneChoice(GameEngine state)
        {
            Require(P(state) is { PlayerSeat: ActorSeat, SourceSeat: DonorSeat, IsPrivate: true } prompt &&
                prompt.Choices.Any(choice => choice.Cards.SequenceEqual([bone]) && choice.Label.Contains("骨", StringComparison.Ordinal) &&
                    !choice.Label.Contains("闪", StringComparison.Ordinal)),
                "The stock Qieting choice includes the original Armor bone under its projected name, without exposing its printed Dodge.");
            return P(state)!.Choices.Single(choice => choice.Cards.SequenceEqual([bone])).Id;
        }
    }

    private static (GameEngine Game, ContentRegistry Registry, int Bone, int Turn) BeginDonorQieting(
        string general, string skill, ContentDeckPhysicalCard[] stock, int? existingArmor,
        int armorSeat = ActorSeat, int boneHolderSeat = DonorSeat)
    {
        var (game, registry) = Start(general, stock);
        var bone = game.CreateSnapshot(SourceSeat).Players[SourceSeat].Hand[0].Id;
        Accept(game, new UseProgramSkillCommand(SourceSeat, Gujing, "bone-path", [], [boneHolderSeat], game.Revision, P(game)!.PromptId));
        foreach (var option in new[] { $"card:{bone}", "slot:Armor", "finish" })
        {
            Reach(game, prompt => prompt.SkillPrompt?.SkillId == Gujing &&
                prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option") == option));
            Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option);
        }
        Settle(game);
        Require(Events<HappyWeiYanBonePlacedEvent>(game).Single() is { Holder: var holder, Slot: EquipmentSlot.Armor } && holder == boneHolderSeat,
            "Stock God Wei Yan places the genuine Dodge in another player's Armor as a bone.");
        AssertBoneViews(game, boneHolderSeat, bone);
        EndPlay(game, SourceSeat);
        Reach(game, prompt => prompt.PlayerSeat == ActorSeat && (prompt.SkillPrompt?.SkillId == skill || prompt.Kind == DecisionKind.PlayCard));
        if (P(game)?.SkillPrompt?.SkillId == skill)
            Skip(game);
        Reach(game, prompt => prompt is { PlayerSeat: ActorSeat, Kind: DecisionKind.PlayCard });
        EquipBagua(ActorSeat);
        EndPlay(game, ActorSeat);
        Reach(game, prompt => prompt is { PlayerSeat: DonorSeat, Kind: DecisionKind.PlayCard });
        EquipBagua(DonorSeat);
        var turn = game.State.TurnNumber;
        EndPlay(game, DonorSeat);
        Reach(game, prompt => prompt.PlayerSeat == ActorSeat && prompt.SkillPrompt?.SkillId == skill &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate"));
        Activate(game);
        return (game, registry, bone, turn);

        void EquipBagua(int seat)
        {
            if (seat != armorSeat || existingArmor is not { } installed)
                return;
            var action = game.GetLegalActions(seat).Single(item => item.Kind == LegalActionKind.Equip && item.CardId == installed);
            Accept(game, new PlayCardCommand(seat, installed, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
            Reach(game, prompt => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat);
            Require(game.CreateSnapshot(seat).Players[seat].Equipment is [{ Id: var physical, Kind: CardKind.BaguaFormation, IsBone: false }] &&
                physical == installed, "The original physical Bagua was natively equipped in the designated player's matching slot.");
        }
    }

    private static void AssertBoneViews(GameEngine game, int holder, int bone)
    {
        var known = game.CreateSnapshot(SourceSeat).Players[holder].Equipment.Single();
        Require(known.Id == bone && known is { Kind: CardKind.Dodge, Suit: Suit.Club, IsBone: true } &&
            Enumerable.Range(1, game.PlayerCount - 1).All(viewer => game.CreateSnapshot(viewer).Players[holder].Equipment.Single() is
                { Id: var id, Kind: CardSnapshot.UndisclosedKind, IsBone: true, OccupiedEquipmentSlot: EquipmentSlot.Armor } && id == bone),
            "Only the original Gujing source sees the printed Dodge while the other seats see the represented Armor bone.");
    }

    private static ContentDeckPhysicalCard[] DodgeStock() => Enumerable.Range(0, 32)
        .Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Club, index % 13 + 1)).ToArray();

    private static (ContentDeckPhysicalCard[] Stock, int Bagua) WithBagua(string general, ContentDeckPhysicalCard[] stock, int seat = ActorSeat)
    {
        var probe = Start(general, stock).Game;
        var bagua = probe.CreateSnapshot(seat).Players[seat].Hand[0].Id;
        var testDeck = stock.ToArray();
        testDeck[bagua - 1] = new("standard:bagua", Suit.Club, 2);
        return (testDeck, bagua);
    }

    private static bool IsOption(PromptChoice choice, string option) => choice.Parameters.GetValueOrDefault("option") == option;
    private static void EndPlay(GameEngine game, int seat) => Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
    private static IEnumerable<T> Events<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(Enumerable.Range(0, game.PlayerCount).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) ==
            SnapshotJson.Serialize(restored.CreateSnapshot(seat))), "Every original seat view survives cold command replay.");
        return restored;
    }

    private static (GameEngine Game, ContentRegistry Registry) Start(string general, ContentDeckPhysicalCard[] stock)
    {
        string[] generals = [WeiYan, general, Donor, Peer];
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(generals, stock));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = SourceSeat,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 8 }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral or DecisionKind.SelectFaction } selection)
        {
            if (selection.Kind == DecisionKind.SelectFaction)
                Answer(game, choice => choice.Parameters.GetValueOrDefault("faction-id") == "shu");
            else
                Accept(game, new SelectGeneralCommand(selection.PlayerSeat, generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, _ => true);
        }
        Settle(game);
        return (game, registry);
    }

    private sealed class Fixture(string[] generals, ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-qieting-bone", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, WeiYan, generals[ActorSeat]);
            var catalog = SkillProgramCatalog.Load($$"""
                {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[{"id":"{{Watch}}","revision":1,"triggers":[
                  {"id":"bone-move","window":"cardsMoved","subject":"owner","sourceZones":["equipment"],"movementReasons":["{{MoveReason}}","{{BoundaryMoveReason}}"],
                   "movementOccurrence":"perOwnerBatch","optional":false,
                   "effects":[{"op":"chooseOption","target":"owner","resultBind":"returned","options":[{"id":"continue"}]}]}]}]}
                """, $$"""
                {"schemaVersion":{{SkillProgramCatalog.PresentationSchemaVersion}},"skills":{"{{Watch}}":{
                 "name":"窃听移动","description":"等待原装备区的牌完成移动。","optionLabels":{"continue":"继续"} } } }
                """);
            builder.AddSkill(new(Watch, "窃听移动", "等待原装备区的牌完成移动。")
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            builder.AddGeneral(new(Donor, "骨钉持有人", "", Watch, "qun", 4));
            builder.AddGeneral(new(Peer, "其他角色", "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "窃听骨钉测试牌堆", 3, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "窃听骨钉场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }
}
