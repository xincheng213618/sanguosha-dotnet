using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Wpf;
using CardGame.Wpf.Persistence;
using CardGame.Wpf.ViewModels;

internal static class AnniversaryJieLiuFengUiChecks
{
    private const string Hero = "card:anniversary-jie-liu-feng", Skill = "card:anniversary-jie-xiansi";
    private const string Activation = "own-pile-slash", Mode = "identity:classic-anniversary-jie-liu-feng-ui";
    private const string Deck = "fixture:xiansi-ui-deck", Quiet = "fixture:xiansi-ui-quiet";

    public static void SelectSecondTargetAndOneInverse()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var checkpoint = Prepare(registry).CreateCheckpoint();
        var store = new MemorySaveStore();
        store.Write(GameSaveSlot.Manual, new(GameSaveFile.CurrentFormatVersion, DateTimeOffset.UtcNow, false, checkpoint));
        using var model = new MainViewModel(false, 31, true, store, contentRegistry: registry)
            { IsMotionEnabled = false, IsSoundEnabled = false, IsMusicEnabled = false };
        LegacySaveFixtures.Load(model);
        var game = Program.Engine(model);
        var owner = model.ChoiceSnapshot.Players[0];
        var pile = owner.AuthorityCards!.Select(card => card.Id).ToArray();
        var action = model.HumanActiveSkillActions.Single(a => a.ProgramSkillId == Skill && a.ProgramActivationId == Activation);
        Program.Assert(!model.HasSaveError && owner.GeneralId == Hero && pile.Length > owner.Hp &&
            action is { ProgramSkillOwnerSeat: 0, TargetSeats.Count: 0, MinTargetCount: 1, MaxTargetCount: 1 } &&
            action.SelectableTargetSeats.SequenceEqual([1, 3]) && action.SelectableCardIds.Order().SequenceEqual(pile.Order()) &&
            model.SupplementalActiveSkillActions.All(a => a.ProgramSkillId != Skill),
            "The single Xiansi rail entry offers both legal targets and the real public pile without preselecting a neighbor.");
        var window = new MainWindow(model);
        try
        {
            var root = (FrameworkElement)window.Content;
            var confirm = (Button)window.FindName("PlayCardButton");
            var prompt = model.ChoiceSnapshot.PendingDecision!.PromptId;
            var moves = game.CardMovements.Count;
            Layout();
            Click(Bound(model.ActivateHumanSkillCommand, model.HumanSkillCards.Single(s => s.ContentId == Skill)));
            Program.Assert(model.IsActiveSkillSelectionPending && model.Seats.All(s => !s.IsSelectedTarget) &&
                model.Seats.Where(s => s.IsLegalTarget).Select(s => s.Seat).Order().SequenceEqual([1, 3]) &&
                model.ActiveSkillEquipmentChoices.SelectMany(c => c.Cards).Order().SequenceEqual(pile.Order()) && !confirm.IsEnabled,
                "A single click exposes every Inverse and both portraits, leaving the opposite seat unavailable.");

            Click(Bound(model.SelectTargetCommand, model.Seats.Single(s => s.Seat == 3)));
            Program.Assert(model.Seats.Single(s => s.IsSelectedTarget).Seat == 3 && !confirm.IsEnabled,
                "Choosing the second neighbor alone cannot pay Xiansi.");
            var id = pile[1];
            var choice = model.ActiveSkillEquipmentChoices.Single(c => c.Cards.SequenceEqual([id]));
            Click(Bound(model.SelectActiveSkillEquipmentChoiceCommand, choice));
            Program.Assert(model.Seats.Single(s => s.IsSelectedTarget).Seat == 3 && model.CanConfirmSelected && confirm.IsEnabled &&
                model.Hand.All(c => !c.IsSelected) && game.Revision == checkpoint.Revision && game.CardMovements.Count == moves,
                "The selected Inverse keeps seat 3 selected without moving a card or submitting early.");
            Click(confirm);
            Program.Assert(game.AcceptedCommands.Skip(checkpoint.Commands.Count).ToArray() is
                [UseProgramSkillCommand { ActorSeat: 0, SkillOwnerSeat: 0, SkillId: Skill, ActivationId: Activation } paid] &&
                paid.PromptId == prompt && paid.TargetSeats.SequenceEqual([3]) && paid.CardIds.SequenceEqual([id]) &&
                game.CardMovements.Skip(moves).Count(m => m.From == CardLocation.Authority(0)) == 1 &&
                game.CardMovements.Skip(moves).Any(m => m.CardId == id && m.From == CardLocation.Authority(0) && m.To == CardLocation.DiscardPile) &&
                game.ResolutionStack.OfType<CardUseFrame>().Single() is { SourceSeat: 0, CardId: 0, CardKind: CardKind.Slash, TargetSeats: [3] },
                "Confirmation pays exactly the chosen Inverse and issues one native virtual Slash against seat 3.");

            Button Bound(ICommand command, object parameter) => Program.Find<Button>(root).Single(button =>
                ReferenceEquals(button.Command, command) && ReferenceEquals(button.CommandParameter, parameter));
            void Click(Button button)
            {
                Program.Assert(button.IsEnabled && button.Visibility == Visibility.Visible && button.ActualWidth > 0,
                    "The bound Xiansi interaction must be visible and enabled.");
                typeof(ButtonBase).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(button, null);
                Layout();
            }
            void Layout()
            {
                root.Measure(new Size(1280, 800));
                root.Arrange(new Rect(0, 0, 1280, 800));
                root.UpdateLayout();
                root.Dispatcher.Invoke(() => { }, DispatcherPriority.DataBind);
                root.UpdateLayout();
            }
        }
        finally { window.Content = null; window.Close(); }
    }

    private static GameEngine Prepare(ContentRegistry registry)
    {
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 31, PlayerCount = 4, HumanSeat = 0,
            HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false,
            AdvanceAfterHumanCommands = false, MaxTurns = 12 }, registry);
        Accept(new StartGameCommand());
        for (var step = 0; step < 240; step++)
        {
            var view = game.CreateSnapshot(0);
            var prompt = view.PendingDecision;
            if (prompt is null)
                Accept(new AdvanceOneStepCommand(game.Revision));
            else if (prompt.Kind == DecisionKind.SelectGeneral)
                Accept(new SelectGeneralCommand(0, Hero, game.Revision, prompt.PromptId));
            else if (prompt.Kind == DecisionKind.PlayCard)
            {
                if (view.Players[0].AuthorityCards!.Count > view.Players[0].Hp)
                    return game;
                Accept(new EndPlayPhaseCommand(0, game.Revision, prompt.PromptId));
            }
            else
            {
                var choice = prompt.Choices.First(c => c.Parameters.GetValueOrDefault("program-action") == "activate" ||
                    c.Parameters.GetValueOrDefault("program-action") == "public-pile-collection" && c.Targets.SequenceEqual([1, 2]));
                Accept(new AnswerPromptCommand(0, prompt.PromptId, choice.Id, game.Revision));
            }
        }
        throw new InvalidOperationException("The real preparation phases did not build Liu Feng's public pile.");

        void Accept(GameCommand command)
        {
            var result = game.Submit(command);
            Program.Assert(result.Accepted, result.Error?.Message ?? "Rejected Xiansi setup command.");
        }
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-jie-liu-feng-ui", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero, "classic:liu-feng");
            var catalog = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[{"id":"{{Quiet}}","revision":1,"triggers":[{"id":"no-play","window":"afterNormalDraw",
                    "subject":"owner","optional":false,"effects":[{"op":"skipTurnPhases","target":"owner","phases":["play"]}]}]}]}
                """, $$$"""
                {"schemaVersion":{{{SkillProgramCatalog.PresentationSchemaVersion}}},"skills":{"{{{Quiet}}}":{"name":"旁观","description":"跳过出牌阶段。"} } }
                """);
            builder.AddSkill(new(Quiet, "旁观", "跳过出牌阶段。")
                { Program = catalog.Programs[Quiet], ProgramPresentation = catalog.Presentations[Quiet] });
            var peers = Enumerable.Range(1, 3).Select(i => $"fixture:xiansi-ui-peer-{i}").ToArray();
            foreach (var peer in peers)
                builder.AddGeneral(new(peer, "同桌", "", Quiet, "qun", 4));
            builder.AddDeck(new(Deck, "陷嗣交互", 4, 0, [new("standard:dodge", 24)]));
            builder.AddMode(new(Mode, "界刘封交互", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                Deck, GeneralCandidateCount: 4, GeneralPoolIds: [Hero, .. peers]));
        }
    }
}
