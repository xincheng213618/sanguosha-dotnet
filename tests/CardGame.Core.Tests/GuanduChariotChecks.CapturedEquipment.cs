using System.Text.Json;
using CardGame.Core;
using CardGame.Core.EngineOwners;
using static GuanduCardChecks;

internal static partial class GuanduChariotChecks
{
    private const string Zhijian = "boundary:zhijian", Jieyin = "boundary:jieyin-current";

    private static void ProgramEquipmentReplacementReturnsOriginalMovementCold(string skill)
    {
        const string activation = "place-equipment";
        var (g, registry) = StartChariot(replaceFromDeck: true, scenarioSkill: skill, peerChariots: true);
        var ownChariot = Chariot(g);
        Accept(g, new EndPlayPhaseCommand(0, g.Revision, P(g)!.PromptId));
        Play(g);
        var foreign = E<GuanduChariotCreatedEvent>(g).First(fact => fact.OwnerSeat != 0 &&
            V(g, fact.OwnerSeat).Equipment.Any(card => card.Id == fact.CardId));
        var recipient = foreign.OwnerSeat;
        Need(skill != Jieyin || V(g, recipient).Hp > V(g, 0).Hp,
            "The real Jieyin recipient starts with more HP and qualifies as the pair's draw recipient.");
        var crossbow = V(g, 0).Hand.First(card => card.Kind == CardKind.Crossbow).Id;
        var offers = g.GetHumanLegalActions().Where(action => action.ProgramSkillId == skill && action.ProgramActivationId == activation).ToArray();
        Need(offers.Any(action => action.SelectableCardIds.Contains(crossbow)) &&
            offers.All(action => !action.SelectableCardIds.Contains(ownChariot)),
            $"Stock {skill} offers an actual hand weapon and excludes its nontransferable equipped chariot.");

        var revision = g.Revision;
        var commandCount = g.AcceptedCommands.Count;
        var movementCount = g.CardMovements.Count;
        var forced = g.Submit(new UseProgramSkillCommand(0, skill, activation, [ownChariot], [recipient], revision, P(g)!.PromptId));
        Need(!forced.Accepted && g.Revision == revision && g.AcceptedCommands.Count == commandCount &&
            g.CardMovements.Count == movementCount && V(g, 0).Equipment.Any(card => card.Id == ownChariot) &&
            V(g, recipient).Equipment.Any(card => card.Id == foreign.CardId),
            "Forcing the excluded cost leaves both original chariots and the accepted command journal untouched.");

        Accept(g, new UseProgramSkillCommand(0, skill, activation, [crossbow], [recipient], g.Revision, P(g)!.PromptId));
        Until(g, () => P(g) is { PlayerSeat: var seat } prompt && seat == recipient && prompt.SkillPrompt?.SkillId == QuietSkill);
        var change = E<EquipmentChangedEvent>(g).Single(fact =>
            fact.PlayerSeat == recipient && fact.CardId == crossbow && fact.ReplacedCardId == foreign.CardId);
        var ownerId = change.ResolutionId;
        var replacement = g.CardMovements.Single(move => move.CardId == foreign.CardId && move.Reason == CardMoveReasons.EquipmentReplace);
        var entry = g.CardMovements.Single(move => move.CardId == crossbow && move.Reason == CardMoveReasons.EquipmentEnter);
        Need(entry.From == CardLocation.Hand(0) && entry.To == CardLocation.Equipment(recipient) &&
            replacement.Sequence < entry.Sequence &&
            !E<CapturedEquipmentRewardDrawnEvent>(g).Any(fact => fact.ProgramFrameId == ownerId) &&
            !E<ProgramDrawCompletedEvent>(g).Any(fact => fact.FrameId == ownerId),
            "The exact hand Crossbow replaces the real foreign chariot before the original skill may draw.");
        if (skill == Zhijian)
            Need(E<CapturedEquipmentPlacedEvent>(g).Where(fact => fact.ProgramFrameId == ownerId).ToArray() is [var placement] &&
                placement.RecipientSeat == recipient && placement.CardId == crossbow && placement.ReplacedCardId == foreign.CardId &&
                placement.SequenceBefore < replacement.Sequence && placement.EntryMovementSequence == entry.Sequence,
                "Zhijian publishes the original recipient, paid card and exact placement movement sequence.");
        DestroyedOnce(g, foreign.CardId, replacement.Sequence, recipient);

        void AssertReplacementObserver(GameEngine game)
        {
            var frames = game.ResolutionStack.ToList();
            var index = frames.FindIndex(frame => frame.Id == ownerId);
            Need(index >= 0 && index + 1 < frames.Count &&
                frames[index] is ProgramSkillFrame owner && owner.SkillId == skill &&
                frames[index + 1] is CardsMovedTriggerWindowFrame moved &&
                moved.Batch.ParentFrameId == ownerId && moved.Batch.AwaitingProgramFrameId == ownerId &&
                moved.Batch.Movements.SequenceEqual([replacement]),
                $"The original {skill} frame owns its real chariot replacement observer.");
            var producer = (ProgramSkillFrame)frames[index];
            if (skill == Zhijian)
                Need(producer.CapturedEquipmentDraw is { Stage: CapturedEquipmentDrawStage.Placed, PlacementMovements: { } paid } &&
                    paid.Entry == entry && paid.Replacement == replacement &&
                    game.GetRuntimeModule<CoreGameEngineActualDiscardRecoveryObserversRuntime>().ActualEquipmentOrDiscardFirstObserver(index, producer),
                    "Zhijian retains the exact placement and replacement records on its pending frame.");
            else
                Need(producer.SelectedCardPayment is { Operation: SkillProgramEffectOp.PlaceSelectedEquipment,
                        MovementCommitted: true, PlacementMovements: { } paid } payment &&
                    payment.RecipientSeat == recipient && payment.CardIds.SequenceEqual([crossbow]) &&
                    paid.Entry == entry && paid.Replacement == replacement && producer.HpPairSnapshot is null,
                    "Jieyin's paid equipment and original recipient remain frozen while the HP pair waits for the replacement observer.");
        }

        AssertReplacementObserver(g);
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(g.CreateCheckpoint())), registry);
        Need(Enumerable.Range(0, 8).All(seat => SnapshotJson.Serialize(restored.CreateSnapshot(seat)) ==
            SnapshotJson.Serialize(g.CreateSnapshot(seat))), "Cold replay preserves the real pending placement observer and every seat view.");
        AssertReplacementObserver(restored);
        Play(restored);
        var exactDraw = skill == Zhijian
            ? E<CapturedEquipmentRewardDrawnEvent>(restored).Where(fact => fact.ProgramFrameId == ownerId).ToArray()
                is [{ OwnerSeat: 0, Requested: 1, Actual: 1 }]
            : E<ProgramDrawCompletedEvent>(restored).Where(fact => fact.FrameId == ownerId).ToArray()
                is [{ RecipientSeat: var drawnBy, RequestedCount: 1, ActualDrawCount: 1 }] && drawnBy == recipient;
        var drawSeat = skill == Zhijian ? 0 : recipient;
        var drawReason = skill == Zhijian ? "skill-program.boundary:zhijian.captured-equipment-reward" : "skill-program.boundary:jieyin-current.Draw";
        Need(exactDraw &&
            E<ProgramSkillResolvedEvent>(restored).Count(fact => fact.FrameId == ownerId && fact.Completed) == 1 &&
            restored.CardMovements.Count(move => move.Reason.Value == drawReason && move.From == CardLocation.DrawPile &&
                move.To == CardLocation.Hand(drawSeat)) == 1 &&
            V(restored, 0).Equipment.Any(card => card.Id == ownChariot) &&
            V(restored, recipient).Equipment.Any(card => card.Id == crossbow),
            $"The restored replacement returns to the original {skill}, pays one actual draw and resumes Play.");
        DestroyedOnce(restored, foreign.CardId, replacement.Sequence, recipient);
        Cold(restored, registry);
    }
}
