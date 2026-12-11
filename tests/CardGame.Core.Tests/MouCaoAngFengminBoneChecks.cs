using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class MouCaoAngFengminBoneChecks
{
    private const string WeiYan = "happy:shen-wei-yan", Gujing = "happy:gujing", CaoAng = "mou:cao-ang", Fengmin = "mou:fengmin";
    private const string BoneSource = "fixture:fengmin-gujing", Holder = "fixture:fengmin-bone-holder", Peer = "fixture:fengmin-bone-peer";
    private const string Watch = "fixture:fengmin-bone-gain", DrawReason = "skill-program.mou:fengmin.draw";
    private const string Mode = "identity:classic-fengmin-bone", Deck = "fixture:fengmin-bone-deck";
    private const int SourceSeat = 0, HolderSeat = 1, ActorSeat = 2;
    private static readonly string[] Generals = [BoneSource, Holder, CaoAng, Peer];

    public static void FengminCountsRemainingArmorBoneCold()
    {
        var stock = Enumerable.Range(0, 36).Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Club, index % 13 + 1)).ToArray();
        var opening = Start(stock).Game;
        var weapon = opening.CreateSnapshot(HolderSeat).Players[HolderSeat].Hand[0].Id;
        var actorHand = opening.CreateSnapshot(ActorSeat).Players[ActorSeat].Hand;
        var first = actorHand[0].Id;
        var second = actorHand[1].Id;
        stock[weapon - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[first - 1] = new("standard:dismantlement", Suit.Spade, 3);
        stock[second - 1] = new("standard:dismantlement", Suit.Spade, 4);
        var (game, registry) = Start(stock);

        var bone = game.CreateSnapshot(SourceSeat).Players[SourceSeat].Hand[0].Id;
        Accept(game, new UseProgramSkillCommand(SourceSeat, Gujing, "bone-path", [], [HolderSeat], game.Revision, P(game)!.PromptId));
        foreach (var option in new[] { $"card:{bone}", "slot:Armor", "finish" })
        {
            Reach(game, prompt => prompt.SkillPrompt?.SkillId == Gujing &&
                prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option") == option));
            Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option);
        }
        Settle(game);
        Require(Events<HappyWeiYanBonePlacedEvent>(game).Single() is { Holder: HolderSeat, Slot: EquipmentSlot.Armor } &&
            game.CreateSnapshot(SourceSeat).Players[HolderSeat].Equipment is [{ Id: var id, Kind: CardKind.Dodge, IsBone: true }] && id == bone,
            "The genuine non-equipment Dodge is placed by stock Gujing in the intended Armor slot.");
        EndPlay(game, SourceSeat);
        ReachPlay(game, HolderSeat);
        var equip = game.GetLegalActions(HolderSeat).Single(action => action.Kind == LegalActionKind.Equip && action.CardId == weapon);
        Accept(game, new PlayCardCommand(HolderSeat, weapon, equip.TargetSeats, game.Revision, P(game)!.PromptId, equip.PlayedCardKind));
        ReachPlay(game, HolderSeat);
        Require(game.CreateSnapshot(ActorSeat).Players[HolderSeat].Equipment.Select(card => card.Id).ToHashSet().SetEquals([bone, weapon]),
            "The holder actually equips the real Crossbow beside the original Armor bone.");
        EndPlay(game, HolderSeat);
        ReachPlay(game, ActorSeat);

        var turn = game.State.TurnNumber;
        Dismantle(first, weapon);
        Reach(game, IsGain);
        var promptId = P(game)!.PromptId;
        var paid = Events<MouCaFengminPaidEvent>(game).Single();
        var outcome = Events<MouCaDrawReturnedEvent>(game).Single();
        var parent = FengminRoot(game);
        var loss = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Id == paid.BatchId);
        var gain = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Batch.ParentFrameId == parent.Id);
        var departure = loss.Batch.Movements.Single(move => move.CardId == weapon && move.From == CardLocation.Equipment(HolderSeat));
        var draws = Draws(game);
        var drawnIds = draws.Select(move => move.CardId).ToArray();
        var receipt = parent.NativeOperationDrawReturns.Single();
        Require(paid is { Owner: ActorSeat, TurnOwner: ActorSeat, Loser: HolderSeat, Count: 4 } && paid.Turn == turn && paid.FrameId == parent.Id &&
            parent.WindowContext?.ParentFrameId == loss.Id && parent.MouCaoAng is { Stage: MouCaoAngStage.DrawChildren, Requested: 4 } &&
            departure.To == CardLocation.Processing && game.CreateSnapshot(ActorSeat).Players[HolderSeat].Equipment is
                [{ Id: var left, Kind: CardSnapshot.UndisclosedKind, IsBone: true, OccupiedEquipmentSlot: EquipmentSlot.Armor }] && left == bone,
            "One original foreign equipment loss leaves precisely the physical Armor bone and pays for four empty slots.");
        Require(receipt is { Operation: SkillProgramEffectOp.ResolveMouCaoAngFengmin, Outcome: { RecipientSeat: ActorSeat, RequestedCount: 4, Replacement: null } } &&
            receipt.Reason.Value == DrawReason && receipt.Outcome.ActualDrawIds.SequenceEqual(drawnIds) && receipt.Outcome.SequenceBefore >= departure.Sequence &&
            drawnIds.Length == 4 && drawnIds.Distinct().Count() == 4 && draws.All(move => move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(ActorSeat)) &&
            gain.Batch.Movements.Count > 0 && gain.Batch.Movements.All(move => drawnIds.Contains(move.CardId)) &&
            outcome is { Requested: 4, Actual: 4, Replacement: 0 } && outcome.FrameId == parent.Id &&
            !Events<MouCaCompletedEvent>(game).Any(fact => fact.FrameId == parent.Id),
            "The same Fengmin issues and draws four real cards before the original gain observer returns.");

        game = Cold(game, registry);
        Require(P(game)?.PromptId == promptId && FengminRoot(game).Id == parent.Id &&
            FengminRoot(game).NativeOperationDrawReturns.Single().Outcome.ActualDrawIds.SequenceEqual(drawnIds) &&
            game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Any(frame => frame.Id == gain.Id && frame.Batch.Movements.SequenceEqual(gain.Batch.Movements)) &&
            Draws(game).SequenceEqual(draws), "Cold replay retains the one original paid draw and its exact gain child.");
        for (var returned = 0; returned < draws.Length; returned++)
        {
            Reach(game, prompt => IsGain(prompt) || prompt is { PlayerSeat: ActorSeat, Kind: DecisionKind.PlayCard });
            if (!IsGain(P(game)!)) break;
            Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        }
        ReachPlay(game, ActorSeat);
        Dismantle(second, bone);
        Reach(game, prompt => IsGain(prompt) || prompt is { PlayerSeat: ActorSeat, Kind: DecisionKind.PlayCard });
        Require(P(game) is { PlayerSeat: ActorSeat, Kind: DecisionKind.PlayCard } && game.State.TurnNumber == turn &&
            game.CreateSnapshot(ActorSeat).Players[HolderSeat].Equipment.Count == 0 &&
            game.CardMovements.Count(move => move.CardId == bone && move.From == CardLocation.Equipment(HolderSeat) && move.To == CardLocation.Processing) == 1 &&
            game.CreateCardZoneDiagnostics().Where(card => card.CardId == weapon || card.CardId == bone).All(card => card.Location == CardLocation.DiscardPile) &&
            Events<MouCaFengminPaidEvent>(game).SequenceEqual([paid]) && Events<MouCaDrawReturnedEvent>(game).SequenceEqual([outcome]) &&
            Events<MouCaCompletedEvent>(game).Count(fact => fact.FrameId == parent.Id) == 1 && Draws(game).SequenceEqual(draws),
            "The second actual Dismantlement discards the bone on the same turn without repeating Fengmin or its draw.");
        _ = Cold(game, registry);

        void Dismantle(int trick, int equipment)
        {
            var action = game.GetLegalActions(ActorSeat).Single(item => item is { Kind: LegalActionKind.Dismantlement, ConversionSource: null } &&
                item.CardId == trick && item.TargetCardId == equipment && item.TargetSeats.SequenceEqual([HolderSeat]));
            Accept(game, new PlayCardCommand(ActorSeat, trick, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind, equipment));
        }
    }

    private static ProgramSkillFrame FengminRoot(GameEngine game) => game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Fengmin);
    private static CardMovementRecord[] Draws(GameEngine game) => game.CardMovements.Where(move => move.Reason.Value == DrawReason).ToArray();
    private static bool IsGain(PendingDecision prompt) => prompt is { PlayerSeat: ActorSeat, SkillPrompt.SkillId: Watch };
    private static void EndPlay(GameEngine game, int seat) => Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
    private static void ReachPlay(GameEngine game, int seat) => Reach(game, prompt => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat);
    private static IEnumerable<T> Events<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(restored.CreateSnapshot(seat))),
            "Every seat view and exact physical movement survive cold replay.");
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
        public PackageManifest Manifest { get; } = new("fixture-fengmin-bone", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var catalog = SkillProgramCatalog.Load($$"""
                {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[{"id":"{{Watch}}","revision":1,"triggers":[
                  {"id":"paid-fengmin","window":"cardsGained","subject":"owner","destinationZones":["hand"],
                   "movementReasons":["{{DrawReason}}"],"movementOccurrence":"perBatch","optional":false,"isSkillInvocation":false,
                   "effects":[{"op":"chooseOption","target":"owner","resultBind":"paid","options":[{"id":"continue"}]}]}]}]}
                """, $$"""
                {"schemaVersion":{{SkillProgramCatalog.PresentationSchemaVersion}},"skills":{"{{Watch}}":{
                 "name":"丰愍得牌","description":"等待丰愍实际得牌结算。","optionLabels":{"continue":"继续"} } } }
                """);
            builder.AddSkill(new(Watch, "丰愍得牌", "等待丰愍实际得牌结算。")
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            CharacterFixtureContent.Register(new GainWatchBuilder(builder), WeiYan, CaoAng);
            builder.AddGeneral(new(BoneSource, "骨径场景", "", Gujing, "shu", 4));
            builder.AddGeneral(new(Holder, "装备持有者", "", "standard:none", "qun", 4));
            builder.AddGeneral(new(Peer, "同桌", "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "丰愍骨钉测试牌堆", 3, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "丰愍骨钉场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class GainWatchBuilder(IContentRegistryBuilder inner) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => inner.AddGeneral(general.Id == CaoAng
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Watch] } : general);
        public void AddSkill(ContentSkillDefinition skill) => inner.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => inner.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => inner.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => inner.AddMode(mode);
    }
}
