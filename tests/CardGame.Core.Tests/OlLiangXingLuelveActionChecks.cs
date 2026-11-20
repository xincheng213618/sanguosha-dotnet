using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlLiangXingLuelveActionChecks
{
    private const string Luelve = "ol:luelve", Driver = "fixture:luelve-stock", Watch = "fixture:luelve-counter-watch";
    private const string Mode = "identity:classic-luelve-action", Deck = "fixture:luelve-action-deck";
    private const int StockBatch = 16, Stock = 3 * StockBatch;
    private static readonly string[] Generals = ["ol:liang-xing", "fixture:luelve-counterpart", "fixture:luelve-peer", "fixture:luelve-slash-target"];

    public static void LuelveCounterSlashAndLaterPhysicalUsesHaveDistinctActionsCold()
    {
        const int owner = 0, counterpart = 1;
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 31, PlayerCount = 4, ModeId = Mode,
            HumanSeat = owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } setup)
            Accept(game, new SelectGeneralCommand(setup.PlayerSeat, Generals[setup.PlayerSeat], game.Revision, setup.PromptId));

        var activation = Next(game);
        var players = game.CreateSnapshot(owner).Players;
        Require(activation is { PlayerSeat: owner, SkillPrompt.SkillId: Luelve } &&
            players[counterpart].HandCount > 0 && players[counterpart].HandCount < players[owner].HandCount,
            "The owner's actual Play start offers Luelve with a living adjacent counterpart holding fewer cards.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");
        Next(game);
        Answer(game, choice => choice.Targets.SequenceEqual([counterpart]));
        Require(Next(game) is { PlayerSeat: counterpart, SkillPrompt.SkillId: Luelve }, "The original other participant chooses the flip-and-Slash branch.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "flip-slash");
        var counterPrompt = Next(game);
        var counterUse = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.CardId == 0 && frame.CardKind == CardKind.Slash);
        var counterId = counterUse.Id;
        Require(counterPrompt is { PlayerSeat: counterpart, SkillPrompt.SkillId: Watch } &&
            counterUse is { Action: { } counter, PhysicalCardIds.Count: 0 } &&
            counter.ActorSeat == counterpart && counter.ProviderSeat == counterpart && counter.TargetSeats.SequenceEqual([owner]) &&
            game.CreateSnapshot(counterpart).Players[counterpart].IsFaceDown &&
            Facts<CardUseDeclaredEvent>(game).Count(fact => fact.ResolutionId == counterId && fact.CardId == 0) == 1 &&
            !Facts<CardUseFinishedEvent>(game).Any(fact => fact.ResolutionId == counterId),
            "The exact Luelve frame has flipped the counterpart and issued a real cardless counter-Slash before native settlement.");
        game = Cold(game, registry);
        Require(P(game)?.PromptId == counterPrompt.PromptId, "Cold replay keeps the genuine committed counter-Slash and its pause.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        var play = FinishSlash(game, owner);
        var accepted = Facts<CardActionAcceptedEvent>(game).Single(fact => fact.Action is { Type: CardActionType.Use, ActorSeat: counterpart,
            EffectiveKind: CardKind.Slash, PhysicalCards.Count: 0 } action && action.ConversionChain.Any(source => source.SkillId == Luelve)).Action;
        Require(accepted.TargetSeats.SequenceEqual([owner]) &&
            Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == counterId && fact.CardId == 0) == 1 &&
            Facts<DamageAppliedEvent>(game).Any(fact => fact.SourceCardUseResolutionId == counterId && fact.SourceSeat == counterpart &&
                fact.TargetSeat == owner && fact.Amount == 2),
            "That accepted virtual Slash resolves once and hits the original beneficiary of the counter at the genuine face-state-adjusted amount.");

        Accept(game, new UseProgramSkillCommand(owner, Driver, "stock", [], [], game.Revision, play.PromptId));
        var later = new List<CardActionContext>();
        var turn = game.State.TurnNumber;
        for (var step = 0; step < Stock; step++)
        {
            play = Next(game);
            Require(play is { PlayerSeat: owner, Kind: DecisionKind.PlayCard } && game.State.TurnNumber == turn,
                "All subsequent physical Slash actions must be accepted in the original actual Play phase.");
            var target = step < Stock / 2 ? 3 : 2;
            var slash = game.GetHumanLegalActions().First(action => action.Kind == LegalActionKind.Slash && action.TargetSeats.SequenceEqual([target]));
            var material = slash.CardId!.Value;
            Accept(game, new PlayCardCommand(owner, material, slash.TargetSeats, game.Revision, play.PromptId, slash.PlayedCardKind));
            FinishSlash(game, owner);
            var physical = Facts<CardActionAcceptedEvent>(game).Single(fact => fact.Action is { Type: CardActionType.Use, ActorSeat: owner, PhysicalCards: [var cost] } && cost.CardId == material).Action;
            later.Add(physical);
            if (physical.ActionId >= counterId)
                break;
        }

        Require(later.Any(action => action.ActionId == counterId),
            $"The bounded real physical action stream must reach counter frame number {counterId}. Actual last action {later.LastOrDefault()?.ActionId}.");
        Require(later.All(action => action.ActionId != accepted.ActionId) && later[0].ActionId == accepted.ActionId + 1,
            $"The accepted counter-Slash uses action {accepted.ActionId}, with resolution {counterId}. The original physical action stream [{string.Join(", ", later.Select(action => action.ActionId))}] must use fresh native action IDs.");
    }

    private static PendingDecision FinishSlash(GameEngine game, int playOwner)
    {
        var prompt = Next(game);
        if (prompt.Kind == DecisionKind.RespondDodge)
        {
            Answer(game, choice => choice.Parameters.GetValueOrDefault("response") is "pass" or "take-damage");
            prompt = Next(game);
        }
        Require(prompt is { Kind: DecisionKind.PlayCard } && prompt.PlayerSeat == playOwner,
            $"The original actor must recover the native Play boundary. Actual prompt {prompt.Kind}/{prompt.SkillPrompt?.SkillId} for {prompt.PlayerSeat}.");
        return prompt;
    }

    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }

    private static IEnumerable<T> Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(restored.CreateSnapshot(seat))) &&
            game.CardMovements.SequenceEqual(restored.CardMovements), "Cold replay preserves the actual virtual use boundary and all seat views.");
        return restored;
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-luelve-counter-action", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(new LiangXingBuilder(builder), Generals[0]);
            var catalog = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[
                  {"id":"{{Driver}}","revision":1,"modifiers":[
                    {"id":"slash-quota","query":"slashLimit","operation":"add","value":{{Stock}},"priority":0},
                    {"id":"slash-range","query":"attackRange","operation":"set","value":4,"priority":0}],
                   "activations":[{"id":"stock","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,"targetKind":"anyLiving",
                    "usesPerTurn":1,"effects":[{"op":"draw","target":"owner","amount":{{StockBatch}}},
                      {"op":"draw","target":"owner","amount":{{StockBatch}}},{"op":"draw","target":"owner","amount":{{StockBatch}}}]}]},
                  {"id":"{{Watch}}","revision":1,"triggers":[{"id":"hold-counter-slash","window":"cardUseCommitted","ownerRelation":"actor",
                    "cardKinds":["slash"],"optional":false,"effects":[{"op":"chooseOption","target":"owner","resultBind":"pause","options":[{"id":"continue"}]}]}]}]}
                """, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object> {
                        [Driver] = new { name = "实体用牌储备", description = "摸实体牌并增加本阶段杀次数。" },
                        [Watch] = new { name = "原杀暂停", description = "在原杀使用后继续结算。",
                            optionLabels = new Dictionary<string, string> { ["continue"] = "继续" } }
                    } }));
            foreach (var (id, program) in catalog.Programs)
                builder.AddSkill(new(id, catalog.Presentations[id].Name, catalog.Presentations[id].Description)
                    { Program = program, ProgramPresentation = catalog.Presentations[id] });
            builder.AddGeneral(new(Generals[1], "Original counterpart", "supporter", Watch, "wei", 6));
            builder.AddGeneral(new(Generals[2], "Quiet second Slash target", "supporter", "standard:none", "wei", 30));
            builder.AddGeneral(new(Generals[3], "Quiet first Slash target", "supporter", "standard:none", "wei", 30));
            builder.AddDeck(new(Deck, "Fixed physical Slashes", 4, 2, []) { PhysicalCards = Enumerable.Range(0, 96)
                .Select(_ => new ContentDeckPhysicalCard("standard:slash", Suit.Club, 7)).ToArray() });
            builder.AddMode(new(Mode, "Luelve native action identities", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 }, Deck,
                GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class LiangXingBuilder(IContentRegistryBuilder inner) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => inner.AddGeneral(general.Id == Generals[0]
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Driver] }
            : general);
        public void AddSkill(ContentSkillDefinition skill) => inner.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => inner.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => inner.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => inner.AddMode(mode);
    }
}
