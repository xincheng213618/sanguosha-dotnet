using CardGame.Core;
using static GuanduCardChecks;

internal static partial class GuanduChariotChecks
{
    private const string BoundaryJiewei = "boundary:jiewei-current";
    private const string JieweiTurnover = "turn-over-for-jiewei";
    private const string JieweiMove = "skill-program.boundary:jiewei-current.jiewei-move";

    private static void JieweiMovesOnlySurvivingEquipmentCold()
    {
        const int recipient = 1;
        var (g, registry) = StartChariot(scenarioSkill: BoundaryJiewei);
        var chariot = Chariot(g);
        var armor = Physical(g, CardKind.BaguaFormation, []);
        Play(g);
        var cost = V(g, 0).Hand.First(card => card.Kind == CardKind.BaguaFormation).Id;
        Need(!V(g, 0).IsFaceDown && V(g, 0).Equipment.Select(card => card.Id).ToHashSet().SetEquals([chariot, armor]) &&
            V(g, recipient).Equipment.Count == 0,
            "The player starts face up with the real Polu chariot and physically equipped Bagua; the recipient has a free field.");

        Accept(g, new UseProgramSkillCommand(0, Driver, JieweiTurnover, [], [], g.Revision, P(g)!.PromptId));
        Until(g, () => P(g) is { PlayerSeat: 0, SkillPrompt.SkillId: BoundaryJiewei } prompt &&
            prompt.Choices.Any(choice => JieweiAction(choice) == "activate"));
        var driver = g.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Driver);
        var faceUp = g.ResolutionStack.OfType<ProgramLifecycleTriggerWindowFrame>().Single(frame =>
            frame.Window == SkillProgramTriggerWindow.CharacterTurnedFaceUp);
        Need(!V(g, 0).IsFaceDown && faceUp.OwnerSeat == 0 && faceUp.ResumeProgramFrameId == driver.Id &&
            E<CharacterStateChangedEvent>(g).Count(fact => fact.Change ==
                new CharacterStateChangeContext(faceUp.Id, driver.Id, 0, SkillProgramTriggerWindow.CharacterTurnedFaceUp)) == 1,
            "The original face-up state change owns the actual Jiewei activation window.");
        Answer(g, choice => JieweiAction(choice) == "activate");
        Until(g, () => P(g)?.Choices.Any(choice => JieweiAction(choice) == "select-and-move-owned-card" &&
            choice.Cards.SequenceEqual([cost])) == true);
        Answer(g, choice => JieweiAction(choice) == "select-and-move-owned-card" && choice.Cards.SequenceEqual([cost]));
        Until(g, () => P(g)?.Choices.Any(choice => JieweiAction(choice) == "select-target" &&
            choice.Targets.SequenceEqual([recipient])) == true);
        Answer(g, choice => JieweiAction(choice) == "select-target" && choice.Targets.SequenceEqual([recipient]));
        Until(g, () => P(g) is { SkillPrompt.SkillId: BoundaryJiewei } prompt &&
            prompt.Choices.Any(choice => JieweiAction(choice) == "strategic-choice"));

        var producer = g.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == BoundaryJiewei);
        Need(producer.TriggerId == "face-up-relocation" &&
            producer.StrategicDraft is { Op: SkillProgramEffectOp.MoveFieldEquipment, TargetSeat: recipient } draft &&
            draft.Candidates.SequenceEqual([armor]) &&
            P(g)!.Choices.SelectMany(choice => choice.Cards).SequenceEqual([armor]) &&
            g.CardMovements.Count(move => move.CardId == cost && move.From == CardLocation.Hand(0) &&
                move.To == CardLocation.DiscardPile) == 1,
            "One paid hand card leads to the real Jiewei equipment choice, which offers the armor and excludes the chariot.");
        var views = Enumerable.Range(0, 8).Select(seat => SnapshotJson.Serialize(g.CreateSnapshot(seat))).ToArray();
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(g.CreateCheckpoint())), registry);
        var coldProducer = restored.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == producer.Id);
        Need(coldProducer.StrategicDraft is { TargetSeat: recipient } coldDraft &&
            coldDraft.Candidates.SequenceEqual([armor]) &&
            Enumerable.Range(0, 8).Select(seat => SnapshotJson.Serialize(restored.CreateSnapshot(seat))).SequenceEqual(views),
            "Cold replay preserves the paid Jiewei draft, recipient and private choice.");
        var commandCount = restored.AcceptedCommands.Count;
        var movementCount = restored.CardMovements.Count;
        var forged = new ChoiceId($"strategic.frame-{producer.Id}.0.card-{chariot}");
        var rejected = restored.Submit(new AnswerPromptCommand(0, P(restored)!.PromptId, forged, restored.Revision));
        Need(!rejected.Accepted && rejected.Error?.Code == CommandErrorCode.InvalidChoice &&
            restored.AcceptedCommands.Count == commandCount && restored.CardMovements.Count == movementCount &&
            Enumerable.Range(0, 8).Select(seat => SnapshotJson.Serialize(restored.CreateSnapshot(seat))).SequenceEqual(views),
            "Forcing the excluded chariot preserves the cold prompt, paid cost and original equipment.");

        Answer(restored, choice => JieweiAction(choice) == "strategic-choice" && choice.Cards.SequenceEqual([armor]));
        Play(restored);
        var moved = restored.CardMovements.Single(move => move.Reason.Value == JieweiMove);
        Need(moved.CardId == armor && moved.From == CardLocation.Equipment(0) && moved.To == CardLocation.Equipment(recipient) &&
            V(restored, recipient).Equipment.Single().Id == armor && V(restored, 0).Equipment.Single().Id == chariot &&
            !restored.CardMovements.Any(move => move.CardId == chariot && move.From == CardLocation.Equipment(0)) &&
            !E<GuanduChariotDestroyedEvent>(restored).Any(fact => fact.CardId == chariot) &&
            E<ProgramBindingResolvedEvent>(restored).Count(fact => fact.SkillId == BoundaryJiewei &&
                fact.BindingId == "face-up-relocation" && fact.Activated && fact.Completed) == 1 &&
            E<ProgramSkillResolvedEvent>(restored).Count(fact => fact.FrameId == driver.Id && fact.Completed) == 1,
            "The cold face-up window moves the original Bagua once and returns to Play with the chariot still equipped.");
        Cold(restored, registry);
    }

    private static string? JieweiAction(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action");
}
