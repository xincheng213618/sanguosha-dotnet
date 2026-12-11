using CardGame.Content.Standard;
using CardGame.Core;
using System.Collections;
using System.Reflection;

internal static class WoodenOxChecks
{
    private const string Jiewei = "boundary:jiewei-current", TurnoverDriver = "fixture:wooden-ox-turnover";
    private const string JieweiMove = "skill-program.boundary:jiewei-current.jiewei-move";
    private const string SealTreasure = "fixture:wooden-ox-seal-treasure";
    private enum Scenario { Storage, Jiewei, SealedTreasure }

    public static void StoresPrivatePlayableGrainAndReplays() => CheckStoredGrain(Scenario.Storage);
    public static void JieweiTransfersLoadedOxCold() => CheckStoredGrain(Scenario.Jiewei);
    public static void RejectsSealedTreasureSlotBeforeStorageCold() => CheckStoredGrain(Scenario.SealedTreasure);

    private static void CheckStoredGrain(Scenario scenario)
    {
        var registry = ContentRegistry.Build(
            new StandardContentPackage(),
            new StandardActiveSkillExpansionPackage(includeJijiu: true),
            new StandardRescueSkillExpansionPackage(),
            new StandardClassicGeneralPackage(),
            new ScenarioPackage(scenario));

        for (var seed = 1; seed <= 256; seed++)
        {
            var game = GameEngine.CreateStandard(new GameOptions
            {
                Seed = seed,
                HumanSeat = 0,
                HumanRole = Role.Lord,
                PlayerCount = 5,
                ModeId = ScenarioPackage.ModeId,
                UseInteractiveSetup = false,
                UseInteractiveDiscard = false,
                AdvanceAfterHumanCommands = false,
                MaxTurns = 20
            }, registry);
            Require(game.Submit(new StartGameCommand()).Accepted, "Wooden Ox fixture failed to start.");
            if (game.PendingDecision is not { Kind: DecisionKind.PlayCard } play)
            {
                continue;
            }

            if (scenario == Scenario.SealedTreasure &&
                (TreasureCapacity(game.State.Players[0]) == 0 ||
                 !game.State.Players.Skip(1).Any(player => TreasureCapacity(player) == 0) ||
                 !game.State.Players.Skip(1).Any(player => TreasureCapacity(player) > 0)))
                continue;

            var equip = game.GetHumanLegalActions().FirstOrDefault(action =>
                action.CardId is { } id && game.State.Players[0].Hand.Single(card => card.Id == id).Kind == CardKind.WoodenOx);
            if (equip is null)
            {
                continue;
            }

            Require(game.Submit(new PlayCardCommand(0, equip.CardId!.Value, [], game.Revision, play.PromptId)).Accepted,
                "Wooden Ox could not be equipped.");
            if (game.PendingDecision is null)
            {
                Require(game.Submit(new AdvanceOneStepCommand(game.Revision)).Accepted, "Wooden Ox play did not resume.");
            }

            var action = game.GetHumanLegalActions().Single(candidate =>
                candidate.Kind == LegalActionKind.UseEquipmentEffect && candidate.EquipmentKind == CardKind.WoodenOx);
            if (scenario == Scenario.SealedTreasure)
            {
                CheckSealedTreasureTransfer(game, registry, equip.CardId!.Value, action);
                return;
            }
            var storedId = action.SelectableCardIds.First(id =>
                game.State.Players[0].Hand.Single(card => card.Id == id).Kind == CardKind.Slash);
            var beforeStorage = game.CreateCheckpoint();
            Require(game.Submit(new UseEquipmentEffectCommand(0, CardKind.WoodenOx, [storedId], [],
                game.Revision, game.PendingDecision!.PromptId)).Accepted, "Wooden Ox storage was rejected.");
            if (game.PendingDecision is null)
            {
                Require(game.Submit(new AdvanceOneStepCommand(game.Revision)).Accepted,
                    "Wooden Ox storage did not return to the play prompt.");
            }

            var owner = game.CreateSnapshot(0).Players[0];
            var other = game.CreateSnapshot(1).Players[0];
            Require(owner.WoodenOxGrainCount == 1 && owner.WoodenOxGrain!.Single().Id == storedId,
                "The owner must see the exact stored grain.");
            Require(other.WoodenOxGrainCount == 1 && other.WoodenOxGrain!.Count == 0,
                "Other viewers must see only the public grain count.");
            Require(game.GetHumanLegalActions().Any(candidate => candidate.CardId == storedId),
                "A stored grain must remain available for normal use.");
            Require(game.GetHumanLegalActions().All(candidate => candidate.EquipmentKind != CardKind.WoodenOx),
                "Wooden Ox may be activated only once in the play phase.");

            var replayed = GameReplay.Restore(
                GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
            Require(SnapshotJson.Serialize(replayed.CreateSnapshot(0, revealAll: true)) ==
                    SnapshotJson.Serialize(game.CreateSnapshot(0, revealAll: true)),
                "Wooden Ox storage must replay exactly.");

            if (scenario == Scenario.Jiewei)
            {
                TransferLoadedOxWithJiewei(replayed, registry, equip.CardId!.Value, storedId);
                return;
            }

            var transferred = GameReplay.Restore(beforeStorage, registry);
            var targetSeat = action.SelectableTargetSeats.First();
            Require(transferred.Submit(new UseEquipmentEffectCommand(0, CardKind.WoodenOx, [storedId], [targetSeat],
                transferred.Revision, transferred.PendingDecision!.PromptId)).Accepted,
                "Wooden Ox transfer was rejected.");
            var transferState = transferred.CreateSnapshot(0, revealAll: true);
            Require(transferState.Players[0].WoodenOxGrainCount == 0 &&
                    transferState.Players[targetSeat].Equipment.Any(card => card.Kind == CardKind.WoodenOx) &&
                    transferState.Players[targetSeat].WoodenOxGrainCount == 1 &&
                    transferState.Players[targetSeat].WoodenOxGrain!.Single().Id == storedId,
                "Moving Wooden Ox between equipment zones must carry all stored grain.");

            var players = (IList)global::FixtureRuntimeAccess.Engine
                .GetField("_players", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(transferred)!;
            var targetRuntime = players[targetSeat]!;
            var findCard = global::FixtureRuntimeAccess.Engine.GetMethod(
                "FindOwnedPlayableCard", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var woodenOx = findCard.Invoke(transferred, [targetRuntime, transferState.Players[targetSeat]
                .Equipment.Single(card => card.Kind == CardKind.WoodenOx).Id])!;
            global::FixtureRuntimeAccess.Engine.GetMethod("MoveCard", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(transferred,
                [woodenOx, CardLocation.Equipment(targetSeat), CardLocation.DiscardPile, CardMoveReasons.DismantlementFinished, null, true, CardMovementDisclosure.Unspecified]);
            Require(transferred.CardMovements.Any(move =>
                    move.CardId == storedId &&
                    move.From == CardLocation.WoodenOxGrain(targetSeat) &&
                    move.To == CardLocation.DiscardPile &&
                    move.Reason == CardMoveReasons.WoodenOxGrainDiscard),
                "Wooden Ox grain must be discarded when the treasure leaves the equipment area.");
            return;
        }

        throw new InvalidOperationException("No bounded Wooden Ox fixture found.");
    }

    private static int TreasureCapacity(PlayerSnapshot player) =>
        player.EquipmentSlotCapacities?.GetValueOrDefault(EquipmentSlot.Treasure, 1) ?? 1;

    private static void CheckSealedTreasureTransfer(GameEngine game, ContentRegistry registry, int ox, LegalAction offer)
    {
        const int actor = 0;
        var peers = game.State.Players.Skip(1).ToArray();
        var blocked = peers.First(player => TreasureCapacity(player) == 0).Seat;
        var open = peers.Where(player => TreasureCapacity(player) > 0).Select(player => player.Seat).ToArray();
        var recipient = open[0];
        var grain = offer.SelectableCardIds.First();
        Require(!game.State.Players[blocked].IsEquipmentAreaAbolished &&
            game.Events.Select(item => item.Payload).OfType<EquipmentSlotCapacityChangedEvent>().Any(fact =>
                fact.Seat == blocked && fact.Slot == EquipmentSlot.Treasure && fact.Capacity == 0),
            "The real setup seals just the destination's treasure slot.");
        Require(offer.MinTargetCount == 0 && offer.SelectableTargetSeats.ToHashSet().SetEquals(open),
            "Wooden Ox offers every open recipient, excludes the sealed treasure slot, and retains store-only.");

        var checkpoint = GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint()));
        var views = Enumerable.Range(0, game.PlayerCount).Select(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat))).ToArray();
        game = GameReplay.Restore(checkpoint, registry);
        var accepted = game.AcceptedCommands.Count;
        var movements = game.CardMovements.ToArray();
        var rejected = game.Submit(new UseEquipmentEffectCommand(actor, CardKind.WoodenOx, [grain], [blocked],
            game.Revision, game.PendingDecision!.PromptId));
        Require(!rejected.Accepted && rejected.Error?.Code == CommandErrorCode.InvalidTarget &&
            game.AcceptedCommands.Count == accepted && game.CardMovements.SequenceEqual(movements) &&
            Enumerable.Range(0, game.PlayerCount).Select(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat))).SequenceEqual(views),
            "Cold invalid transfer rejects before paying the grain, spending the use or changing the prompt.");
        Require(game.Submit(new UseEquipmentEffectCommand(actor, CardKind.WoodenOx, [grain], [recipient],
            game.Revision, game.PendingDecision!.PromptId)).Accepted,
            "The same original card and use can still transfer through a legal treasure slot.");
        var delivered = game.CreateSnapshot(recipient).Players[recipient];
        Require(delivered.Equipment.Single().Id == ox && delivered.WoodenOxGrain is [{ Id: var received }] && received == grain &&
            game.CreateSnapshot(actor).Players[recipient].WoodenOxGrain is { Count: 0 } &&
            game.CardMovements.Count(move => move.CardId == grain && move.Reason == CardMoveReasons.WoodenOxStore &&
                move.From == CardLocation.Hand(actor) && move.To == CardLocation.WoodenOxGrain(actor)) == 1 &&
            game.CardMovements.Count(move => move.CardId == grain && move.Reason == CardMoveReasons.WoodenOxTransfer &&
                move.From == CardLocation.WoodenOxGrain(actor) && move.To == CardLocation.WoodenOxGrain(recipient)) == 1,
            "The legal destination receives the original Ox and one privately transferred grain.");

        var storeOnly = GameReplay.Restore(checkpoint, registry);
        Require(storeOnly.Submit(new UseEquipmentEffectCommand(actor, CardKind.WoodenOx, [grain], [],
            storeOnly.Revision, storeOnly.PendingDecision!.PromptId)).Accepted &&
            storeOnly.State.Players[actor].Equipment.Single().Id == ox &&
            storeOnly.State.Players[actor].WoodenOxGrain is [{ Id: var stored }] && stored == grain,
            "The same cold checkpoint also permits storing without choosing a transfer target.");
    }

    private static void TransferLoadedOxWithJiewei(GameEngine game, ContentRegistry registry, int ox, int grain)
    {
        const int recipient = 1;
        var cost = game.CreateSnapshot(0).Players[0].Hand.First().Id;
        Require(game.Submit(new UseProgramSkillCommand(0, TurnoverDriver, "flip-down-and-up", [], [], game.Revision,
            game.PendingDecision!.PromptId)).Accepted, "The public turnover driver failed.");
        Pick("activate");
        Pick("select-and-move-owned-card", choice => choice.Cards.SequenceEqual([cost]));
        Pick("select-target", choice => choice.Targets.SequenceEqual([recipient]));
        for (var step = 0; step < 30 && game.PendingDecision is null; step++)
            Require(game.Submit(new AdvanceOneStepCommand(game.Revision)).Accepted, "Jiewei did not offer the original field card.");
        var frame = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(item => item.SkillId == Jiewei);
        Require(frame.StrategicDraft is { Op: SkillProgramEffectOp.MoveFieldEquipment, TargetSeat: recipient } draft &&
            draft.Candidates.SequenceEqual([ox]) &&
            game.CardMovements.Count(move => move.CardId == cost && move.From == CardLocation.Hand(0) &&
                move.To == CardLocation.DiscardPile) == 1,
            "The paid face-up Jiewei owns the original loaded Wooden Ox choice.");
        var offer = game.PendingDecision!.Choices.Select(choice => choice.Id).ToArray();
        game = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(game.PendingDecision!.Choices.Select(choice => choice.Id).SequenceEqual(offer),
            "Cold replay retains the paid Jiewei field offer.");
        Pick("strategic-choice", choice => choice.Cards.SequenceEqual([ox]));
        for (var step = 0; step < 30 && game.PendingDecision is not { Kind: DecisionKind.PlayCard, PlayerSeat: 0 }; step++)
            Require(game.Submit(new AdvanceOneStepCommand(game.Revision)).Accepted, "Jiewei did not resume Play.");
        var moveOx = game.CardMovements.Single(move => move.CardId == ox && move.Reason.Value == JieweiMove);
        var moveGrain = game.CardMovements.Single(move => move.CardId == grain && move.Reason == CardMoveReasons.WoodenOxTransfer);
        var newHolder = game.CreateSnapshot(recipient).Players[recipient];
        Require(moveOx.From == CardLocation.Equipment(0) && moveOx.To == CardLocation.Equipment(recipient) &&
            moveGrain.From == CardLocation.WoodenOxGrain(0) && moveGrain.To == CardLocation.WoodenOxGrain(recipient) &&
            moveGrain.Sequence > moveOx.Sequence && newHolder.WoodenOxGrain is [{ Id: var received }] && received == grain &&
            game.CreateSnapshot(0).Players[0].WoodenOxGrainCount == 0 &&
            game.CreateSnapshot(0).Players[recipient].WoodenOxGrain is { Count: 0 } &&
            game.Events.Select(item => item.Payload).OfType<ProgramBindingResolvedEvent>().Count(fact =>
                fact.SkillId == Jiewei && fact.BindingId == "face-up-relocation" && fact.Activated && fact.Completed) == 1 &&
            game.PendingDecision is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 },
            "The original Jiewei moves the Ox and its exact private grain once before native Play resumes.");

        void Pick(string action, Func<PromptChoice, bool>? matches = null)
        {
            for (var step = 0; step < 30; step++)
            {
                if (game.PendingDecision is { PlayerSeat: 0, SkillPrompt.SkillId: Jiewei } prompt &&
                    prompt.Choices.FirstOrDefault(candidate => candidate.Parameters.GetValueOrDefault("program-action") == action &&
                        (matches is null || matches(candidate))) is { } choice)
                {
                    Require(game.Submit(new AnswerPromptCommand(0, prompt.PromptId, choice.Id, game.Revision)).Accepted,
                        $"The original Jiewei choice {action} was rejected.");
                    return;
                }
                Require(game.Submit(new AdvanceOneStepCommand(game.Revision)).Accepted, $"Jiewei did not offer {action}.");
            }
            throw new InvalidOperationException($"Jiewei did not reach the expected choice {action}.");
        }
    }

    private sealed class ScenarioPackage(Scenario scenario) : IGameContentPackage
    {
        public const string ModeId = "identity:classic-wooden-ox-5";
        public PackageManifest Manifest { get; } = new("wooden-ox-scenario", new Version(1, 0, 0),
            [new PackageDependency("standard-classic-generals", new Version(1, 35, 0))]);

        public void Register(IContentRegistryBuilder builder)
        {
            builder.AddDeck(new ContentDeckRecipe("wooden-ox-scenario:deck", "木牛流马测试牌堆", 4, 2,
            [
                new ContentDeckCardCount("classic:wooden-ox", 24),
                new ContentDeckCardCount("standard:slash", 24),
                new ContentDeckCardCount("standard:dodge", 12),
                new ContentDeckCardCount("standard:peach", 8)
            ]));
            string[] pool = ["classic:sun-quan", "classic:huang-gai", "classic:gan-ning", "classic:lu-meng", "classic:zhang-fei"];
            if (scenario == Scenario.Jiewei)
            {
                var catalog = SkillProgramCatalog.Load($$"""
                    {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[{"id":"{{TurnoverDriver}}","revision":1,"activations":[
                      {"id":"flip-down-and-up","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,"targetKind":"anyLiving","usesPerTurn":1,
                       "effects":[{"op":"turnOver","target":"owner"},{"op":"turnOver","target":"owner"}]}]}]}
                    """, $$"""
                    {"schemaVersion":{{SkillProgramCatalog.PresentationSchemaVersion}},"skills":{"{{TurnoverDriver}}":{"name":"翻面","description":"使武将牌先翻至背面，再翻至正面。"} } }
                    """);
                builder.AddSkill(new(TurnoverDriver, "翻面", "使武将牌先翻至背面，再翻至正面。")
                    { Program = catalog.Programs[TurnoverDriver], ProgramPresentation = catalog.Presentations[TurnoverDriver] });
                pool = Enumerable.Range(0, 5).Select(index => $"fixture:wooden-ox-jiewei-{index}").ToArray();
                foreach (var id in pool)
                    builder.AddGeneral(new(id, "解围场景", "", Jiewei, "wei", 4, [TurnoverDriver]));
            }
            if (scenario == Scenario.SealedTreasure)
            {
                var catalog = SkillProgramCatalog.Load($$"""
                    {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[{"id":"{{SealTreasure}}","revision":1,"triggers":[
                      {"id":"seal-treasure","window":"gameStarting","subject":"owner","optional":false,
                       "effects":[{"op":"alterEquipmentSlots","target":"owner","equipmentSlots":["treasure"],"amount":0}]}]}]}
                    """, $$"""
                    {"schemaVersion":{{SkillProgramCatalog.PresentationSchemaVersion}},"skills":{"{{SealTreasure}}":{"name":"封宝","description":"游戏开始时封闭自己的宝物栏。"} } }
                    """);
                builder.AddSkill(new(SealTreasure, "封宝", "游戏开始时封闭自己的宝物栏。")
                    { Program = catalog.Programs[SealTreasure], ProgramPresentation = catalog.Presentations[SealTreasure] });
                pool = ["fixture:wooden-ox-sealed-a", "fixture:wooden-ox-sealed-b", .. pool.Take(3)];
                foreach (var id in pool.Take(2))
                    builder.AddGeneral(new(id, "封宝场景", "", SealTreasure, "wei", 4));
            }
            builder.AddMode(new ContentModeDefinition(ModeId, "五人经典身份（木牛流马场景）", 5, 5,
                new Dictionary<string, int>
                {
                    [nameof(Role.Lord)] = 1,
                    [nameof(Role.Loyalist)] = 1,
                    [nameof(Role.Rebel)] = 2,
                    [nameof(Role.Renegade)] = 1
                }, "wooden-ox-scenario:deck", 3,
                pool));
        }
    }

    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
