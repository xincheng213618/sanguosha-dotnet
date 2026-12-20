using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using CardGame.Core;
using CardGame.Content.Standard;
using CardGame.Wpf;
using CardGame.Wpf.Controls;
using CardGame.Wpf.Persistence;
using CardGame.Wpf.ViewModels;

internal static class StalePromptChoiceChecks
{
    public static void ReloadedChoices(string output)
    {
        ReloadedPlayChoice(output);
        PublicTargetChoice(output);
        foreach (var kind in new[] { DecisionKind.RespondDodge, DecisionKind.RespondSlash,
                     DecisionKind.RescueDying, DecisionKind.Nullification, DecisionKind.FireAttackReveal,
                     DecisionKind.FireAttackDiscard })
        {
            var (model, _) = StableHandResponseFixture.Create(kind, output);
            using (model)
            {
                var stale = Choices(model, kind).First(choice => choice.Cards.Count == 1);
                var retiredCard = model.Hand.First(card => card.IsPlayable);
                LegacySaveFixtures.Load(model);
                var current = Choices(model, kind).Single(choice => choice.Id == stale.Id);
                Program.Assert(!ReferenceEquals(stale, current), "Reload must replace the published choice objects.");
                var engine = Program.Engine(model);
                var revision = engine.Revision;
                var promptId = engine.PendingDecision!.PromptId;
                var movements = engine.CardMovements.Count;
                var state = SnapshotJson.Serialize(engine.CreateSnapshot(0, true));
                var playerState = SnapshotJson.Serialize(engine.CreateSnapshot(0));
                var currentCard = model.Hand.Single(card => card.Id == retiredCard.Id);
                Program.Assert(!ReferenceEquals(retiredCard, currentCard), "Reload must replace hand view models.");
                model.SelectCardCommand.Execute(retiredCard);
                Program.Assert(!model.HasSelection && !currentCard.IsSelected && engine.Revision == revision &&
                               SnapshotJson.Serialize(engine.CreateSnapshot(0)) == playerState,
                    $"{kind}: a retired hand parameter selected the current response card by its ID.");
                model.SelectCardCommand.Execute(currentCard);
                Program.Assert(currentCard.IsSelected && model.CanConfirmSelected && engine.Revision == revision,
                    $"{kind}: the current hand parameter must still prepare its exact response.");
                var promptText = model.PromptText;
                var commandCount = engine.AcceptedCommands.Count;
                foreach (var (route, active) in new[]
                {
                    (model.SelectDyingChoiceCommand, model.IsDyingSelectionPending),
                    (model.SelectHarvestChoiceCommand, model.IsHarvestSelectionPending),
                    (model.SelectTargetCardChoiceCommand, model.IsTargetCardSelectionPending),
                    (model.SelectFireAttackChoiceCommand, model.IsFireAttackSelectionPending),
                    (model.SelectNullificationChoiceCommand, model.IsNullificationSelectionPending),
                    (model.SelectResponseChoiceCommand, model.IsResponseSelectionPending),
                    (model.SelectSkillChoiceCommand, model.IsSkillSelectionPending)
                })
                {
                    if (!active) route.Execute(current);
                }
                Program.Assert(currentCard.IsSelected && model.CanConfirmSelected && model.PromptText == promptText &&
                    engine.Revision == revision && engine.AcceptedCommands.Count == commandCount &&
                    engine.CardMovements.Count == movements && SnapshotJson.Serialize(engine.CreateSnapshot(0, true)) == state,
                    $"{kind}: an inactive choice route must not consume a current choice or clear the prepared response.");
                model.ClearSelectionCommand.Execute(null);
                var command = Command(model, kind);
                command.Execute(stale);
                command.Execute(current with { });
                model.SelectHandResponseChoiceCommand.Execute(stale);
                model.SelectHandResponseChoiceCommand.Execute(current with { });
                Program.Assert(engine.Revision == revision && engine.CardMovements.Count == movements &&
                               SnapshotJson.Serialize(engine.CreateSnapshot(0, true)) == state,
                    $"{kind}: a stale or copied button choice was rebound to the current prompt and paid its cost.");
                command.Execute(current);
                Program.Assert(engine.Revision == revision + 1 &&
                               engine.AcceptedCommands.Last() is AnswerPromptCommand answer &&
                               answer.PromptId == promptId && answer.Choice == current.Id,
                    $"{kind}: the current published choice no longer submits exactly once.");
                command.Execute(current);
                Program.Assert(engine.Revision == revision + 1,
                    $"{kind}: a retired button choice answered the next prompt.");
            }
        }
    }

