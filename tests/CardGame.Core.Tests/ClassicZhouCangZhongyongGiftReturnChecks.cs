using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using static BoundaryLiDianChecks;

internal static class ClassicZhouCangZhongyongGiftReturnChecks
{
    private const string Hero = "classic:zhou-cang", Zhongyong = "classic:zhongyong";
    private const string Opponent = "fixture:zhongyong-red-dodger", Recipient = "fixture:zhongyong-red-recipient";
    private const string Watch = "fixture:zhongyong-red-gain", Deck = "fixture:zhongyong-red-deck";
    private const string Gift = "skill-program." + Zhongyong + ".completed-card-gift";

    internal static void RedDodgeGainChildBlocksRecipientSlashCold()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var setup = new ShanheBattleSetup(43, 1, "zhongyong-red-dodge-return", Hero, 4, 0, 0, 0, 0, [],
            [new(CardKind.Slash, Suit.Spade, 7)], [],
            [new(Opponent, Hp: 2) { StartingHand = [new(CardKind.Dodge, Suit.Heart, 2)] },
             new(Recipient) { StartingHand = [new(CardKind.Slash, Suit.Club, 5)] }], [], new string('a', 64));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 3, HumanSeat = 0, HumanRole = null,
            HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup,
            UseInteractiveSetup = false, ConfirmOpeningHand = false, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, prompt => prompt is { PlayerSeat: 0, Kind: DecisionKind.PlayCard });
        var play = P(game)!;
        var players = game.CreateSnapshot(0).Players;
        var opponent = players.Single(player => player.GeneralId == Opponent).Seat;
        var recipient = players.Single(player => player.GeneralId == Recipient).Seat;
        var slash = players[0].Hand.Single(card => card.Kind == CardKind.Slash).Id;
        var dodge = game.CreateSnapshot(opponent).Players[opponent].Hand.Single(card => card is { Kind: CardKind.Dodge, Suit: Suit.Heart }).Id;
        var nextSlash = game.CreateSnapshot(recipient).Players[recipient].Hand.Single(card => card.Kind == CardKind.Slash).Id;
        var action = game.GetHumanLegalActions().Single(move => move.CardId == slash && move.TargetSeats.SequenceEqual([opponent]));
        Accept(game, new PlayCardCommand(0, slash, action.TargetSeats, game.Revision, play.PromptId, action.PlayedCardKind));

        Reach(game, prompt => prompt is { PlayerSeat: 0, SkillPrompt.SkillId: Zhongyong });
        var root = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Zhongyong);
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.CardId == slash);
        var response = Facts<CardActionAcceptedEvent>(game).Select(fact => fact.Action).Single(item =>
            item is { Type: CardActionType.Response, EffectiveKind: CardKind.Dodge } && item.ActorSeat == opponent);
        var discard = game.CardMovements.Single(move => move.CardId == dodge && move.Reason == CardMoveReasons.ResponseFinished);
        Require(response.ParentActionId == use.Action!.ActionId && response.PhysicalCards is [{ CardKind: CardKind.Dodge } cost] &&
            cost.CardId == dodge && cost.From == CardLocation.Hand(opponent) && discard.From == CardLocation.Processing &&
            discard.To == CardLocation.DiscardPile && use.NativeDodgeResponses!.Single().Entries.Any(entry =>
                entry.CardId == discard.CardId && entry.Sequence == discard.Sequence) &&
            root.WindowContext?.CardUse?.ParentCardUseFrameId == use.Id &&
            Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == use.Id) == 1,
            "Zhongyong is offering the original physical red Dodge from the actual finished Slash.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("gift-option") == "give" &&
            choice.Cards.SequenceEqual([dodge]) && choice.Targets.SequenceEqual([recipient]));

        var gift = game.CardMovements.Single(move => move.CardId == dodge && move.Reason.Value == Gift);
        var paid = Facts<CompletedCardGiftedEvent>(game).Single();
        Require(gift.From == CardLocation.DiscardPile && gift.To == CardLocation.Hand(recipient) && gift.Sequence > discard.Sequence &&
            paid.FrameId == root.Id && paid.CardActionId == use.Action.ActionId && paid.RecipientSeat == recipient &&
            paid.CardIds.SequenceEqual([dodge]) && paid.IsRed &&
            game.CreateSnapshot(recipient).Players[recipient].Hand.Select(card => card.Id).Order().SequenceEqual(new[] { dodge, nextSlash }.Order()),
            "The paid gift delivers the exact red Dodge to the selected seat, which already holds a distinct physical Slash.");

        PendingDecision? RecipientPrompt() => game.CreateSnapshot(recipient).PendingDecision;
        var pause = RecipientPrompt();
        var suffix = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == root.Id);
        Require(pause is { SkillPrompt.SkillId: Watch } && suffix.SlashRequest is null,
            $"The actual red Dodge recipient's CardsGained child must precede the recipient Slash request. Observed {pause?.SkillPrompt?.SkillId ?? "no prompt"}; options [{string.Join(", ", pause?.Choices.Select(choice => choice.Parameters.GetValueOrDefault("gift-option") ?? choice.Id.Value) ?? [])}].");
        var watcher = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Watch);
        var child = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Id == watcher.WindowContext!.ParentFrameId);
        var prohibition = Facts<CardActionProhibitionGrantedEvent>(game).Single().Prohibition;
        Require(child.Batch.ParentFrameId == root.Id && child.Batch.Movements.SequenceEqual([gift]) &&
            prohibition.ParentFrameId == watcher.Id && prohibition.AffectedSeat == recipient && prohibition.CardKinds.Contains(CardKind.Slash) &&
            prohibition.ActionTypes.SequenceEqual([CardActionType.Use]),
            "The original gift's actual gain child applies the Slash prohibition to the receiving seat before any use.");

        var before = game;
        game = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(RecipientPrompt()?.PromptId == pause!.PromptId && game.CardMovements.SequenceEqual(before.CardMovements) &&
            game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Id == child.Id).Batch.Movements.SequenceEqual([gift]),
            "Cold replay keeps the actual gain child and its original red Dodge movement suspended.");

        for (var step = 0; step < 24 && !Facts<ProgramBindingResolvedEvent>(game).Any(fact => fact.FrameId == root.Id); step++)
        {
            var prompt = RecipientPrompt();
            Require(prompt is null || prompt.SkillPrompt?.SkillId == Watch ||
                prompt.Choices.All(choice => choice.Parameters.GetValueOrDefault("gift-option") == "decline"),
                "The actual CardsGained prohibition leaves the recipient no Slash option when the paid gift returns.");
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        }

        Require(Facts<ProgramBindingResolvedEvent>(game).Count(fact => fact.FrameId == root.Id && fact.Completed) == 1 &&
            Facts<CompletedCardGiftedEvent>(game).Count(fact => fact.FrameId == root.Id) == 1 &&
            Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == use.Id) == 1 &&
            !Facts<CardActionAcceptedEvent>(game).Any(fact => fact.Action is { Type: CardActionType.Use, EffectiveKind: CardKind.Slash } item && item.ActorSeat == recipient) &&
            game.CardMovements.Last(move => move.CardId == dodge) == gift,
            "The original completed Slash and red Dodge gift each settle once without a follow-up Slash.");
    }

    private static IEnumerable<T> Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>();

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-classic-zhongyong-red-dodge-return", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            var catalog = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[{"id":"{{Watch}}","revision":1,"triggers":[{"id":"paid-red-dodge-gain","window":"cardsGained",
                  "subject":"owner","destinationZones":["hand"],"movementOccurrence":"perBatch","movementReasons":["{{Gift}}"],
                  "optional":false,"isSkillInvocation":false,"effects":[
                    {"op":"grantTurnCardActionProhibition","target":"owner","cardKinds":["slash","fireSlash","thunderSlash"],"actionTypes":["use"]},
                    {"op":"chooseOption","target":"owner","resultBind":"gain-child","options":[{"id":"continue"}]}]}]}]}
                """, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion, skills = new Dictionary<string, object>
                {
                    [Watch] = new { name = "After actual red Dodge gain", description = "Forbid the receiving seat from using Slash and pause",
                        optionLabels = new Dictionary<string, string> { ["continue"] = "Continue" } }
                } }));
            builder.AddSkill(new(Watch, catalog.Presentations[Watch].Name, catalog.Presentations[Watch].Description)
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            builder.AddGeneral(new(Opponent, "Fixed Dodge responder", "supporter", "standard:none", "qun", 4));
            builder.AddGeneral(new(Recipient, "Fixed recipient", "supporter", Watch, "qun", 4));
            builder.AddDeck(new(Deck, "Fixed two-card draw", 0, 2, [])
            {
                PhysicalCards = [new("standard:dodge", Suit.Heart, 5), new("standard:dodge", Suit.Diamond, 6)]
            });
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "Classic Zhongyong paid gain", 3, 3, new Dictionary<string, int>(), Deck,
                GeneralPoolIds: [Hero, Opponent, Recipient], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 1, [ShanheBattleSetup.EnemyTeamId] = 2 }));
        }
    }
}
