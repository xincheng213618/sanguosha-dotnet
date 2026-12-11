using CardGame.Core;
using static GuanduCardChecks;

internal static partial class GuanduChariotChecks
{
    private const string Peiqi = "anniversary:peiqi", PeiqiDamage = "take-damage-for-peiqi";
    private const string PeiqiMove = "anniversary.peiqi.move";

    public static void PeiqiMovesOnlySurvivingEquipmentCold()
    {
        const int peer = 1;
        var (g, registry) = StartChariot(scenarioSkill: Peiqi);
        var chariot = Chariot(g);
        Need(g.CreateCardZoneDiagnostics().Where(card => card.Location.Zone is CardZoneKind.Equipment or CardZoneKind.Judgment)
            .Select(card => card.CardId).SequenceEqual([chariot]),
            "The first damage sees only the genuine Polu chariot on the field.");
        var hp = V(g, 0).Hp;
        TriggerDamage();
        Until(g, () => IsPlay(g) || P(g)?.SkillPrompt?.SkillId == Peiqi);
        Need(IsPlay(g) && V(g, 0).Hp == hp - 1 &&
            E<DamageAppliedEvent>(g).Single() is { SourceSeat: peer, TargetSeat: 0, Amount: 1 } &&
            !E<DuKuiStartedEvent>(g).Any(),
            "A genuine damage application offers no Peiqi when the only field card is destroyed on departure.");

        var armor = Physical(g, CardKind.BaguaFormation, []);
        Play(g);
        Need(V(g, 0).Equipment.Select(card => card.Id).ToHashSet().SetEquals([chariot, armor]) &&
            V(g, peer).Equipment.Count == 0,
            "The same owner has a real transferable Bagua in addition to the chariot, and the peer's slot is empty.");
        TriggerDamage();
        Until(g, () => P(g) is { PlayerSeat: 0, SkillPrompt.SkillId: Peiqi } prompt &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate"));
        Answer(g, choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");
        Until(g, () => P(g) is { PlayerSeat: 0, SkillPrompt.SkillId: Peiqi } prompt &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("verb") == "field"));
        var producer = g.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Peiqi);
        var receipt = producer.DuKui!;
        var damage = g.ResolutionStack.OfType<DamageTriggerWindowFrame>().Single(frame => frame.Id == receipt.ParentId);
        Need(V(g, 0).Hp == hp - 2 && damage is { SourceSeat: peer, TargetSeat: 0, TriggerWindow: SkillProgramTriggerWindow.AfterDamageApplied } &&
            receipt is { Stage: DuKuiStage.MoveChoice, Moves: 0, Operation: SkillProgramEffectOp.ResolveAnniversaryDuKuiPeiqi } &&
            E<DuKuiStartedEvent>(g).Single() is { FrameId: var startedId, ParentId: var startedDamage } &&
            startedId == producer.Id && startedDamage == damage.Id &&
            P(g)!.Choices.SelectMany(choice => choice.Cards).Distinct().SequenceEqual([armor]) &&
            P(g)!.Choices.Any(choice => choice.Cards.SequenceEqual([armor]) && choice.Targets.SequenceEqual([peer])),
            "The typed Peiqi window belongs to the second damage and offers the real Bagua while excluding the chariot.");
        var views = Enumerable.Range(0, 8).Select(seat => SnapshotJson.Serialize(g.CreateSnapshot(seat))).ToArray();
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(g.CreateCheckpoint())), registry);
        Need(restored.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == producer.Id).DuKui is
                { Stage: DuKuiStage.MoveChoice, Moves: 0 } coldReceipt &&
            coldReceipt.ParentId == receipt.ParentId && coldReceipt.Source == receipt.Source &&
            Enumerable.Range(0, 8).Select(seat => SnapshotJson.Serialize(restored.CreateSnapshot(seat))).SequenceEqual(views),
            "Cold replay preserves the original damage-bound Peiqi receipt and all published choices.");
        var commands = restored.AcceptedCommands.Count;
        var movements = restored.CardMovements.Count;
        var forged = new ChoiceId($"du-kui.{producer.Id}.{receipt.Iteration}.{receipt.Moves}.field.{chariot}.{peer}");
        var blocked = restored.Submit(new AnswerPromptCommand(0, P(restored)!.PromptId, forged, restored.Revision));
        Need(!blocked.Accepted && blocked.Error?.Code == CommandErrorCode.InvalidChoice &&
            restored.AcceptedCommands.Count == commands && restored.CardMovements.Count == movements &&
            Enumerable.Range(0, 8).Select(seat => SnapshotJson.Serialize(restored.CreateSnapshot(seat))).SequenceEqual(views),
            "The forged chariot choice leaves the cold damage window, accepted commands and physical zones unchanged.");
        Answer(restored, choice => choice.Cards.SequenceEqual([armor]) && choice.Targets.SequenceEqual([peer]));
        Until(restored, () => P(restored) is { PlayerSeat: 0, SkillPrompt.SkillId: Peiqi } prompt &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("verb") == "finish"));
        var move = restored.CardMovements.Single(item => item.Reason.Value == PeiqiMove);
        var followUp = restored.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == producer.Id).DuKui!;
        Need(followUp is { Stage: DuKuiStage.MoveChoice, Moves: 1 } && followUp.MovementSequence == move.Sequence &&
            followUp.To == CardLocation.Equipment(peer) &&
            P(restored)!.Choices.Any(choice => choice.Cards.SequenceEqual([armor]) && choice.Targets.SequenceEqual([0])) &&
            P(restored)!.Choices.All(choice => !choice.Cards.Contains(chariot)),
            "With all seats in range, the repeat opens after actual delivery and sees the updated field.");
        Cold(restored, registry);
        Answer(restored, choice => choice.Parameters.GetValueOrDefault("verb") == "finish");
        Play(restored);
        Need(move.CardId == armor && move.From == CardLocation.Equipment(0) && move.To == CardLocation.Equipment(peer) &&
            E<DuKuiFieldMovedEvent>(restored).Single() == new DuKuiFieldMovedEvent(producer.Id, 1, armor, move.From, move.To, move.Sequence) &&
            restored.CardMovements.Count(item => item.Reason.Value == PeiqiMove) == 1 &&
            V(restored, peer).Equipment.Single().Id == armor && V(restored, 0).Equipment.Single().Id == chariot &&
            !restored.CardMovements.Any(item => item.CardId == chariot && item.From == CardLocation.Equipment(0)) &&
            !E<GuanduChariotDestroyedEvent>(restored).Any(fact => fact.CardId == chariot) &&
            E<ProgramBindingResolvedEvent>(restored).Count(fact => fact.SkillId == Peiqi &&
                fact.BindingId == "move-and-check-all-ranges" && fact.Activated && fact.Completed) == 1,
            "The original Peiqi moves exactly one real Bagua, keeps the chariot and returns to Play once.");
        Cold(restored, registry);

        void TriggerDamage() => Accept(g, new UseProgramSkillCommand(0, Driver, PeiqiDamage, [], [peer], g.Revision, P(g)!.PromptId));
    }
}
