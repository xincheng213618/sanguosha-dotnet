using System.Reflection;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using CardGame.Wpf;
using CardGame.Wpf.Persistence;
using CardGame.Wpf.Controls;
using CardGame.Wpf.ViewModels;

internal static class ShanheSourceDifficultyUiChecks
{
    private const string SourcePlayerPortraitPath = "src/CardGame.Wpf/Assets/Shanhe/Npc/generalface_664.png";

    public static void SourceSelectionStartsActualBattleAndRestoresTwentyFifthTier(string output)
    {
        var progress = new MemoryShanheCampaignSaveStore();
        var account = new MemoryShanheCodexStore();
        account.Write(new());
        using var vm = Create();
        vm.SelectedShanheScenario = vm.ShanheScenarios.Single(option => option.Id == StandardShanheCampaignCatalog.Source2026EditionId);
        Program.Assert(vm.ShanheDifficulties.Select(option => option.Value).SequenceEqual(Enumerable.Range(1, 25)) &&
            vm.ShanheDifficulties[24].Name.Contains("炼狱5", StringComparison.Ordinal),
            "The source-reproduction scenario exposes the genuine twenty-five distinct source identities.");
        vm.SelectedShanheDifficulty = vm.ShanheDifficulties[24];
        vm.ShanheGeneralSearch = "SP刘备·煮酒";
        vm.ToggleShanheGeneralRosterCommand.Execute(null);
        vm.SelectedShanheGeneral = vm.ShanheGenerals.Single(general => general.Id == StandardOlSpLiuBei664Package.GeneralId);
        vm.SelectedShanheScenario = vm.ShanheScenarios.Single(option => option.Id == StandardShanheCampaignCatalog.LocalEditionId);
        Program.Assert(vm.ShanheDifficulties.Count == 3 && vm.SelectedShanheDifficulty.Value == 1,
            "Returning to the old local scenario safely replaces a source-only selection with a valid local difficulty.");
        vm.SelectedShanheScenario = vm.ShanheScenarios.Single(option => option.Id == StandardShanheCampaignCatalog.Source2026EditionId);
        vm.SelectedShanheDifficulty = vm.ShanheDifficulties[24];
        var panel = new ShanheCampaignPanel { DataContext = vm };
        panel.Measure(new Size(1440, 880)); panel.Arrange(new Rect(0, 0, 1440, 880)); panel.UpdateLayout();
        panel.Dispatcher.Invoke(() => { }, DispatcherPriority.DataBind);
        var selector = (ComboBox)panel.FindName("ShanheDifficultySelector");
        Program.Assert(selector.Items.Count == 25 && selector.SelectedItem is ShanheDifficultyOption { Value: 25 } &&
            selector.ToolTip is string description && description.Contains("炼狱5", StringComparison.Ordinal),
            "The real bound selector shows tier twenty-five and its difficulty explanation.");
        vm.StartShanheCommand.Execute(null);
        var session = Session(vm);
        Program.Assert(session.Definition.SourceDifficultyId == 25 && session.CreateCheckpoint().Options.SourceDifficultyId == 25 &&
            session.CreateCheckpoint().Options.PreferSourceOrdinaryEncounters &&
            session.CreateCheckpoint().Options.UseSourceSceneCityBindings &&
            session.CreateCheckpoint().Options.PlayerGeneralId == StandardOlSpLiuBei664Package.GeneralId &&
            session.Snapshot.PlayerGeneralId == StandardOlSpLiuBei664Package.GeneralId &&
            vm.ShanheGuideTaskChapters.SelectMany(chapter => chapter.Tasks).Where(task => !task.RequiresScore)
                .All(task => !task.Availability.StartsWith("待开放", StringComparison.Ordinal)),
            "The actual start command binds source difficulty, opts the new expedition into source ordinary encounters and opens the four non-score tasks.");
        panel.UpdateLayout();
        Program.Render(panel, 1440, 880, Path.Combine(output, "shanhe-source-25-map.png"));
        var offeredButtons = Program.Find<Button>(panel).Where(button => button.DataContext is ShanheJourneyNode { IsAvailable: true }).ToArray();
        var bounds = offeredButtons.Select(button => button.TransformToAncestor(panel).TransformBounds(new Rect(new Size(button.ActualWidth, button.ActualHeight)))).ToArray();
        Program.Assert(offeredButtons.Select(button => ((ShanheJourneyNode)button.DataContext).Node.Id).ToHashSet()
                .SetEquals(session.Snapshot.AvailableNodes.Select(node => node.Id)) && vm.ShanheSourceRegions.Count == 1 &&
            bounds.SelectMany((rectangle, index) => bounds.Skip(index + 1).Select(other => rectangle.IntersectsWith(other))).All(overlap => !overlap),
            "Every available route destination has a separate clickable rectangle; future chapters and unchosen regions do not crowd the map.");
        var naturalRegionSelector = (ComboBox)panel.FindName("ShanheSourceRegionSelector");
        var naturalGold = (FrameworkElement)panel.FindName("ShanheMapGoldCounter");
        var naturalViewport = (ScrollViewer)panel.FindName("ShanheMapScroll");
        var naturalMap = (ShanheJourneyMap)panel.FindName("ShanheMapRows");
        var naturalViewportBounds = naturalViewport.TransformToAncestor(panel).TransformBounds(new Rect(naturalViewport.RenderSize));
        var naturalGoldBounds = naturalGold.TransformToAncestor(panel).TransformBounds(new Rect(naturalGold.RenderSize));
        Program.Assert(vm.HasShanheNativeMap && !vm.HasShanheSourceRegionChoices &&
                naturalRegionSelector.Visibility == Visibility.Collapsed && naturalGold.Visibility == Visibility.Visible &&
                naturalGold.ActualWidth > 0 && naturalGold.ActualHeight > 0 && naturalViewportBounds.Contains(naturalGoldBounds) &&
                !naturalGold.IsHitTestVisible && !naturalMap.IsAncestorOf(naturalGold) && !naturalMap.IsAncestorOf(naturalRegionSelector) &&
                ((TextBlock)panel.FindName("ShanheMapGoldValue")).Text == vm.ShanheGoldText,
            "A natural single-region source opening keeps its real copper balance visible in the unscaled viewport toolbar while hiding the unnecessary region selector.");
        Program.Assert(session.Snapshot.AvailableNodes.Count == 2 &&
                session.Snapshot.AvailableNodes.All(node => node.Kind == ShanheNodeKind.Battle && node.ChapterRole == ShanheChapterNodeRole.OpeningBattle) &&
                vm.ShanheMapNodes.Count(node => node.IsBattle && node.IsAvailable) == 2 &&
                vm.ShanheMapNodes.All(node => node.Kind != ShanheNodeKind.Shop) &&
                session.ChapterProgress == 0 && vm.ShanheChapterMainProgress == 0 && vm.ShanheChapterStepCount == 6 &&
                vm.ShanheChapterProgressTarget == 6 && vm.ShanheChapterProgressText.Contains("0 / 6", StringComparison.Ordinal) &&
                !session.IsChapterMarketUnlocked && !vm.OpenShanheMarketCommand.CanExecute(null),
            "The persistent market stays outside the itinerary and locked; a fresh chapter offers exactly its two opening battles while keeping later mainline and optional destinations locked.");
        var first = vm.ShanheMapRows.SelectMany(row => row.Nodes).First(node => node.IsAvailable);
        var preview = session.PreviewEncounter(first.Id);
        Program.Assert(first.Id == "source-city-5041" && preview.SourceBattleId is > 0 && preview.SourceCityId == 5041,
            "The existing seed-71 source25 opening naturally selects a published source recipe at its actual source city, without replacing an enemy or searching seeds.");
        var previewJournal = ShanheCampaignJson.Serialize(session.CreateCheckpoint());
        var previewSave = ShanheCampaignJson.Serialize(progress.Read().Campaign);
        vm.PreviewShanheNodeCommand.Execute(first);
        Program.Assert(vm.ShanheEncounterEnemyCards.Count == preview.Enemies.Count && preview.Enemies.Count > 0 &&
            preview.Enemies.Select((enemy, index) => enemy.InitialArmor <= 0 ||
                vm.ShanheEncounterEnemyCards[index].Stats.Contains($"初始护甲 {enemy.InitialArmor}", StringComparison.Ordinal)).All(matches => matches),
            "The real encounter preview reports the same grown initial armor that will enter battle.");
        Program.Render(panel, 1440, 880, Path.Combine(output, "shanhe-source-25-native-opening-preview.png"));
        Program.Assert(ShanheCampaignJson.Serialize(session.CreateCheckpoint()) == previewJournal &&
                ShanheCampaignJson.Serialize(progress.Read().Campaign) == previewSave,
            "Reading and painting every natural source enemy's original card removes its placeholder without entering battle, rolling another encounter or writing progress.");
        panel.DataContext = null;
        vm.ChallengeShanheEncounterCommand.Execute(null);
        Program.Assert(vm.IsShanheBattleSession && session.PendingBattleSetup is { } && vm.FlushShanheProgress(),
            $"A real source-tier map command starts and saves the native encounter, including all generated growth. Phase={session.Snapshot.Phase}; Status={vm.ShanheStatusText}");
        Program.Assert(Program.Engine(vm).CreateSnapshot(0).Players[0].GeneralId == StandardOlSpLiuBei664Package.GeneralId &&
            Program.Engine(vm).CreateSnapshot(0).Players[0].Skills!.Any(skill => skill.ContentId == StandardOlSpLiuBei664Package.ZhujiuSkillId),
            "The newly registered SP version is selected through the real roster and enters battle with its executable brewing skill.");
        var originalSetup = Program.Engine(vm).CreateCheckpoint().Options.ShanheBattle!;
        AssertSourceEntryMatchesPreview(session, originalSetup, preview);
        var entry = progress.Read().Campaign;
        var saved = ShanheCampaignJson.Serialize(entry);
        using var cold = Create();
        cold.ContinueShanheCommand.Execute(null);
        Program.Assert(cold.IsShanheBattleRetryReady && !cold.IsShanheBattleSession &&
                Session(cold).Snapshot.PlayerGeneralId == StandardOlSpLiuBei664Package.GeneralId &&
                Session(cold).CreateCheckpoint().Options.PlayerGeneralId == StandardOlSpLiuBei664Package.GeneralId &&
                Session(cold).CreateCheckpoint().Options.PreferSourceOrdinaryEncounters &&
                Session(cold).CreateCheckpoint().Options.UseSourceSceneCityBindings &&
                ShanheCampaignJson.Serialize(progress.Read().Campaign) == saved,
            "Source progress restores the current encounter entry without an in-flight game or a write to the saved source.");
        cold.ResumeShanheBattleCommand.Execute(null);
        Program.Assert(cold.IsShanheBattleSession && cold.SelectedShanheScenario.Id == StandardShanheCampaignCatalog.Source2026EditionId &&
                cold.SelectedShanheDifficulty.Value == 25,
            $"Retry must enter a real battle at source tier twenty-five. Status={cold.ShanheStatusText}");
        var retrySetup = Program.Engine(cold).CreateCheckpoint().Options.ShanheBattle!;
        AssertSourceEntryMatchesPreview(Session(cold), retrySetup, preview);
        var expectedJournal = entry with
        {
            Revision = entry.Revision + 1,
            Commands = entry.Commands.Append(new BeginShanheBattleAttemptCommand(entry.Revision)).ToArray()
        };
        Program.Assert(retrySetup.AttemptNumber == originalSetup.AttemptNumber + 1 && retrySetup.BattleSeed != originalSetup.BattleSeed &&
                ShanheBattleSetup.ValueEquals(retrySetup with { AttemptNumber = originalSetup.AttemptNumber }, originalSetup) &&
                ShanheCampaignJson.Serialize(progress.Read().Campaign) == ShanheCampaignJson.Serialize(expectedJournal),
            "Retry preserves the source roster, growth, entry resources and build, changing only the attempt seed and appending its single start command.");
        var fresh = StandardShanheCampaignCatalog.CreateBattle(retrySetup);
        var started = fresh.Submit(new StartGameCommand());
        Program.Assert(started.Accepted &&
                SnapshotJson.Serialize(Program.Engine(cold).CreateSnapshot(0)) == SnapshotJson.Serialize(fresh.CreateSnapshot(0)),
            "The retried source battle must match an independently constructed native opening for its newly issued attempt.");

        MainViewModel Create() => new(false, 71, true, new MemorySaveStore(), useExpandedContent: true,
            shanheSaveStore: progress, shanheCodexStore: account);
    }

    private static void AssertSourceEntryMatchesPreview(ShanheCampaignSession session, ShanheBattleSetup setup,
        ShanheEncounterDefinition preview)
    {
        Program.Assert(session.CreateCheckpoint().Options.PreferSourceOrdinaryEncounters &&
                setup.SourceDifficultyId == session.Definition.SourceDifficultyId && setup.NodeId == session.Snapshot.CurrentNodeId &&
                JsonSerializer.Serialize(setup.EnemyRoster) == JsonSerializer.Serialize(preview.Enemies),
            "The actual challenge or cold retry enters the exact source battle/city that was previewed, with its same full grown enemy roster and opted-in campaign policy.");
    }

    private static ShanheCampaignSession Session(MainViewModel model) => (ShanheCampaignSession)typeof(MainViewModel)
        .GetField("_shanheSession", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(model)!;
}
