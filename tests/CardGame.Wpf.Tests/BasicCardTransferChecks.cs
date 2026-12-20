using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CardGame.Core;
using CardGame.Wpf.Controls;
using CardGame.Wpf.Persistence;
using CardGame.Wpf.Presentation;
using CardGame.Wpf.ViewModels;
using DrawingGeometry = System.Windows.Media.Geometry;
using static Program;

internal static class BasicCardTransferChecks
{
    public static void Harvest(string output)
    {
        var (source, registry) = StalePromptChoiceChecks.CreatePublicTargetFixture("standard:five_grains");
        var action = source.GetHumanLegalActions().First(candidate => candidate.Kind == LegalActionKind.FiveGrains);
        Accept(source.Submit(new PlayCardCommand(0, action.CardId!.Value, action.TargetSeats, source.Revision,
            source.PendingDecision!.PromptId, action.PlayedCardKind)));
        for (var step = 0; step < 40 && source.PendingDecision?.Kind != DecisionKind.SelectHarvestCard; step++)
            Accept(source.Submit(new AdvanceOneStepCommand(source.Revision)));
        Assert(source.PendingDecision is { Kind: DecisionKind.SelectHarvestCard, PlayerSeat: 0 },
            "The fixed native Five Grains must reach Human0's actual public-card choice.");
        // Restore while the cards are still publicly revealed. The later pick
        // must use that public cache, without consulting its new owner's hand.
        using var model = Restore(source, registry);
        var game = Engine(model);
        using var host = new NativeResponseStatusChecks.NativeHost(model);
        // Keep the native regression at the narrow layout that exposed clipped transfers.
        ((Grid)host.Window.FindName("GameArea")).ColumnDefinitions[1].Width = new GridLength(300);
        host.Capture(output, "basic-transfer-Harvest-before", 1120);
        var coldFaces = Find<PublicRevealSurface>(host.Root).Where(face => face.IsVisible).ToArray();
        Assert(coldFaces.Length == model.PublicRevealedCards.Count && coldFaces.Length > 0 &&
            coldFaces.All(face => face.RevealProgress == 1 && face.Opacity == 1 && face.RenderTransform.Value.IsIdentity),
            "Cold loading an already revealed Harvest pool must show settled faces without replaying its entrance.");
        var before = Enumerable.Range(0, 4).Select(seat => game.CreateSnapshot(seat)).ToArray();
        var choice = model.HarvestChoices.First();
        var chosenId = choice.Cards.Single();
        var publicFace = before[0].PublicRevealedCards.Single(card => card.Id == chosenId);
        Assert(before.All(view => view.PublicRevealedCards.Any(card => card.Id == chosenId)) && model.BattleCues.Count == 0,
            "Cold loading the real Harvest prompt must retain its public faces without replaying history.");
        var commandCount = game.AcceptedCommands.Count;
        var eventCursor = game.Events.Count;
        var moveCursor = game.CardMovements.Count;
        var prompt = game.PendingDecision!.PromptId;
        var publicCard = model.PublicRevealedCards.Single(card => card.Id == chosenId);
        Click(BoundButton(host.Root, model.SelectRevealedCardCommand, publicCard));
        Assert(game.AcceptedCommands.Count == commandCount + 1 && game.AcceptedCommands.Last() is AnswerPromptCommand answer &&
            answer.PromptId == prompt && answer.Choice == choice.Id,
            "The actual Harvest card button must submit its original published choice once.");
        var events = game.Events.Skip(eventCursor).ToArray();
        var envelope = events.Single(item => item.Payload is HarvestCardSelectedEvent { PlayerSeat: 0 });
        var selected = (HarvestCardSelectedEvent)envelope.Payload;
        var cue = model.BattleCues.Single(item => item.Sequence == envelope.Sequence);
        Assert(selected.CardId == chosenId && cue is { Kind: BattleCueKind.CardTransfer, SourceSeat: -1, TransferCount: 1,
                OriginZone: CardZoneKind.Processing } && cue.TargetSeats.SequenceEqual([0]) &&
            cue.PublicCardId == chosenId && cue.CardKind == publicFace.Kind &&
            JsonSerializer.Serialize(cue.PublicCard) == JsonSerializer.Serialize(publicFace) &&
            cue.SourceCardUseResolutionId == selected.ResolutionId &&
            game.CardMovements.Skip(moveCursor).Count(move => move.CardId == chosenId &&
                move.From == CardLocation.Processing && move.To == CardLocation.Hand(0) && move.Reason == CardMoveReasons.HarvestPick) == 1 &&
            game.CreateSnapshot(0).Players[0].Hand.Any(card => card.Id == chosenId),
            "Harvest feedback must fly its actual previously revealed physical face from Processing to its chosen recipient.");
        AssertPublicProjection(events, before, game, cue);
        AssertOnlyTrickWasPlayed(model, events, action.CardId!.Value, chosenId);
        using (var waiting = Restore(game, registry))
            Assert(waiting.IsHarvestDisplayVisible && !waiting.IsHarvestSelectionPending && waiting.BattleCues.Count == 0 &&
                waiting.PublicRevealedCards.Select(card => card.Id).SequenceEqual(model.PublicRevealedCards.Select(card => card.Id)),
                "Cold loading another player's Harvest choice must restore the public pool without replaying completed flights.");
        var aiPicks = 0;
        for (var step = 0; step < 40 && game.CreateSnapshot(0).HarvestPickerSeat is not null; step++)
        {
            Render(host.Root, 1120, 740, null);
            var remaining = model.PublicRevealedCards.ToArray();
            var previousCommands = game.AcceptedCommands.Count;
            model.SelectRevealedCardCommand.Execute(remaining[0]);
            Assert(game.AcceptedCommands.Count == previousCommands, "Viewing the public Harvest must not allow picking for an AI.");
            var cursor = game.Events.Count;
            Assert(model.CanStepAi, "The public Harvest must allow the current AI to continue.");
            model.StepAiCommand.Execute(null);
            var picked = game.Events.Skip(cursor).Select(item => item.Payload).OfType<HarvestCardSelectedEvent>().SingleOrDefault();
            if (picked is null) continue;
            aiPicks++;
            var pickedCue = model.BattleCues.Last(item => item.PublicCardId == picked.CardId && item.Kind == BattleCueKind.CardTransfer);
            Assert(pickedCue.TargetSeats.SequenceEqual([picked.PlayerSeat]) && pickedCue.PublicCard?.Id == picked.CardId &&
                !model.PublicRevealedCards.Any(card => card.Id == picked.CardId) &&
                remaining.Length == model.PublicRevealedCards.Count + 1,
                "Each AI must visibly remove exactly its chosen public face and fly it to that recipient.");
            Render(host.Root, 1120, 740, null);
        }
        Assert(aiPicks == 3 && !model.IsHarvestDisplayVisible && model.PublicRevealedCards.Count == 0 &&
            !((FrameworkElement)host.Window.FindName("HarvestSelectionHeader")).IsVisible,
            "The public Harvest panel must close only after the final recipient finishes.");
        ReachPlay(model);
        AssertColdRestore(game, registry);
        Console.WriteLine($"Native Harvest: seed31, cold public prompt, event={envelope.Sequence}@{envelope.Revision}, " +
            $"Processing->Hand0, public face={chosenId}:{publicFace.Kind}, no new public play.");
    }

