using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class MobileShiZhouYuChiyunPhaseChecks
{
    private const string Hero = "mobile:shi-zhou-yu", Chiyun = "mobile:shi-chiyun", Xiongzi = "mobile:shi-xiongzi";
    private const string InsertPlay = "fixture:chiyun-insert-play", Mode = "identity:chiyun-insert-play";
    private const string Deck = "fixture:chiyun-insert-play-deck";
    private static readonly string[] Generals = [Hero, "fixture:chiyun-peer-1", "fixture:chiyun-peer-2", "fixture:chiyun-peer-3"];

    internal static void FirstGainIsIndependentInInsertedPlayCold()
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 17, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        Require(P(game) is { PlayerSeat: 0, SkillPrompt.SkillId: Xiongzi }, "The registered limited skill is offered before the first Play.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == "cancel");

        var turn = game.State.TurnNumber;
        Require(IsPlay(Next(game)) && PlayEntries(game) == 1 && Facts<ShiZhouYuChiyunPhaseSeenEvent>(game).Length == 0,
            "The original turn reaches its normal Play with no earlier acquisition offering Chiyun.");
        var first = UseDrawTwo(game);
        Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: Chiyun } && GainsSince(game, first.Before).Length == 2,
            "The first original physical DrawTwo really gains two cards and opens Chiyun.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == "cancel");
        Require(IsPlay(Next(game)) && Finished(game, first.CardId), "The declined first acquisition returns to its original physical Use.");

        var second = UseDrawTwo(game);
        var samePhase = Next(game);
        Require(IsPlay(samePhase) && PlayEntries(game) == 1 && game.State.TurnNumber == turn &&
            GainsSince(game, second.Before).Length == 2 && Finished(game, second.CardId) &&
            Facts<ShiZhouYuChiyunPhaseSeenEvent>(game).Length == 1,
            $"A second actual gain in the same normal Play does not reopen Chiyun. Observed {samePhase.Kind}/{samePhase.SkillPrompt?.SkillId}.");

        Accept(game, new EndPlayPhaseCommand(0, game.Revision, samePhase.PromptId));
        Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: InsertPlay }, "The original Play ending offers the real inserted Play.");
        Answer(game, choice => choice.Targets.SequenceEqual([0]));
        var insertedPlay = Next(game);
        var schedule = Facts<ProgramPhaseScheduledEvent>(game).Single(fact => fact.SkillId == InsertPlay);
        Require(IsPlay(insertedPlay) && insertedPlay.PromptId != samePhase.PromptId && PlayEntries(game) == 2 &&
            schedule is { Phase: TurnPhase.Play, OwnerSeat: 0, Started: true } && game.State.TurnNumber == turn,
            "The same actual turn enters another native Play through the original scheduled phase.");

        game = Cold(game, content);
        Require(P(game)?.PromptId == insertedPlay.PromptId && PlayEntries(game) == 2 &&
            Facts<ProgramPhaseScheduledEvent>(game).Single(fact => fact.SkillId == InsertPlay) == schedule,
            "Cold replay keeps both actual Play entries and the outstanding inserted phase.");
        var third = UseDrawTwo(game);
        var next = Next(game);
        var gained = GainsSince(game, third.Before);
        Require(gained.Length == 2 && PlayEntries(game) == 2 && game.State.TurnNumber == turn,
            "The inserted Play independently settles the third physical DrawTwo with exactly two actual cards.");
        Require(next is { PlayerSeat: 0, SkillPrompt.SkillId: Chiyun },
            $"The inserted Play must offer Chiyun for its first real gain. Observed {next.Kind}/{next.SkillPrompt?.SkillId} after DrawTwo {third.CardId} gained [{string.Join(", ", gained.Select(move => move.CardId))}].");

        var chiyun = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Chiyun);
        Require(chiyun.WindowContext is { Window: SkillProgramTriggerWindow.CardsGained, MovementBatch: { } batch } &&
            batch.Movements.SequenceEqual(gained) && Facts<ShiZhouYuChiyunPhaseSeenEvent>(game).Length == 2,
            "The fresh choice owns the inserted Play's exact physical gain batch.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == "cancel");
        Require(IsPlay(Next(game)) && Finished(game, third.CardId) && PlayEntries(game) == 2 &&
            game.State.TurnNumber == turn && Facts<ShiZhouYuChiyunGivenEvent>(game).Length == 0,
            "Declining the second phase's first gain returns its original Use exactly once without transferring a card.");
    }

    private static bool IsPlay(PendingDecision prompt) => prompt is { PlayerSeat: 0, Kind: DecisionKind.PlayCard };
    private static int PlayEntries(GameEngine game) => Facts<PhaseChangedEvent>(game).Count(fact => fact is { ActorSeat: 0, Phase: TurnPhase.Play });
    private static bool Finished(GameEngine game, int card) => Facts<CardUseFinishedEvent>(game).Count(fact => fact.CardId == card) == 1;
    private static T[] Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();
    private static CardMovementRecord[] GainsSince(GameEngine game, int before) => game.CardMovements.Skip(before)
        .Where(move => move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(0)).ToArray();

    private static (int CardId, int Before) UseDrawTwo(GameEngine game)
    {
        var play = P(game)!;
        var action = game.GetLegalActions(0).First(choice => choice.Kind == LegalActionKind.DrawTwo &&
            choice.CardId is not null && choice.ConversionSource is null);
        var card = action.CardId!.Value;
        var before = game.CardMovements.Count;
        Accept(game, new PlayCardCommand(0, card, action.TargetSeats, game.Revision, play.PromptId, action.PlayedCardKind));
        return (card, before);
    }

    private static PendingDecision Next(GameEngine game)
    {
        Reach(game, _ => true);
        return P(game)!;
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold restores the original movement journal and current Play for all seat views.");
        return restored;
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-chiyun-insert-play", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var rules = $$$"""
                {"skills":[{"id":"{{{InsertPlay}}}","revision":1,"triggers":[{"id":"insert","window":"playEnding","subject":"owner",
                  "optional":false,"usageScope":"game","usageLimit":1,"effects":[{"op":"selectTarget","target":"owner","targetKind":"currentTurnPlayer"},
                  {"op":"insertPhase","target":"selectedTarget","phase":"play","phaseContinuation":"beforeNormalPreparation"}]}]}]}
                """;
            var presentation = JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                skills = new Dictionary<string, object> { [InsertPlay] = new { name = "额外出牌阶段", description = "令当前回合角色执行额外的出牌阶段。" } } });
            var catalog = SkillProgramCatalog.LoadCurrent(rules, presentation);
            builder.AddSkill(new(InsertPlay, "额外出牌阶段", "令当前回合角色执行额外的出牌阶段。")
            { Program = catalog.Programs[InsertPlay], ProgramPresentation = catalog.Presentations[InsertPlay] });
            CharacterFixtureContent.Register(new OwnerBuilder(builder), Hero);
            foreach (var peer in Generals.Skip(1))
                builder.AddGeneral(new(peer, "同桌", "supporter", "standard:none", "wei", 6));
            builder.AddDeck(new(Deck, "固定无中生有", InitialHandSize: 4, DrawPerTurn: 0, [])
            { PhysicalCards = Enumerable.Range(0, 32).Select(index => new ContentDeckPhysicalCard("standard:draw_two", Suit.Heart, index % 13 + 1)).ToArray() });
            builder.AddMode(new(Mode, "炽沄出牌阶段", 4, 4, new Dictionary<string, int>
            { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 }, Deck,
                GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class OwnerBuilder(IContentRegistryBuilder inner) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => inner.AddGeneral(general.Id == Hero
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], InsertPlay] } : general);
        public void AddSkill(ContentSkillDefinition skill) => inner.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => inner.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => inner.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => inner.AddMode(mode);
    }
}
