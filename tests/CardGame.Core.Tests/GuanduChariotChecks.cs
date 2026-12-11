using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.EngineOwners;
using static GuanduCardChecks;

internal static partial class GuanduChariotChecks
{
    private const string ModeId = "fixture:guandu-chariot", Driver = "fixture:guandu-chariot-driver",
        Watcher = "fixture:guandu-chariot-watcher", QuietSkill = "fixture:guandu-chariot-quiet",
        Wusheng = "sp:guan-yu-wusheng", Yuanhu = "ol:yuanhu", Qieting = "boundary:qieting-current",
        OrdinaryQieting = "ol:qieting", MobileQieting = "boundary:qieting-mobile",
        OrdinaryXianzhou = "ol:xianzhou", BoundaryXianzhou = "boundary:xianzhou-current";

    public static void RedChariotWushengResponseKeepsSingleDestroyedInvoiceAndTypedCompletion()
    {
        var (g, r) = StartChariot(); var chariot = Chariot(g);
        Accept(g, new UseProgramSkillCommand(0, Driver, "jianji", [], [7], g.Revision, P(g)!.PromptId));
        Until(g, () => P(g)?.Kind == DecisionKind.RespondSlash);
        var duel = g.ResolutionStack.OfType<CardUseFrame>().Single(f => f.CardKind == CardKind.Duel);
        Need(duel.SourceSeat == 7 && duel.TargetSeats.SequenceEqual([0]) && duel.CardId > 0,
            "The enemy really uses its exact drawn physical Duel against SP Guan Yu, rather than issuing a synthetic response request.");
        Need(P(g)!.Choices.Any(c => c.Cards.Contains(chariot) &&
            c.Parameters.GetValueOrDefault("conversion-skill-id") == Wusheng),
            "The real red equipped chariot is offered by SP Guan Yu's registered equipment-enabled Wusheng response.");
        Cold(g, r);
        Answer(g, c => c.Cards.Contains(chariot) && c.Parameters.GetValueOrDefault("conversion-skill-id") == Wusheng);
        Until(g, () => IsWatcher(g, "accepted"));
        var action = E<CardActionAcceptedEvent>(g).Single(e => e.Action.Type == CardActionType.Response &&
            e.Action.PhysicalCards.Any(c => c.CardId == chariot)).Action;
        var invoice = E<GuanduChariotResponsePaidEvent>(g).Single(e => e.ActionId == action.ActionId);
        Need(action.EffectiveKind == CardKind.Slash && action.ActorSeat == 0 && action.ProviderSeat == 0 &&
            action.PhysicalCards is [{ CardId: var id, CardKind: CardKind.ThunderChariot, From: var from }] && id == chariot && from == CardLocation.Equipment(0) &&
            action.ConversionChain.Single().SkillId == Wusheng && invoice.ParentFrameId == duel.Id &&
            invoice.Continuation == ProgramCardContinuation.DuelSlash && invoice.BatchId > 0,
            "The accepted native Slash response freezes the real equipment material, Wusheng source and exact Duel-parent destruction invoice.");
        DestroyedOnce(g, chariot, invoice.MovementSequence); Cold(g, r); Continue(g);
        Until(g, () => IsWatcher(g, "completed"));
        var completion = g.ResolutionStack.OfType<ProgramCardTriggerWindowFrame>().Single(f => f.ResponseCompletion?.ActionId == action.ActionId);
        Need(completion.ResponseCompletion is { CostsDrained: true, OriginalContinuation: ProgramCardContinuation.DuelSlash } receipt &&
            receipt.ParentFrameId == duel.Id && receipt.NativeCosts is [var cost] && cost.Sequence == invoice.MovementSequence &&
            cost.From == CardLocation.Equipment(0) && cost.To == CardLocation.OutsideGame &&
            E<CardResponseCompletedEvent>(g).Count(e => e.ActionId == action.ActionId && e.ParentFrameId == duel.Id && e.EffectiveKind == CardKind.Slash) == 1,
            "The typed response completion drains the one actual destruction as its whole material payment before the original Duel cursor resumes.");
        Cold(g, r); Continue(g); Play(g);
        Need(E<DuelResponseEvent>(g).Count(e => e.ResolutionId == duel.Id && e.ResponderSeat == 0 && e.UsedSlash && e.SlashCardId == chariot) == 1 &&
            E<CardUseFinishedEvent>(g).Count(e => e.ResolutionId == duel.Id) == 1 &&
            E<ProgramBindingResolvedEvent>(g).Count(e => e.SkillId == Watcher && e.Activated && e.Completed) == 2,
            "Both real response child programs complete once and return to the original Duel without charging the destroyed entity again.");
        DestroyedOnce(g, chariot, invoice.MovementSequence); Cold(g, r);
        DeckEquipmentReplacementReturnsOriginalMovementCold();
        ProgramEquipmentReplacementReturnsOriginalMovementCold(Zhijian);
        ProgramEquipmentReplacementReturnsOriginalMovementCold(Jieyin);
        YuanhuEquipmentReplacementReturnsOriginalMovementCold(discardForeignChariot: false);
        YuanhuEquipmentReplacementReturnsOriginalMovementCold(discardForeignChariot: true);
        QietingEquipmentAfterActualTurnReturnsCold(peerChariots: false);
        QietingEquipmentAfterActualTurnReturnsCold(peerChariots: false, drawFirst: true);
        QietingEquipmentAfterActualTurnReturnsCold(peerChariots: true);
        foreach (var skill in new[] { OrdinaryQieting, MobileQieting })
        {
            QietingTransfersOnlySurvivingEquipmentCold(skill);
            QietingWeaponReplacementFollowsEditionCold(skill);
        }
        XianzhouActualEquipmentDonationReturnsCold(OrdinaryXianzhou, mixed: true);
        XianzhouActualEquipmentDonationReturnsCold(BoundaryXianzhou, mixed: false);
        YishiMovesOnlySurvivingEquipmentCold();
        JieweiMovesOnlySurvivingEquipmentCold();
    }

    private static (GameEngine Game, ContentRegistry Registry, ProgramSkillFrame Producer) BeginEditionQieting(string skill, bool mixedDonor)
    {
        var (g, r) = StartChariot(replaceFromDeck: true, scenarioSkill: skill, peerChariots: mixedDonor);
        Accept(g, new EndPlayPhaseCommand(0, g.Revision, P(g)!.PromptId));
        Until(g, () => P(g)?.SkillPrompt?.SkillId == skill);
        Answer(g, choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");
        return (g, r, g.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == skill));
    }

