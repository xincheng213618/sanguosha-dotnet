using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Wpf;
using CardGame.Wpf.Persistence;
using CardGame.Wpf.ViewModels;

internal static class OpeningCustomizationUiChecks
{
    public static void RolesRosterAndHandConfirmation()
    {
        using var vm = new MainViewModel(autoAdvance: false, seed: 31, showSetup: true,
            saveStore: new MemorySaveStore(), confirmOpeningHand: true, useExpandedContent: true,
            contentRegistry: StandardContentRegistry.CreateWithClassicGenerals(), wushuangSaveStore: new MemorySaveStore()) { IsMotionEnabled = false };
        vm.SelectedTableMode = vm.TableModes.Single(mode => mode.ModeId == "identity:classic-5");
        vm.StartNewGameFromLobbyCommand.Execute(null);
        GeneralChoiceViewModel? retiredIdentityChoice = null;
        foreach (var role in new[] { Role.Loyalist, Role.Rebel, Role.Renegade, Role.Lord })
        {
            var option = vm.StartingRoles.Single(option => option.Role == role);
            vm.ChangeStartingIdentityCommand.Execute(option);
            var snapshot = Program.Engine(vm).CreateSnapshot(0, revealAll: true);
            Program.Assert(vm.IsIdentityRevealOpen && vm.CanCustomizeStartingIdentity &&
                snapshot.Players[0].Role == role && snapshot.Players.Count(p => p.Role == Role.Lord) == 1 &&
                snapshot.Players.Count(p => p.Role == Role.Loyalist) == 1 &&
                snapshot.Players.Count(p => p.Role == Role.Rebel) == 2 &&
                snapshot.Players.Count(p => p.Role == Role.Renegade) == 1,
                "Changing an assigned identity rebuilds a valid five-seat role distribution before general confirmation.");
            var game = Program.Engine(vm);
            if (retiredIdentityChoice is not null)
            {
                var unchanged = SnapshotJson.Serialize(game.CreateSnapshot(0));
                var acceptedBeforeRetiredChoice = game.AcceptedCommands.Count;
                vm.SelectGeneralChoiceCommand.Execute(retiredIdentityChoice);
                Program.Assert(SnapshotJson.Serialize(game.CreateSnapshot(0)) == unchanged &&
                    game.AcceptedCommands.Count == acceptedBeforeRetiredChoice,
                    "Changing identity must retire the previous identity's roster controls without selecting a general.");
            }
            if (role == Role.Lord)
            {
                Program.Assert(!vm.GeneralSelectionSubtitle.Contains(snapshot.Players[0].GeneralName, StringComparison.Ordinal),
                    "The unselected human lord must not expose a placeholder general in the selection subtitle.");
                continue;
            }
            var humanView = game.CreateSnapshot(0);
            var lord = humanView.Players.Single(player => player.Role == Role.Lord);
            var lordSeat = vm.Seats.Single(seat => seat.Seat == lord.Seat);
            Program.Assert(lord.IsGeneralPublic && lord.GeneralId.Length > 0 && lord.Skills is not null &&
                lord.Skills.Select(skill => (skill.ContentId, skill.Name, skill.Description))
                    .SequenceEqual(snapshot.Players[lord.Seat].Skills!.Select(skill => (skill.ContentId, skill.Name, skill.Description))) &&
                lordSeat.GeneralId == lord.GeneralId && lordSeat.GeneralName == lord.GeneralName && lordSeat.DisplaySeatNumber == 1 &&
                vm.GeneralSelectionSubtitle.Contains(lord.GeneralName, StringComparison.Ordinal) &&
                humanView.Players.Where(player => !player.IsHuman && player.Seat != lord.Seat).All(player =>
                    !player.IsGeneralPublic && player.GeneralId.Length == 0 && player.Skills is null) &&
                vm.Seats.Where(seat => !seat.IsHuman && seat.Seat != lord.Seat).All(seat => seat.GeneralId.Length == 0) &&
                game.Events.Select(item => item.Payload).OfType<GeneralSelectedEvent>().Single().ActorSeat == lord.Seat,
                "A non-lord human must see the already selected public lord while every remaining AI general is still unselected and hidden.");
            vm.ToggleGeneralRosterCommand.Execute(null);
            var modeDefinition = game.ContentRegistry.Modes[game.ModeId];
            var lordFamily = modeDefinition.GeneralVariantGroups?.Values.FirstOrDefault(ids =>
                ids.Contains(lord.GeneralId, StringComparer.Ordinal)) ?? [lord.GeneralId];
            var expectedRoster = (modeDefinition.GeneralSelectionPoolIds ?? modeDefinition.GeneralPoolIds!)
                .Except(lordFamily, StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);
            Program.Assert(vm.IsCustomGeneralSelectionOpen &&
                vm.CustomGeneralChoices.Select(choice => choice.GeneralId).ToHashSet(StringComparer.Ordinal).SetEquals(expectedRoster) &&
                Enumerable.Range(1, humanView.Players.Count - 1).All(seat => game.CreateSnapshot(seat).PendingDecision is null),
                "The non-lord's private full roster excludes the public lord's whole character family without deductions from other AI selections.");
            retiredIdentityChoice = vm.CustomGeneralChoices[0];
        }
        vm.ContinueFromIdentityRevealCommand.Execute(null);
        LegacySaveFixtures.Save(vm);
        LegacySaveFixtures.Load(vm);
        Program.Assert(!vm.HasSaveError && vm.SelectedStartingRole.Role is null &&
            Program.Engine(vm).CreateSnapshot(0).Players.Single(player => player.IsHuman).Role == Role.Lord,
            "The current-identity regression must cold restore an actual Lord while the requested lobby identity is random.");
        vm.PreviewGeneralChoiceCommand.Execute(vm.GeneralChoices.Last());
        var candidates = vm.GeneralChoices.Select(choice => choice.GeneralId).ToHashSet();
        var retired = vm.GeneralChoices[0];
        vm.ToggleGeneralRosterCommand.Execute(null);
        Program.Assert(vm.IsCustomGeneralSelectionOpen && vm.CustomGeneralChoices.Count > candidates.Count,
            "Self selection opens the full currently available mode roster.");
        var custom = vm.CustomGeneralChoices.First(choice => !candidates.Contains(choice.GeneralId));
        vm.CustomGeneralSearch = custom.Name;
        Program.Assert(vm.CustomGeneralChoices.Contains(custom) && vm.CustomGeneralChoices.All(choice =>
            choice.Name.Contains(custom.Name, StringComparison.OrdinalIgnoreCase)), "The roster searches real general names.");
        vm.PreviewGeneralChoiceCommand.Execute(custom);
        var before = SnapshotJson.Serialize(Program.Engine(vm).CreateSnapshot(0));
        vm.SelectGeneralChoiceCommand.Execute(retired);
        Program.Assert(before == SnapshotJson.Serialize(Program.Engine(vm).CreateSnapshot(0)),
            "A retired candidate control cannot confirm against the expanded roster.");
        vm.ConfirmGeneralChoiceCommand.Execute(null);
        for (var step = 0; step < 30 && !vm.CanRerollOpeningHand; step++) vm.StepAiCommand.Execute(null);
        Program.Assert(!vm.IsOpeningDealVisible && vm.CanRerollOpeningHand && vm.OpeningHandCards.Count == vm.Hand.Count &&
            Program.Engine(vm).State.TurnNumber == 0 && !vm.CanStepAi,
            "Even with motion disabled, initial cards wait for explicit confirmation before any turn.");
        var oldCards = vm.Hand.Select(card => card.Id).ToArray();
        vm.RerollOpeningHandCommand.Execute(null);
        Program.Assert(vm.Hand.Count == oldCards.Length && !vm.Hand.Select(card => card.Id).SequenceEqual(oldCards) &&
            vm.OpeningHandCards.Select(card => card.Id).SequenceEqual(vm.Hand.Select(card => card.Id)),
            "The reroll button changes the real private hand and refreshes its visible card faces.");
        var saved = SnapshotJson.Serialize(Program.Engine(vm).CreateSnapshot(0));
        LegacySaveFixtures.Save(vm);
        LegacySaveFixtures.Load(vm);
        vm.IsMotionEnabled = false;
        Program.Assert(saved == SnapshotJson.Serialize(Program.Engine(vm).CreateSnapshot(0)) &&
            !vm.IsOpeningDealVisible && vm.CanRerollOpeningHand && !vm.IsOpeningHandEditorOpen,
            "Loading the pre-game save restores both the actual hand and its manual confirmation controls.");
        vm.DismissOpeningDealCommand.Execute(null);
        before = SnapshotJson.Serialize(Program.Engine(vm).CreateSnapshot(0));
        vm.RerollOpeningHandCommand.Execute(null);
        vm.ChangeStartingIdentityCommand.Execute(vm.StartingRoles[2]);
        Program.Assert(!vm.IsOpeningDealVisible && !vm.CanRerollOpeningHand &&
            before == SnapshotJson.Serialize(Program.Engine(vm).CreateSnapshot(0)),
            "Retired setup commands cannot change cards or identities after entering the match.");
    }
}
