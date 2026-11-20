using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlZhangHuaBihunRedirectedGainChecks
{
    private const string WeiYan = "happy:shen-wei-yan", ZhangHua = "ol:zhang-hua";
    private const string Gujing = "happy:gujing", Bihun = "ol:bihun", Wusheng = "classic:wusheng";
    private const string Watch = "fixture:bihun-redirected-gain", Give = "skill-program.overflow-target-cancellation.give";
    private const string Mode = "identity:bihun-redirected-gain", Deck = "fixture:bihun-redirected-gain-deck";
    private static readonly string[] Generals = [WeiYan, "fixture:bihun-original-target", ZhangHua, "fixture:bihun-peer"];

    internal static void GujingRedirectedEquipmentKeepsTheActualCancellationChildCold()
    {
        const int recipient = 0, target = 1, actor = 2;
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = Start(content);
        var bone = game.CreateSnapshot(recipient).Players[recipient].Hand.First().Id;
        var gujingPlay = Play(game, recipient);
        Accept(game, new UseProgramSkillCommand(recipient, Gujing, "bone-path", [], [target], game.Revision, gujingPlay.PromptId));
        ChooseGujing(game, "card:" + bone);
        ChooseGujing(game, "slot:Armor");
        ChooseGujing(game, "abolish:" + bone);
        ChooseGujing(game, "finish");
        var abolition = Facts<HappyWeiYanGujingAbolishedEvent>(game).Single();
        var gujing = Facts<HappyWeiYanGujingIssuedEvent>(game).Single();
        Require(abolition is { Holder: target, Slot: EquipmentSlot.Armor } && gujing.Source.OwnerSeat == recipient &&
            game.CardMovements.Any(move => move.CardId == bone && move.From == CardLocation.Equipment(target) &&
                move.To == CardLocation.DiscardPile && move.Sequence == abolition.After),
            "Actual Gujing pays its original physical bone and abolishes the future target's Armor slot.");

        EndPlay(game, recipient);
        if (Next(game) is { PlayerSeat: recipient, SkillPrompt.SkillId: "happy:ezhi" })
            Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == "skip");
        EndPlay(game, target);
        Play(game, actor);
        var player = game.CreateSnapshot(actor).Players[actor];
        var armor = player.Hand.First(card => card is { Kind: CardKind.BaguaFormation, Suit: Suit.Heart });
        Require(player.HandLimit is { } limit && player.HandCount - 1 > limit,
            $"Zhang Hua must still exceed the real hand limit after paying one armor. " +
            $"Seat {player.Seat}, hand {player.HandCount}, HP {player.Hp}/{player.MaxHp}, limit {player.HandLimit}.");
        var slash = game.GetLegalActions(actor).Single(action => action.CardId == armor.Id && action.Kind == LegalActionKind.Slash &&
            action.TargetSeats.SequenceEqual([target]) && action.ConversionSource?.SkillId == Wusheng);
        var play = Play(game, actor);
        Accept(game, new PlayCardCommand(actor, armor.Id, slash.TargetSeats, game.Revision, play.PromptId, slash.PlayedCardKind)
        {
            ConversionSource = slash.ConversionSource,
            AdditionalConversionSources = slash.AdditionalConversionSources
        });

        var prompt = Next(game);
        Require(prompt is { PlayerSeat: recipient, SkillPrompt.SkillId: Watch }, "The actual receiving seat waits inside the redirected gain child.");
        var root = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Bihun);
        var paid = root.OverflowTargetCancellation!;
        var gainChild = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Batch.Id == paid.MovementBatchId);
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == paid.CardUseFrameId);
        var placement = game.CardMovements.Single(move => move.CardId == armor.Id && move.Reason == CardMoveReasons.Use);
        var gain = game.CardMovements.Single(move => move.CardId == armor.Id && move.Reason.Value == Give);
        var redirect = gain.HappyWeiYanGainDestination;
        Require(paid is { RecipientSeat: target, EffectiveKind: CardKind.Slash, MovementIssued: true } &&
            paid.OriginalTargetSeats.SequenceEqual([target]) && paid.CanceledPrimaryTargetSeats.SequenceEqual([target]) &&
            paid.HandCount == player.HandCount - 1 && paid.HandLimit == player.HandLimit &&
            paid.MaterialCardIds.SequenceEqual([armor.Id]) && use.TargetSeats.Count == 0 && use.Action?.ActionId == paid.ActionId &&
            placement.From == CardLocation.Hand(actor) && placement.To == CardLocation.Processing &&
            gain.From == placement.To && gain.To == CardLocation.Hand(recipient) && gain.Sequence > placement.Sequence &&
            redirect is { } && redirect.RequestedTo == CardLocation.Hand(target) && redirect.ActualTo == gain.To &&
            redirect.IssueFrameId == gujing.FrameId && gainChild.Batch.ParentFrameId == root.Id &&
            gainChild.Batch.AwaitingProgramFrameId == root.Id && gainChild.Batch.Movements.SequenceEqual([gain]),
            "The real canceled Slash pays its original armor to the actual Gujing recipient, with the original target and exact gain batch retained.");

        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        var restoredRoot = restored.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == root.Id);
        var restoredChild = restored.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Id == gainChild.Id);
        Require(P(restored)?.PromptId == prompt.PromptId && restored.CardMovements.SequenceEqual(game.CardMovements),
            "Cold replay preserves the original redirected transfer and its live gain choice.");
        Require(game.OverflowTargetCancellationObserversEntries.OverflowTargetCancellationStructuralEdge(root, gainChild) &&
            restored.OverflowTargetCancellationObserversEntries.OverflowTargetCancellationStructuralEdge(restoredRoot, restoredChild),
            "Bihun must recognize its actual Gujing-redirected gain child under the same paid cancellation frame, including after cold replay.");

        Answer(restored, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        Play(restored, actor);
        Require(Facts<OverflowUseTargetsCanceledEvent>(restored).Count(fact => fact.ProgramFrameId == root.Id) == 1 &&
            Facts<OverflowTargetCancellationCompletedEvent>(restored).Count(fact => fact.ProgramFrameId == root.Id && fact.ActionId == paid.ActionId) == 1 &&
            Facts<CardUseFinishedEvent>(restored).Count(fact => fact.ResolutionId == use.Id) == 1 &&
            !Facts<DamageAppliedEvent>(restored).Any(fact => fact.SourceCardUseResolutionId == use.Id) &&
            restored.CardMovements.Last(move => move.CardId == armor.Id) == gain &&
            restored.CreateCardZoneDiagnostics().Single(card => card.CardId == armor.Id).Location == gain.To,
            "The original Slash returns once without damage or a second move after the actual recipient's gain child finishes.");
    }

    private static GameEngine Start(ContentRegistry content)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 17, PlayerCount = 4, ModeId = Mode, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral or DecisionKind.SelectFaction } selection)
        {
            if (selection.Kind == DecisionKind.SelectFaction)
                Answer(game, choice => choice.Parameters.GetValueOrDefault("faction-id") == "shu");
            else
                Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        }
        return game;
    }

    private static void ChooseGujing(GameEngine game, string option)
    {
        Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: Gujing }, $"Expected Gujing's original choice for {option}.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option);
    }

    private static void EndPlay(GameEngine game, int seat)
    {
        var prompt = Play(game, seat);
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, prompt.PromptId));
    }

    private static PendingDecision Play(GameEngine game, int seat)
    {
        var prompt = Next(game);
        Require(prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat, $"Expected seat {seat} to reach its actual Play phase.");
        return prompt;
    }

    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }
    private static IEnumerable<T> Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>();

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-bihun-redirected-gain", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var catalog = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[{"id":"{{Watch}}","revision":1,"triggers":[{
                    "id":"wait-for-bihun-material","window":"cardsGained","subject":"owner","destinationZones":["hand"],
                    "movementOccurrence":"perBatch","movementReasons":["{{Give}}"],"optional":false,"isSkillInvocation":false,
                    "effects":[{"op":"chooseOption","target":"owner","resultBind":"seen","options":[{"id":"continue"}]}]}]}]}
                """, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object> { [Watch] = new { name = "观察弼昏", description = "获得弼昏牌后暂停。",
                        optionLabels = new Dictionary<string, string> { ["continue"] = "继续" } } } }));
            builder.AddSkill(new(Watch, catalog.Presentations[Watch].Name, catalog.Presentations[Watch].Description)
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            CharacterFixtureContent.Register(new ExtraSkillBuilder(builder), WeiYan, ZhangHua, "classic:guan-yu");
            builder.AddGeneral(new(Generals[1], "受领目标", "supporter", "standard:none", "wei", 6));
            builder.AddGeneral(new(Generals[3], "同桌", "supporter", "standard:none", "wu", 6));
            builder.AddDeck(new(Deck, "固定红桃八卦阵", InitialHandSize: 8, DrawPerTurn: 0, [])
            {
                PhysicalCards = Enumerable.Range(0, 48).Select(index => new ContentDeckPhysicalCard("standard:bagua", Suit.Heart, index % 13 + 1)).ToArray()
            });
            builder.AddMode(new(Mode, "弼昏原牌移交", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class ExtraSkillBuilder(IContentRegistryBuilder inner) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => inner.AddGeneral(general.Id switch
        {
            WeiYan => general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Watch] },
            ZhangHua => general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Wusheng] },
            _ => general
        });
        public void AddSkill(ContentSkillDefinition skill) => inner.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => inner.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => inner.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => inner.AddMode(mode);
    }
}