    private static void ReloadedPlayChoice(string output)
    {
        var game = BorrowedSwordScenario.FindHumanSourcePlay();
        var registry = BorrowedSwordScenario.CreateSourcePlayFixtureRegistry();
        var store = new MemorySaveStore();
        store.Write(GameSaveSlot.Manual, new(1, DateTimeOffset.UtcNow, false, game.CreateCheckpoint()));
        using var model = new MainViewModel(false, game.Seed, true, store, contentRegistry: registry) { IsMotionEnabled = false };
        LegacySaveFixtures.Load(model);
        var engine = Program.Engine(model);
        var action = engine.GetHumanLegalActions().First(candidate => candidate.Kind == LegalActionKind.BorrowedSword);
        Console.WriteLine($"Play-choice fixture: seed {game.Seed}, {game.AcceptedCommands.Count} setup commands, native Borrowed Sword.");
        model.SelectCardCommand.Execute(model.Hand.Single(card => card.Id == action.CardId));
        var retired = model.TargetCombinationChoices.First(choice => choice.Cards.SequenceEqual([action.CardId!.Value]));
        var window = new MainWindow(model);
        try
        {
            var root = (FrameworkElement)window.Content;
            Program.Render(root, 1120, 740, Path.Combine(output, "retired-borrowed-choice.png"));
            var button = Program.Find<Button>(root).Single(candidate => candidate.Command == model.SelectTargetCombinationChoiceCommand &&
                ReferenceEquals(candidate.CommandParameter, retired));
            Program.Assert(button.IsEnabled && button.Visibility == Visibility.Visible && button.ActualHeight > 0,
                "The fixed Borrowed Sword choice must be captured from a real enabled rendered button.");
            var capturedCommand = button.Command!;
            var capturedParameter = button.CommandParameter;
            LegacySaveFixtures.Load(model);
            engine = Program.Engine(model);
            model.SelectCardCommand.Execute(model.Hand.Single(card => card.Id == action.CardId));
            var current = model.TargetCombinationChoices.Single(choice => choice.Id == retired.Id);
            Program.Assert(!ReferenceEquals(retired, current), "A real load must replace the published Borrowed Sword choice.");
            var revision = engine.Revision;
            var movements = engine.CardMovements.Count;
            var commands = engine.AcceptedCommands.Count;
            var state = SnapshotJson.Serialize(engine.CreateSnapshot(0));
            var prompt = engine.PendingDecision!.PromptId;
            capturedCommand.Execute(capturedParameter);
            Program.Assert(engine.Revision == revision && engine.CardMovements.Count == movements &&
                engine.AcceptedCommands.Count == commands && SnapshotJson.Serialize(engine.CreateSnapshot(0)) == state && model.HasSelection,
                "A retired Borrowed Sword button rebound to the loaded Play prompt and paid its physical card.");
            capturedCommand.Execute(current with { });
            Program.Assert(engine.Revision == revision && SnapshotJson.Serialize(engine.CreateSnapshot(0)) == state,
                "A copied Borrowed Sword choice must not substitute for the current published button parameter.");
            capturedCommand.Execute(current);
            Program.Assert(engine.Revision == revision + 1 && engine.AcceptedCommands.Count == commands + 1 &&
                engine.AcceptedCommands.Last() is PlayCardCommand command && command.CardId == action.CardId &&
                command.TargetSeats.SequenceEqual(current.Targets) && command.PromptId == prompt &&
                command.ExpectedRevision == revision && !model.HasSelection &&
                model.Hand.All(card => !card.IsSelected) && model.Seats.All(seat => !seat.IsSelectedTarget) &&
                engine.CardMovements.Skip(movements).Count(move => move.CardId == action.CardId &&
                    move.From == CardLocation.Hand(0) && move.To == CardLocation.Processing && move.Reason == CardMoveReasons.Use) == 1,
                "The current Borrowed Sword choice must submit its exact ordered targets and physical cost once.");
            capturedCommand.Execute(current);
            Program.Assert(engine.Revision == revision + 1 && engine.AcceptedCommands.Count == commands + 1,
                "The committed Borrowed Sword parameter must not submit a second action.");
        }
        finally { window.Content = null; window.Close(); }
    }

