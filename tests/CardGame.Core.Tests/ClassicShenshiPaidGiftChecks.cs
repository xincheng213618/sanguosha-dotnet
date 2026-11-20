using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;

internal static class ClassicShenshiPaidGiftChecks
{
    private const string Hero = "classic:kuai-yue-kuai-liang", Shenshi = "classic:shenshi";
    private const string Watch = "fixture:shenshi-paid-watch", Recipient = "fixture:shenshi-paid-recipient";
    private const string Peer = "fixture:shenshi-paid-peer", Deck = "fixture:shenshi-paid-deck";

    internal static void YangGiftKeepsOriginalDamageAfterSourceLossCold()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var setup = new ShanheBattleSetup(7, 1, "shenshi-paid-gift", Hero, 3, 0, 0, 0, 0, [Watch],
            [new(CardKind.Dodge, Suit.Spade, 7)], [],
            [new(Peer, Hp: 8) { StartingHand = [] }, new(Peer, Hp: 8) { StartingHand = [] }],
            [new(Recipient, Hp: 8) { StartingHand = [new(CardKind.Dodge, Suit.Club, 9)] }], new string('d', 64));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = 0, HumanRole = null,
            HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup,
            UseInteractiveSetup = false, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 4
        }, registry);

        PendingDecision? Prompt() => game.CreateSnapshot(0).PendingDecision;
        IEnumerable<T> Facts<T>() where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>();
        void Submit(GameCommand command)
        {
            var result = game.Submit(command);
            Need(result.Accepted, result.Error?.Message ?? "The Shenshi fixture command was rejected.");
        }
        PendingDecision Reach(Func<PendingDecision, bool> ready)
        {
            for (var step = 0; step < 80 && game.State.Winner == Winner.None; step++)
            {
                var prompt = Prompt();
                if (prompt is not null) return ready(prompt) ? prompt : throw new InvalidOperationException(
                    $"Shenshi stopped at unexpected seat {prompt.PlayerSeat}, {prompt.Kind}, {prompt.SkillPrompt?.SkillId}.");
                Submit(new AdvanceOneStepCommand(game.Revision));
            }
            throw new InvalidOperationException($"Shenshi missed its expected prompt in {game.State.Phase}.");
        }

        Submit(new StartGameCommand());
        var play = Reach(prompt => prompt is { PlayerSeat: 0, Kind: DecisionKind.PlayCard });
        var players = game.CreateSnapshot(0).Players;
        var recipient = players.Single(player => player.GeneralId == Recipient);
        var gift = players[0].Hand.Single(card => card is { Kind: CardKind.Dodge, Suit: Suit.Spade, Rank: 7 }).Id;
        var action = game.GetHumanLegalActions().Single(candidate => candidate.Kind == LegalActionKind.UseProgramSkill &&
            candidate.ProgramSkillId == Shenshi && candidate.ProgramActivationId == "yang");
        Need(action.SelectableTargetSeats.SequenceEqual([recipient.Seat]) && action.SelectableCardIds.Contains(gift),
            "The original Yang activation offers the unique highest-hand recipient and the exact hand material.");
        Submit(new UseProgramSkillCommand(0, Shenshi, "yang", [gift], [recipient.Seat], game.Revision, play.PromptId));

        var paused = Reach(prompt => prompt.SkillPrompt?.SkillId == Watch);
        var paid = Facts<NativeCardsGivenEvent>().Single();
        var source = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Shenshi);
        var watcher = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Watch);
        var batch = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Id == watcher.WindowContext!.ParentFrameId);
        var move = game.CardMovements.Single(entry => entry.Sequence == paid.CompletionSequence);
        var changed = Facts<SkillStateChangedEvent>().Single(fact => fact.Seat == 0 && fact.SkillId == Shenshi);
        Need(paid is { Giver: 0, Count: 1 } && paid.Recipient == recipient.Seat && paid.ProducerId == source.Id &&
            watcher.WindowContext!.NativeGive?.Id == paid.Id && batch.Batch.ParentFrameId == source.Id &&
            move.CardId == gift && move.From == CardLocation.Hand(0) && move.To == CardLocation.Hand(recipient.Seat) &&
            source.ConvertingGift is { Observe: false, Stage: "gift-movement" } draft && draft.GiftCardId == gift &&
            draft.GiftOrdinal == move.Sequence && draft.RecipientSeat == recipient.Seat,
            "The paused native Give belongs to the original paid Shenshi frame and records its exact entity and recipient.");
        Need(changed.Action == SkillStateAction.Lose && changed.Origin?.FrameId == watcher.Id &&
            !game.CreateSnapshot(0).Players[0].Skills!.Any(skill => skill.ContentId == Shenshi) &&
            game.CreateCardZoneDiagnostics().Single(card => card.CardId == gift).Location == CardLocation.Hand(recipient.Seat) &&
            !Facts<DamageRequestedEvent>().Any(),
            "The movement observer removes Shenshi after the recipient gets the card and before the paid damage begins.");

        var original = game;
        game = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Need(Prompt()?.PromptId == paused.PromptId && game.CardMovements.SequenceEqual(original.CardMovements) &&
            JsonSerializer.Serialize(game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == source.Id).ConvertingGift) ==
                JsonSerializer.Serialize(source.ConvertingGift),
            "Cold replay keeps the original paid gift frame suspended under its source-loss observer.");
        Submit(new AnswerPromptCommand(0, paused.PromptId, paused.Choices.Single().Id, game.Revision));
        Reach(prompt => prompt is { PlayerSeat: 0, Kind: DecisionKind.PlayCard });

        Need(Facts<DamageRequestedEvent>().ToArray() is [{ SourceSeat: 0, Amount: 1, SourceCard: null } request] && request.TargetSeat == recipient.Seat &&
            Facts<DamageAppliedEvent>().ToArray() is [{ SourceSeat: 0, Amount: 1 } applied] && applied.TargetSeat == recipient.Seat &&
            game.CreateSnapshot(0).Players[recipient.Seat].Hp == recipient.Hp - 1,
            "The paid Yang gift deals exactly one point of native damage to the original recipient after real source loss.");
        var polarity = Facts<ProgramConversionPolarityCommittedEvent>().Single(fact => fact.SkillId == Shenshi);
        Need(polarity.FrameId == source.Id && polarity.PreviousState == SkillPolarity.Yang && polarity.CurrentState == SkillPolarity.Yin &&
            Facts<NativeCardsGivenEvent>().Count() == 1 && game.CardMovements.Count(entry => entry == move) == 1,
            "Returning to Play preserves the one original gift and the Yang-to-Yin commitment.");
    }

    private static void Need(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-shenshi-paid-gift", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            var catalog = SkillProgramCatalog.Load($$"""
                {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[{"id":"{{Watch}}","revision":1,
                    "triggers":[{"id":"lose-after-give","window":"cardsMoved","subject":"owner","movementOccurrence":"perNativeGive","optional":false,
                    "effects":[{"op":"skillState","target":"owner","action":"lose","match":{"skillIds":["{{Shenshi}}"]} },
                        {"op":"chooseOption","target":"owner","resultBind":"paused","options":[{"id":"continue"}]}
                    ]}]}]}
                """, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion, skills = new Dictionary<string, object>
                {
                    [Watch] = new { name = "Paid Give observer", description = "Remove the source after native delivery", optionLabels = new Dictionary<string, string> { ["continue"] = "Continue" } }
                } }));
            builder.AddSkill(new(Watch, "Paid Give observer", "Remove the source after native delivery")
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            builder.AddGeneral(new(Recipient, "Fixed recipient", "supporter", "standard:none", "wei", 8));
            builder.AddGeneral(new(Peer, "Fixed peer", "supporter", "standard:none", "wei", 8));
            builder.AddDeck(new(Deck, "Fixed Dodge deck", 0, 0, [])
            {
                PhysicalCards = Enumerable.Range(0, 40).Select(_ => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 3)).ToArray()
            });
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "Shenshi paid gift", 4, 4, new Dictionary<string, int>(), Deck,
                GeneralPoolIds: [Hero, Recipient, Peer], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 2, [ShanheBattleSetup.EnemyTeamId] = 2 }));
        }
    }
}
