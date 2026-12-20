using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CardGame.Core;
using CardGame.Wpf;
using CardGame.Wpf.Persistence;
using CardGame.Wpf.Presentation;
using CardGame.Wpf.ViewModels;

internal static class PlaybackChecks
{
    public static void AutomaticStepsPreserveCommittedBoundaries()
    {
        var saveStore = new MemorySaveStore();
        using var automatic = Create(saveStore);
        using var singleStep = Create(new MemorySaveStore());
        var automaticFeedback = ObserveFeedback(automatic);
        var singleFeedback = ObserveFeedback(singleStep);
        var tick = typeof(MainViewModel).GetMethod("OnAdvanceTick", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var coalesced = false;
        var checkedPause = false;
        var checkedHuman = false;
        var automaticWindow = new MainWindow(automatic);
        var singleWindow = new MainWindow(singleStep);
        var automaticRoot = (FrameworkElement)automaticWindow.Content;
        var singleRoot = (FrameworkElement)singleWindow.Content;
        foreach (var root in new[] { automaticRoot, singleRoot })
        {
            root.Measure(new Size(1120, 740));
            root.Arrange(new Rect(0, 0, 1120, 740));
            root.UpdateLayout();
        }
        try
        {
            for (var iteration = 0; iteration < 140 && !automatic.HasGameOver; iteration++)
            {
                var before = Program.Engine(automatic).AcceptedCommands.Count;
                automatic.SelectedPlaybackSpeed = PlaybackSpeed.All[iteration % PlaybackSpeed.All.Count];
                automatic.IsAutoAdvance = true;
                if (automatic.CanStepAi && !checkedPause)
                {
                    automatic.IsHelpOpen = true;
                    tick.Invoke(automatic, [null, EventArgs.Empty]);
                    Program.Assert(Program.Engine(automatic).AcceptedCommands.Count == before,
                        "Automatic batching advanced behind an open guide.");
                    automatic.IsHelpOpen = false;
                    checkedPause = true;
                }
                var wasAi = automatic.CanStepAi;
                tick.Invoke(automatic, [null, EventArgs.Empty]);
                automaticRoot.UpdateLayout();
                automatic.IsAutoAdvance = false;
                var after = Program.Engine(automatic).AcceptedCommands.Count;
                if (!wasAi)
                {
                    checkedHuman = true;
                    Program.Assert(after == before && State(automatic) == State(singleStep),
                        "Automatic batching answered or bypassed a human decision.");
                    PersistenceChecks.Step(automatic);
                    PersistenceChecks.Step(singleStep);
                    automaticRoot.UpdateLayout();
                    singleRoot.UpdateLayout();
                }
                else
                {
                    Program.Assert(after > before, "Automatic playback did not advance an AI turn.");
                    coalesced |= after - before > 1;
                    for (var index = before; index < after; index++) singleStep.StepAiCommand.Execute(null);
                    singleRoot.UpdateLayout();
                }
                Program.Assert(State(automatic) == State(singleStep) &&
                        GameCheckpointJson.Serialize(Program.Engine(automatic).CreateCheckpoint()) ==
                        GameCheckpointJson.Serialize(Program.Engine(singleStep).CreateCheckpoint()),
                    "Coalescing internal continuations changed the committed commands or replay state.");
                Program.Assert(View(automatic) == View(singleStep) && automaticFeedback.SequenceEqual(singleFeedback),
                    "Automatic presentation lost or reordered public feedback, sound, hand availability or seat state.");
                Program.Assert(SnapshotJson.Serialize(automatic.ChoiceSnapshot) ==
                               SnapshotJson.Serialize(Program.Engine(automatic).CreateSnapshot(0)),
                    "An automatic slice returned with an outdated player view.");
                if (coalesced && checkedPause && checkedHuman) break;
            }
            Program.Assert(coalesced && checkedPause && checkedHuman,
                "Playback must batch steps and pause at modal and human decisions.");
        }
        finally
        {
            automaticWindow.Content = null;
            singleWindow.Content = null;
            automaticWindow.Close();
            singleWindow.Close();
        }

        static MainViewModel Create(MemorySaveStore store) => new(false, 17, false, store,
            historyStore: new MemoryMatchHistoryStore(), preferencesStore: new MemoryPlayerPreferencesStore())
            { IsMotionEnabled = false, IsSoundEnabled = false };
    }

    private static List<string> ObserveFeedback(MainViewModel vm)
    {
        var events = new List<string>();
        vm.BattleCues.CollectionChanged += (_, args) =>
        {
            if (args.NewItems is not null)
                foreach (var cue in args.NewItems) events.Add("cue:" + JsonSerializer.Serialize(cue));
        };
        vm.SoundsRequested += (_, args) => events.Add("sound:" + JsonSerializer.Serialize(args.Sounds));
        vm.VoiceRequested += (_, args) => events.Add("voice:" + JsonSerializer.Serialize(args.Voice));
        return events;
    }

    private static string View(MainViewModel vm) => JsonSerializer.Serialize(new
    {
        vm.CanStepAi, vm.CanEndTurn, vm.HasGameOver, vm.PromptText, vm.PublicRevealTitle,
        Hand = vm.Hand.Select(card => new { card.Id, card.IsPlayable, card.IsSelected, card.AvailabilityText }),
        Seats = vm.Seats.Select(seat => new { seat.Seat, seat.GeneralName, seat.RoleLabel, seat.Hp, seat.HandCount,
            seat.IsCurrent, seat.EquipmentText, seat.JudgmentText, seat.DistanceText }),
        RecentPlays = vm.RecentPlays.Select(play => new { play.Sequence, play.Name, play.ActorName, play.Kind }),
        vm.GameLog
    });

    private static string State(MainViewModel vm) => SnapshotJson.Serialize(Program.Engine(vm).CreateSnapshot(0, true));
}
