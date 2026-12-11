using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class WoodenOxExchangeChecks
{
    private const string Gujing = "happy:gujing", Ganlu = "boundary:ganlu-mobile";
    private const string BoneOwner = "fixture:ganlu-ox-gujing", Holder = "fixture:ganlu-ox-holder", Peer = "fixture:ganlu-ox-peer", Other = "fixture:ganlu-ox-other";
    private const string Watch = "fixture:ganlu-ox-movement", Deck = "fixture:ganlu-ox-deck";
    private const string Mode = "identity:classic-ganlu-ox-4";
    private const string ExchangeReason = "skill-program.boundary:ganlu-mobile.equipment-exchange";
    private static readonly string[] Generals = [BoneOwner, Peer, Holder, Other];

    public static void GanluCarriesLoadedOxGrainOnceDespiteOxBoneCold()
    {
        const int gujingOwner = 0, recipient = 1, holder = 2;
        var (game, registry) = Start();
        var bone = game.CreateSnapshot(gujingOwner).Players[gujingOwner].Hand.First().Id;
        var holderHand = game.CreateSnapshot(holder).Players[holder].Hand;
        var ox = holderHand[0].Id;
        var grain = holderHand[1].Id;
        var returningOx = game.CreateSnapshot(recipient).Players[recipient].Hand.First().Id;
        var play = P(game)!;
        Accept(game, new UseProgramSkillCommand(gujingOwner, Gujing, "bone-path", [], [holder], game.Revision, play.PromptId));
        foreach (var option in new[] { $"card:{bone}", "slot:Armor", "finish" })
        {
            Reach(game, prompt => prompt.SkillPrompt?.SkillId == Gujing &&
                prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option") == option));
            Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option);
        }
        Settle(game);
        Require(Events<HappyWeiYanBonePlacedEvent>(game).Single() is { Holder: holder, Slot: EquipmentSlot.Armor } &&
            game.CreateSnapshot(gujingOwner).Players[holder].Equipment.Any(card => card.Id == bone &&
                card is { IsBone: true, Kind: CardKind.WoodenOx, OccupiedEquipmentSlot: EquipmentSlot.Armor }),
            "The original second printed Wooden Ox really occupies Armor as a Gujing bone.");

        Accept(game, new EndPlayPhaseCommand(gujingOwner, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: recipient });
        Accept(game, new PlayCardCommand(recipient, returningOx, [], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: recipient });
        Accept(game, new EndPlayPhaseCommand(recipient, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: holder });
        game = Cold(game, registry);
        var beforeStorage = game.CreateSnapshot(holder);
        Require(beforeStorage.Players[holder].Equipment is [{ Id: var equipped, IsBone: true }] && equipped == bone &&
            beforeStorage.Players[holder].Hand.Any(card => card.Id == grain) &&
            game.GetLegalActions(holder).All(action => action.Kind != LegalActionKind.UseEquipmentEffect ||
                action.EquipmentKind != CardKind.WoodenOx),
            "The sole Ox-printed Armor bone offers no printed storage action even with a real hand card available.");
        var beforeRevision = game.Revision;
        var beforeCommands = game.AcceptedCommands.Count;
        var beforeMoves = game.CardMovements.ToArray();
        var rejected = game.Submit(new UseEquipmentEffectCommand(holder, CardKind.WoodenOx, [grain], [],
            beforeRevision, P(game)!.PromptId));
        Require(!rejected.Accepted && rejected.Error?.Code == CommandErrorCode.IllegalAction && game.Revision == beforeRevision &&
            game.AcceptedCommands.Count == beforeCommands && game.CardMovements.SequenceEqual(beforeMoves) &&
            SnapshotJson.Serialize(game.CreateSnapshot(holder)) == SnapshotJson.Serialize(beforeStorage),
            "Cold public storage with only an Ox-printed bone rejects before taking its original hand grain or consuming a use.");

        Accept(game, new PlayCardCommand(holder, ox, [], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: holder });
        var storage = game.GetLegalActions(holder).Single(action => action.Kind == LegalActionKind.UseEquipmentEffect &&
            action.EquipmentKind == CardKind.WoodenOx);
        Require(storage.SelectableCardIds.SequenceEqual([grain]),
            "The stock Ox in Treasure can store the remaining original physical hand card.");
        Accept(game, new UseEquipmentEffectCommand(holder, CardKind.WoodenOx, [grain], [], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: holder });
        var initial = game.CreateSnapshot(holder).Players[holder];
        Require(initial.Equipment.Any(card => card.Id == ox && !card.IsBone) &&
            initial.Equipment.Any(card => card.Id == bone && card.IsBone) &&
            initial.WoodenOxGrain is [{ Id: var stored }] && stored == grain,
            "The same participant has the loaded true Ox and a distinct Ox-printed Armor bone.");
        game = Cold(game, registry);
        var ganlu = game.GetLegalActions(holder).Single(action => action.ProgramSkillId == Ganlu &&
            action.ProgramActivationId == "exchange-equipment");
        Require(ganlu.SelectableTargetSeats.Contains(holder) && ganlu.SelectableTargetSeats.Contains(recipient),
            "Stock mobile Ganlu permits the self-inclusive exchange with the other equipped participant.");
        Accept(game, new UseProgramSkillCommand(holder, Ganlu, "exchange-equipment", [], [recipient, holder],
            game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { PlayerSeat: holder, SkillPrompt.SkillId: Watch });
        var producer = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Ganlu);
        var received = AssertExchange(game);
        var child = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Batch.Id == received[0].BatchId);
        Require(child.Batch.ParentFrameId == producer.Id && child.Batch.Movements.SequenceEqual(received),
            "The original Ganlu waits for the exact atomic native movement watcher.");
        game = Cold(game, registry);
        Require(AssertExchange(game).SequenceEqual(received) &&
            game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Id == child.Id).Batch.Movements.SequenceEqual(received),
            "Cold replay preserves the exact atomic swap and in-flight watcher.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: holder });
        Require(AssertExchange(game).SequenceEqual(received) && Events<ProgramSkillResolvedEvent>(game).Count(fact =>
                fact.FrameId == producer.Id && fact.SkillId == Ganlu && fact.Completed) == 1,
            "The original Ganlu returns from cold exactly once without repeating any equipment or grain movement.");
        _ = Cold(game, registry);

        CardMovementRecord[] AssertExchange(GameEngine state)
        {
            var equipmentMoves = state.CardMovements.Where(move => move.Reason.Value == ExchangeReason &&
                move.From.Zone == CardZoneKind.Equipment).ToArray();
            var transferredGrain = state.CardMovements.Single(move => move.CardId == grain &&
                move.From == CardLocation.WoodenOxGrain(holder));
            var target = state.CreateSnapshot(recipient).Players[recipient];
            Require(equipmentMoves.Length == 3 &&
                equipmentMoves.Where(move => move.From == CardLocation.Equipment(holder) && move.To == CardLocation.Equipment(recipient))
                    .Select(move => move.CardId).ToHashSet().SetEquals([ox, bone]) &&
                equipmentMoves.Count(move => move.CardId == returningOx && move.From == CardLocation.Equipment(recipient) &&
                    move.To == CardLocation.Equipment(holder)) == 1 &&
                transferredGrain.To == CardLocation.WoodenOxGrain(recipient) && transferredGrain.BatchId == equipmentMoves[0].BatchId,
                "Only the active Ox carries the original grain, once in the same native equipment swap.");
            Require(target.Equipment.Any(card => card.Id == ox && !card.IsBone) &&
                target.Equipment.Any(card => card.Id == bone &&
                    card is { IsBone: true, OccupiedEquipmentSlot: EquipmentSlot.Armor }) &&
                target.WoodenOxGrain is [{ Id: var delivered }] && delivered == grain &&
                state.CreateSnapshot(holder).Players[holder].WoodenOxGrainCount == 0 &&
                state.CreateSnapshot(holder).Players[recipient].WoodenOxGrain is { Count: 0 },
                "The destination still has the represented Armor bone and sees the exact private grain under the actual Ox.");
            return [.. equipmentMoves, transferredGrain];
        }
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(Enumerable.Range(0, game.PlayerCount).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) ==
            SnapshotJson.Serialize(restored.CreateSnapshot(seat))), "All seat views survive the same cold accepted command journal.");
        return restored;
    }

    private static IEnumerable<T> Events<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private static (GameEngine Game, ContentRegistry Registry) Start()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new StandardActiveSkillExpansionPackage(includeJijiu: true),
            new StandardRescueSkillExpansionPackage(), new StandardClassicGeneralPackage(), new Fixture());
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
        Require(P(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 }, "The stock Gujing carrier starts the original identity turn.");
        return (game, registry);
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ganlu-ox", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var catalog = SkillProgramCatalog.Load($$"""
                {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[{"id":"{{Watch}}","revision":1,"triggers":[
                  {"id":"exchange-paid","window":"cardsMoved","subject":"owner","sourceZones":["equipment"],"movementReasons":["{{ExchangeReason}}"],
                   "movementOccurrence":"perOwnerBatch","optional":false,
                   "effects":[{"op":"chooseOption","target":"owner","resultBind":"returned","options":[{"id":"continue"}]}]}]}]}
                """, $$"""
                {"schemaVersion":{{SkillProgramCatalog.PresentationSchemaVersion}},"skills":{"{{Watch}}":{
                 "name":"甘露结算","description":"等待本次装备交换结算。","optionLabels":{"continue":"继续"} } } }
                """);
            builder.AddSkill(new(Watch, "甘露结算", "等待本次装备交换结算。")
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            builder.AddGeneral(new(BoneOwner, "骨钉场景", "", Gujing, "shu", 4));
            builder.AddGeneral(new(Holder, "甘露场景", "", Ganlu, "wu", 4, [Watch]));
            builder.AddGeneral(new(Peer, "交换对象", "", "standard:none", "qun", 8));
            builder.AddGeneral(new(Other, "场景角色", "", "standard:none", "qun", 8));
            builder.AddDeck(new(Deck, "甘露测试牌堆", 2, 0, []) { PhysicalCards = Enumerable.Range(0, 24)
                .Select(index => new ContentDeckPhysicalCard("classic:wooden-ox", Suit.Diamond, index % 13 + 1)).ToArray() });
            builder.AddMode(new(Mode, "甘露测试场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
