using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Wpf.Persistence;
using CardGame.Wpf.ViewModels;

internal static class ActiveSkillMatchingCountUiChecks
{
    private const string General = "card:jie-ma-su", Skill = "card:jie-sanyao", Activation = "discard-and-damage";
    private const string Mode = "identity:classic-card-jie-ma-su-ui", Deck = "fixture:jie-ma-su-ui-deck";
    private static readonly string[] Generals = [General, "fixture:jie-ma-su-ui-first", "fixture:jie-ma-su-ui-second", "fixture:jie-ma-su-ui-low"];

    public static void SanyaoDraftRequiresEqualCountsInEitherOrder()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var original = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 31, PlayerCount = 4, HumanSeat = 0, HumanRole = Role.Lord, ModeId = Mode,
            UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(original, new StartGameCommand());
        var selection = original.CreateSnapshot(0).PendingDecision!;
        Program.Assert(selection is { Kind: DecisionKind.SelectGeneral, PlayerSeat: 0 }, "The real fixture starts at the human general selection.");
        Accept(original, new SelectGeneralCommand(0, General, original.Revision, selection.PromptId));
        for (var step = 0; step < 40 && original.CreateSnapshot(0).PendingDecision?.Kind != DecisionKind.PlayCard; step++)
            Accept(original, new AdvanceOneStepCommand(original.Revision));
        Program.Assert(original.CreateSnapshot(0).PendingDecision is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 },
            "The native Sanyao fixture reaches the owner's Play phase.");

        var store = new MemorySaveStore();
        store.Write(GameSaveSlot.Manual, new(GameSaveFile.CurrentFormatVersion, DateTimeOffset.UtcNow, false, original.CreateCheckpoint()));
        using var model = new MainViewModel(false, 31, true, store, contentRegistry: registry)
            { IsMotionEnabled = false, IsSoundEnabled = false, IsMusicEnabled = false };
        foreach (var targetsFirst in new[] { true, false })
        {
            LegacySaveFixtures.Load(model);
            var game = Program.Engine(model);
            var action = model.HumanActiveSkillActions.Single(item => item.ProgramSkillId == Skill && item.ProgramActivationId == Activation);
            var cards = model.Hand.Where(card => action.SelectableCardIds.Contains(card.Id)).Take(2).ToArray();
            var targets = model.Seats.Where(seat => action.SelectableTargetSeats.Contains(seat.Seat)).ToArray();
            Program.Assert(!model.HasSaveError && action.SelectedCardCountMatchesTargets && cards.Length == 2 && targets.Length == 2,
                "The real Sanyao action exposes equal counts, two highest opponents and their available payment cards.");
            var commandsBefore = game.AcceptedCommands.Count;
            var revision = game.Revision;
            var prompt = game.CreateSnapshot(0).PendingDecision!.PromptId;
            model.SelectActiveSkillCommand.Execute(action);
            if (targetsFirst)
            {
                model.SelectTargetCommand.Execute(targets[0]);
                model.SelectTargetCommand.Execute(targets[1]);
                model.SelectCardCommand.Execute(cards[0]);
            }
            else
            {
                model.SelectCardCommand.Execute(cards[0]);
                model.SelectCardCommand.Execute(cards[1]);
                model.SelectTargetCommand.Execute(targets[0]);
            }

            Program.Assert(model.Hand.Count(card => card.IsSelected) == (targetsFirst ? 1 : 2) &&
                model.Seats.Count(seat => seat.IsSelectedTarget) == (targetsFirst ? 2 : 1) &&
                !model.CanConfirmActiveSkill && !model.CanConfirmSelected && !model.ConfirmSelectedCommand.CanExecute(null) &&
                game.Revision == revision && game.AcceptedCommands.Count == commandsBefore,
                "A target-first 1+2 or card-first 2+1 draft stays selected and cannot issue a command.");

            if (targetsFirst)
                model.SelectCardCommand.Execute(cards[1]);
            else
                model.SelectTargetCommand.Execute(targets[1]);
            Program.Assert(model.CanConfirmActiveSkill && model.CanConfirmSelected && model.ConfirmSelectedCommand.CanExecute(null),
                "Either order can produce a complete equal-count draft through the normal selection commands.");
            model.ConfirmSelectedCommand.Execute(null);
            Program.Assert(game.Revision == revision + 1 && game.AcceptedCommands.Count == commandsBefore + 1 &&
                game.AcceptedCommands.Last() is UseProgramSkillCommand command && command.SkillId == Skill &&
                command.ActivationId == Activation && command.PromptId == prompt &&
                command.CardIds.Order().SequenceEqual(cards.Select(card => card.Id).Order()) &&
                command.TargetSeats.Order().SequenceEqual(targets.Select(seat => seat.Seat).Order()),
                "The primary confirmation submits the exact two cards and two targets once through the real command path.");
        }
    }

    private static void Accept(GameEngine game, GameCommand command)
    {
        var result = game.Submit(command);
        Program.Assert(result.Accepted, result.Error?.Message ?? "A fixture command was rejected.");
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-jie-ma-su-ui", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, General, "classic:ma-su");
            builder.AddGeneral(new(Generals[1], "并列一", "", "standard:none", "qun", 4));
            builder.AddGeneral(new(Generals[2], "并列二", "", "standard:none", "qun", 4));
            builder.AddGeneral(new(Generals[3], "较低", "", "standard:none", "qun", 2));
            builder.AddDeck(new(Deck, "散谣草稿测试牌堆", 4, 0, [new("standard:dodge", 24)]));
            builder.AddMode(new(Mode, "散谣草稿测试", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
