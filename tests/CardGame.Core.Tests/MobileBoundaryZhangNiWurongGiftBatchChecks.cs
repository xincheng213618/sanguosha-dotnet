using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class MobileBoundaryZhangNiWurongGiftBatchChecks
{
    private const string ZhangNi = "boundary:zhang-ni-mobile", Wurong = "boundary:wurong-mobile";
    private const string Watch = "fixture:wurong-mixed-gift-watch", Mode = "identity:classic-wurong-gift-batch", Deck = "fixture:wurong-gift-deck";
    private const string GiftReason = "skill-program.boundary-zhang-ni.wurong.gift";
    private static readonly string[] Generals = [ZhangNi, "fixture:wurong-recipient", "fixture:wurong-peer-a", "fixture:wurong-peer-b"];

    internal static void WurongPaysOneMixedHandEquipmentGiftBatchCold()
    {
        const int giver = 0, recipient = 1, observer = 2;
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 31, PlayerCount = 4, HumanSeat = giver, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } setup)
            Accept(game, new SelectGeneralCommand(setup.PlayerSeat, Generals[setup.PlayerSeat], game.Revision, setup.PromptId));

        var play = Next(game);
        Require(play is { PlayerSeat: giver, Kind: DecisionKind.PlayCard }, "Zhang Ni reaches the first actual Play phase with ordinary equipment in hand.");
        var armor = game.CreateSnapshot(giver).Players[giver].Hand.First(card => card.Kind == CardKind.BaguaFormation).Id;
        var equip = game.GetLegalActions(giver).Single(action => action.CardId == armor && action.Kind == LegalActionKind.Equip);
        Accept(game, new PlayCardCommand(giver, armor, equip.TargetSeats, game.Revision, play.PromptId, equip.PlayedCardKind));
        play = Next(game);
        Require(play is { PlayerSeat: giver, Kind: DecisionKind.PlayCard } && game.CreateSnapshot(observer).Players[giver].Equipment.Any(card => card.Id == armor),
            "The selected ordinary armor is physically equipped and visible to another seat.");
        var hand = game.CreateSnapshot(giver).Players[giver].Hand.First(card => card.Id != armor).Id;
        Require(game.CreateSnapshot(observer).Players[giver].Hand.All(card => card.Id != hand), "The other payment card is still private in the giver's hand.");

        Accept(game, new UseProgramSkillCommand(giver, Wurong, "private-mouyi", [], [recipient], game.Revision, play.PromptId));
        Require(Next(game) is { PlayerSeat: giver, SkillPrompt.SkillId: Wurong, IsPrivate: true }, "Zhang Ni privately commits his strategy.");
        Branch(game, "suppress");
        Require(Next(game) is { PlayerSeat: recipient, SkillPrompt.SkillId: Wurong, IsPrivate: true } && !Facts<BoundaryWurongRevealedEvent>(game).Any(),
            "The recipient chooses privately before either strategy is revealed.");
        Branch(game, "submit");
        Require(Next(game) is { PlayerSeat: giver, SkillPrompt.SkillId: Wurong } take && take.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "select-and-move-owned-card"),
            "The original suppress and submit branch first takes one actual card from the other seat.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("program-action") == "select-and-move-owned-card");
        Require(Next(game) is { PlayerSeat: giver, SkillPrompt.SkillId: Wurong, IsPrivate: true }, "That same branch now requires a private two-card gift.");
        var root = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Wurong);
        Branch(game, "card", hand);
        Branch(game, "card", armor);
        Require(game.CreateSnapshot(giver).Players[giver].Hand.Any(card => card.Id == hand) &&
            game.CreateSnapshot(observer).Players[giver].Equipment.Any(card => card.Id == armor) &&
            !Facts<BoundaryWurongGiftPaidEvent>(game).Any(), "The original two selections are an unpaid draft across both source zones.");
        Branch(game, "pay");

        var prompt = Next(game);
        Require(prompt is { PlayerSeat: recipient, SkillPrompt.SkillId: Watch }, "The actual receiving seat pauses in its declared per-batch CardsGained observer.");
        var watch = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Watch);
        var gain = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Id == watch.WindowContext!.ParentFrameId);
        var actual = game.CardMovements.Where(move => move.Reason.Value == GiftReason).ToArray();
        var paid = Facts<BoundaryWurongGiftPaidEvent>(game).Single();
        var entities = Facts<BoundaryWurongGiftEntityEvent>(game).ToArray();
        Require(gain.Batch.ParentFrameId == root.Id && gain.Batch.AwaitingProgramFrameId == root.Id && gain.Batch.OriginOwnerSeat == giver &&
            paid is { Giver: giver, Recipient: recipient, Count: 2 } && paid.FrameId == root.Id &&
            game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == root.Id).BoundaryWurong is { Stage: BoundaryWurongStage.GiftChildren } &&
            actual is [var handMove, var equipMove] && handMove.CardId == hand && handMove.From == CardLocation.Hand(giver) &&
            equipMove.CardId == armor && equipMove.From == CardLocation.Equipment(giver) && actual.All(move =>
                move.To == CardLocation.Hand(recipient) && move.Disclosure == CardMovementDisclosure.Unspecified && move.Sequence > paid.Before && move.Sequence <= paid.After) &&
            entities.SequenceEqual(actual.Select(move => new BoundaryWurongGiftEntityEvent(root.Id, move.CardId, move.From, move.To, move.Sequence))) &&
            game.CreateSnapshot(recipient).Players[recipient].Hand.Count(card => card.Id == hand || card.Id == armor) == 2 &&
            game.CreateSnapshot(observer).Players[recipient].Hand.All(card => card.Id != hand && card.Id != armor),
            "The confirmed exact two entities enter the original recipient's hand with their distinct physical sources and default disclosure.");

        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        var restoredGain = restored.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Id == gain.Id);
        Require(P(restored)?.PromptId == prompt.PromptId && restoredGain.Batch.ParentFrameId == root.Id &&
            restoredGain.Batch.Movements.SequenceEqual(gain.Batch.Movements) &&
            Facts<BoundaryWurongGiftPaidEvent>(restored).SequenceEqual([paid]) && Facts<BoundaryWurongGiftEntityEvent>(restored).SequenceEqual(entities),
            "Cold replay preserves the exact private paid observer, original giver and both physical gift records.");
        Require(restoredGain.Batch.Movements.SequenceEqual(actual) && actual.All(move => move.BatchId == restoredGain.Batch.Id),
            $"Wurong's single simultaneous mixed-zone gift must present both entities to the same CardsGained batch. Original child contained {restoredGain.Batch.Movements.Count}, movement batch IDs [{string.Join(", ", actual.Select(move => move.BatchId))}].");
        Answer(restored, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        Require(Next(restored) is { PlayerSeat: giver, Kind: DecisionKind.PlayCard } &&
            Facts<ProgramBindingResolvedEvent>(restored).Count(fact => fact.FrameId == watch.Id && fact.Completed) == 1 &&
            Facts<ProgramBindingStartedEvent>(restored).Count(fact => fact.SkillId == Watch && fact.OwnerSeat == recipient) == 1 &&
            Facts<ProgramSkillResolvedEvent>(restored).Count(fact => fact.FrameId == root.Id && fact.Completed) == 1 &&
            restored.CardMovements.Where(move => move.Reason.Value == GiftReason).SequenceEqual(actual),
            "The one actual recipient observer returns once to the original paid Wurong without repeated choices or payments.");
    }

    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }
    private static void Branch(GameEngine game, string branch, int? card = null) =>
        Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == branch && (card is null || choice.Cards.SequenceEqual([card.Value])));
    private static IEnumerable<T> Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>();

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-wurong-mixed-gift-batch", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var catalog = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[
                  {"id":"{{Watch}}","revision":1,"triggers":[
                  {"id":"simultaneous-gift","window":"cardsGained","subject":"owner",
                   "destinationZones":["hand"],"movementOccurrence":"perBatch","movementReasons":["{{GiftReason}}"],"optional":false,"isSkillInvocation":false,
                   "effects":[{"op":"chooseOption","target":"owner","resultBind":"paid","options":[{"id":"continue"}]}]}
                  ]}
                ]}
                """, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object> { [Watch] = new { name = "Observe paid gift", description = "Pause in the original recipient's actual gift movement batch.", optionLabels = new Dictionary<string, string> { ["continue"] = "Continue" } } } }));
            builder.AddSkill(new(Watch, catalog.Presentations[Watch].Name, catalog.Presentations[Watch].Description)
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            CharacterFixtureContent.Register(builder, ZhangNi);
            builder.AddGeneral(new(Generals[1], "Actual recipient", "supporter", Watch, "wei", 6));
            foreach (var peer in Generals.Skip(2))
                builder.AddGeneral(new(peer, "Fixed peer", "supporter", "standard:none", "wei", 6));
            builder.AddDeck(new(Deck, "Ordinary armor", InitialHandSize: 4, DrawPerTurn: 0, [])
            {
                PhysicalCards = Enumerable.Range(0, 32).Select(index => new ContentDeckPhysicalCard("standard:bagua", Suit.Club, index % 13 + 1)).ToArray()
            });
            builder.AddMode(new(Mode, "Wurong simultaneous gift", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