    private static void PublicTargetChoice(string output)
    {
        var (game, registry) = CreatePublicTargetFixture();
        var weapon = game.CreateSnapshot(0).Players[1].Equipment.Single(card => card.Kind == CardKind.Crossbow);
        Program.Assert(game.CardMovements.Any(move => move.CardId == weapon.Id && move.To == CardLocation.Equipment(1)),
            "The public target must be an actual equipped physical weapon, not a fabricated snapshot.");
        var action = game.GetHumanLegalActions().First(candidate => candidate.Kind == LegalActionKind.Dismantlement &&
            candidate.TargetSeat == 1 && candidate.TargetCardId == weapon.Id);
        PublicTargetChoiceControls(output, game, registry, weapon, action);
    }

    internal static (GameEngine Game, ContentRegistry Registry) CreatePublicTargetFixture(
        string effectCardId = "standard:dismantlement", string equipmentCardId = "standard:crossbow",
        bool useClassicRules = false, params IGameContentPackage[] additionalPackages) =>
        CreatePublicTargetFixture([effectCardId], equipmentCardId, useClassicRules, additionalPackages);

    internal static (GameEngine Game, ContentRegistry Registry) CreatePublicTargetFixture(
        IReadOnlyList<string> effectCardIds, string equipmentCardId,
        bool useClassicRules = false, params IGameContentPackage[] additionalPackages)
    {
        var modeId = useClassicRules ? "identity:classic-published-play-choice" : PublicTargetFixture.Mode;
        var registry = ContentRegistry.Build([new StandardContentPackage(), .. additionalPackages,
            new PublicTargetFixture(effectCardIds, equipmentCardId, modeId)]);
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 31, PlayerCount = 4, HumanSeat = 0, HumanRole = Role.Lord,
            ModeId = modeId, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
        }, registry);
        void Accept(GameCommand command)
        {
            var result = game.Submit(command);
            Program.Assert(result.Accepted, result.Error?.Message ?? "Expected a real public-target fixture command.");
        }
        void ReachPlay()
        {
            for (var step = 0; step < 40 && game.PendingDecision?.Kind != DecisionKind.PlayCard; step++)
                Accept(new AdvanceOneStepCommand(game.Revision));
            Program.Assert(game.PendingDecision is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 },
                "The public-target fixture must reach a real human Play boundary.");
        }
        Accept(new StartGameCommand());
        Accept(new SelectGeneralCommand(0, PublicTargetFixture.Owner, game.Revision, game.PendingDecision!.PromptId));
        ReachPlay();
        Accept(new UseProgramSkillCommand(0, PublicTargetFixture.Driver, "equip", [], [1], game.Revision, game.PendingDecision!.PromptId));
        ReachPlay();
        return (game, registry);
    }

    private static void PublicTargetChoiceControls(string output, GameEngine game, ContentRegistry registry,
        CardSnapshot weapon, LegalAction action)
    {
        var store = new MemorySaveStore();
        store.Write(GameSaveSlot.Manual, new(1, DateTimeOffset.UtcNow, false, game.CreateCheckpoint()));
        using var model = new MainViewModel(false, game.Seed, true, store, contentRegistry: registry) { IsMotionEnabled = false };
        LegacySaveFixtures.Load(model);
        model.SelectCardCommand.Execute(model.Hand.Single(card => card.Id == action.CardId));
        model.SelectTargetCommand.Execute(model.Seats.Single(seat => seat.Seat == 1));
        var retired = model.PublicTargetChoices.Single(choice => choice.Cards.SequenceEqual([action.CardId!.Value]) &&
            choice.Parameters.GetValueOrDefault("target-card-id") == weapon.Id.ToString());
        var window = new MainWindow(model);
        try
        {
            var root = (FrameworkElement)window.Content;
            Program.Render(root, 1120, 740, Path.Combine(output, "retired-public-target-choice.png"));
            var button = Program.Find<Button>(root).Single(candidate => candidate.Command == model.SelectPublicTargetChoiceCommand &&
                ReferenceEquals(candidate.CommandParameter, retired));
            Program.Assert(button.IsEnabled && button.Visibility == Visibility.Visible && button.ActualHeight > 0,
                "The public weapon option must be captured from a real enabled rendered button.");
            var capturedCommand = button.Command!;
            var capturedParameter = button.CommandParameter;
            model.SelectTargetCommand.Execute(model.Seats.Single(seat => seat.Seat == 2));
            var engine = Program.Engine(model);
            var published = model.ChoiceSnapshot;
            Program.Assert(model.Seats.Single(seat => seat.Seat == 2).IsSelectedTarget &&
                model.PublicTargetChoices.Count == published.Players.Single(player => player.Seat == 2).HandCount &&
                model.PublicTargetChoices.All(choice => !ReferenceEquals(choice, retired) &&
                    choice.Targets.SequenceEqual([2]) && choice.Parameters.ContainsKey("target-hand-slot")) &&
                published.PendingDecision!.Choices.Any(choice => ReferenceEquals(choice, retired)),
                "Selecting another legal target must replace the weapon button with that target's opaque hand slots while retaining the original published choice in the same prompt.");
            Console.WriteLine($"Public-target fixture: seed 31, {game.AcceptedCommands.Count} setup commands, " +
                $"physical weapon {weapon.Id}, same-prompt target 1 to 2.");
            var revision = engine.Revision;
            var movements = engine.CardMovements.Count;
            var commands = engine.AcceptedCommands.Count;
            var state = SnapshotJson.Serialize(engine.CreateSnapshot(0));
            capturedCommand.Execute(capturedParameter);
            Program.Assert(engine.Revision == revision && engine.CardMovements.Count == movements &&
                engine.AcceptedCommands.Count == commands && SnapshotJson.Serialize(engine.CreateSnapshot(0)) == state &&
                model.Seats.Single(seat => seat.Seat == 2).IsSelectedTarget,
                "A withdrawn public weapon button committed against the previous target in the same Play prompt.");

            LegacySaveFixtures.Load(model);
            model.SelectCardCommand.Execute(model.Hand.Single(card => card.Id == action.CardId));
            model.SelectTargetCommand.Execute(model.Seats.Single(seat => seat.Seat == 1));
            engine = Program.Engine(model);
            var current = model.PublicTargetChoices.Single(choice => choice.Id == retired.Id);
            Program.Assert(!ReferenceEquals(retired, current), "Reload must replace the public weapon choice object.");
            state = SnapshotJson.Serialize(engine.CreateSnapshot(0));
            capturedCommand.Execute(retired);
            capturedCommand.Execute(current with { });
            Program.Assert(engine.Revision == revision && engine.CardMovements.Count == movements && engine.AcceptedCommands.Count == commands &&
                SnapshotJson.Serialize(engine.CreateSnapshot(0)) == state && model.Seats.Single(seat => seat.Seat == 1).IsSelectedTarget,
                "A retired or copied public weapon choice committed against the loaded prompt.");
            var prompt = engine.PendingDecision!.PromptId;
            capturedCommand.Execute(current);
            Program.Assert(engine.Revision == revision + 1 && engine.AcceptedCommands.Count == commands + 1 &&
                engine.AcceptedCommands.Last() is PlayCardCommand command && command.CardId == action.CardId &&
                command.TargetSeats.SequenceEqual([1]) && command.TargetCardId == weapon.Id && command.PromptId == prompt &&
                command.ExpectedRevision == revision && !model.HasSelection &&
                model.Hand.All(card => !card.IsSelected) && model.Seats.All(seat => !seat.IsSelectedTarget) &&
                engine.CardMovements.Skip(movements).Count(move => move.CardId == action.CardId &&
                    move.From == CardLocation.Hand(0) && move.To == CardLocation.Processing && move.Reason == CardMoveReasons.Use) == 1,
                "The current public target option must submit its exact card, prompt, seat and physical weapon once.");
            capturedCommand.Execute(current);
            Program.Assert(engine.Revision == revision + 1 && engine.AcceptedCommands.Count == commands + 1,
                "The committed public target parameter must not submit a second action.");
            for (var step = 0; step < 40 && model.CanStepAi; step++) model.StepAiCommand.Execute(null);
            Console.WriteLine($"Public-target settlement: status={engine.CreateSnapshot(0).Status}, prompt={engine.PendingDecision?.Kind}, " +
                $"moves={string.Join("; ", engine.CardMovements.Skip(movements).Where(move => move.CardId == weapon.Id || move.CardId == action.CardId).Select(move => $"{move.CardId}:{move.From}->{move.To}:{move.Reason.Value}"))}.");
            Program.Assert(engine.PendingDecision is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 } &&
                engine.CardMovements.Skip(movements).Count(move => move.CardId == weapon.Id &&
                    move.From == CardLocation.Equipment(1) && move.To == CardLocation.Processing && move.Reason == CardMoveReasons.Dismantlement) == 1 &&
                engine.CardMovements.Skip(movements).Count(move => move.CardId == weapon.Id &&
                    move.From == CardLocation.Processing && move.To == CardLocation.DiscardPile && move.Reason == CardMoveReasons.DismantlementFinished) == 1 &&
                engine.CardMovements.Skip(movements).Count(move => move.CardId == action.CardId &&
                    move.From == CardLocation.Processing && move.To == CardLocation.DiscardPile && move.Reason == CardMoveReasons.UseFinished) == 1,
                "The current public target use must finish its native effect, discard the exact weapon and complete the paid card once.");
            var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(engine.CreateCheckpoint())), registry);
            Program.Assert(Enumerable.Range(0, 4).All(seat => SnapshotJson.Serialize(engine.CreateSnapshot(seat)) ==
                SnapshotJson.Serialize(restored.CreateSnapshot(seat))), "The public target UI command must replay every player view exactly.");
        }
        finally { window.Content = null; window.Close(); }
    }

    private sealed class PublicTargetFixture(IReadOnlyList<string> effectCardIds, string equipmentCardId, string modeId) : IGameContentPackage
    {
        internal const string Mode = "fixture:published-play-choice";
        internal const string Owner = "fixture:published-play-choice-owner";
        internal const string Driver = "fixture:published-play-choice-driver";
        public PackageManifest Manifest { get; } = new("fixture-published-play-choice", new(1, 0, 0), []);
        public void Register(IContentRegistryBuilder builder)
        {
            var catalog = SkillProgramCatalog.Load($$"""
                {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[
                    {"id":"{{Driver}}","revision":1,"activations":[{"id":"equip","usesPerTurn":1,"minCards":0,"maxCards":0,
                        "minTargets":1,"maxTargets":1,"targetKind":"anyLiving","effects":[
                            {"op":"useRandomDeckEquipment","target":"owner","resultBind":"gear"}]},
                        {"id":"strip","usesPerTurn":null,"minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving","effects":[
                            {"op":"selectAndMoveOwnedCard","target":"owner","chooserRef":{"kind":"owner"},"cardOwnerRef":{"kind":"selectedTarget"},"zones":["hand","equipment","judgment"],"count":1,"destination":"discardPile"}]},
                        {"id":"take","usesPerTurn":null,"minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving","effects":[
                            {"op":"selectAndMoveOwnedCard","target":"owner","chooserRef":{"kind":"owner"},"cardOwnerRef":{"kind":"selectedTarget"},"zones":["hand","equipment","judgment"],"count":1,"destination":"ownerHand"}]}]}]}
                """, JsonSerializer.Serialize(new
                {
                    schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object> { [Driver] = new { name = "真实装备准备", description = "公开目标按钮夹具" } }
                }));
            builder.AddSkill(new(Driver, "真实装备准备", "公开目标按钮夹具") { Program = catalog.Programs[Driver] });
            builder.AddGeneral(new(Owner, "出牌者", "supporter", Driver, "wei", 4));
            var peers = Enumerable.Range(1, 3).Select(seat => $"fixture:published-play-choice-peer-{seat}").ToArray();
            foreach (var id in peers) builder.AddGeneral(new(id, id, "supporter", "standard:none", "wei", 4));
            builder.AddDeck(new("fixture:published-play-choice-deck", "公开装备目标", 4, 0, [])
            {
                PhysicalCards = Enumerable.Range(0, 56).Select(index => new ContentDeckPhysicalCard(
                    index < 20 * effectCardIds.Count ? effectCardIds[index / 20] : equipmentCardId, Suit.Spade, index % 13 + 1)).ToArray()
            });
            builder.AddMode(new(modeId, "公开装备目标", 4, 4,
                new Dictionary<string, int> { [nameof(Role.Lord)] = 1, [nameof(Role.Renegade)] = 3 },
                "fixture:published-play-choice-deck", GeneralCandidateCount: 4, GeneralPoolIds: [Owner, .. peers]));
        }
    }

    private static IEnumerable<PromptChoice> Choices(MainViewModel model, DecisionKind kind) => kind switch
    {
        DecisionKind.RescueDying => model.DyingChoices,
        DecisionKind.Nullification => model.NullificationChoices,
        DecisionKind.FireAttackReveal or DecisionKind.FireAttackDiscard => model.FireAttackChoices,
        _ => model.ResponseChoices
    };

    private static ICommand Command(MainViewModel model, DecisionKind kind) => kind switch
    {
        DecisionKind.RescueDying => model.SelectDyingChoiceCommand,
        DecisionKind.Nullification => model.SelectNullificationChoiceCommand,
        DecisionKind.FireAttackReveal or DecisionKind.FireAttackDiscard => model.SelectFireAttackChoiceCommand,
        _ => model.SelectResponseChoiceCommand
    };
}
