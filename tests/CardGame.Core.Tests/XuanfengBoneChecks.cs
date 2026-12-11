using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class XuanfengBoneChecks
{
    private const string Gujing = "happy:gujing", Xuanfeng = "boundary:xuanfeng-mobile", LingTong = "boundary:ling-tong-mobile";
    private const string BoneOwner = "fixture:xuanfeng-bone-gujing", Holder = "fixture:xuanfeng-bone-holder", Recipient = "fixture:xuanfeng-bone-recipient";
    private const string Watch = "fixture:xuanfeng-bone-watch", MovementReason = "skill-program.boundary:xuanfeng-mobile.SelectAndMoveOwnedCard";
    private const string Mode = "identity:classic-xuanfeng-bone", Deck = "fixture:xuanfeng-bone-deck";
    private static readonly string[] Generals = [BoneOwner, LingTong, Holder, Recipient];

    public static void XuanfengMovesOtherOwnersBoneAfterActualDiscardCold()
    {
        const int source = 0, actor = 1, holder = 2, recipient = 3;
        var (game, registry) = Start();
        var bone = game.CreateSnapshot(source).Players[source].Hand[0].Id;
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
            "Gujing places a physical Dodge as the only field card in another player's Armor.");
        AssertBoneViews(game, holder);
        Accept(game, new EndPlayPhaseCommand(source, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { PlayerSeat: source, Kind: DecisionKind.DiscardCards } or
            { PlayerSeat: actor, Kind: DecisionKind.PlayCard });
        if (P(game) is { PlayerSeat: source, Kind: DecisionKind.DiscardCards } sourceDiscard)
        {
            PayDiscard(game, sourceDiscard);
            Reach(game, prompt => prompt is { PlayerSeat: actor, Kind: DecisionKind.PlayCard });
        }
        Accept(game, new EndPlayPhaseCommand(actor, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { PlayerSeat: actor, Kind: DecisionKind.DiscardCards });
        var discard = P(game)!;
        Require(discard.RequiredCardCount == 2, "The real Ling Tong must pay two cards in his own discard phase.");
        var paid = PayDiscard(game, discard);
        Reach(game, prompt => prompt is { PlayerSeat: actor, SkillPrompt.SkillId: Xuanfeng } &&
            prompt.Choices.Any(choice => Action(choice) == "activate"));
        var turn = game.State.TurnNumber;
        var phaseInvocations = Events<NativeLogicalDiscardInvocationRecordedEvent>(game).Where(fact =>
            fact.Phase is { Kind: ActualDiscardRecoveryPhaseKind.Discard, ActorSeat: actor, ActualTurnOwnerSeat: actor } &&
            fact.ExecutorSeat == actor && fact.TurnNumber == turn).Select(fact => fact.InvocationId).ToHashSet();
        var materials = Events<NativeLogicalDiscardMaterialCompletedEvent>(game).Where(fact => phaseInvocations.Contains(fact.InvocationId)).ToArray();
        var window = game.ResolutionStack.OfType<ProgramLifecycleTriggerWindowFrame>().Single(frame =>
            frame.OwnerSeat == actor && frame.Window == SkillProgramTriggerWindow.DiscardPhaseEnded);
        Require(materials.Length == 2 && materials.Select(fact => fact.CardId).ToHashSet().SetEquals(paid) &&
            materials.All(fact => fact.From == CardLocation.Hand(actor) && fact.To == CardLocation.DiscardPile) &&
            window.Candidates.Any(candidate => candidate.SkillId == Xuanfeng && candidate.BindingId == "discard-phase"),
            "The original Xuanfeng opportunity belongs to the actual phase-end window after both physical discards.");

        Answer(game, choice => Action(choice) == "activate");
        Reach(game, prompt => prompt is { PlayerSeat: actor, SkillPrompt.SkillId: Xuanfeng } && prompt.Choices.Any(choice =>
            choice.Parameters.GetValueOrDefault("result-bind") == "xuanfeng-branch"));
        Require(P(game)!.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option-id") == "move"),
            "Xuanfeng offers its move branch when the sole equipment-area card is an Armor bone printed as Dodge.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "move");
        Reach(game, prompt => prompt is { PlayerSeat: actor, SkillPrompt.SkillId: Xuanfeng } &&
            prompt.Choices.Any(choice => Action(choice) == "boundary-ling-tong-equipment"));
        var parent = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Xuanfeng);
        Require(parent.WindowContext?.ParentFrameId == window.Id && P(game)!.Choices is [var toSource, var toRecipient] &&
            toSource.Targets.SequenceEqual([holder, source]) && toRecipient.Targets.SequenceEqual([holder, recipient]),
            "The pair selector offers only the two legal transfers between distinct other living seats.");
        Answer(game, choice => choice.Targets.SequenceEqual([holder, recipient]));
        Reach(game, prompt => prompt is { PlayerSeat: actor, SkillPrompt.SkillId: Xuanfeng } &&
            prompt.Choices.Any(choice => Action(choice) == "select-and-move-owned-card"));
        var beforeSave = MaskedCardChoice(game);
        game = Cold(game, registry);
        Require(MaskedCardChoice(game) == beforeSave &&
            Events<BoundaryLingTongEquipmentPairSelectedEvent>(game).Single() is { SourceSeat: holder, DestinationSeat: recipient } pair &&
            pair.FrameId == parent.Id, "Cold replay restores the original other-seat pair and masked physical choice.");
        Answer(game, choice => choice.Id == beforeSave);
        Reach(game, prompt => prompt is { PlayerSeat: holder, SkillPrompt.SkillId: Watch });
        var movement = game.CardMovements.Single(move => move.Reason.Value == MovementReason);
        Require(movement.CardId == bone && movement.From == CardLocation.Equipment(holder) &&
            movement.To == CardLocation.Equipment(recipient), "The chosen physical bone was delivered to the selected matching slot.");
        AssertBoneViews(game, recipient);
        game = Cold(game, registry);
        var child = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Batch.Id == movement.BatchId);
        Require(child.Batch.ParentFrameId == parent.Id && child.Batch.AwaitingProgramFrameId == parent.Id &&
            child.Batch.Movements.SequenceEqual([movement]) && game.ResolutionStack.Any(frame => frame.Id == window.Id),
            "Cold replay preserves the exact delivered movement child and its original discard-phase ancestor.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        Reach(game, prompt => prompt is { PlayerSeat: holder, Kind: DecisionKind.PlayCard });
        Require(Events<ProgramBindingResolvedEvent>(game).Count(fact => fact.FrameId == parent.Id && fact.SkillId == Xuanfeng &&
                fact.BindingId == "discard-phase" && fact.Activated && fact.Completed) == 1 &&
            game.CardMovements.Count(move => move.Reason.Value == MovementReason) == 1 &&
            game.State.TurnNumber == turn + 1 && !game.ResolutionStack.Any(frame => frame.Id == window.Id),
            "The original discard phase and its Xuanfeng binding finish once before the next player reaches Play.");
        AssertBoneViews(Cold(game, registry), recipient);

        ChoiceId MaskedCardChoice(GameEngine state)
        {
            var choice = P(state)!.Choices.Single(item => Action(item) == "select-and-move-owned-card");
            Require(choice.Cards.SequenceEqual([bone]) && choice.Label.Contains("骨", StringComparison.Ordinal) &&
                Enumerable.Range(0, state.PlayerCount).All(seat => state.CreateSnapshot(seat).PendingDecision?.Choices
                    .All(item => !item.Label.Contains("闪", StringComparison.Ordinal)) != false),
                "The actual field choice identifies the represented bone while concealing its printed Dodge name.");
            return choice.Id;
        }

        void AssertBoneViews(GameEngine state, int seat)
        {
            var known = state.CreateSnapshot(source).Players[seat].Equipment.Single();
            Require(known.Id == bone && known is { Kind: CardKind.Dodge, Suit: Suit.Club, IsBone: true } &&
                Enumerable.Range(1, state.PlayerCount - 1).All(viewer =>
                    state.CreateSnapshot(viewer).Players[seat].Equipment.Single() is
                        { Id: var id, Kind: CardSnapshot.UndisclosedKind, IsBone: true, OccupiedEquipmentSlot: EquipmentSlot.Armor } && id == bone),
                "Only the actual Gujing source knows the printed Dodge while the other seats see the represented Armor bone.");
        }
    }

    private static int[] PayDiscard(GameEngine game, PendingDecision prompt)
    {
        var cards = prompt.ValidCardIds.Take(prompt.RequiredCardCount).ToArray();
        Accept(game, new DiscardCardsCommand(prompt.PlayerSeat, cards, prompt.PromptId, game.Revision));
        return cards;
    }

    private static string? Action(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action");
    private static IEnumerable<T> Events<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(Enumerable.Range(0, game.PlayerCount).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) ==
            SnapshotJson.Serialize(restored.CreateSnapshot(seat))), "Every original seat view survives cold command replay.");
        return restored;
    }

    private static (GameEngine Game, ContentRegistry Registry) Start()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = 0,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = true, AdvanceAfterHumanCommands = false, MaxTurns = 8 }, registry);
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

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-xuanfeng-bone", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, "happy:shen-wei-yan", LingTong);
            var catalog = SkillProgramCatalog.Load($$"""
                {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[{"id":"{{Watch}}","revision":1,"triggers":[
                  {"id":"bone-move","window":"cardsMoved","subject":"owner","sourceZones":["equipment"],"movementReasons":["{{MovementReason}}"],
                   "movementOccurrence":"perOwnerBatch","optional":false,
                   "effects":[{"op":"chooseOption","target":"owner","resultBind":"returned","options":[{"id":"continue"}]}]}]}]}
                """, $$"""
                {"schemaVersion":{{SkillProgramCatalog.PresentationSchemaVersion}},"skills":{"{{Watch}}":{
                 "name":"旋风移动","description":"等待场上牌移动结算。","optionLabels":{"continue":"继续"} } } }
                """);
            builder.AddSkill(new(Watch, "旋风移动", "等待场上牌移动结算。")
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            builder.AddGeneral(new(BoneOwner, "骨径场景", "", Gujing, "shu", 4));
            builder.AddGeneral(new(Holder, "骨钉持有人", "", Watch, "qun", 4));
            builder.AddGeneral(new(Recipient, "旋风移动目标", "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "旋风骨钉测试牌堆", 6, 0, []) { PhysicalCards = Enumerable.Range(0, 40)
                .Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Club, index % 13 + 1)).ToArray() });
            builder.AddMode(new(Mode, "旋风骨钉场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
