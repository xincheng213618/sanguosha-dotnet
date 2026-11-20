using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using CardGame.Core.EngineOwners;

using static BoundaryLiDianChecks;

internal static class OlJiangGanDaoshuHiddenGainChecks
{
    private const int Owner = 0, Target = 1;
    private const string Hero = "ol:jiang-gan", Daoshu = "ol:daoshu", Activation = "daoshu-guess";
    private const string Watch = "fixture:daoshu-paid-gain", Peer = "fixture:daoshu-peer", Deck = "fixture:daoshu-gain-deck";
    private const string Take = "skill-program.ol:daoshu.daoshu-take", Give = "skill-program.ol:daoshu.daoshu-give";

    internal static void WrongGuessWaitsForActualGainBeforeShowingHandCold()
    {
        VerifyGuesses(suppressDaoshu: false);
        VerifyGuesses(suppressDaoshu: true);
    }

    private static void VerifyGuesses(bool suppressDaoshu)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(suppressDaoshu));
        var target = new ShanheCombatantDefinition(Peer) { StartingHand = [new(CardKind.Slash, Suit.Spade, 7)] };
        var peer = new ShanheCombatantDefinition(Peer) { StartingHand = [] };
        var setup = new ShanheBattleSetup(7, 1, "daoshu-paid-gain", Hero, 3, 0, 0, 0, 0, [Watch],
            [new(CardKind.Dodge, Suit.Heart, 11)], [], [peer, peer], [target], new string('b', 64)) { ExtraSkillSlots = 1 };
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = Owner, HumanRole = null,
            HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup,
            UseInteractiveSetup = false, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 4
        }, registry);

        Accept(game, new StartGameCommand());
        Settle(game);
        var stolen = Player(Target).Hand.Single();
        var red = Player(Owner).Hand.Single(card => card.Suit == Suit.Heart);
        Require(stolen is { Kind: CardKind.Slash, Suit: Suit.Spade } &&
            Player(Owner).Hand.All(card => card.Id == red.Id || card.Suit == Suit.Spade) &&
            game.GetLegalActions(Owner).Any(action => action.ProgramSkillId == Daoshu && action.ProgramActivationId == Activation),
            "The Daoshu target has exactly one Spade and Jiang Gan initially holds exactly one differently suited hand card.");
        Accept(game, new UseProgramSkillCommand(Owner, Daoshu, Activation, [], [Target], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => IsOption(prompt, "daoshu-suit"));
        var parent = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Daoshu);
        var targetHp = Player(Target).Hp;
        if (suppressDaoshu)
        {
            ResolveCorrectGuess();
            return;
        }

        var chooseSuit = GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint()));
        var (decision, movement, take) = GuessThroughPaidGain(Suit.Heart);
        game = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(P(game)?.PromptId == decision.PromptId &&
            game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Any(frame => frame.Id == movement.Id && frame.Batch.ParentFrameId == parent.Id) &&
            game.CardMovements.Where(move => move.Reason.Value == Take).SequenceEqual(take),
            "Cold replay preserves the actual gain, original frame and private observation without retaking the card.");
        Answer(game, choice => choice.Cards.SequenceEqual([red.Id]));
        Settle(game);

        var settled = Facts<ProgramDaoshuEvent>().Single();
        var shown = Facts<ProgramCardsRevealedEvent>().Single();
        var hand = Player(Owner).Hand;
        var expectedIds = hand.Select(card => card.Id);
        Require(hand.All(card => card.Suit == Suit.Spade) && hand.Any(card => card.Id == stolen.Id) &&
            settled is { SkillId: Daoshu, OwnerSeat: Owner, TargetSeat: Target, ChosenSuit: Suit.Heart,
                TookHandCard: true, SameSuit: false, GivenCardId: null } && settled.FrameId == parent.Id &&
            settled.RevealedCardIds.SequenceEqual(expectedIds) && shown.FrameId == parent.Id && shown.Bind == "daoshu-reveal" &&
            shown.Cards.Select(card => card.Id).SequenceEqual(expectedIds) &&
            game.CardMovements.Count(move => move.CardId == red.Id && move.From == CardLocation.Hand(Owner) &&
                move.To == CardLocation.DiscardPile && move.Reason.Value == $"skill-program.{Watch}.SelectAndMoveOwnedCard") == 1 &&
            game.CardMovements.Count(move => move.Reason.Value == Take) == 2 &&
            !game.CardMovements.Any(move => move.Reason.Value == Give) &&
            Facts<ProgramSkillResolvedEvent>().Count(fact => fact.FrameId == parent.Id && fact.Completed) == 1,
            "The gain observer pays the only Heart and the original failed guess reveals the actual remaining hand once.");

        game = GameReplay.Restore(chooseSuit, registry);
        ResolveCorrectGuess();

        void ResolveCorrectGuess()
        {
            var (_, child, gain) = GuessThroughPaidGain(Suit.Spade);
            Answer(game, choice => choice.Cards.SequenceEqual([red.Id]));
            if (suppressDaoshu)
            {
                Reach(game, prompt => prompt.SkillPrompt?.SkillId == Watch &&
                    prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option-id") == "continue"));
                var suppression = Facts<SkillStateChangedEvent>().Single(fact => fact.SkillId == Daoshu);
                var pause = P(game)!.PromptId;
                Require(suppression is { Seat: Owner, SourceSeat: Owner, Action: SkillStateAction.Suppress,
                    Origin.Source.SkillId: Watch } && Player(Target).Hp == targetHp &&
                    !Facts<DamageAppliedEvent>().Any() && !Facts<ProgramDaoshuEvent>().Any() &&
                    Facts<ProgramSkillResolvedEvent>().All(fact => fact.FrameId != parent.Id),
                    "The genuine gain observer suppresses Daoshu after payment while the original correct guess is still pending.");
                game = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
                var paid = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == parent.Id);
                Require(P(game)?.PromptId == pause &&
                    game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Any(frame => frame.Id == child.Id && frame.Batch.ParentFrameId == paid.Id) &&
                    game.CardMovements.Where(move => move.Reason.Value == Take).SequenceEqual(gain) &&
                    !game.GetRuntimeModule<CoreGameEngineProgramLifecycleRuntime>().CanInvokeProgramSkill(paid),
                    "Cold restore retains the paid original frame and its gain observer with Daoshu still suppressed.");
                Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
            }

            Settle(game);
            Require(Facts<DamageAppliedEvent>() is [{ SourceSeat: Owner, TargetSeat: Target, Amount: 1 }] &&
                Player(Target).Hp == targetHp - 1 &&
                Facts<ProgramDaoshuEvent>().Single() is { SameSuit: true, FrameId: var success } && success == parent.Id &&
                !Facts<ProgramCardsRevealedEvent>().Any() && !game.CardMovements.Any(move => move.Reason.Value == Give) &&
                Facts<ProgramSkillResolvedEvent>().Single(fact => fact.FrameId == parent.Id).Completed,
                "The accepted correct guess applies one damage after the gain child and completes its original frame.");
        }

        (PendingDecision Decision, CardsMovedTriggerWindowFrame Movement, CardMovementRecord[] Take) GuessThroughPaidGain(Suit suit)
        {
            Answer(game, choice => choice.Parameters.GetValueOrDefault("suit") == suit.ToString());
            Reach(game, prompt => prompt.SkillPrompt?.SkillId == Watch || IsOption(prompt, "daoshu-give-back") ||
                prompt.Kind == DecisionKind.PlayCard);
            var current = P(game)!;
            var movements = game.CardMovements.Where(move => move.CardId == stolen.Id && move.Reason.Value == Take).ToArray();
            Require(movements is [var departed, var gained] && departed.From == CardLocation.Hand(Target) &&
                departed.To == CardLocation.Processing && gained.From == departed.To && gained.To == CardLocation.Hand(Owner) &&
                Player(Owner).Hand.Any(card => card.Id == stolen.Id) && Player(Target).HandCount == 0,
                "The guess has already moved the hidden physical Spade into Jiang Gan's hand exactly once.");
            Require(current.SkillPrompt?.SkillId == Watch,
                $"The actual gain child must settle before Daoshu continues. First prompt {current.SkillPrompt?.SkillId}, offers Heart {current.Choices.Any(choice => choice.Cards.Contains(red.Id))}.");
            var child = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame =>
                frame.Batch.Movements.Any(move => move == movements[1]));
            Require(child.Batch.ParentFrameId == parent.Id && current is { PlayerSeat: Owner, IsPrivate: true } &&
                current.Choices.Any(choice => choice.Cards.SequenceEqual([red.Id])) && game.CreateSnapshot(Target).PendingDecision is null &&
                Player(Target).Hp == targetHp && !Facts<ProgramDaoshuEvent>().Any() && !Facts<ProgramCardsRevealedEvent>().Any(),
                "The original paid Daoshu frame owns this private gain observer before either branch settles.");
            return (current, child, movements);
        }

        PlayerSnapshot Player(int seat) => game.CreateSnapshot(seat).Players[seat];
        T[] Facts<T>() where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();
    }

    private static bool IsOption(PendingDecision prompt, string action) =>
        prompt.SkillPrompt?.SkillId == Daoshu &&
        prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == action);

    private sealed class Fixture(bool suppressDaoshu) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-daoshu-paid-gain", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            var suppression = suppressDaoshu ? $$"""
                        ,{"op":"skillState","target":"owner","action":"suppress","match":{"skillIds":["{{Daoshu}}"]},
                          "until":[{"event":"turnCleanup","participant":{"kind":"turnOwner"},"timing":"before"}]}
                        ,{"op":"chooseOption","target":"owner","resultBind":"suppressed","options":[{"id":"continue"}]}
                """ : "";
            var suppressionPresentation = suppressDaoshu ? ""","optionLabels":{"continue":"继续"}""" : "";
            var catalog = SkillProgramCatalog.Load($$$"""
                {"schemaVersion":{{{SkillProgramCatalog.RulesSchemaVersion}}},"skills":[{"id":"{{{Watch}}}","revision":1,"triggers":[
                    {"id":"paid-daoshu-gain","window":"cardsGained","subject":"owner","destinationZones":["hand"],
                     "movementOccurrence":"perBatch","movementReasons":["{{{Take}}}"],"optional":false,"effects":[
                        {"op":"selectAndMoveOwnedCard","target":"owner","chooserRef":{"kind":"owner"},"cardOwnerRef":{"kind":"owner"},
                         "zones":["hand"],"count":1,"destination":"discardPile","awaitMovementTriggers":true}{{{suppression}}}
                    ]}
                ]}]}
                """, $$"""
                {"schemaVersion":{{SkillProgramCatalog.PresentationSchemaVersion}},"skills":{"{{Watch}}":{
                    "name":"盗书得牌观察","description":"取得盗书的实际手牌后弃置一张牌。"{{suppressionPresentation}}
                } } }
                """);
            builder.AddSkill(new(Watch, catalog.Presentations[Watch].Name, catalog.Presentations[Watch].Description)
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            builder.AddGeneral(new(Peer, "同桌", "supporter", "standard:none", "wei", 4));
            builder.AddDeck(new(Deck, "固定盗书手牌", 0, 2, [])
            {
                PhysicalCards = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Spade, 4), 32).ToArray()
            });
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "盗书先结算真实得牌", 4, 4, new Dictionary<string, int>(), Deck,
                GeneralPoolIds: [Hero, Peer], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 2, [ShanheBattleSetup.EnemyTeamId] = 2 }));
        }
    }
}
