using System.IO;
using System.Windows.Input;
using CardGame.Core;
using CardGame.Wpf;
using CardGame.Wpf.Persistence;
using CardGame.Wpf.ViewModels;

internal static class PersistenceChecks
{
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static string State(MainViewModel vm) => SnapshotJson.Serialize(Program.Engine(vm).CreateSnapshot(0, true));
    private static MainViewModel Create(IGameSaveStore store, bool showSetup = false) =>
        new(false, 721019, showSetup, store, wushuangSaveStore: new MemorySaveStore());

    private static FileGameSaveStore FileStore(string output, string name) =>
        new(Path.Combine(output, "save-fixtures", $"{name}-{Guid.NewGuid():N}"));

    public static void RoundTrips(string output)
    {
        var store = FileStore(output, "round-trip");
        using var original = Create(store);
        original.IsMotionEnabled = false;
        original.StartNewGameCommand.Execute(null);
        Require(Program.Engine(original).CreateCheckpoint().Options.AiPolicyVersion == AiDecisionPolicy.CurrentVersion, "New UI games must use the current public-evidence AI.");
        var seen = new HashSet<string>();
        var restoredMotionPreferences = new HashSet<bool>();
        for (var step = 0; step < 6000; step++)
        {
            var engine = Program.Engine(original);
            var label = original.HasGameOver ? "Completed" : engine.PendingDecision?.Kind.ToString()
                ?? (engine.ResolutionStack.Count > 0 ? "InFlight" : "Running");
            if (seen.Add(label))
            {
                LegacySaveFixtures.Save(original);
                var expected = State(original);
                var expectedLog = original.GameLog.ToArray();
                var expectedPlays = original.RecentPlays.ToArray();
                var savedText = File.ReadAllText(store.GetPath(GameSaveSlot.Manual));
                using var restored = Create(store, showSetup: true);
                Require(File.ReadAllText(store.GetPath(GameSaveSlot.Manual)) == savedText, "Constructing a new view overwrote a save.");
                // Device preferences are independent of Windows' system animation
                // setting and the source match. Cover both values without another match.
                var expectedMotion = seen.Count % 2 != 0;
                restored.IsMotionEnabled = expectedMotion;
                LegacySaveFixtures.Load(restored);
                Require(!restored.HasSaveError && !restored.IsNewGameSetupOpen, $"{label}: {restored.SaveStatus}");
                Require(State(restored) == expected && restored.GameLog.SequenceEqual(expectedLog), $"Restored {label} state or public log differs.");
                Require(Program.Engine(restored).CreateCheckpoint().Options.AiPolicyVersion == AiDecisionPolicy.CurrentVersion, "Restoring a new game lost its public-evidence AI policy.");
                Require(restored.RecentPlays.SequenceEqual(expectedPlays), $"Restored {label} public card display differs.");
                Require(restored.IsMotionEnabled == expectedMotion,
                    "A restored match must preserve the current device's animation preference.");
                restoredMotionPreferences.Add(expectedMotion);
                Require(restored.Hand.All(card => !card.IsSelected) && restored.SelectedDiscardCount == 0, "Restore retained stale visual selection.");
                if (!original.HasGameOver)
                {
                    Step(original);
                    Step(restored);
                    Require(State(original) == State(restored), $"Restored {label} continuation diverged.");
                }
                Require(File.ReadAllText(store.GetPath(GameSaveSlot.Manual)) == savedText, "Continuing the match changed the manual slot.");
            }
            else if (!original.HasGameOver) Step(original);

            if (original.HasGameOver) break;
            if (seen.Contains("SelectGeneral") && seen.Contains("PlayCard") && seen.Contains("DiscardCards") &&
                seen.Contains("InFlight") && seen.Count(label => label is not ("SelectGeneral" or "PlayCard" or "DiscardCards" or "Running" or "InFlight")) >= 2) break;
        }
        Require(seen.Contains("SelectGeneral") && seen.Contains("PlayCard") && seen.Contains("DiscardCards") && seen.Contains("InFlight"), "Round-trip coverage missed a required game boundary.");
        Require(seen.Any(label => label is "RespondDodge" or "RespondSlash" or "SelectHarvestCard" or "RescueDying"), "Round-trip coverage missed an actual response.");
        Require(restoredMotionPreferences.SetEquals([false, true]), "Round-trip coverage must preserve both device animation preferences.");
        Console.WriteLine($"  Restored and continued: {string.Join(", ", seen)}.");

        var legacy = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 721019,
            HumanSeat = 0,
            HumanRole = Role.Lord,
            UseInteractiveSetup = true,
            AdvanceAfterHumanCommands = false,
            AiPolicyVersion = 1
        }, CardGame.Content.Standard.StandardContentRegistry.Create());
        Require(legacy.Submit(new StartGameCommand()).Accepted, "Legacy UI fixture failed to start.");
        store.Write(GameSaveSlot.Manual, store.Read(GameSaveSlot.Manual) with { Checkpoint = legacy.CreateCheckpoint() });
        var legacyPath = store.GetPath(GameSaveSlot.Manual);
        var oldJson = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(legacyPath))!;
        oldJson["Checkpoint"]!["Options"]!.AsObject().Remove("AiPolicyVersion");
        oldJson["Checkpoint"]!["RulesVersion"] = int.MaxValue;
        File.WriteAllText(legacyPath, oldJson.ToJsonString());
        using var resumedLegacy = Create(store, showSetup: true);
        var oldFileText = File.ReadAllText(legacyPath);
        LegacySaveFixtures.Load(resumedLegacy);
        Require(!resumedLegacy.HasSaveError &&
                State(resumedLegacy) == SnapshotJson.Serialize(legacy.CreateSnapshot(0, true)) &&
                File.ReadAllText(legacyPath) == oldFileText,
            "Legacy JSON fields do not block replay or rewrite the source file.");
        LegacySaveFixtures.Save(resumedLegacy);
        Require(!resumedLegacy.HasSaveError &&
                !System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(legacyPath))!["Checkpoint"]!.AsObject().ContainsKey("RulesVersion"),
            "Saving the restored match must omit the removed rules epoch.");
        resumedLegacy.StartNewGameCommand.Execute(null);
        Require(Program.Engine(resumedLegacy).CreateCheckpoint().Options.AiPolicyVersion == AiDecisionPolicy.CurrentVersion, "Starting another game should opt into the current public-evidence AI.");

        var historyDirectory = Path.Combine(output, "versionless-history");
        var historyStore = new FileMatchHistoryStore(historyDirectory);
        var historyEntry = new MatchHistoryEntry(1, new string('c', 64), DateTimeOffset.UtcNow, "存档夹具", MatchOutcome.Win,
            new CardGame.Wpf.Presentation.MatchSummary(1,
                [new CardGame.Wpf.Presentation.PlayerMatchResult(0, "战绩夹具", "主公", true, true, 1, 0, 0, 0, 0, 0, 0)]));
        var historyPath = Path.Combine(historyDirectory, historyEntry.Id + ".json");
        if (File.Exists(historyPath)) File.Delete(historyPath);
        historyStore.Record(historyEntry);
        var historyJson = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(historyPath))!.AsObject();
        Require(!historyJson.ContainsKey("RulesVersion"), "New history records must omit the removed rules epoch.");
        historyJson["RulesVersion"] = int.MaxValue;
        File.WriteAllText(historyPath, historyJson.ToJsonString());
        var history = historyStore.Read();
        Require(history.UnreadableCount == 0 && history.Entries.Single().Id == historyEntry.Id,
            "Old history JSON retains its identity and remains readable after removing the rules field.");
    }

    internal static void Step(MainViewModel vm)
    {
        if (vm.IsGeneralSelectionPending) vm.SelectGeneralChoiceCommand.Execute(vm.GeneralChoices[0]);
        else if (vm.IsDiscardSelectionPending)
        {
            vm.RecommendDiscardCommand.Execute(null);
            vm.ConfirmSelectedCommand.Execute(null);
        }
        else if (vm.CanStepAi) vm.StepAiCommand.Execute(null);
        else if (vm.CanEndTurn) vm.EndTurnCommand.Execute(null);
        else
        {
            var choices = new (IEnumerable<PromptChoice>, ICommand)[]
            {
                (vm.ResponseChoices, vm.SelectResponseChoiceCommand), (vm.DyingChoices, vm.SelectDyingChoiceCommand),
                (vm.HarvestChoices, vm.SelectHarvestChoiceCommand), (vm.TargetCardChoices, vm.SelectTargetCardChoiceCommand),
                (vm.FireAttackChoices, vm.SelectFireAttackChoiceCommand),
                (vm.NullificationChoices, vm.SelectNullificationChoiceCommand), (vm.SkillChoices, vm.SelectSkillChoiceCommand)
            };
            var found = choices.FirstOrDefault(pair => pair.Item1.Any());
            Require(found.Item1 is not null, "UI has no available continuation.");
            found.Item2.Execute(found.Item1!.First());
        }
        Require(!vm.PromptText.Contains("未执行"), vm.PromptText);
    }
}
