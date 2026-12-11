using System.Text.Json;
using CardGame.Core;
using static GuanduCardChecks;

internal static partial class GuanduChariotChecks
{
    private const string MouYishi = "mou-ol:yishi";
    private const string YishiActivation = "keep-suits-and-move";
    private const string YishiFieldMove = "skill-program.mou-ol:yishi.field";

    private static void YishiMovesOnlySurvivingEquipmentCold()
    {
        const int recipient = 1;
        var (g, registry) = StartChariot(scenarioSkill: MouYishi);
        var chariot = Chariot(g);
        Need(g.CreateCardZoneDiagnostics().Where(card => card.Location.Zone is CardZoneKind.Equipment or CardZoneKind.Judgment)
                .Select(card => card.CardId).SequenceEqual([chariot]),
            "Stock Polu supplies the only actual field card before the armor is used.");
        Need(g.GetHumanLegalActions().All(action => action.ProgramSkillId != MouYishi),
            "Yishi cannot start from a field whose only card would be destroyed on departure.");
        var initialRevision = g.Revision;
        var initialCommands = g.AcceptedCommands.Count;
        var initialMoves = g.CardMovements.Count;
        var forcedActivation = g.Submit(new UseProgramSkillCommand(0, MouYishi, YishiActivation, [], [], initialRevision, P(g)!.PromptId));
        Need(!forcedActivation.Accepted && g.Revision == initialRevision && g.AcceptedCommands.Count == initialCommands &&
            g.CardMovements.Count == initialMoves && !E<MouDongZhaoYishiStartedEvent>(g).Any() &&
            V(g, 0).Equipment.Any(card => card.Id == chariot),
            "Forcing the unavailable activation preserves the equipped chariot and does not spend Yishi.");

        var armor = Physical(g, CardKind.BaguaFormation, []);
        Play(g);
        Need(V(g, 0).Equipment.Select(card => card.Id).ToHashSet().SetEquals([chariot, armor]) &&
            g.GetHumanLegalActions().Any(action => action.ProgramSkillId == MouYishi && action.ProgramActivationId == YishiActivation),
            "The same actor can use Yishi after equipping a transferable physical Bagua.");
        var kept = V(g, 0).Hand.Where(card => card.Suit != Suit.None).GroupBy(card => card.Suit)
            .Select(group => group.First().Id).ToArray();
        Accept(g, new UseProgramSkillCommand(0, MouYishi, YishiActivation, [], [], g.Revision, P(g)!.PromptId));
        Until(g, () => P(g)?.SkillPrompt?.SkillId == MouYishi);
        foreach (var id in kept)
            Answer(g, choice => YishiVerb(choice) == "keep-toggle" && choice.Cards.SequenceEqual([id]));
        Answer(g, choice => YishiVerb(choice) == "keep-confirm");
        Until(g, () => P(g) is { SkillPrompt.SkillId: MouYishi } prompt && prompt.Choices.Any(choice => YishiVerb(choice) == "field"));

        var producer = g.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == MouYishi);
        Need(producer.MouDongZhao is { Stage: MouDongZhaoStage.ChoosingMove } &&
            P(g)!.Choices.SelectMany(choice => choice.Cards).Distinct().SequenceEqual([armor]) &&
            P(g)!.Choices.Any(choice => choice.Cards.SequenceEqual([armor]) && choice.Targets.SequenceEqual([recipient])),
            "The original field prompt offers the transferable armor and excludes every destination for the Thunder Chariot.");
        var views = Enumerable.Range(0, 8).Select(seat => SnapshotJson.Serialize(g.CreateSnapshot(seat))).ToArray();
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(g.CreateCheckpoint())), registry);
        var coldProducer = restored.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == MouYishi);
        Need(coldProducer.Id == producer.Id && coldProducer.MouDongZhao is { Stage: MouDongZhaoStage.ChoosingMove } &&
            Enumerable.Range(0, 8).Select(seat => SnapshotJson.Serialize(restored.CreateSnapshot(seat))).SequenceEqual(views),
            "Cold replay preserves the original Yishi field choice and every seat's view.");
        var commandCount = restored.AcceptedCommands.Count;
        var movementCount = restored.CardMovements.Count;
        var forged = new ChoiceId($"mou-dong-zhao.{producer.Id}.{MouDongZhaoStage.ChoosingMove}.field.{chariot}.{recipient}.Equipment.");
        var rejected = restored.Submit(new AnswerPromptCommand(0, P(restored)!.PromptId, forged, restored.Revision));
        Need(!rejected.Accepted && rejected.Error?.Code == CommandErrorCode.InvalidChoice &&
            restored.AcceptedCommands.Count == commandCount && restored.CardMovements.Count == movementCount &&
            Enumerable.Range(0, 8).Select(seat => SnapshotJson.Serialize(restored.CreateSnapshot(seat))).SequenceEqual(views),
            "Forcing the excluded chariot leaves the original field prompt, journal and zones untouched.");

        Answer(restored, choice => YishiVerb(choice) == "field" && choice.Cards.SequenceEqual([armor]) &&
            choice.Targets.SequenceEqual([recipient]));
        Play(restored);
        var moved = restored.CardMovements.Single(move => move.Reason.Value == YishiFieldMove);
        Need(moved.CardId == armor && moved.From == CardLocation.Equipment(0) && moved.To == CardLocation.Equipment(recipient) &&
            E<MouDongZhaoFieldMovedEvent>(restored).Single(fact => fact.FrameId == producer.Id) ==
                new MouDongZhaoFieldMovedEvent(producer.Id, armor, Suit.Heart, moved.From, moved.To, moved.Sequence) &&
            V(restored, recipient).Equipment.Any(card => card.Id == armor) &&
            V(restored, 0).Equipment.Single().Id == chariot &&
            !restored.CardMovements.Any(move => move.CardId == chariot && move.From == CardLocation.Equipment(0)) &&
            !E<GuanduChariotDestroyedEvent>(restored).Any(fact => fact.CardId == chariot) &&
            E<MouDongZhaoCompletedEvent>(restored).Count(fact => fact.FrameId == producer.Id) == 1 &&
            restored.GetHumanLegalActions().All(action => action.ProgramSkillId != MouYishi),
            "The cold invocation moves the original Bagua once, keeps the chariot equipped, and spends one Yishi use.");
        Cold(restored, registry);
    }

    private static string? YishiVerb(PromptChoice choice) => choice.Parameters.GetValueOrDefault("verb");
}
