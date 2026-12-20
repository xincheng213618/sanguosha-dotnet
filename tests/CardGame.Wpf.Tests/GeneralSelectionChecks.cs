using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Wpf;
using CardGame.Wpf.Persistence;
using CardGame.Wpf.ViewModels;

internal static class GeneralSelectionChecks
{
    public static void RelatedVariants()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new StandardActiveSkillExpansionPackage(includeJijiu: true),
            new StandardRescueSkillExpansionPackage(), new StandardClassicGeneralPackage(), new EditionPackage());
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 31, PlayerCount = 5, HumanSeat = 0, HumanRole = Role.Lord,
            ModeId = EditionPackage.Mode, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false }, registry);
        Program.Assert(game.Submit(new StartGameCommand()).Accepted, "The edition fixture must start through a real command.");
        for (var step = 0; step < 16 && game.PendingDecision?.Kind != DecisionKind.SelectGeneral; step++)
            Program.Assert(game.Submit(new AdvanceOneStepCommand(game.Revision)).Accepted, "The edition fixture must reach its actual selection prompt.");
        var store = new MemorySaveStore();
        store.Write(GameSaveSlot.Manual, new(1, DateTimeOffset.UtcNow, false, game.CreateCheckpoint()));
        using var vm = new MainViewModel(autoAdvance: false, seed: 31, showSetup: true, saveStore: store,
            useExpandedContent: false, contentRegistry: registry, wushuangSaveStore: new MemorySaveStore()) { IsMotionEnabled = false };
        LegacySaveFixtures.Load(vm);
        var engine = Program.Engine(vm);
        var revision = engine.Revision;
        var state = SnapshotJson.Serialize(engine.CreateSnapshot(0));
        var ling = vm.GeneralChoices.Single(choice => EditionPackage.Ling.Contains(choice.GeneralId));
        vm.PreviewGeneralChoiceCommand.Execute(ling);
        Program.Assert(vm.SelectedGeneralVariants.Select(choice => choice.GeneralId).ToHashSet().SetEquals(EditionPackage.Ling),
            "Ling Tong must expose both ordinary and boundary editions.");
        vm.PreviewGeneralChoiceCommand.Execute(vm.SelectedGeneralVariants.Single(choice => choice.GeneralId == "boundary:ling-tong"));
        Program.Assert(vm.GeneralChoices.Count == 3 && vm.GeneralChoices.Any(choice => choice.GeneralId == "boundary:ling-tong") &&
            vm.SelectedGeneralChoice!.GeneralId == "boundary:ling-tong", "Switching editions must replace the same candidate slot and its skills.");
        vm.PreviewGeneralChoiceCommand.Execute(vm.GeneralChoices.Single(choice => EditionPackage.Zhao.Contains(choice.GeneralId)));
        Program.Assert(vm.SelectedGeneralVariants.Select(choice => choice.GeneralId).ToHashSet().SetEquals(EditionPackage.Zhao),
            "Zhao Yun must expose the requested ordinary, boundary, SP, God and Gundam editions.");
        Program.Assert(engine.Revision == revision && SnapshotJson.Serialize(engine.CreateSnapshot(0)) == state,
            "Previewing editions must leave the match untouched.");
        vm.ConfirmGeneralChoiceCommand.Execute(null);
        Program.Assert(engine.Revision == revision + 1 && engine.AcceptedCommands.Last() is SelectGeneralCommand,
            "Confirming the preview submits one selection.");
    }

    private sealed class EditionPackage : IGameContentPackage
    {
        internal const string Mode = "identity:classic-variants-ui-5";
        internal static readonly string[] Ling = ["classic:ling-tong", "boundary:ling-tong"];
        internal static readonly string[] Zhao = ["classic:zhao-yun", "boundary:zhao-yun", "sp:zhao-yun", "classic:shen-zhao-yun", "ol:shen-zhao-yun", "classic:gao-da-yi-hao"];
        public PackageManifest Manifest { get; } = new("general-edition-ui-check", new Version(1, 0, 0), []);
        public void Register(IContentRegistryBuilder builder)
        {
            builder.AddMode(new(Mode, "版本切换检查", 5, 5,
                new Dictionary<string, int> { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2, [nameof(Role.Renegade)] = 1 },
                "classic:standard-deck", GeneralCandidateCount: 3,
                GeneralPoolIds: Ling.Concat(Zhao).Append("classic:cao-cao").ToArray())
                { GeneralVariantGroups = new Dictionary<string, IReadOnlyList<string>> { ["character:ling-tong"] = Ling, ["character:zhao-yun"] = Zhao } });
        }
    }
}
