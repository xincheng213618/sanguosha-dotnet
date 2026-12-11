using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using static GuanduCardChecks;

internal static class MouTianFengAdviceChecks
{
    private const string Hero = "mou:tian-feng-ol", Skill = "mou-ol:zhijian-advice";
    private const string Recipient = "fixture:advised-gift-recipient", Peer = "fixture:advised-gift-peer";
    private const string Deck = "fixture:advised-gift-deck";

    internal static void RecipientSelfDefenseCanRenewWithinOriginalTurn()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var setup = new ShanheBattleSetup(7, 1, "advised-gift", Hero, 3, 0, 0, 0, 0, [],
            [new(CardKind.Slash, Suit.Spade, 7), new(CardKind.Peach, Suit.Heart, 8)],
            [new(CardKind.QinggangSword, Suit.Spade, 6)],
            [new(Recipient, Hp: 8) { StartingHand = [new(CardKind.Dodge, Suit.Club, 9)] }, new(Peer, Hp: 8) { StartingHand = [] }],
            [new(Peer, Hp: 8) { StartingHand = [] }], new string('d', 64));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = 0, HumanRole = null,
            HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup,
            UseInteractiveSetup = false, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 4
        }, registry);

        PendingDecision Reach(Func<PendingDecision, bool> match)
        {
            for (var step = 0; step < 80 && game.State.Winner == Winner.None; step++)
            {
                var prompt = game.CreateSnapshot(0).PendingDecision;
                if (prompt is not null)
                    return match(prompt) ? prompt : throw new InvalidOperationException(
                        $"Advised gift stopped at unexpected seat {prompt.PlayerSeat}, {prompt.Kind}, {prompt.SkillPrompt?.SkillId}.");
                Accept(game, new AdvanceOneStepCommand(game.Revision));
            }
            throw new InvalidOperationException($"Advised gift missed its expected prompt in {game.State.Phase}.");
        }

        void Answer(PendingDecision prompt, Func<PromptChoice, bool> choose) =>
            Accept(game, new AnswerPromptCommand(0, prompt.PromptId, prompt.Choices.First(choose).Id, game.Revision));
        IEnumerable<T> Facts<T>() where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>();
        int Drawn() => game.CardMovements.Count(move => move.To == CardLocation.Hand(0) && move.Reason.Value == "skill-program.advised-gift-draw");

        Accept(game, new StartGameCommand());
        var play = Reach(prompt => prompt.Kind == DecisionKind.PlayCard);
        var snapshot = game.CreateSnapshot(0);
        var recipient = snapshot.Players.Single(player => player.GeneralId == Recipient).Seat;
        var gift = snapshot.Players[0].Hand.Single(card => card is { Kind: CardKind.Peach, Rank: 8 }).Id;
        var slash = snapshot.Players[0].Hand.Single(card => card is { Kind: CardKind.Slash, Rank: 7 }).Id;
        Accept(game, new UseProgramSkillCommand(0, Skill, "give-advice", [], [recipient], game.Revision, play.PromptId));
        var initial = Reach(prompt => prompt.SkillPrompt?.SkillId == Skill);
        Need(Drawn() == 3 && initial.Choices.Any(choice => choice.Cards.SequenceEqual([gift])),
            "The first advice draws three before asking for the exact owned gift.");
        Answer(initial, choice => choice.Cards.SequenceEqual([gift]));
        play = Reach(prompt => prompt.Kind == DecisionKind.PlayCard);
        Need(!game.GetHumanLegalActions().Any(action => action.ProgramSkillId == Skill && action.ProgramActivationId == "give-advice"),
            "Ordinary activation is spent for the current Play phase.");
        Need(Facts<CardEntityMarkedEvent>().Any(fact => fact.CardId == gift && fact.Mark == "advised-gift") &&
            game.CardMovements.Any(move => move.CardId == gift && move.To == CardLocation.Hand(recipient)),
            "The marked card is the delivered physical gift.");

        var attack = game.GetHumanLegalActions().Single(action => action.CardId == slash &&
            action.ConversionSource is null && action.TargetSeats.SequenceEqual([recipient]));
        Accept(game, new PlayCardCommand(0, slash, attack.TargetSeats, game.Revision, play.PromptId));
        var renewed = Reach(prompt => prompt.SkillPrompt?.SkillId == Skill &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate"));
        Need(Facts<ActualCardActionRecordedEvent>().Any(fact => fact.Action.ActorSeat == recipient &&
            fact.Action.EffectiveKind == CardKind.Dodge && fact.IsSelfNativeResponseUse),
            "The recipient's own actual Dodge use authorizes the same recipient again.");
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Need(SnapshotJson.Serialize(game.CreateSnapshot(0)) == SnapshotJson.Serialize(restored.CreateSnapshot(0)),
            "Cold replay keeps the same renewal prompt after the actual self-defense.");
        game = restored;
        Answer(renewed, choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");
        var repeated = Reach(prompt => prompt.SkillPrompt?.SkillId == Skill);
        Need(Drawn() == 5, "The renewal within the original actual turn draws two more cards.");
        Answer(repeated, choice => choice.Cards.Count == 1);
        Reach(prompt => prompt.Kind == DecisionKind.PlayCard);
        Need(game.CardMovements.Count(move => move.To == CardLocation.Hand(recipient) && move.Reason.Value == "skill-program.advised-gift") == 2,
            "Both gifts reach the same recipient through native movement.");
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-advised-gift", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            builder.AddGeneral(new(Recipient, "Advised recipient", "supporter", "standard:none", "wei", 8));
            builder.AddGeneral(new(Peer, "Quiet peer", "supporter", "standard:none", "wei", 8));
            builder.AddDeck(new(Deck, "Fixed Dodge deck", 0, 0, [])
            {
                PhysicalCards = Enumerable.Range(0, 40).Select(_ => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 3)).ToArray()
            });
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "Advised gift", 4, 4, new Dictionary<string, int>(), Deck,
                GeneralPoolIds: [Hero, Recipient, Peer], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 2, [ShanheBattleSetup.EnemyTeamId] = 2 }));
        }
    }
}
