using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;

internal static class MouTianFengXiaojieChecks
{
    private const string Hero = "mou:tian-feng-ol";
    private const string Skill = "mou-ol:xiaojie-resolve";
    private const string Peer = "fixture:xiaojie-peer";
    private const string Deck = "fixture:xiaojie-deck";

    internal static void VirtualDuelReturnsOnceToCompletedSlashCold()
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var setup = new ShanheBattleSetup(39, 1, "xiaojie-duel", Hero, 4, 1, 0, 0, 0, [],
            [new(CardKind.Duel, Suit.Spade, 1), new(CardKind.Dodge, Suit.Heart, 2)], [],
            [new(Peer) { StartingHand =
                [new(CardKind.Slash, Suit.Spade, 7), new(CardKind.Slash, Suit.Club, 8), new(CardKind.Slash, Suit.Diamond, 9)] }],
            [], new string('b', 64));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 2, HumanSeat = 0, HumanRole = null,
            HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId,
            ShanheBattle = setup, UseInteractiveSetup = false, UseInteractiveDiscard = false,
            AdvanceAfterHumanCommands = false, MaxTurns = 4
        }, content);
        Submit(game, new StartGameCommand());

        var play = Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 });
        var firstDuelCard = Play(game, play, CardKind.Duel, 1);
        play = Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 });
        var firstDuel = Facts<CardUseDeclaredEvent>(game).Single(fact => fact.CardId == firstDuelCard);
        Require(Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == firstDuel.ResolutionId) == 1,
            "Tian Feng must finish a physically paid Duel before the incoming Slash.");
        Submit(game, new EndPlayPhaseCommand(0, game.Revision, play.PromptId));

        var waive = Reach(game, prompt => prompt is { PlayerSeat: 0, SkillPrompt.SkillId: Skill } &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate"));
        var slash = Facts<CardUseDeclaredEvent>(game).Single(fact =>
            fact.SourceSeat == 1 && fact.CardKind == CardKind.Slash);
        Answer(game, waive, choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");
        var reward = Reach(game, prompt => prompt is { PlayerSeat: 0, SkillPrompt.SkillId: Skill } &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "historical-trick-response-reward"));
        var rewardFrame = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Skill);
        Require(rewardFrame.WindowContext?.CardUse?.ParentCardUseFrameId == slash.ResolutionId &&
            Facts<DamageAppliedEvent>(game).Count(fact => fact.SourceCardUseResolutionId == slash.ResolutionId &&
                fact.SourceSeat == 1 && fact.TargetSeat == 0) == 1 &&
            Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == slash.ResolutionId) == 1 &&
            game.CreateSnapshot(0).Players[0].Hand.Any(card => card.Kind == CardKind.Dodge),
            "The original Slash finishes dealing damage before its reward. Waiving did not spend a Dodge.");
        Answer(game, reward, choice => choice.Targets.SequenceEqual([1]));

        Reach(game, prompt => prompt is { Kind: DecisionKind.RespondSlash, PlayerSeat: 1 });
        var copy = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.CardKind == CardKind.Duel);
        var receipt = copy.HistoricalTrickResponseReturn;
        Require(copy.CardId == 0 && copy.PhysicalCardIds is { Count: 0 } &&
            copy.Action is { ActorSeat: 0, EffectiveKind: CardKind.Duel, PhysicalCards.Count: 0 } action &&
            receipt is not null && receipt.ProgramId == rewardFrame.Id && receipt.UseId == copy.Id &&
            receipt.ActionId == action.ActionId &&
            game.ResolutionStack.OfType<CardUseFrame>().Any(frame =>
                frame.Id == slash.ResolutionId && frame.Step == ResolutionFrameStep.Completed),
            "A real native Duel response waits on a zero-material use bound to the original Slash reward.");

        game = Cold(game, content);
        var restoredCopy = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == copy.Id);
        Require(restoredCopy.HistoricalTrickResponseReturn == receipt && restoredCopy.Action?.ActionId == receipt!.ActionId,
            "The cold native Duel prompt retains its exact typed origin.");
        for (var step = 0; step < 100 && game.ResolutionStack.Count > 0; step++)
            Submit(game, new AdvanceOneStepCommand(game.Revision));

        Require(game.ResolutionStack.Count == 0 && game.State is { CurrentSeat: 1, Phase: TurnPhase.Play } &&
            Facts<DuelResponseEvent>(game).Count(fact => fact.ResolutionId == copy.Id && fact.ResponderSeat == 1) == 1 &&
            Facts<DamageAppliedEvent>(game).Count(fact => fact.SourceCardUseResolutionId == copy.Id) == 1 &&
            Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == copy.Id && fact.CardId == 0) == 1 &&
            Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == slash.ResolutionId) == 1 &&
            Facts<ProgramBindingResolvedEvent>(game).Count(fact => fact.FrameId == rewardFrame.Id && fact.Completed) == 1 &&
            game.CardMovements.Count(movement => movement.CardId == slash.CardId && movement.To == CardLocation.DiscardPile) == 1,
            "The child Duel deals damage and returns once, the original Slash finishes only once, and its actor resumes Play.");
    }

    private static int Play(GameEngine game, PendingDecision prompt, CardKind kind, int target)
    {
        var hand = game.CreateSnapshot(prompt.PlayerSeat).Players[prompt.PlayerSeat].Hand;
        var action = game.GetLegalActions(prompt.PlayerSeat).First(option => option.ConversionSource is null &&
            option.TargetSeats.SequenceEqual([target]) && hand.Any(card => card.Id == option.CardId && card.Kind == kind));
        var cardId = action.CardId!.Value;
        Submit(game, new PlayCardCommand(prompt.PlayerSeat, cardId, action.TargetSeats, game.Revision,
            prompt.PromptId, action.PlayedCardKind));
        return cardId;
    }

    private static PendingDecision Reach(GameEngine game, Func<PendingDecision, bool> wanted)
    {
        for (var step = 0; step < 100; step++)
        {
            var prompt = game.CreateSnapshot(0).PendingDecision ?? game.CreateSnapshot(1).PendingDecision;
            if (prompt is not null)
            {
                if (wanted(prompt)) return prompt;
                if (prompt.PlayerSeat == 0)
                    throw new InvalidOperationException($"Unexpected prompt {prompt.Kind} for seat {prompt.PlayerSeat}: {prompt.Prompt}");
            }
            Submit(game, new AdvanceOneStepCommand(game.Revision));
        }
        throw new InvalidOperationException("The fixed Xiaojie fixture never reached the expected prompt.");
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(Enumerable.Range(0, 2).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) ==
            SnapshotJson.Serialize(restored.CreateSnapshot(seat))) &&
            JsonSerializer.Serialize(game.CardMovements) == JsonSerializer.Serialize(restored.CardMovements),
            "The paused virtual attack, both private prompts, and physical movements survive cold replay.");
        return restored;
    }

    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>();

    private static void Answer(GameEngine game, PendingDecision prompt, Func<PromptChoice, bool> match) =>
        Submit(game, new AnswerPromptCommand(prompt.PlayerSeat, prompt.PromptId, prompt.Choices.Single(match).Id, game.Revision));

    private static void Submit(GameEngine game, GameCommand command)
    {
        var result = game.Submit(command);
        Require(result.Accepted, result.Error?.Message ?? "A public native Xiaojie fixture command was rejected.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture:xiaojie-duel", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            builder.AddGeneral(new(Peer, "对手", "", "standard:none", "wei", 6));
            builder.AddDeck(new(Deck, "效竭固定牌堆", 0, 2, [new("standard:dodge", 20)]));
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "效竭原生回归", 2, 2,
                new Dictionary<string, int>(), Deck, GeneralPoolIds: [Hero, Peer], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int>
                {
                    [ShanheBattleSetup.PlayerTeamId] = 1,
                    [ShanheBattleSetup.EnemyTeamId] = 1
                }));
        }
    }
}
