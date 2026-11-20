using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;

using static BoundaryLiDianChecks;

internal static class ProgramJudgmentFrozenSuitChecks
{
    private const string Hero = "classic:xiao-qiao", Hongyan = "classic:hongyan";
    private const string Driver = "fixture:program-judgment-frozen-suit", Peer = "fixture:program-judgment-peer";
    private const string Deck = "fixture:program-judgment-spade-deck", Reason = "fixture:program-judgment-spade";
    private const string Activation = "judge", ResultBind = "result", Watch = "watch-final-suit";

    internal static void FinalizedSuitSurvivesLossOfHongyanCold()
    {
        const int owner = 0;
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var peer = new ShanheCombatantDefinition(Peer) { StartingHand = [] };
        var setup = new ShanheBattleSetup(7, 1, "program-judgment-frozen-suit", Hero, 3, 0, 0, 0, 0,
            [Driver], [], [], [peer, peer], [peer], new string('b', 64)) { ExtraSkillSlots = 1 };
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = owner, HumanRole = null,
            HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup,
            UseInteractiveSetup = false, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 4
        }, registry);

        Accept(game, new StartGameCommand());
        Settle(game);
        Accept(game, new UseProgramSkillCommand(owner, Driver, Activation, [], [], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => IsChoice(prompt, "lose-hongyan"));

        var judgment = game.ResolutionStack.OfType<JudgmentFrame>().Single();
        var parent = game.ResolutionStack.OfType<ProgramSkillFrame>()
            .Single(frame => frame.Id == judgment.ParentFrameId && frame.SkillId == Driver);
        var observer = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.TriggerId == Watch);
        var printed = game.CreateSnapshot(owner).Players[owner].Judgment.Single(card => card.Id == judgment.CardId);
        var final = Facts<JudgmentResolvedEvent>().Single(fact => fact.ResolutionId == judgment.Id);
        Require(printed is { Suit: Suit.Spade, Rank: 7 } && judgment is { Suit: Suit.Heart, FinalRank: 7 } &&
            final is { Suit: Suit.Heart, Rank: 7 } && final.CardId == printed.Id && final.ParentResolutionId == parent.Id &&
            observer.WindowContext is { Window: SkillProgramTriggerWindow.JudgmentFinalized, Judgment.Suit: Suit.Heart } &&
            Location(printed.Id) == CardLocation.Judgment(owner) && !Facts<CharacterSkillsLostEvent>().Any(),
            "Hongyan freezes the printed Spade 7 as Heart 7 before the finalized observer can remove the skill.");

        Cold();
        var restoredJudgment = game.ResolutionStack.OfType<JudgmentFrame>().Single();
        Require(restoredJudgment.Id == judgment.Id && restoredJudgment.ParentFrameId == parent.Id &&
            restoredJudgment.CardId == printed.Id && restoredJudgment is { Suit: Suit.Heart, FinalRank: 7 } &&
            game.ResolutionStack.OfType<ProgramSkillFrame>().Any(frame => frame.Id == observer.Id && frame.TriggerId == Watch) &&
            Location(printed.Id) == CardLocation.Judgment(owner),
            "Cold replay retains the same finalized judgment and the pending skill-loss observer.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "lose-hongyan");
        Reach(game, prompt => IsChoice(prompt, "finish-return"));

        var loss = Facts<CharacterSkillsLostEvent>().Single();
        Require(loss is { Seat: owner, SourceSeat: owner } && loss.SkillIds.SequenceEqual([Hongyan]) &&
            Facts<JudgmentResolvedEvent>().SequenceEqual([final]) &&
            game.ResolutionStack.All(frame => frame.Id != judgment.Id),
            "The observer actually removes Hongyan after finalization, then returns the original judgment once.");
        var liveSuit = ReturnedSuit();
        Cold();
        var restoredSuit = ReturnedSuit();
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "finish-return");
        Settle(game);

        var moves = game.CardMovements.Where(move => move.CardId == printed.Id).ToArray();
        Require(moves is [var reveal, var handoff, var cleanup] && reveal.Reason == CardMoveReasons.JudgmentReveal &&
            reveal.From == CardLocation.DrawPile && reveal.To == CardLocation.Judgment(owner) &&
            handoff.From == reveal.To && handoff.To == CardLocation.Processing && handoff.Reason.Value == "skill-program.judgment.result" &&
            cleanup.From == handoff.To && cleanup.To == CardLocation.DiscardPile &&
            Location(printed.Id) == CardLocation.DiscardPile &&
            Facts<ProgramSkillResolvedEvent>().Count(fact => fact.FrameId == parent.Id && fact.Completed) == 1,
            "The original activation owns, transfers and cleans up one real judgment entity.");
        Require(liveSuit == Suit.Heart && restoredSuit == Suit.Heart,
            $"The ordinary judgment return must preserve the frozen Heart after Hongyan is lost. Live {liveSuit}, cold {restoredSuit}.");

        CardLocation Location(int cardId) => game.CreateCardZoneDiagnostics().Single(card => card.CardId == cardId).Location;
        T[] Facts<T>() where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();
        void Cold()
        {
            var prompt = P(game)!.PromptId;
            game = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
            Require(P(game)?.PromptId == prompt, "Cold replay preserves the current public-command boundary.");
        }
        Suit? ReturnedSuit()
        {
            var active = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == parent.Id);
            var binding = active.CardSetBindings.Single(item => item.Name == ResultBind);
            Require(active.JudgmentOutcomeBindings is not { Count: > 0 } &&
                binding.Visibility == SkillProgramCardSetVisibility.Public && binding.CardIds.SequenceEqual([printed.Id]) &&
                binding.SourceLocations.SequenceEqual([CardLocation.Processing]) && Location(printed.Id) == CardLocation.Processing,
                "A plain StartJudgment returns the same Processing entity through its public card set.");
            return binding.FrozenRevealedSuit;
        }
    }

    private static bool IsChoice(PendingDecision prompt, string option) =>
        prompt.PlayerSeat == 0 && prompt.SkillPrompt?.SkillId == Driver &&
        prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option-id") == option);

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-program-judgment-frozen-suit", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            var catalog = SkillProgramCatalog.Load($$"""
                {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[{
                    "id":"{{Driver}}","revision":1,
                    "activations":[{"id":"{{Activation}}","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,
                        "targetKind":"anyLiving","usesPerTurn":1,"effects":[
                            {"op":"startJudgment","target":"owner","judgmentReason":"{{Reason}}","resultBind":"{{ResultBind}}","visibility":"public"},
                            {"op":"chooseOption","target":"owner","resultBind":"confirmed","options":[{"id":"finish-return"}]},
                            {"op":"moveBoundCards","target":"owner","sourceBind":"{{ResultBind}}","destination":"discardPile"}
                        ]}],
                    "triggers":[{"id":"{{Watch}}","window":"judgmentFinalized","subject":"owner","optional":false,
                        "excludedReasons":[],"judgmentReasons":["{{Reason}}"],"suits":["heart"],"minimumRank":7,"maximumRank":7,
                        "effects":[
                            {"op":"chooseOption","target":"owner","resultBind":"seen","options":[{"id":"lose-hongyan"}]},
                            {"op":"skillState","target":"owner","action":"lose","match":{"skillIds":["{{Hongyan}}"]},"until":[]}
                        ]}]
                }]}
                """, $$"""
                {"schemaVersion":{{SkillProgramCatalog.PresentationSchemaVersion}},"skills":{"{{Driver}}":{
                    "name":"判定花色续接","description":"暂停并检查判定结果。",
                    "optionLabels":{"lose-hongyan":"失去红颜","finish-return":"完成原判定"}
                } } }
                """);
            builder.AddSkill(new(Driver, catalog.Presentations[Driver].Name, catalog.Presentations[Driver].Description)
                { Program = catalog.Programs[Driver], ProgramPresentation = catalog.Presentations[Driver] });
            builder.AddGeneral(new(Peer, "固定同桌", "", "standard:none", "wei", 4));
            builder.AddDeck(new(Deck, "固定印刷黑桃七", 0, 2, [])
            {
                PhysicalCards = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Spade, 7), 32).ToArray()
            });
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "判定花色续接", 4, 4, new Dictionary<string, int>(), Deck,
                GeneralPoolIds: [Hero, Peer], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 2, [ShanheBattleSetup.EnemyTeamId] = 2 }));
        }
    }
}
