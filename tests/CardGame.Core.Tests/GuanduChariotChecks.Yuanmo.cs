using CardGame.Core;
using static GuanduCardChecks;

internal static partial class GuanduChariotChecks
{
    private const string Yuanmo = "mobile:shi-yuanmo", YuanmoDamage = "take-damage-for-yuanmo";
    private const string YuanmoMove = "skill-program.mobile:shi-yuanmo.move";
    private const string YuanmoWatcher = "yuanmo-delivered-equipment";
    private const string YuanmoEquipPeer = "yuanmo-equip-peer";

    public static void YuanmoMovesOnlySurvivingEquipmentCold()
    {
        const int peer = 1;
        var (g, registry) = StartChariot(scenarioSkill: Yuanmo);
        var chariot = Chariot(g);
        var hp = V(g, 0).Hp;
        Need(g.CreateCardZoneDiagnostics().Where(card => card.Location.Zone is CardZoneKind.Equipment or CardZoneKind.Judgment)
                .Select(card => card.CardId).SequenceEqual([chariot]),
            "Only the actual Polu chariot is on the field at the first damage.");
        TriggerDamage();
        Until(g, () => IsPlay(g) || P(g)?.SkillPrompt?.SkillId == Yuanmo);
        Need(IsPlay(g) && V(g, 0).Hp == hp - 1 &&
            E<DamageAppliedEvent>(g).Single() is { SourceSeat: peer, TargetSeat: 0, Amount: 1 } &&
            !E<ShiYhYuanmoUsedEvent>(g).Any(),
            "Genuine damage does not open Yuanmo or spend a use when the only field card is a chariot.");

        var armor = Physical(g, CardKind.BaguaFormation, []);
        Play(g);
        Need(V(g, 0).Equipment.Select(card => card.Id).ToHashSet().SetEquals([chariot, armor]) && V(g, peer).Equipment.Count == 0,
            "The next damage sees the genuine equipped Bagua and the original chariot.");
        TriggerDamage();
        Until(g, () => P(g) is { PlayerSeat: 0, SkillPrompt.SkillId: Yuanmo });
        var producer = g.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Yuanmo);
        var damage = g.ResolutionStack.OfType<DamageTriggerWindowFrame>().Single(frame => frame.Id == producer.WindowContext?.ParentFrameId);
        Need(V(g, 0).Hp == hp - 2 && producer.TriggerId == "yuanmo-damage" &&
            producer.YangHong is { Stage: ShiYhStage.MoveChoice } &&
            damage is { SourceSeat: peer, TargetSeat: 0, TriggerWindow: SkillProgramTriggerWindow.AfterDamageApplied } &&
            P(g)!.Choices.SelectMany(choice => choice.Cards).Distinct().SequenceEqual([armor]) &&
            P(g)!.Choices.Any(choice => choice.Cards.SequenceEqual([armor]) && choice.Targets.SequenceEqual([peer])),
            "The real damage-bound field choice offers Bagua and excludes every chariot destination.");
        var views = Enumerable.Range(0, 8).Select(seat => SnapshotJson.Serialize(g.CreateSnapshot(seat))).ToArray();
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(g.CreateCheckpoint())), registry);
        Need(restored.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == producer.Id) is
                { YangHong.Stage: ShiYhStage.MoveChoice } coldProducer && coldProducer.WindowContext?.ParentFrameId == damage.Id &&
            Enumerable.Range(0, 8).Select(seat => SnapshotJson.Serialize(restored.CreateSnapshot(seat))).SequenceEqual(views),
            "Cold replay preserves the exact original Yuanmo prompt and all seat views.");
        var commandCount = restored.AcceptedCommands.Count;
        var moveCount = restored.CardMovements.Count;
        var forged = new ChoiceId($"shi-yang-hong.{producer.Id}.move-{chariot}-{peer}");
        var rejected = restored.Submit(new AnswerPromptCommand(0, P(restored)!.PromptId, forged, restored.Revision));
        Need(!rejected.Accepted && rejected.Error?.Code == CommandErrorCode.InvalidChoice &&
            restored.AcceptedCommands.Count == commandCount && restored.CardMovements.Count == moveCount &&
            Enumerable.Range(0, 8).Select(seat => SnapshotJson.Serialize(restored.CreateSnapshot(seat))).SequenceEqual(views),
            "Forcing the excluded chariot leaves the field, pending choice and journal intact.");
        Answer(restored, choice => choice.Cards.SequenceEqual([armor]) && choice.Targets.SequenceEqual([peer]));
        Until(restored, () => IsWatcher(restored, YuanmoWatcher) || P(restored)?.SkillPrompt?.SkillId == Yuanmo);
        var moved = restored.CardMovements.Single(move => move.Reason.Value == YuanmoMove);
        var watcherId = AssertMovementWatcher(restored);
        var watchedViews = Enumerable.Range(0, 8).Select(seat => SnapshotJson.Serialize(restored.CreateSnapshot(seat))).ToArray();
        restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(restored.CreateCheckpoint())), registry);
        Need(AssertMovementWatcher(restored) == watcherId &&
            Enumerable.Range(0, 8).Select(seat => SnapshotJson.Serialize(restored.CreateSnapshot(seat))).SequenceEqual(watchedViews),
            "Cold replay keeps the exact paid movement child and its original private choice.");
        Continue(restored);
        Until(restored, () => P(restored) is { PlayerSeat: 0, SkillPrompt.SkillId: Yuanmo } prompt &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("branch") == "pass"));
        Need(restored.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == producer.Id).YangHong is
                { Stage: ShiYhStage.DrawChoice, MoverSeat: 0, Drawn: 0 } &&
            P(restored)!.Choices.Select(choice => choice.Parameters.GetValueOrDefault("branch")).SequenceEqual(["pass"]) &&
            E<ProgramBindingResolvedEvent>(restored).Count(fact => fact.SkillId == Watcher &&
                fact.BindingId == YuanmoWatcher && fact.Activated && fact.Completed) == 1,
            "Only after the actual movement observer returns does the original Yuanmo offer its zero-range-loss pass.");
        Answer(restored, choice => choice.Parameters.GetValueOrDefault("branch") == "pass");
        Play(restored);
        Need(E<ShiYhYuanmoMovedEvent>(restored).Single() ==
                new ShiYhYuanmoMovedEvent(producer.Id, 0, armor, moved.From, moved.To, 0),
            "The Yuanmo fact identifies the exact Bagua delivery.");
        Need(E<ShiYhYuanmoUsedEvent>(restored).Single() == new ShiYhYuanmoUsedEvent(producer.Id, 0, restored.State.TurnNumber),
            "The original paid movement spends exactly one Yuanmo use.");
        Need(V(restored, peer).Equipment.Single().Id == armor && V(restored, 0).Equipment.Single().Id == chariot &&
            !restored.CardMovements.Any(move => move.CardId == chariot && move.From == CardLocation.Equipment(0)) &&
            !E<GuanduChariotDestroyedEvent>(restored).Any(fact => fact.CardId == chariot),
            "Bagua is in the destination slot and the chariot has never left its original slot.");
        Need(E<ProgramBindingResolvedEvent>(restored).Count(fact => fact.FrameId == producer.Id && fact.SkillId == Yuanmo &&
            fact.BindingId == "yuanmo-damage" && fact.Activated && fact.Completed) == 1,
            "The original damage binding resolves exactly once before native Play resumes.");
        Cold(restored, registry);

        long AssertMovementWatcher(GameEngine game)
        {
            var stack = game.ResolutionStack.ToList();
            var parentIndex = stack.FindIndex(frame => frame.Id == producer.Id);
            Need(IsWatcher(game, YuanmoWatcher) && parentIndex >= 0 && parentIndex + 1 < stack.Count &&
                stack[parentIndex + 1] is CardsMovedTriggerWindowFrame child &&
                child.Batch.ParentFrameId == producer.Id && child.Batch.AwaitingProgramFrameId == producer.Id &&
                child.Batch.Movements.SequenceEqual([moved]) &&
                moved.CardId == armor && moved.From == CardLocation.Equipment(0) && moved.To == CardLocation.Equipment(peer),
                "The first visible prompt after delivery belongs to the original Yuanmo movement child.");
            return stack[parentIndex + 1].Id;
        }

        void TriggerDamage() => Accept(g, new UseProgramSkillCommand(0, Driver, YuanmoDamage, [], [peer], g.Revision, P(g)!.PromptId));
    }

    public static void YuanmoDrawsForRealRangeLossCold()
    {
        const int donor = 1, recipient = 2;
        var (g, registry) = StartChariot(replaceFromDeck: true, scenarioSkill: Yuanmo);
        var chariot = Chariot(g);
        Accept(g, new UseProgramSkillCommand(0, Driver, YuanmoEquipPeer, [], [donor], g.Revision, P(g)!.PromptId));
        Play(g);
        var weapon = V(g, donor).Equipment.Single(card => card.Kind == CardKind.QinglongCrescentBlade).Id;
        var originalRange = g.GetAttackRange(donor);
        var previouslyCovered = Enumerable.Range(0, g.PlayerCount).Where(seat => seat != donor &&
            V(g, seat).IsAlive && g.GetCombatDistance(donor, seat) <= originalRange).ToArray();
        Accept(g, new UseProgramSkillCommand(0, Driver, YuanmoDamage, [], [donor], g.Revision, P(g)!.PromptId));
        Until(g, () => P(g) is { PlayerSeat: 0, SkillPrompt.SkillId: Yuanmo });
        var producer = g.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Yuanmo);
        Answer(g, choice => choice.Cards.SequenceEqual([weapon]) && choice.Targets.SequenceEqual([recipient]));
        Until(g, () => P(g) is { PlayerSeat: 0, SkillPrompt.SkillId: Yuanmo } prompt &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("branch") == "draw"));
        var reducedRange = g.GetAttackRange(donor);
        var expected = Math.Min(5, previouslyCovered.Count(seat => g.GetCombatDistance(donor, seat) > reducedRange));
        Need(reducedRange < originalRange && expected > 0 &&
            g.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == producer.Id).YangHong is
                { Stage: ShiYhStage.DrawChoice, MoverSeat: donor, Drawn: var owed } && owed == expected,
            "The actual destination succeeds and the original donor can draw for exactly its lost public attack coverage.");

        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(g.CreateCheckpoint())), registry);
        Need(restored.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == producer.Id).YangHong is
                { Stage: ShiYhStage.DrawChoice, MoverSeat: donor, Drawn: var replayedOwed } && replayedOwed == expected,
            "Cold replay preserves the same original donor and exact nonzero draw entitlement.");
        var handBefore = V(restored, donor).HandCount;
        var drawAfter = restored.CardMovements.Last().Sequence;
        Answer(restored, choice => choice.Parameters.GetValueOrDefault("branch") == "draw");
        Play(restored);
        Need(V(restored, donor).HandCount == handBefore + expected &&
            restored.CardMovements.Count(move => move.Sequence > drawAfter && move.From == CardLocation.DrawPile &&
                move.To == CardLocation.Hand(donor)) == expected,
            "The original donor receives precisely the promised physical cards after the cold draw choice.");
        Need(E<ShiYhYuanmoUsedEvent>(restored).Single() == new ShiYhYuanmoUsedEvent(producer.Id, 0, restored.State.TurnNumber) &&
            restored.CardMovements.Single(move => move.Reason.Value == YuanmoMove) is { CardId: var delivered } movement &&
            delivered == weapon && movement.From == CardLocation.Equipment(donor) && movement.To == CardLocation.Equipment(recipient) &&
            V(restored, 0).Equipment.Single().Id == chariot,
            "The actual weapon transfers once to the third seat, spends one use and preserves the original chariot.");
        Cold(restored, registry);
    }
}
