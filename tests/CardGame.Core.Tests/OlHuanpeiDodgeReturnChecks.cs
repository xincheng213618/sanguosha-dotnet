using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using CardGame.Core.EngineOwners;
using static BoundaryLiDianChecks;

internal static class OlHuanpeiDodgeReturnChecks
{
    private const string Hero = "ol:huan-shu-jun", Huanpei = "ol:huanpei";
    private const string Watch = "fixture:huanpei-spent-dodge-watch", Incoming = "fixture:huanpei-spent-dodge-slash";
    private const string Peer = "fixture:huanpei-spent-dodge-peer", Deck = "fixture:huanpei-spent-dodge-deck";
    private const string Cost = "skill-program.huan-shu-jun.huanpei.discard";

    internal static void PaidAdjustmentDoesNotReofferSpentDodgeCold()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var peer = new ShanheCombatantDefinition(Peer, Hp: 8) { StartingHand = [] };
        var setup = new ShanheBattleSetup(7, 1, "huanpei-spent-dodge", Hero, 3, 0, 0, 0, 0, [Watch],
            [new(CardKind.Dodge, Suit.Heart, 7), new(CardKind.Peach, Suit.Heart, 3),
             new(CardKind.Peach, Suit.Heart, 4), new(CardKind.Peach, Suit.Heart, 5)],
            [new(CardKind.BaguaFormation, Suit.Spade, 2)], [peer, peer], [peer], new string('d', 64));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = 0, HumanRole = null,
            HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup,
            UseInteractiveSetup = false, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 4
        }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, prompt => prompt is { PlayerSeat: 0, Kind: DecisionKind.PlayCard });
        var play = P(game)!;
        var paidCard = game.CreateSnapshot(0).Players[0].Hand.Single(card => card.Kind == CardKind.Dodge).Id;
        Accept(game, new EndPlayPhaseCommand(0, game.Revision, play.PromptId));

        Reach(game, prompt => prompt is { PlayerSeat: 0, Kind: DecisionKind.RespondDodge });
        var initial = P(game)!;
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.CardAttack is { Active: true, TargetSeat: 0 });
        var attack = use.CardAttack!;
        var window = game.ResolutionStack.OfType<ResponseWindowFrame>().Single(frame => frame.ParentFrameId == use.Id);
        var skipBagua = initial.Choices.Single(choice => choice.Parameters.GetValueOrDefault("response") == "bagua-skip");
        Require(initial.Choices.Any(choice => choice.Parameters.GetValueOrDefault("response") == "bagua") &&
            Facts<ResponseRequestedEvent>(game).Count(fact => IsOriginalDodgeRequest(fact, attack.SourceSeat)) == 1,
            "The original Slash opens one native Dodge window with an actual Bagua choice.");
        Answer(game, choice => choice.Id == skipBagua.Id);

        var original = P(game)!;
        var huanpei = original.Choices.Single(choice => choice.Parameters.ContainsKey("huanpei-open") &&
            choice.Parameters.GetValueOrDefault("output-kind") == nameof(CardKind.Dodge));
        Require(attack.SourceSeat != 0 && use.Action is { Type: CardActionType.Use, EffectiveKind: CardKind.Slash } &&
            original.PromptId != initial.PromptId && game.ResolutionStack.LastOrDefault()?.Id == window.Id &&
            original.Choices.All(choice => !IsBaguaChoice(choice)) &&
            game.CreateSnapshot(0).Players[0] is { Hp: 3, HandCount: 4 } && original.ValidCardIds.Contains(paidCard) &&
            original.Choices.Any(choice => choice.Cards.SequenceEqual([paidCard]) && !choice.Parameters.ContainsKey("huanpei-open")),
            "After publicly skipping Bagua, the same native window still offers the actual hand Dodge and Huanpei.");
        Answer(game, choice => choice.Id == huanpei.Id);
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == Huanpei &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("huan-shu-jun") == "cost-toggle"));
        Answer(game, choice => choice.Cards.SequenceEqual([paidCard]) && choice.Parameters.GetValueOrDefault("huan-shu-jun") == "cost-toggle");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("huan-shu-jun") == "cost-confirm");

        Reach(game, prompt => prompt is { PlayerSeat: 0, SkillPrompt.SkillId: Watch });
        var pause = P(game)!;
        var root = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Huanpei);
        var watcher = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Watch);
        var movement = game.CardMovements.Single(move => move.CardId == paidCard && move.Reason.Value == Cost);
        var paid = Facts<HuanpeiCostEntityEvent>(game).Single();
        var prohibition = Facts<CardActionProhibitionGrantedEvent>(game).Single().Prohibition;
        var rules = game.GetRuntimeModule<CoreGameEngineCardUseModulesRuntime>();
        Require(root.HuanShuJun is { Paid: true, Stage: HuanShuJunStage.AdjustmentChildren, Request: { Intent: HuanpeiIntent.OwnSlashDodge, ParentFrameId: var parent } } && parent == use.Id &&
            paid.FrameId == root.Id && paid.CardId == paidCard && paid.Sequence == movement.Sequence &&
            movement.From == CardLocation.Hand(0) && movement.To == CardLocation.DiscardPile &&
            watcher.WindowContext!.MovementBatch!.ParentFrameId == root.Id &&
            prohibition.ParentFrameId == watcher.Id && prohibition.AffectedSeat == 0 &&
            game.CreateSnapshot(0).Players[0].Equipment.Any(card => card.Kind == CardKind.BaguaFormation) &&
            rules.IsCardUseForbidden(0, CardKind.Dodge, CardActionType.Use) && rules.IsCardUseForbidden(0, CardKind.Dodge, CardActionType.Response),
            "The paid child spends the only Dodge and forbids Huanpei's Dodge while the skipped Bagua remains equipped.");

        var before = game;
        game = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(P(game)?.PromptId == pause.PromptId && game.CardMovements.SequenceEqual(before.CardMovements) &&
            game.ResolutionStack.OfType<ProgramSkillFrame>().Any(frame => frame.Id == root.Id && frame.HuanShuJun?.Paid == true),
            "Cold replay resumes the paid discard observer on the original Huanpei frame.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");

        for (var step = 0; step < 40 && !Facts<CardUseFinishedEvent>(game).Any(fact => fact.ResolutionId == use.Id); step++)
        {
            if (P(game) is { } prompt)
            {
                Require(prompt is { PlayerSeat: 0, Kind: DecisionKind.RespondDodge } && prompt.PromptId != original.PromptId &&
                    !prompt.ValidCardIds.Contains(paidCard) && prompt.Choices.All(choice => !choice.Cards.Contains(paidCard) &&
                        !choice.Parameters.ContainsKey("huanpei-open")),
                    "The original live Slash must never republish the physical Dodge spent by the failed Huanpei replacement.");
                Require(prompt.Choices.All(choice => !IsBaguaChoice(choice)),
                    "The original Dodge window must keep its completed public Bagua skip after the paid Huanpei return.");
                throw new InvalidOperationException("With no remaining defense, the original Slash should settle without another Dodge decision.");
            }
            else Accept(game, new AdvanceOneStepCommand(game.Revision));
        }

        Require(Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == use.Id) == 1 &&
            Facts<DamageAppliedEvent>(game).Where(fact => fact.SourceCardUseResolutionId == use.Id).ToArray() is [{ TargetSeat: 0, Amount: 1 } damage] &&
            damage.SourceSeat == attack.SourceSeat && !Facts<HuanpeiIssuedEvent>(game).Any(fact => fact.PaymentFrameId == root.Id) &&
            !Facts<CardRespondedEvent>(game).Any(fact => fact.ResponderSeat == 0) &&
            Facts<ResponseRequestedEvent>(game).Count(fact => IsOriginalDodgeRequest(fact, attack.SourceSeat)) == 1 &&
            Facts<HuanpeiAdjustmentAcceptedEvent>(game).Count(fact => fact.FrameId == root.Id) == 1 &&
            game.CardMovements.Last(move => move.CardId == paidCard) == movement,
            "The original Slash requests Dodge once, settles one native damage and pays the Huanpei adjustment once.");
    }

    private static bool IsBaguaChoice(PromptChoice choice) =>
        choice.Parameters.GetValueOrDefault("response") is "bagua" or "bagua-skip";

    private static bool IsOriginalDodgeRequest(ResponseRequestedEvent fact, int source) =>
        fact.SourceSeat == source && fact is { TargetSeat: 0, IncomingCard: CardKind.Slash, RequiredCardKind: CardKind.Dodge };

    private static IEnumerable<T> Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>();

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-huanpei-dodge-return", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            var catalog = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[
                  {"id":"{{Watch}}","revision":1,"modifiers":[{"id":"hold","query":"handLimit","operation":"add","value":2,"priority":0}],
                    "triggers":[{"id":"after-paid-discard","window":"cardsMoved","subject":"owner","sourceZones":["hand"],
                      "movementOccurrence":"perBatch","movementReasons":["{{Cost}}"],"optional":false,"effects":[
                        {"op":"grantTurnCardActionProhibition","target":"owner","cardKinds":["dodge"],"actionTypes":["use","response"]},
                        {"op":"chooseOption","target":"owner","resultBind":"settled","options":[{"id":"continue"}]}]}]},
                  {"id":"{{Incoming}}","revision":1,"triggers":[{"id":"incoming","window":"turnStartBeforeNormalFlow","subject":"owner",
                    "optional":false,"usageScope":"game","usageLimit":1,"effects":[
                      {"op":"selectTarget","target":"owner","targetKind":"otherLivingHighestHand"},{"op":"useVirtualSlash","target":"selectedTarget"}]}]}]}
                """, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion, skills = new Dictionary<string, object>
                {
                    [Watch] = new { name = "After paid adjustment", description = "Issue an actual Dodge prohibition and pause",
                        optionLabels = new Dictionary<string, string> { ["continue"] = "Continue" } },
                    [Incoming] = new { name = "Incoming Slash", description = "Use a native Slash at the first actual turn start" }
                } }));
            foreach (var (id, program) in catalog.Programs)
                builder.AddSkill(new(id, catalog.Presentations[id].Name, catalog.Presentations[id].Description)
                    { Program = program, ProgramPresentation = catalog.Presentations[id] });
            builder.AddGeneral(new(Peer, "Fixed peer", "supporter", Incoming, "wei", 8));
            builder.AddDeck(new(Deck, "Fixed Peach deck", 0, 0, [])
            {
                PhysicalCards = Enumerable.Range(0, 40).Select(_ => new ContentDeckPhysicalCard("standard:peach", Suit.Heart, 3)).ToArray()
            });
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "Huanpei native Dodge return", 4, 4, new Dictionary<string, int>(), Deck,
                GeneralPoolIds: [Hero, Peer], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 2, [ShanheBattleSetup.EnemyTeamId] = 2 }));
        }
    }
}