    private static void QietingTransfersOnlySurvivingEquipmentCold(string skill)
    {
        var (g, r, producer) = BeginEditionQieting(skill, mixedDonor: true);
        var donor = producer.OrdinaryQieting!.Qualification.TurnOwnerSeat;
        var chariot = E<GuanduChariotCreatedEvent>(g).Single(fact => fact.OwnerSeat == donor).CardId;
        var armor = V(g, donor).Equipment.Single(card => card.Kind == CardKind.BaguaFormation).Id;
        Need(donor != 0 && V(g, 0).Equipment.Count == 0 &&
            V(g, donor).Equipment.Select(card => card.Id).ToHashSet().SetEquals([chariot, armor]),
            "The actual ended donor has stock Polu equipment and a genuine Bagua while the Qieting receiver has an empty field.");
        Need(P(g)!.Choices.All(choice => !choice.Cards.Contains(chariot)) &&
            P(g)!.Choices.Any(choice => choice.Cards.SequenceEqual([armor])) &&
            P(g)!.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option") == "draw"),
            "The Qieting edition offers the transferable armor and Draw while excluding the foreign chariot.");

        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(g.CreateCheckpoint())), r);
        Need(Enumerable.Range(0, 8).All(seat => SnapshotJson.Serialize(restored.CreateSnapshot(seat)) ==
            SnapshotJson.Serialize(g.CreateSnapshot(seat))), "Cold replay preserves the exact Qieting equipment menu.");
        var revision = restored.Revision;
        var invalid = restored.Submit(new AnswerPromptCommand(0, P(restored)!.PromptId,
            new ChoiceId($"ordinary-qieting.{producer.Id}.equipment:{chariot}"), revision));
        Need(!invalid.Accepted && invalid.Error?.Code == CommandErrorCode.InvalidChoice && restored.Revision == revision &&
            V(restored, donor).Equipment.Any(card => card.Id == chariot),
            "Forcing the excluded chariot through the genuine Qieting prompt leaves the original equipment untouched.");
        Answer(restored, choice => choice.Cards.SequenceEqual([armor]));
        Until(restored, () => E<OrdinaryQietingCompletedEvent>(restored).Any(fact => fact.FrameId == producer.Id));
        Need(V(restored, 0).Equipment is [{ Id: var equipped }] && equipped == armor &&
            V(restored, donor).Equipment is [{ Id: var remaining }] && remaining == chariot &&
            E<OrdinaryQietingEquipmentMovedEvent>(restored).Count(fact => fact.FrameId == producer.Id &&
                fact.CardId == armor && fact.From == CardLocation.Equipment(donor) && fact.To == CardLocation.Equipment(0)) == 1 &&
            E<OrdinaryQietingCompletedEvent>(restored).Count(fact => fact.FrameId == producer.Id && fact.Paid) == 1 &&
            !E<GuanduChariotDestroyedEvent>(restored).Any(fact => fact.CardId == chariot),
            "The paid armor transfer resolves once and the donor keeps the exact Polu chariot.");
        Cold(restored, r);
    }

    private static void QietingWeaponReplacementFollowsEditionCold(string skill)
    {
        var (g, r, producer) = BeginEditionQieting(skill, mixedDonor: false);
        var chariot = Chariot(g);
        var donor = producer.OrdinaryQieting!.Qualification.TurnOwnerSeat;
        var crossbow = V(g, donor).Equipment.Single(card => card.Kind == CardKind.Crossbow).Id;
        if (skill == OrdinaryQieting)
        {
            Need(P(g)!.Choices.Select(choice => choice.Parameters.GetValueOrDefault("option")).SequenceEqual(["draw"]),
                "OL Qieting keeps its empty-slot requirement for the donor's otherwise transferable Crossbow.");
            Cold(g, r);
            Answer(g, choice => choice.Parameters.GetValueOrDefault("option") == "draw");
            Until(g, () => E<OrdinaryQietingCompletedEvent>(g).Any(fact => fact.FrameId == producer.Id));
            Need(V(g, 0).Equipment.Any(card => card.Id == chariot) && V(g, donor).Equipment.Any(card => card.Id == crossbow) &&
                E<OrdinaryQietingDrawReturnedEvent>(g).Count(fact => fact.FrameId == producer.Id && fact.ActualCount == 1) == 1,
                "The OL Draw leaves both original weapons in their existing slots.");
            return;
        }

        Answer(g, choice => choice.Cards.SequenceEqual([crossbow]));
        Until(g, () => IsWatcher(g, "replaced-equipment"));
        var replacement = g.CardMovements.Single(move => move.CardId == chariot && move.Reason == CardMoveReasons.EquipmentReplace);
        var entry = g.CardMovements.Single(move => move.CardId == crossbow && move.From == CardLocation.Equipment(donor) &&
            move.Reason.Value == CharacterCaiFuRenOlRuntime.OrdinaryQietingMoveReason);
        Need(entry.To == CardLocation.Equipment(0) && V(g, 0).Equipment is [{ Id: var equipped }] && equipped == crossbow,
            "Mobile Qieting installs the exact original foreign Crossbow over its own stock chariot.");
        DestroyedOnce(g, chariot, replacement.Sequence);

        void AssertReplacementObserver(GameEngine game)
        {
            var frames = game.ResolutionStack.ToList();
            var index = frames.FindIndex(frame => frame.Id == producer.Id);
            Need(index >= 0 && index + 1 < frames.Count && frames[index] is ProgramSkillFrame owner &&
                frames[index + 1] is CardsMovedTriggerWindowFrame moved && moved.Batch.Movements.SequenceEqual([replacement]) &&
                game.GetRuntimeModule<CharacterCaiFuRenOlRuntime>().OrdinaryQietingFirstChild(owner, moved),
                "The Mobile Qieting frame owns the exact real chariot destruction as its replacement child.");
        }

        AssertReplacementObserver(g);
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(g.CreateCheckpoint())), r);
        Need(Enumerable.Range(0, 8).All(seat => SnapshotJson.Serialize(restored.CreateSnapshot(seat)) ==
            SnapshotJson.Serialize(g.CreateSnapshot(seat))), "Cold replay preserves the pending Mobile Qieting replacement observer.");
        AssertReplacementObserver(restored);
        Continue(restored);
        Until(restored, () => E<OrdinaryQietingCompletedEvent>(restored).Any(fact => fact.FrameId == producer.Id));
        Need(E<OrdinaryQietingEquipmentMovedEvent>(restored).Count(fact => fact.FrameId == producer.Id && fact.CardId == crossbow &&
                fact.MovementSequence == entry.Sequence) == 1 &&
            E<OrdinaryQietingCompletedEvent>(restored).Count(fact => fact.FrameId == producer.Id && fact.Paid) == 1 &&
            E<ProgramBindingResolvedEvent>(restored).Count(fact => fact.SkillId == Watcher &&
                fact.BindingId == "replaced-equipment" && fact.Completed) == 1,
            "The pending replacement observer returns into the original one-paid Mobile Qieting invocation.");
        DestroyedOnce(restored, chariot, replacement.Sequence);
        Cold(restored, r);
    }

    private static void XianzhouActualEquipmentDonationReturnsCold(string skill, bool mixed)
    {
        const string activation = "all-equipment-donation";
        const int recipient = 1;
        var (g, r) = StartChariot(scenarioSkill: skill);
        var chariot = Chariot(g);
        int? armor = null;
        if (mixed)
        {
            armor = Physical(g, CardKind.BaguaFormation, []);
            Play(g);
            Need(V(g, 0).Equipment.Any(card => card.Id == armor),
                "The donor equips the real hand Bagua through its normal public card use.");
        }

        var original = V(g, 0).Equipment.Select(card => card.Id).Order().ToArray();
        var actualCount = mixed ? 1 : 0;
        Need(original.Length == 1 + actualCount && original.Contains(chariot) &&
            g.GetHumanLegalActions().Any(action => action.ProgramSkillId == skill),
            "The original limited donation is offered with the actual stock chariot in its equipment group.");
        Accept(g, new UseProgramSkillCommand(0, skill, activation, [], [recipient], g.Revision, P(g)!.PromptId));
        const string watcher = "donated-equipment";
        Until(g, () => IsWatcher(g, watcher));
        var paid = E<EquipmentDonationPaidEvent>(g).Single(fact => fact.Source.SkillId == skill);
        var observed = new List<int>();
        bool RecipientChoice() => P(g) is { PlayerSeat: recipient } prompt && prompt.SkillPrompt?.SkillId == skill;
        while (observed.Count < original.Length && IsWatcher(g, watcher))
        {
            var frames = g.ResolutionStack.ToList();
            var index = frames.FindIndex(frame => frame.Id == paid.ProgramFrameId);
            var observers = g.GetRuntimeModule<CoreGameEngineEquipmentDonationObserversRuntime>();
            Need(index >= 0 && index + 1 < frames.Count && frames[index] is ProgramSkillFrame owner &&
                observers.IsValidAllEquipmentDonation(owner) && observers.EquipmentDonationInitialObserverEdge(index, owner),
                "Each actual equipment departure observer returns to the already-paid donation.");
            var child = (CardsMovedTriggerWindowFrame)frames[index + 1];
            observed.AddRange(child.Batch.Movements.Select(move => move.CardId));
            Continue(g);
            Until(g, () => IsWatcher(g, watcher) || RecipientChoice());
        }
        Need(RecipientChoice() && observed.Order().SequenceEqual(original),
            "Every original equipment departure is observed once before the recipient chooses.");

        void AssertRecipientChoice(GameEngine game)
        {
            var owner = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == paid.ProgramFrameId);
            var prompt = game.CreateSnapshot(recipient).PendingDecision;
            Need(owner.EquipmentDonation is { Stage: EquipmentDonationStage.RecipientChoice, RecipientSeat: recipient } receipt &&
                receipt.PaidCardIds.SequenceEqual(original) && receipt.ActualDeliveredCount == actualCount &&
                prompt is not null && prompt.Choices.Select(choice => choice.Parameters.GetValueOrDefault("option")).SequenceEqual(["recover", "damage"]) &&
                (skill != OrdinaryXianzhou || prompt.IsPrivate) &&
                game.GetRuntimeModule<CoreGameEngineEquipmentDonationObserversRuntime>().IsValidAllEquipmentDonation(owner),
                "The actual recipient's original choice reads X from delivered entities after mixed or zero delivery.");
        }

        Need(paid.PaidCount == original.Length && paid.ActualDeliveredCount == actualCount &&
            V(g, 0).Equipment.Count == 0 && V(g, recipient).Hand.All(card => card.Id != chariot),
            "The entire original group leaves equipment and only delivered cards count for X.");
        var departure = g.CardMovements.Single(move => move.CardId == chariot && move.From == CardLocation.Equipment(0));
        var paidEntities = E<EquipmentDonationEntityPaidEvent>(g).Where(fact => fact.ProgramFrameId == paid.ProgramFrameId).ToArray();
        Need(paidEntities.Select(fact => fact.CardId).SequenceEqual(original) &&
            paidEntities.Count(fact => fact.Delivered) == actualCount &&
            paidEntities.Single(fact => fact.CardId == chariot) is { Delivered: false } retired &&
            retired.MovementSequence == departure.Sequence,
            "The receipt identifies the exact chariot departure without a false transfer.");
        DestroyedOnce(g, chariot, departure.Sequence);
        if (armor is { } donatedArmor)
            Need(V(g, recipient).Hand.Any(card => card.Id == donatedArmor) &&
                g.CardMovements.Count(move => move.CardId == donatedArmor && move.From == CardLocation.Processing &&
                    move.To == CardLocation.Hand(recipient) && move.Reason.Value == CoreGameEngineEquipmentDonationProgramsRuntime.EquipmentDonationMoveReason) == 1,
                "Only the original Bagua enters the actual recipient's hand.");
        AssertRecipientChoice(g);

        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(g.CreateCheckpoint())), r);
        Need(Enumerable.Range(0, 8).All(seat => SnapshotJson.Serialize(restored.CreateSnapshot(seat)) ==
            SnapshotJson.Serialize(g.CreateSnapshot(seat))), "Cold replay preserves the original private recipient choice and actual card locations.");
        AssertRecipientChoice(restored);
        if (!mixed)
        {
            Accept(restored, new AdvanceOneStepCommand(restored.Revision));
            Need(restored.CreateSnapshot(recipient).PendingDecision is { } zeroTargetChoice &&
                zeroTargetChoice.Choices.Select(choice => choice.Parameters.GetValueOrDefault("option")).SequenceEqual(["confirm"]),
                "The actual recipient's zero-delivery damage option offers only confirmation and no fictitious target.");
        }

        Play(restored);
        Need(E<SkillUsageConsumedEvent>(restored).Count(fact => fact.SkillOwnerSeat == 0 && fact.SkillId == skill &&
                fact.Scope == SkillUsageScope.Game && fact.Count == 1) == 1 &&
            E<EquipmentDonationPaidEvent>(restored).Count(fact => fact.ProgramFrameId == paid.ProgramFrameId) == 1 &&
            E<ProgramSkillResolvedEvent>(restored).Count(fact => fact.FrameId == paid.ProgramFrameId && fact.Completed) == 1 &&
            (mixed || !E<EquipmentDonationBenefitIssuedEvent>(restored).Any(fact => fact.ProgramFrameId == paid.ProgramFrameId && fact.Benefit == "damage")),
            "The paid invocation consumes its game-wide use and resolves once, with no damage when X is zero.");
        DestroyedOnce(restored, chariot, departure.Sequence);
        _ = Physical(restored, CardKind.BaguaFormation, []);
        Play(restored);
        Need(!restored.GetHumanLegalActions().Any(action => action.ProgramSkillId == skill),
            "Equipping another real card never reopens the consumed limited action.");
        Cold(restored, r);
    }

    private static void QietingEquipmentAfterActualTurnReturnsCold(bool peerChariots, bool drawFirst = false)
    {
        var (g, r) = StartChariot(replaceFromDeck: true, scenarioSkill: Qieting, peerChariots: peerChariots);
        var chariot = Chariot(g);
        Accept(g, new EndPlayPhaseCommand(0, g.Revision, P(g)!.PromptId));
        Until(g, () => P(g)?.SkillPrompt?.SkillId == Qieting);
        Answer(g, choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");

        var producer = g.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Qieting);
        var qualification = producer.ActualEndedEquipment!.Qualification;
        var donor = qualification.TurnOwnerSeat;
        var turn = qualification.TurnNumber;
        Need(donor != 0 && qualification.MaximumDistinctOptions == 2 && !qualification.UsedOnAnother &&
            E<TurnEndedEvent>(g).Count(fact => fact.ActorSeat == donor && fact.TurnNumber == turn) == 1,
            "The stock Qieting invocation follows a different living participant's completed actual turn with two distinct options.");

        if (peerChariots)
        {
            var donorChariot = E<GuanduChariotCreatedEvent>(g).Single(fact => fact.OwnerSeat == donor).CardId;
            Need(V(g, donor).Equipment is [{ Id: var onlyEquipment, Kind: CardKind.ThunderChariot }] &&
                onlyEquipment == donorChariot && P(g)!.Choices.Select(choice => choice.Parameters.GetValueOrDefault("option")).SequenceEqual(["draw"]),
                "Qieting offers only Draw when the ended participant's sole actual equipment is a stock chariot that cannot be transferred.");
            var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(g.CreateCheckpoint())), r);
            Answer(restored, choice => choice.Parameters.GetValueOrDefault("option") == "draw");
            Until(restored, () => restored.State.TurnNumber > turn);
            Need(E<ActualEndedTurnEquipmentOptionIssuedEvent>(restored).Where(fact => fact.ProgramFrameId == producer.Id)
                    .ToArray() is [{ Option: "draw", ActualDrawCount: 1 }] &&
                V(restored, donor).Equipment.Any(card => card.Id == donorChariot) &&
                !E<GuanduChariotDestroyedEvent>(restored).Any(fact => fact.CardId == donorChariot),
                "The cold draw-only branch finishes without moving or destroying the foreign stock chariot.");
            return;
        }

        var crossbow = V(g, donor).Equipment.Single(card => card.Kind == CardKind.Crossbow).Id;
        if (drawFirst)
        {
            Answer(g, choice => choice.Parameters.GetValueOrDefault("option") == "draw");
            Until(g, () => P(g)?.SkillPrompt?.SkillId == Qieting);
            Need(P(g)!.Choices.Select(choice => choice.Parameters.GetValueOrDefault("option")).SequenceEqual(["equipment"]),
                "A paid Draw leaves the original equipment as the only remaining Qieting option.");
        }
        Answer(g, choice => choice.Parameters.GetValueOrDefault("option") == "equipment" && choice.Cards.SequenceEqual([crossbow]));
        Until(g, () => IsWatcher(g, "replaced-equipment"));
        var replacement = g.CardMovements.Single(move => move.CardId == chariot && move.Reason == CardMoveReasons.EquipmentReplace);
        var transfer = g.CardMovements.Single(move => move.CardId == crossbow && move.Reason.Value == CoreGameEngineActualEndedTurnEquipmentRuntime.ActualEndedEquipmentMoveReason);
        Need(transfer.From == CardLocation.Equipment(donor) && transfer.To == CardLocation.Equipment(0) &&
            V(g, 0).Equipment is [{ Id: var equipped, Kind: CardKind.Crossbow }] && equipped == crossbow,
            "Qieting transfers the ended participant's original equipped Crossbow into the receiver's weapon slot.");
        DestroyedOnce(g, chariot, replacement.Sequence);

        void AssertReplacementObserver(GameEngine game)
        {
            var frames = game.ResolutionStack.ToList();
            var index = frames.FindIndex(frame => frame.Id == producer.Id);
            var observers = game.GetRuntimeModule<CoreGameEngineEquipmentDonationObserversRuntime>();
            Need(index >= 0 && index + 1 < frames.Count && frames[index] is ProgramSkillFrame owner &&
                frames[index + 1] is CardsMovedTriggerWindowFrame moved && moved.Batch.Movements.SequenceEqual([replacement]) &&
                observers.IsValidActualEndedEquipment(owner) && observers.EquipmentDonationInitialObserverEdge(index, owner),
                "The actual Qieting frame recognizes the original chariot destruction as its paid replacement observer.");
        }

        AssertReplacementObserver(g);
        var withObserverPending = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(g.CreateCheckpoint())), r);
        Need(Enumerable.Range(0, 8).All(seat => SnapshotJson.Serialize(withObserverPending.CreateSnapshot(seat)) ==
            SnapshotJson.Serialize(g.CreateSnapshot(seat))), "Cold replay preserves the pending Qieting replacement and every seat view.");
        AssertReplacementObserver(withObserverPending);
        Continue(withObserverPending);
        if (!drawFirst)
        {
            Until(withObserverPending, () => P(withObserverPending)?.SkillPrompt?.SkillId == Qieting);
            Need(P(withObserverPending)!.Choices.Select(choice => choice.Parameters.GetValueOrDefault("option")).SequenceEqual(["draw"]),
                "After the exact equipment observer returns, the same Qieting invocation offers its remaining distinct Draw.");
            Answer(withObserverPending, choice => choice.Parameters.GetValueOrDefault("option") == "draw");
        }
        Until(withObserverPending, () => withObserverPending.State.TurnNumber > turn);
        var options = E<ActualEndedTurnEquipmentOptionIssuedEvent>(withObserverPending).Where(fact => fact.ProgramFrameId == producer.Id).ToArray();
        string[] expectedOptions = drawFirst ? ["draw", "equipment"] : ["equipment", "draw"];
        var paid = options.Single(fact => fact.Option == "equipment");
        Need(options.Select(fact => fact.Option).SequenceEqual(expectedOptions) &&
            options.Single(fact => fact.Option == "draw").ActualDrawCount == 1 &&
            paid.EquipmentCardId == crossbow && paid.ReplacedEquipmentCardId == chariot &&
            paid.SequenceBefore < replacement.Sequence && replacement.Sequence < transfer.Sequence &&
            transfer.Sequence <= paid.SequenceAfter &&
            E<ProgramBindingResolvedEvent>(withObserverPending).Count(fact => fact.SkillId == Qieting && fact.Activated && fact.Completed) == 1,
            "The original ended-turn receipt pays exactly one replacement and one Draw before resolving once.");
        DestroyedOnce(withObserverPending, chariot, replacement.Sequence);
        Cold(withObserverPending, r);
    }

    private static void YuanhuEquipmentReplacementReturnsOriginalMovementCold(bool discardForeignChariot)
    {
        var (g, r) = StartChariot(replaceFromDeck: true, scenarioSkill: Yuanhu, peerChariots: discardForeignChariot);
        var chariot = Chariot(g);
        if (discardForeignChariot)
        {
            Accept(g, new EndPlayPhaseCommand(0, g.Revision, P(g)!.PromptId));
            Play(g);
        }
        Accept(g, new EndPlayPhaseCommand(0, g.Revision, P(g)!.PromptId));
        Until(g, () => P(g)?.SkillPrompt?.SkillId == Yuanhu);
        Answer(g, choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");
        var weapon = V(g, 0).Hand.First(card => card.Kind == CardKind.Crossbow).Id;
        Need(P(g)!.Choices.Any(choice => choice.Cards.SequenceEqual([weapon])) &&
            P(g)!.Choices.All(choice => !choice.Cards.Contains(chariot)),
            "Yuanhu offers the hand Crossbow and excludes the equipped chariot that cannot survive a transfer.");
        Answer(g, choice => choice.Cards.SequenceEqual([weapon]) && choice.Parameters.GetValueOrDefault("step") == "equipment");
        Answer(g, choice => choice.Targets.SequenceEqual([0]) && choice.Parameters.GetValueOrDefault("step") == "recipient");
        Until(g, () => IsWatcher(g, "replaced-equipment"));

        var replacement = g.CardMovements.Single(move => move.CardId == chariot && move.Reason == CardMoveReasons.EquipmentReplace);
        var entry = g.CardMovements.Single(move => move.CardId == weapon && move.Reason == CardMoveReasons.EquipmentEnter);
        Need(entry.From == CardLocation.Hand(0) && entry.To == CardLocation.Equipment(0) &&
            E<EquipmentChangedEvent>(g).Count(fact => fact.CardId == weapon && fact.ReplacedCardId == chariot) == 1,
            "The production Yuanhu places the exact hand Crossbow and replaces the actual Polu chariot in Ending.");
        DestroyedOnce(g, chariot, replacement.Sequence);

        long AssertPlacement(GameEngine game)
        {
            var producer = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Yuanhu);
            var moved = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Id == replacement.BatchId);
            Need(moved.Batch.ParentFrameId == producer.Id && moved.Batch.Movements.SequenceEqual([replacement]) &&
                game.GetRuntimeModule<CoreGameEnginePlacedEquipmentBenefitObserversRuntime>().ValidPlacedEquipmentBenefit(producer),
                "Yuanhu validates the original placement while the actual chariot destruction observer is pending.");
            return producer.Id;
        }

        var ownerId = AssertPlacement(g);
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(g.CreateCheckpoint())), r);
        Need(Enumerable.Range(0, 8).All(seat => SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(g.CreateSnapshot(seat))) &&
            AssertPlacement(restored) == ownerId, "Cold replay preserves the exact pending Yuanhu replacement.");
        Continue(restored);
        Until(restored, () => P(restored)?.SkillPrompt?.SkillId == Yuanhu);
        GuanduChariotCreatedEvent? foreign = null;
        if (discardForeignChariot)
        {
            var eligible = P(restored)!.Choices
                .Where(choice => choice.Parameters.GetValueOrDefault("step") == "weapon-target")
                .SelectMany(choice => choice.Targets).ToHashSet();
            foreign = E<GuanduChariotCreatedEvent>(restored).FirstOrDefault(fact => fact.OwnerSeat != 0 &&
                eligible.Contains(fact.OwnerSeat) && V(restored, fact.OwnerSeat).Equipment.Any(card => card.Id == fact.CardId));
            Need(foreign is not null, "A distance-one peer still holds a real stock Polu chariot from its preceding turn.");
        }
        Answer(restored, choice => choice.Parameters.GetValueOrDefault("step") == "weapon-target" &&
            (foreign is null || choice.Targets.SequenceEqual([foreign.OwnerSeat])));
        if (foreign is not null)
        {
            var beforePayment = restored;
            restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(beforePayment.CreateCheckpoint())), r);
            Need(Enumerable.Range(0, 8).All(seat => SnapshotJson.Serialize(restored.CreateSnapshot(seat)) ==
                SnapshotJson.Serialize(beforePayment.CreateSnapshot(seat))) &&
                P(restored)!.Choices.Any(choice => choice.Cards.SequenceEqual([foreign.CardId])),
                "The cold weapon-card prompt preserves the exact public foreign chariot.");
        }
        Answer(restored, choice => choice.Parameters.GetValueOrDefault("step") == "weapon-card" &&
            (foreign is null || choice.Cards.SequenceEqual([foreign.CardId])));
        if (foreign is { } discardedChariot)
        {
            void AssertDiscardObserver(GameEngine game)
            {
                var frames = game.ResolutionStack.ToList();
                var index = frames.FindIndex(frame => frame.Id == ownerId);
                Need(index >= 0 && index + 1 < frames.Count &&
                    frames[index] is ProgramSkillFrame producer &&
                    producer.PlacedEquipmentBenefit?.DiscardMovement is { } movement &&
                    movement.CardId == discardedChariot.CardId && movement.To == CardLocation.OutsideGame &&
                    frames[index + 1] is CardsMovedTriggerWindowFrame moved && moved.Batch.Movements.SequenceEqual([movement]) &&
                    game.GetRuntimeModule<CoreGameEnginePlacedEquipmentBenefitObserversRuntime>().ValidPlacedEquipmentBenefit(producer) &&
                    game.GetRuntimeModule<CoreGameEnginePlacedEquipmentBenefitObserversRuntime>().PlacedEquipmentFirstObserver(index, producer),
                    "The foreign equipment observer returns through the exact chariot destruction batch on the original Yuanhu frame.");
            }

            AssertDiscardObserver(restored);
            var withDiscardPending = GameReplay.Restore(
                GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(restored.CreateCheckpoint())), r);
            AssertDiscardObserver(withDiscardPending);
            restored = withDiscardPending;
        }
        Until(restored, () => E<PlacedEquipmentBenefitFinishedEvent>(restored).Any(fact => fact.ProgramFrameId == ownerId));
        Need(E<PlacedEquipmentBenefitFinishedEvent>(restored).Count(fact => fact.ProgramFrameId == ownerId && fact.Placed) == 1 &&
            E<PlacedEquipmentBenefitDiscardedEvent>(restored).Count(fact => fact.ProgramFrameId == ownerId) == 1 &&
            E<ProgramBindingResolvedEvent>(restored).Count(fact => fact.SkillId == Watcher && fact.BindingId == "replaced-equipment" && fact.Completed) == 1,
            "The restored observer returns to the original Yuanhu weapon benefit and its one discard, then closes the skill.");
        DestroyedOnce(restored, chariot, replacement.Sequence);
        if (foreign is not null)
        {
            var movement = restored.CardMovements.Single(move =>
                move.CardId == foreign.CardId && move.Reason.Value == CoreGameEnginePlacedEquipmentBenefitsRuntime.PlacedEquipmentDiscardReason);
            var payment = E<PlacedEquipmentBenefitDiscardedEvent>(restored).Single(fact => fact.ProgramFrameId == ownerId).Payment;
            Need(payment.TargetSeat == foreign.OwnerSeat && payment.CardId == foreign.CardId && payment.PrintedKind == CardKind.ThunderChariot &&
                payment.From == movement.From && payment.SequenceBefore < movement.Sequence && movement.Sequence <= payment.SequenceAfter,
                "The Yuanhu weapon benefit retains the exact paid foreign chariot and its actual destruction sequence.");
            Need(E<ProgramBindingResolvedEvent>(restored).Count(fact => fact.SkillId == QuietSkill &&
                fact.BindingId == "yuanhu-weapon-discard" && fact.OwnerSeat == foreign.OwnerSeat && fact.Completed) == 1,
                "The original foreign equipment movement observer completes once before Yuanhu returns.");
            DestroyedOnce(restored, foreign.CardId, movement.Sequence, foreign.OwnerSeat);
        }
        Cold(restored, r);
    }

    private static void DeckEquipmentReplacementReturnsOriginalMovementCold()
    {
        const string equip = "replace-from-deck", watch = "replaced-equipment";
        var (g, r) = StartChariot(replaceFromDeck: true);
        var chariot = Chariot(g);
        Accept(g, new UseProgramSkillCommand(0, Driver, equip, [], [], g.Revision, P(g)!.PromptId));
        Until(g, () => IsWatcher(g, watch));
        var change = E<EquipmentChangedEvent>(g).Single(e => e.ReplacedCardId == chariot);
        var replacement = g.CardMovements.Single(move => move.CardId == chariot && move.Reason == CardMoveReasons.EquipmentReplace);
        Need(change is { PlayerSeat: 0, CardKind: CardKind.Crossbow } && !V(g, 0).IsChained &&
            V(g, 0).Equipment is [{ Id: var equipped }] && equipped == change.CardId &&
            g.CardMovements.Count(move => move.CardId == equipped && move.From == CardLocation.DrawPile &&
                move.To == CardLocation.Processing && move.Reason == CardMoveReasons.EquipmentUse) == 1 &&
            E<CardUseFinishedEvent>(g).Count(e => e.ResolutionId == change.ResolutionId) == 1,
            "The native deck use installs its physical Crossbow and finishes before its movement observer returns to the skill.");
        DestroyedOnce(g, chariot, replacement.Sequence);

        long AssertReturnedMovement(GameEngine game)
        {
            var producer = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Driver);
            var moved = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Id == replacement.BatchId);
            var settlement = game.GetRuntimeModule<CoreGameEngineDeckEquipmentProgramsRuntime>();
            Need(moved.Batch.ParentFrameId == change.ResolutionId && moved.Batch.AwaitingProgramFrameId == producer.Id &&
                moved.Batch.Movements.SequenceEqual([replacement]) &&
                settlement.ReturnedRandomEquipmentMovementMatches(producer, moved),
                "The original stack edge accepts the exact Thunder Chariot destruction as the returned replacement movement.");
            var entry = game.CardMovements.Single(move => move.CardId == change.CardId && move.Reason == CardMoveReasons.EquipmentEnter);
            Need(!settlement.ReturnedRandomEquipmentMovementMatches(producer,
                moved with { Batch = moved.Batch with { Movements = [entry] } }),
                "A genuine entry from the same native use cannot be substituted into the replacement batch.");
            return producer.Id;
        }

        var producerId = AssertReturnedMovement(g);
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(g.CreateCheckpoint())), r);
        Need(Enumerable.Range(0, 8).All(seat => SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(g.CreateSnapshot(seat))) &&
            JsonSerializer.Serialize(restored.CardMovements) == JsonSerializer.Serialize(g.CardMovements) &&
            AssertReturnedMovement(restored) == producerId,
            "Cold replay preserves the pending replacement observer and its original equipment return.");
        Continue(restored);
        Play(restored);
        Need(V(restored, 0).IsChained && E<ProgramSkillResolvedEvent>(restored).Count(e =>
                e.FrameId == producerId && e.SkillId == Driver && e.ActivationId == equip && e.Completed) == 1 &&
            E<ProgramBindingResolvedEvent>(restored).Count(e =>
                e.SkillId == Watcher && e.BindingId == watch && e.Activated && e.Completed) == 1,
            "After the restored observer completes, the original equipment instruction continues exactly once in the same Play phase.");
        DestroyedOnce(restored, chariot, replacement.Sequence);
        Cold(restored, r);
    }

    private static bool IsWatcher(GameEngine g, string binding) => P(g)?.SkillPrompt?.SkillId == Watcher &&
        g.ResolutionStack.OfType<ProgramSkillFrame>().Any(f => f.SkillId == Watcher && f.TriggerId == binding);
    private static void Continue(GameEngine g) => Answer(g, c => c.Parameters.GetValueOrDefault("option-id") == "continue");
    private static int Chariot(GameEngine g)
    {
        var made = E<GuanduChariotCreatedEvent>(g).Single(e => e.OwnerSeat == 0);
        Need(g.CreateCardZoneDiagnostics().Single(c => c.CardId == made.CardId) is { CardKind: CardKind.ThunderChariot, Location: var location } &&
            location == CardLocation.Equipment(0) && V(g, 0).Equipment.Single(c => c.Id == made.CardId).Suit == Suit.Diamond,
            "The native mandatory Polu trigger actually creates and equips the red Diamond-nine chariot before SP Guan Yu's first play phase.");
        return made.CardId;
    }
    private static void DestroyedOnce(GameEngine g, int card, int? expectedSequence = null, int ownerSeat = 0)
    {
        var moves = g.CardMovements.Where(m => m.CardId == card && m.From == CardLocation.Equipment(ownerSeat)).ToArray();
        Need(moves is [var destroyed] && destroyed.To == CardLocation.OutsideGame &&
            (expectedSequence is null || destroyed.Sequence == expectedSequence) &&
            g.CardMovements.All(m => m.CardId != card || m.To != CardLocation.Processing && m.To != CardLocation.DiscardPile) &&
            E<GuanduChariotDestroyedEvent>(g).Count(e => e.CardId == card && e.MovementSequence == destroyed.Sequence && e.FormerOwnerSeat == ownerSeat) == 1 &&
            g.CreateCardZoneDiagnostics().Single(c => c.CardId == card).Location == CardLocation.OutsideGame,
            "The physical chariot departs its equipment slot directly to Outside exactly once, with one matching destruction fact and no fabricated Processing or discard movement.");
    }

    private static (GameEngine, ContentRegistry) StartChariot(bool replaceFromDeck = false, string? scenarioSkill = null,
        bool peerChariots = false, string? deckCardId = null)
    {
        var r = ContentRegistry.Build(new StandardContentPackage(), new StandardActiveSkillExpansionPackage(true),
            new StandardRescueSkillExpansionPackage(), new StandardClassicGeneralPackage(), new StandardGuanduActivityPackage(),
            new Fixture(replaceFromDeck, scenarioSkill, peerChariots, deckCardId));
        var g = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 8, HumanSeat = 0, HumanRole = null,
            HumanTeamId = "team:cao", HumanGuanduRole = GuanduSeatRole.Commander, ModeId = ModeId,
            UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = peerChariots ? 25 : 10 }, r);
        Accept(g, new StartGameCommand()); Until(g, () => P(g)?.Kind == DecisionKind.SelectGeneral);
        Accept(g, new SelectGeneralCommand(0, P(g)!.Choices.First().ContentIds.Single(), g.Revision, P(g)!.PromptId));
        if (scenarioSkill == Yuanmo)
        {
            Until(g, () => IsPlay(g) || P(g)?.SkillPrompt?.SkillId == Yuanmo);
            Need(IsPlay(g), "The first Preparation does not offer Yuanmo when Polu's chariot is the sole field card.");
        }
        else
            Play(g);
        return (g, r);
    }

    private sealed class Fixture(bool replaceFromDeck, string? scenarioSkill, bool peerChariots, string? deckCardId) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-guandu-chariot", new Version(1, 0, 0), []);
        public void Register(IContentRegistryBuilder b)
        {
            var editionQieting = scenarioSkill is OrdinaryQieting or MobileQieting;
            var mixedDonor = editionQieting && peerChariots;
            var quietPeerStartingEquipment = (scenarioSkill == Qieting && !peerChariots) || editionQieting ||
                (scenarioSkill == Zhenxi && replaceFromDeck)
                ? """
                  ,{"id":"quiet-starting-equipment","window":"gameStarting","subject":"owner","optional":false,
                    "effects":[{"op":"useRandomDeckEquipment","target":"owner","targetRef":{"kind":"owner"},"resultBind":"starting-equipment"}]}
                  """
                : "";
            var quietPeerEquipmentReplacement = scenarioSkill is Zhijian or Jieyin
                ? $$$"""
                  ,{"id":"placement-replacement","window":"cardsMoved","subject":"owner","sourceZones":["equipment"],
                    "movementOccurrence":"perOwnerBatch","movementReasons":["{{{CardMoveReasons.EquipmentReplace.Value}}}"],"optional":false,
                    "effects":[{"op":"chooseOption","target":"owner","resultBind":"continue","options":[{"id":"continue"}]}]}
                  """
                : "";
            var jieweiTurnover = scenarioSkill == BoundaryJiewei
                ? $$$"""
                  ,{"id":"{{{JieweiTurnover}}}","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,"targetKind":"anyLiving","usesPerTurn":null,"usesPerPhase":1,
                    "effects":[{"op":"turnOver","target":"owner"},{"op":"turnOver","target":"owner"}]}
                  """
                : "";
            var damageActivation = scenarioSkill switch { Peiqi => PeiqiDamage, Yuanmo => YuanmoDamage, _ => null };
            var fieldMoveDamage = damageActivation is not null
                ? $$$"""
                  ,{"id":"{{{damageActivation}}}","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving","usesPerTurn":null,
                    "effects":[{"op":"damage","target":"owner","sourceRef":{"kind":"selectedTarget"},"amount":1}]}
                  """
                : "";
            var peiqiRanges = scenarioSkill == Peiqi
                ? ""","modifiers":[{"id":"peiqi-mutual-ranges","query":"attackRange","operation":"add","value":12,"priority":0}]"""
                : "";
            var yuanmoMovementWatcher = scenarioSkill == Yuanmo
                ? $$$"""
                  ,{"id":"{{{YuanmoWatcher}}}","window":"cardsMoved","subject":"owner","sourceZones":["equipment"],"movementOccurrence":"perOwnerBatch",
                    "movementReasons":["{{{YuanmoMove}}}"],"optional":false,
                    "effects":[{"op":"chooseOption","target":"owner","resultBind":"continue","options":[{"id":"continue"}]}]}
                  """
                : "";
            var yuanmoPeerEquipment = scenarioSkill == Yuanmo && replaceFromDeck
                ? $$$"""
                  ,{"id":"{{{YuanmoEquipPeer}}}","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving","usesPerTurn":1,
                    "effects":[{"op":"useRandomDeckEquipment","target":"owner","resultBind":"peer-weapon"}]}
                  """
                : "";
            var rules = $$$"""
            {"schemaVersion":{{{SkillProgramCatalog.RulesSchemaVersion}}},"skills":[
              {"id":"{{{Driver}}}","revision":1,"activations":[
                {"id":"jianji","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving","usesPerTurn":null,"usesPerPhase":1,"effects":[{"op":"drawAndOfferJianjiExactCard","target":"selectedTarget"}]},
                {"id":"replace-from-deck","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,"targetKind":"anyLiving","usesPerTurn":null,"usesPerPhase":1,
                  "effects":[{"op":"useRandomDeckEquipment","target":"owner","targetRef":{"kind":"owner"},"resultBind":"chosen-weapon"},{"op":"setChainedState","target":"owner","chained":true}]}
                {{{jieweiTurnover}}}
                {{{fieldMoveDamage}}}
                {{{yuanmoPeerEquipment}}}],
                "triggers":[{"id":"discard-equipment","window":"discardPhaseStarting","subject":"owner","optional":false,"effects":[{"op":"chooseOption","target":"owner","resultBind":"discard","options":[{"id":"discard"}]},{"op":"discardOwnedZoneCards","target":"owner","zones":["equipment"]}]}]},
              {"id":"{{{Watcher}}}","revision":1{{{peiqiRanges}}},"triggers":[
                {"id":"accepted","window":"cardResponseAccepted","ownerRelation":"actor","cardKinds":["slash"],"optional":false,"effects":[{"op":"chooseOption","target":"owner","resultBind":"continue","options":[{"id":"continue"}]}]},
                {"id":"completed","window":"cardResponseCompleted","ownerRelation":"actor","cardKinds":["slash"],"optional":false,"effects":[{"op":"chooseOption","target":"owner","resultBind":"continue","options":[{"id":"continue"}]}]},
                {"id":"committed","window":"cardUseCommitted","ownerRelation":"actor","cardKinds":["slash"],"optional":false,"effects":[{"op":"chooseOption","target":"owner","resultBind":"continue","options":[{"id":"continue"}]}]},
                {"id":"replaced-equipment","window":"cardsMoved","subject":"owner","sourceZones":["equipment"],"movementOccurrence":"perOwnerBatch","movementReasons":["{{{CardMoveReasons.EquipmentReplace.Value}}}"],"optional":false,
                  "effects":[{"op":"chooseOption","target":"owner","resultBind":"continue","options":[{"id":"continue"}]}]},
                {"id":"donated-equipment","window":"cardsMoved","subject":"owner","sourceZones":["equipment"],"movementOccurrence":"perOwnerBatch",
                  "movementReasons":["{{{CoreGameEngineEquipmentDonationProgramsRuntime.EquipmentDonationMoveReason}}}"],"optional":false,
                  "effects":[{"op":"chooseOption","target":"owner","resultBind":"continue","options":[{"id":"continue"}]}]}
                {{{yuanmoMovementWatcher}}}]},
              {"id":"{{{QuietSkill}}}","revision":1{{{peiqiRanges}}},"triggers":[
                {"id":"quiet","window":"afterNormalDraw","subject":"owner","optional":false,"effects":[{"op":"skipTurnPhases","target":"owner","phases":["play"]}]},
                {"id":"yuanhu-weapon-discard","window":"cardsMoved","subject":"owner","sourceZones":["equipment"],"movementOccurrence":"perOwnerBatch",
                  "movementReasons":["{{{CoreGameEnginePlacedEquipmentBenefitsRuntime.PlacedEquipmentDiscardReason}}}"],"optional":false,
                  "effects":[{"op":"chooseOption","target":"owner","resultBind":"continue","options":[{"id":"continue"}]}]}
                {{{quietPeerStartingEquipment}}}
                {{{quietPeerEquipmentReplacement}}}]}
            ]}
            """;
            var catalog = SkillProgramCatalog.Load(rules, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                skills = new[] { Driver, Watcher, QuietSkill }.ToDictionary(id => id, id => new { name = id,
                    description = "Native red chariot response and destruction fixture.", optionLabels = id == Driver
                        ? new Dictionary<string, string> { ["discard"] = "弃置" }
                        : new Dictionary<string, string> { ["continue"] = "继续" } }) }));
            foreach (var (id, program) in catalog.Programs) b.AddSkill(new(id, id, "Actual native chariot fixture.")
                { Program = program, ProgramPresentation = catalog.Presentations[id] });
            var pools = new Dictionary<string, IReadOnlyList<string>>();
            string[] ownerSkills = mixedDonor
                ? ["sp:danji", scenarioSkill!, Watcher]
                : ["sp:danji", scenarioSkill ?? Driver, Watcher, "guandu:polu"];
            if (scenarioSkill is BoundaryJiewei or Peiqi or Yuanmo)
                ownerSkills = [.. ownerSkills, Driver];
            foreach (var army in new[] { "cao", "yuan" })
            {
                var generals = Enumerable.Range(0, 9).Select(i => $"fixture:guandu-chariot-{army}-{i}").ToArray();
                foreach (var id in generals)
                {
                    var human = army == "cao" && id == generals[0];
                    b.AddGeneral(new(id, human ? "SP关羽" : id, human ? "guan_yu" : "", human ? Wusheng : QuietSkill,
                        army == "cao" ? "wei" : "qun", human ? 4 : 8,
                        human ? ownerSkills : peerChariots && (scenarioSkill != Zhenxi || army == "yuan") ? ["guandu:polu"] : []));
                }
                pools["team:" + army] = generals;
            }
            const string deck = "fixture:guandu-chariot-deck";
            var cardId = deckCardId ?? (scenarioSkill == Yuanmo && replaceFromDeck ? "classic:qinglong-crescent-blade" :
                mixedDonor || scenarioSkill is OrdinaryXianzhou or BoundaryXianzhou or MouYishi or BoundaryJiewei or Peiqi or Yuanmo or Zhenxi
                    ? "standard:bagua" : replaceFromDeck ? "standard:crossbow" : "standard:duel");
            b.AddDeck(new(deck, deck, 4, 2, []) { PhysicalCards = Enumerable.Range(0, 120)
                .Select(i => new ContentDeckPhysicalCard(cardId, Suit.Heart, i % 13 + 1)).ToArray() });
            var layout = new[] { "team:cao", "team:cao", "team:cao", "team:cao", "team:yuan", "team:yuan", "team:yuan", "team:yuan" };
            b.AddMode(new(ModeId, ModeId, 8, 8, new Dictionary<string, int>(), deck, 6, pools.Values.SelectMany(p => p).ToArray(),
                ContentModeKind.Team, new Dictionary<string, int> { ["team:cao"] = 4, ["team:yuan"] = 4 })
            { GuanduActivity = new(pools, new Dictionary<string, string> { ["team:cao"] = pools["team:cao"][0], ["team:yuan"] = pools["team:yuan"][0] },
                [GuanduBattleEvent.Underdog], Enumerable.Range(0, 5).Select(_ => (IReadOnlyList<string>)layout).ToArray(), PlayerTier: 1) });
        }
    }
}