    private static void AssertPublicProjection(EventEnvelope[] events, GameSnapshot[] before, GameEngine game, BattleCue expected)
    {
        for (var viewer = 0; viewer < 4; viewer++)
        {
            var state = new BattleCueProjectionState();
            state.ObservePublicView(before[viewer]);
            var actual = BattleCueProjector.Project(events, game.CreateSnapshot(viewer), state)
                .Single(cue => cue.Sequence == expected.Sequence);
            Assert(JsonSerializer.Serialize(actual) == JsonSerializer.Serialize(expected),
                "Changing the viewer exposed a hidden transfer face or changed the actual public card movement feedback.");
        }
    }

    private static void AssertOnlyTrickWasPlayed(MainViewModel model, EventEnvelope[] events, int usedId, int movedId)
    {
        Assert(!BattleCueProjector.ProjectCardPlays(events, model.ChoiceSnapshot).Any(cue => cue.PublicCardId == movedId) &&
            model.RecentPlays.Count == 1 && model.RecentPlays[0].PublicCardId == usedId &&
            !model.BattleCues.Any(cue => cue.Kind is BattleCueKind.Card or BattleCueKind.Response && cue.PublicCardId == movedId) &&
            !model.BattleCues.Any(cue => cue.Kind == BattleCueKind.Draw),
            "Taking, discarding or picking a card must not manufacture a card use, played public row, or draw from the deck.");
    }

    private static MainViewModel Restore(GameEngine source, ContentRegistry registry)
    {
        var store = new MemorySaveStore();
        store.Write(GameSaveSlot.Manual, new(GameSaveFile.CurrentFormatVersion, DateTimeOffset.UtcNow, false, source.CreateCheckpoint()));
        var model = new MainViewModel(false, source.Seed, true, store, contentRegistry: registry,
            historyStore: new MemoryMatchHistoryStore(), preferencesStore: new MemoryPlayerPreferencesStore())
            { IsMotionEnabled = true, IsSoundEnabled = false, IsMusicEnabled = false };
        LegacySaveFixtures.Load(model);
        Assert(!model.HasSaveError && model.BattleCues.Count == 0, model.SaveStatus);
        return model;
    }

    private static void ReachPlay(MainViewModel model)
    {
        for (var step = 0; step < 40 && Engine(model).PendingDecision?.Kind != DecisionKind.PlayCard; step++)
        {
            Assert(model.CanStepAi, "The fixed native trick unexpectedly requires another human choice.");
            model.StepAiCommand.Execute(null);
        }
        Assert(Engine(model).PendingDecision is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 },
            "The native trick did not return to the human Play boundary.");
    }

    private static void AssertColdRestore(GameEngine game, ContentRegistry registry)
    {
        using var restored = Restore(game, registry);
        Assert(restored.BattleCues.Count == 0 && Enumerable.Range(0, 4).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(Engine(restored).CreateSnapshot(seat))),
            "Cold replay must retain the actual card transfer while leaving completed animations retired.");
    }

    private static Button BoundButton(DependencyObject root, ICommand command, object choice) => Find<Button>(root)
        .Single(button => button.IsVisible && ReferenceEquals(button.Command, command) && ReferenceEquals(button.CommandParameter, choice));
    private static void Click(Button button)
    {
        Assert(button.IsLoaded && button.IsVisible && button.IsEnabled && button.ActualWidth > 0 && button.ActualHeight > 0,
            "The actual native card choice must be loaded, rendered and enabled.");
        button.Command!.Execute(button.CommandParameter);
    }
    private static void Accept(CommandResult result) => Assert(result.Accepted, result.Error?.Message ?? "The fixed native transfer fixture failed.");
}
