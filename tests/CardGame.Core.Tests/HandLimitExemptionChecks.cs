using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;

internal static class HandLimitExemptionChecks
{
    public static void DeclarationsAndIssuedRelationsSurviveRestore()
    {
        CheckDefinitionShape();
        Reject(() => new HandLimitExemptionSpec(new(), [101], HandLimitExemptionExpiry.ActualTurnOpen));
        CheckIssuedJsonFlow();
    }

    private static void CheckDefinitionShape()
    {
        SkillProgramCatalog Load(string policy) => SkillProgramCatalog.LoadCurrent(
            "{\"skills\":[{\"id\":\"fixture:hand-match\",\"revision\":1,\"cardPolicies\":[" + policy + "]}]}",
            JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                skills = new Dictionary<string, object> { ["fixture:hand-match"] = new { name = "Hand", description = "Shared selector" } } }));
        var definition = Load("{\"id\":\"marked\",\"kind\":\"handLimitCardKindExemption\",\"handLimitMatch\":{\"mark\":\"fixture-mark\",\"requireLivingHolder\":true}}");
        Need(definition.Programs["fixture:hand-match"].CardPolicies.Single().HandLimitMatch is { Mark: "fixture-mark", RequireLivingHolder: true },
            "The existing hand-limit policy kind carries its generic immutable selector through the current loader.");
        var legacy = Load("{\"id\":\"legacy\",\"kind\":\"handLimitCardKindExemption\",\"cardKinds\":[\"alcohol\"]}");
        Need(!JsonSerializer.Serialize(legacy.Programs["fixture:hand-match"].CardPolicies.Single()).Contains("HandLimitMatch", StringComparison.Ordinal),
            "Omitting the additive selector preserves existing definition serialization.");
        Reject(() => Load("{\"id\":\"bad\",\"kind\":\"minimumHandLimit\",\"value\":2,\"handLimitMatch\":{}}"));
        Reject(() => Load("{\"id\":\"bad\",\"kind\":\"handLimitCardKindExemption\"}"));
        Reject(() => Load("{\"id\":\"bad\",\"kind\":\"ignoreUseDistance\"}"));
        Reject(() => Load("{\"id\":\"bad\",\"kind\":\"handLimitCardKindExemption\",\"cardKinds\":[\"slash\"],\"handLimitMatch\":{}}"));
        foreach (var missing in new[] { "", ",\"turnRequirements\":[]", ",\"turnRequirements\":[\"none\"]" })
            Reject(() => SkillProgramCatalog.LoadCurrent(
                "{\"skills\":[{\"id\":\"fixture:hand-match\",\"revision\":1,\"activations\":[{\"id\":\"invalid-open\",\"minCards\":0,\"maxCards\":0,\"minTargets\":0,\"maxTargets\":0,\"targetKind\":\"anyLiving\",\"effects\":[{\"op\":\"grantHandLimitExemption\",\"target\":\"owner\",\"relationId\":\"invalid-open\",\"handLimitMatch\":{\"cardKinds\":[\"peach\"]},\"expiry\":\"actualTurnOpen\"" + missing + "}]}]}]}",
                JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object> { ["fixture:hand-match"] = new { name = "Hand", description = "Explicit remaining lifetime" } } })));
    }

    private const string JsonSkill = "fixture:hand-exemption-issued", JsonQuiet = "fixture:hand-exemption-quiet";
    private const string JsonOwner = "fixture:hand-exemption-owner", JsonPeer = "fixture:hand-exemption-peer";
    private static void CheckIssuedJsonFlow()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new IssuedFixture());
        var setup = new ShanheBattleSetup(31, 1, "hand-exemption-json", JsonOwner, 8, 0, 0, 0, 0, [],
            [new(CardKind.Peach, Suit.Heart, 3), new(CardKind.Dodge, Suit.Club, 4)], [],
            [new(JsonPeer, Hp: 8) { StartingHand = [] }, new(JsonPeer, Hp: 8) { StartingHand = [] }],
            [new(JsonPeer, Hp: 8) { StartingHand = [] }], new string('c', 64)) { StartingResourcesExpireOnUse = false };
        var game = GameEngine.CreateStandard(new() { Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = 0, HumanRole = null,
            HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup,
            UseInteractiveSetup = false, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 3 }, registry);
        PendingDecision? Prompt() => game.CreateSnapshot(0).PendingDecision;
        void Submit(GameCommand command)
        { var result = game.Submit(command); Need(result.Accepted, result.Error?.Message ?? "Rejected shared hand-limit node command."); }
        int[] chosen = [];
        void ReachPlay()
        {
            var remaining = chosen.ToHashSet();
            for (var step = 0; step < 100; step++)
            {
                var prompt = Prompt();
                if (prompt is { PlayerSeat: 0, Kind: DecisionKind.PlayCard }) return;
                if (prompt is null) Submit(new AdvanceOneStepCommand(game.Revision));
                else if (prompt.Choices.FirstOrDefault(choice => choice.Parameters.GetValueOrDefault("program-action") == "skip") is { } skip)
                    Submit(new AnswerPromptCommand(0, prompt.PromptId, skip.Id, game.Revision));
                else if (prompt.Choices.FirstOrDefault(choice => choice.Parameters.GetValueOrDefault("program-action") == "select-owned-cards" &&
                    choice.Cards is [var cardId] && remaining.Contains(cardId)) is { } selected)
                {
                    Submit(new AnswerPromptCommand(0, prompt.PromptId, selected.Id, game.Revision));
                    remaining.ExceptWith(selected.Cards);
                }
                else throw new InvalidOperationException("Unexpected hand-limit node boundary " + JsonSerializer.Serialize(prompt));
            }
            throw new InvalidOperationException("The shared hand-limit node missed its bounded native Play return.");
        }
        Submit(new StartGameCommand()); ReachPlay();
        chosen = game.CreateSnapshot(0).Players[0].Hand.Select(card => card.Id).ToArray();
        Need(chosen.Length == 2, "The actual issued-node fixture starts with two fixed physical Hand cards.");
        Submit(new UseProgramSkillCommand(0, JsonSkill, "empty", [], [], game.Revision, Prompt()!.PromptId)); ReachPlay();
        Need(game.GetRuntimeModule<HandLimitExemptionRuntime>().ActiveRelations("fixture:empty", 0).Count == 0,
            "A real empty bound capture returns no grant; it never becomes a wildcard over future hand cards.");
        Submit(new UseProgramSkillCommand(0, JsonSkill, "issue", [], [], game.Revision, Prompt()!.PromptId)); ReachPlay();
        void CheckIssued()
        {
            var shared = game.GetRuntimeModule<HandLimitExemptionRuntime>();
            Need(game.CreateSnapshot(0).Players[0].Skills?.All(skill => skill.ContentId != JsonSkill) == true &&
                chosen.All(id => shared.GetMatchingRelations("fixture:permanent", 0, id).Count == 1 &&
                    shared.GetMatchingRelations("fixture:entry", 0, id).Count == 1) &&
                shared.ActiveRelations("fixture:entry", 0).Single().HandEntries.Count == 2,
                "Real capture and both JSON grant handlers retain their original recipient entities and entry facts after the issuing skill is lost.");
        }
        CheckIssued();
        game = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        CheckIssued();
    }

    private sealed class IssuedFixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-hand-exemption-json", new(1, 0, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            var rules = """
                {"skills":[
                  {"id":"fixture:hand-exemption-quiet","revision":1,"triggers":[{"id":"fixed-draw","window":"drawPhaseStarting","subject":"owner","optional":false,
                    "effects":[{"op":"adjustNormalDraw","target":"owner","amount":-2}]}]},
                  {"id":"fixture:hand-exemption-issued","revision":1,"activations":[
                    {"id":"empty","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,"targetKind":"anyLiving","usesPerTurn":null,
                     "effects":[{"op":"captureCards","target":"owner","resultBind":"empty","cardsExpr":["filter",["publicRevealCards","all"],"emptyCandidate",false]},
                       {"op":"grantHandLimitExemption","target":"owner","relationId":"fixture:empty","cardsBind":"empty"}]},
                    {"id":"issue","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,"targetKind":"anyLiving","usesPerTurn":null,
                     "effects":[{"op":"selectOwnedCards","target":"owner","amount":2,"zones":["hand"],"resultBind":"chosen"},
                       {"op":"revealBoundCards","target":"owner","sourceBind":"chosen"},
                       {"op":"grantHandLimitExemption","target":"owner","relationId":"fixture:permanent","cardsBind":"chosen"},
                       {"op":"grantHandLimitExemption","target":"owner","relationId":"fixture:entry","cardsBind":"chosen","requireCurrentHandEntry":true,
                        "until":[{"event":"turnEnded","participant":{"kind":"target"},"timing":"before","skipIssued":true}]},
                       {"op":"skillState","target":"owner","action":"lose","match":{"skillIds":["fixture:hand-exemption-issued"]}}]},
                    {"id":"future-kind","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,"targetKind":"anyLiving","usesPerTurn":null,
                     "effects":[{"op":"grantHandLimitExemption","target":"owner","relationId":"fixture:future-kind","handLimitMatch":{"cardKinds":["peach"]}}]}]}]}
                """;
            var catalog = SkillProgramCatalog.LoadCurrent(rules, JsonSerializer.Serialize(new
            {
                schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                skills = new[] { JsonQuiet, JsonSkill }.ToDictionary(id => id, id => new { name = id, description = "Shared issued hand relation" })
            }));
            foreach (var (id, program) in catalog.Programs)
                builder.AddSkill(new(id, id, id) { Program = program, ProgramPresentation = catalog.Presentations[id] });
            builder.AddGeneral(new(JsonOwner, "Issued hand owner", "", JsonSkill, "shu", 8, [JsonQuiet]));
            builder.AddGeneral(new(JsonPeer, "Issued hand peer", "", JsonQuiet, "shu", 8));
            builder.AddDeck(new("fixture:hand-exemption-deck", "Fixed hand exemption cards", 0, 0, [])
            { PhysicalCards = Enumerable.Range(0, 24).Select(_ => new ContentDeckPhysicalCard("standard:peach", Suit.Heart, 3)).ToArray() });
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "Hand exemption fixture", 4, 4, new Dictionary<string, int>(),
                "fixture:hand-exemption-deck", GeneralPoolIds: [JsonOwner, JsonPeer], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 2, [ShanheBattleSetup.EnemyTeamId] = 2 }));
        }
    }

    private static void Reject(Action action)
    { try { action(); } catch (InvalidOperationException) { return; } throw new InvalidOperationException("An invalid hand-limit declaration was accepted."); }
    private static void Need(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
