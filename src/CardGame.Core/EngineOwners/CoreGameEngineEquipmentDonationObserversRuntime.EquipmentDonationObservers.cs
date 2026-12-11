#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreGameEngineEquipmentDonationObserversRuntime
{
    [ProgramActivationLegality(ProgramActivationLegalityPhase.BeforeCardCount, 30)]
    internal bool AllowsDonateAllEquipmentAndOfferRecipientBenefitsActivation(ProgramActivationLegalityContext gate)
    {
        var owner = gate.Owner;
        var program = gate.Program;
        var features = gate.Features;
        return !(features.First(SkillProgramEffectOp.DonateAllEquipmentAndOfferRecipientBenefits)is { } donation && !_coreEquipmentDonationProgramsOperations.HasPayableAllEquipmentDonation(owner.Seat, program.Id, donation.StateId!));
    }

    internal bool IsValidAllEquipmentDonation(ProgramSkillFrame f)
    {
        if (f.EquipmentDonation is not { } r || f.TriggerId is not null || f.SelectedCardIds.Count != 0 || r.InstructionIndex != 0 || f.InstructionIndex != 1 || r.Source != new CardConversionSource(f.SkillId, CoreGameEngineProgramLifecycleRuntime.GetProgramBindingId(f), f.OwnerSeat, f.SkillInstanceId) || r.GameplayHash != f.GameplayHash || r.TurnNumber != _coreActualTurnProgressCurrentSeatTurnNumberAccess._turnNumber || r.TurnOwnerSeat != _coreActualTurnProgressCurrentSeatTurnNumberAccess._currentSeat || f.SelectedTargetSeats is not [var recipient] || recipient != r.RecipientSeat || recipient == f.OwnerSeat || !_coreTableSeatQueriesOperations.IsValidPlayerSeat(recipient) || r.PaidCardIds.Count == 0 || r.PaidCardIds.Distinct().Count() != r.PaidCardIds.Count || r.ActualDeliveredCount < 0 || r.ActualDeliveredCount > r.PaidCardIds.Count || r.SequenceBefore < 0 || r.SequenceAfter <= r.SequenceBefore || r.DamageCursor < 0 || r.DamageCursor > r.DamageTargets.Count || r.DamageTargets.Count > r.ActualDeliveredCount || r.DamageTargets.Distinct().Count() != r.DamageTargets.Count || r.DamageTargets.Any(s => !_coreTableSeatQueriesOperations.IsValidPlayerSeat(s) || s == recipient) || _skillRuntimeStateOperations._skillRuntimeState.GetUsage(f.OwnerSeat, f.SkillId, CoreGameEngineEquipmentDonationProgramsRuntime.EquipmentDonationUsage(r.UsageId), SkillUsageScope.Game) != 1)
            return false;
        var definition = _contentRegistryOperations._contentRegistry.GetSkill(f.SkillId).Program!;
        if (definition.GameplayHash != f.GameplayHash)
            return false;
        var instructions = ProgramInstructionResolver.Default.Resolve(f, definition).Instructions;
        if (instructions.Count != 1 || instructions[0].Op is not (SkillProgramEffectOp.DonateAllEquipmentAndOfferRecipientBenefits or SkillProgramEffectOp.ResolveOrdinaryCaiFuRenXianzhou) || instructions[0].StateId != r.UsageId)
            return false;

        var journal = _coreCardMovementJournalCardMovementsAccess._cardMovements;
        if (r.SequenceAfter > (journal.LastOrDefault()?.Sequence ?? 0) ||
            !r.CardPayments.Select(payment => payment.Departure.CardId).SequenceEqual(r.PaidCardIds))
            return false;

        var source = CardLocation.Equipment(f.OwnerSeat);
        var destination = CardLocation.Hand(recipient);
        var reason = new CardMoveReason(CoreGameEngineEquipmentDonationProgramsRuntime.EquipmentDonationMoveReason);
        bool IsRecorded(CardMovementRecord move) => move.BatchId > 0 && move.Sequence > r.SequenceBefore &&
            move.Sequence <= r.SequenceAfter && move.Reason == reason && journal.Contains(move);
        foreach (var payment in r.CardPayments)
        {
            var departure = payment.Departure;
            if (departure.From != source || !IsRecorded(departure))
                return false;
            if (departure.To == CardLocation.OutsideGame)
            {
                if (payment.Transfer is not null)
                    return false;
                continue;
            }

            if (departure.To != CardLocation.Processing || payment.Transfer is not { } transfer ||
                transfer.From != departure.To || transfer.To == transfer.From || transfer.CardId != departure.CardId ||
                transfer.CardKind != departure.CardKind || transfer.Sequence <= departure.Sequence || !IsRecorded(transfer))
                return false;
        }
        return r.ActualDeliveredCount == r.CardPayments.Count(payment => payment.Transfer?.To == destination);
    }

    internal bool IsValidActualEndedEquipment(ProgramSkillFrame f)
    {
        if (f.ActualEndedEquipment is not { } r || !_coreActualEndedTurnEquipmentOperations.MatchesActualEndedEquipmentRoot(f) || r.InstructionIndex != 0 || f.InstructionIndex != 1 || r.Source != new CardConversionSource(f.SkillId, CoreGameEngineProgramLifecycleRuntime.GetProgramBindingId(f), f.OwnerSeat, f.SkillInstanceId) || r.GameplayHash != f.GameplayHash || r.ParentFrameId != f.WindowContext!.ParentFrameId || r.OccurrenceIndex != f.WindowContext.OccurrenceIndex || r.Qualification != f.WindowContext.ActualEndedEquipment || r.Qualification.MaximumDistinctOptions is < 1 or > 2 || (r.EquipmentIssued ? 1 : 0) + (r.DrawIssued ? 1 : 0) > r.Qualification.MaximumDistinctOptions)
            return false;
        if (r.EquipmentIssued != (r.EquipmentPayment is not null) || r.EquipmentIssued != (r.EquipmentMovements is not null) ||
            r.DrawIssued != (r.DrawPayment is not null))
            return false;

        var journal = _coreCardMovementJournalCardMovementsAccess._cardMovements;
        if (r.EquipmentPayment is { } equipment)
        {
            var moves = r.EquipmentMovements!;
            // Placement was checked against the occupied slot at commit. The journal
            // records the physical faces, which can differ from the occupied slots.
            if (equipment.Option != "equipment" || equipment.EquipmentCardId is not > 0 || equipment.ActualDrawCount != 0 ||
                equipment.SequenceBefore < 0 || equipment.SequenceAfter <= equipment.SequenceBefore ||
                !moves.Matches(equipment.EquipmentCardId.Value, CardLocation.Equipment(r.Qualification.TurnOwnerSeat),
                    CardLocation.Equipment(f.OwnerSeat), new(CoreGameEngineActualEndedTurnEquipmentRuntime.ActualEndedEquipmentMoveReason),
                    equipment.ReplacedEquipmentCardId, equipment.SequenceBefore, equipment.SequenceAfter, journal) ||
                (moves.Replacement is { } replacement && _coreAdvancedLifecycleOperations.GetAdvancedCard(replacement.CardId).IsGeneralWeapon) !=
                    equipment.ReplacedGeneralWeapon ||
                journal.Where(m => m.Sequence > equipment.SequenceBefore && m.Sequence <= equipment.SequenceAfter)
                    .Any(m => !moves.IncludesMovement(m)))
                return false;
        }

        if (r.DrawPayment is { } draw)
        {
            bool IsDraw(CardMovementRecord m) => m.From == CardLocation.DrawPile && m.To == CardLocation.Hand(f.OwnerSeat) &&
                m.Reason.Value == CoreGameEngineActualEndedTurnEquipmentRuntime.ActualEndedEquipmentDrawReason;
            var ledger = journal.Where(m => m.Sequence > draw.SequenceBefore && m.Sequence <= draw.SequenceAfter).ToArray();
            if (draw.Option != "draw" || draw.EquipmentCardId is not null || draw.ReplacedEquipmentCardId is not null ||
                draw.ReplacedGeneralWeapon || draw.SequenceBefore < 0 || draw.SequenceAfter < draw.SequenceBefore ||
                draw.ActualDrawCount is < 0 or > 1 || ledger.Count(IsDraw) != draw.ActualDrawCount ||
                ledger.Any(m => !IsDraw(m) && !(m.From == CardLocation.DiscardPile && m.To == CardLocation.DrawPile && m.Reason == CardMoveReasons.Reshuffle)))
                return false;
        }

        if (r.LastPayment is not { } last)
            return !r.EquipmentIssued && !r.DrawIssued;
        if (last == r.EquipmentPayment)
            return r.DrawPayment is null || r.DrawPayment.SequenceAfter <= last.SequenceBefore;
        return last == r.DrawPayment && (r.EquipmentPayment is null || r.EquipmentPayment.SequenceAfter <= last.SequenceBefore);
    }

    internal bool IsEquipmentDonationAttack(ProgramSkillFrame f)
    {
        if (!IsValidAllEquipmentDonation(f) || f.EquipmentDonation is not { Stage: EquipmentDonationStage.Damaging, DamageCursor: > 0 } r || f.AttackAttempt is not { } attack || f.AttackReturn is null || attack.SourceSeat != r.RecipientSeat || attack.SourceLess || attack.IsChainPropagation || attack.Nature != DamageNature.Normal)
            return false;
        var original = r.DamageTargets[r.DamageCursor - 1];
        var history = _coreAlternatingBenefitsOperations.CompleteProgramEventHistory().ToArray();
        if (history.OfType<EquipmentDonationBenefitIssuedEvent>().Count(e => e.ProgramFrameId == f.Id && e.Source == r.Source && e.RecipientSeat == r.RecipientSeat && e.Benefit == "damage" && e.ActualDeliveredCount == r.ActualDeliveredCount && e.TargetSeat == original && e.Ordinal == r.DamageCursor - 1) != 1)
            return false;
        // The original selected target remains frozen. Native damage redirection owns
        // the changed current recipient and its real transfer fact; it never rewrites X.
        return !attack.DamageRedirected ? attack.TargetSeat == original : history.OfType<ProgramDamageTransferredEvent>().Count(e => e.ResolutionId == f.Id && e.SourceSeat == r.RecipientSeat && e.OwnerSeat == original && e.TargetSeat == attack.TargetSeat && e.DamageAmount > 0 && e.Nature == attack.Nature) == 1;
    }

    internal bool EquipmentDonationInitialObserverEdge(int rootIndex, ProgramSkillFrame root)
    {
        var child = _resolutionStackOperations._resolutionStack[rootIndex + 1];
        long before, after;
        ProgramEquipmentDonationReceipt? paidDonation = null;
        EquipmentPlacementMovements? equipment = null;
        if (root.EquipmentDonation is { Stage: EquipmentDonationStage.PaidMovement } donation)
        {
            before = donation.SequenceBefore;
            after = donation.SequenceAfter;
            paidDonation = donation;
        }
        else if (root.ActualEndedEquipment is { Stage: ActualEndedTurnEquipmentStage.Moving, LastPayment: { } payment } ended)
        {
            before = payment.SequenceBefore;
            after = payment.SequenceAfter;
            if (payment.Option == "equipment")
                equipment = ended.EquipmentMovements;
        }
        else if (root.EquipmentDonation is { Stage: EquipmentDonationStage.RecoveryIssued } recovery)
        {
            if (child is RecoveryReplacementFrame replaced)
                return _coreRecoveryReplacementDamageRidesOperations.RecoveryReplacementFrameRidesOn(replaced, root) && replaced.Return.Continuation == PostEventContinuation.Program && replaced.Attempt.SourceSeat == recovery.RecipientSeat && replaced.Attempt.TargetSeat == root.OwnerSeat && replaced.Attempt.Amount > 0 && replaced.Attempt.Amount <= recovery.ActualDeliveredCount && replaced.Attempt.Completion.Producer == RecoveryAttemptProducer.Program;
            return child is HpChangedTriggerWindowFrame hp && hp.Change.ParentFrameId == root.Id && hp.ResumeFrameId == root.Id && hp.Continuation == PostEventContinuation.Program && hp.Change.Kind == HpChangeKind.Recovery && hp.Change.SourceSeat == recovery.RecipientSeat && hp.Change.TargetSeat == root.OwnerSeat && hp.Change.Amount > 0 && hp.Change.Amount <= recovery.ActualDeliveredCount;
        }
        else
            return false;
        if (root.PendingMovementContinuation is not { SubjectSeat: var subject } || subject != root.OwnerSeat)
            return false;
        if (child is CardsMovedTriggerWindowFrame moved)
        {
            var batch = moved.Batch;
            var journal = _coreCardMovementJournalCardMovementsAccess._cardMovements;
            if (paidDonation is not null)
                return RuntimeSkills.RuntimeRules_Core_CommonRules.ProgramMovementReturnMatches(root, moved) &&
                    paidDonation.MovementBatches.Any(paid => paid.Id == batch.Id && paid.ParentBatchId == batch.ParentBatchId &&
                        paid.Movements.SequenceEqual(batch.Movements)) &&
                    batch.Movements.All(m => journal.Contains(m) && m.Sequence > before && m.Sequence <= after);
            if (equipment is not null)
                return RuntimeSkills.RuntimeRules_Core_CommonRules.ProgramMovementReturnMatches(root, moved) &&
                    equipment.IncludesBatch(batch) &&
                    batch.Movements.All(m => journal.Contains(m) && m.Sequence > before && m.Sequence <= after);
            return moved.Batch.ParentFrameId == root.Id && (moved.Batch.AwaitingProgramFrameId is null || moved.Batch.AwaitingProgramFrameId == root.Id) && moved.Batch.OriginSkillId == root.SkillId && moved.Batch.OriginSkillInstanceId == root.SkillInstanceId && moved.Batch.OriginOwnerSeat == root.OwnerSeat && moved.Batch.Movements.Count > 0 && moved.Batch.Movements.All(m => _coreCardMovementJournalCardMovementsAccess._cardMovements.Contains(m) && m.Sequence > before && m.Sequence <= after);
        }

        IEnumerable<CardMovementRecord> possibleRemovals = paidDonation is { } donationPayment
            ? donationPayment.CardPayments.Select(payment => payment.Departure)
            : equipment is { } movedEquipment
                ? new[] { movedEquipment.Entry, movedEquipment.Replacement }.OfType<CardMovementRecord>()
                : _coreCardMovementJournalCardMovementsAccess._cardMovements.Where(m => m.Sequence > before && m.Sequence <= after);
        var removals = possibleRemovals.Where(m => m.CardKind == CardKind.SilverLion &&
            m.From.Zone == CardZoneKind.Equipment && m.From.OwnerSeat is not null && m.To != m.From).ToArray();
        if (child is HpChangedTriggerWindowFrame lion)
            return lion.Change.ParentFrameId == root.Id && lion.ResumeFrameId == root.Id && lion.Continuation == PostEventContinuation.AwaitedProgramMovement && lion.Change.Kind == HpChangeKind.Recovery && lion.Change.Amount == 1 && lion.Change.SourceSeat == lion.Change.TargetSeat && removals.Any(m => m.From.OwnerSeat == lion.Change.TargetSeat);
        return child is RecoveryReplacementFrame silver && _coreRecoveryReplacementDamageRidesOperations.RecoveryReplacementFrameRidesOn(silver, root) && silver.Return.Continuation == PostEventContinuation.AwaitedProgramMovement && silver.Attempt.Completion.Producer == RecoveryAttemptProducer.SilverLion && silver.Attempt.Amount == 1 && silver.Attempt.SourceSeat == silver.Attempt.TargetSeat && removals.Any(m => m.From.OwnerSeat == silver.Attempt.TargetSeat && silver.Attempt.Completion.MoveReason == m.Reason);
    }

    internal ProgramSkillFrame? EquipmentDonationObserverRoot(long rootId)
    {
        var index = _resolutionStackOperations._resolutionStack.FindIndex(f => f.Id == rootId);
        if (index < 0 || _resolutionStackOperations._resolutionStack[index] is not ProgramSkillFrame root || !(root.EquipmentDonation is not null && IsValidAllEquipmentDonation(root) || root.ActualEndedEquipment is not null && IsValidActualEndedEquipment(root)))
            return null;
        if (index == _resolutionStackOperations._resolutionStack.Count - 1 || root.AttackAttempt is not null && IsEquipmentDonationAttack(root))
            return root;
        if (!EquipmentDonationInitialObserverEdge(index, root))
            return null;
        for (var child = index + 1; child < _resolutionStackOperations._resolutionStack.Count; child++)
        {
            // 621's local union retains exact dying-program/hash/turn-over proofs; it does not broaden the old edge.
            if (!_coreProgramChildResolutionOperations.ProgramChildResolutionEdge(child))
                return null;
            if (_resolutionStackOperations._resolutionStack[child] is DyingFrame dying && (_coreParticipantHandDamageRidesOperations.IsPaidHandRepaymentRescueRide(child, dying) || _coreParticipantHandProgramRescueRidesOperations.IsPaidHandRepaymentProgramAlcoholRide(child, dying) || _coreUnrespondableCounterspellsOperations.PolicyCounterspellVirtualAlcoholRide(child, dying)))
                break;
        }

        return root;
    }
    internal bool HasEquipmentDonationDamageObserver(long? damageWindowId = null)
    {
        foreach (var root in _resolutionStackOperations._resolutionStack.OfType<ProgramSkillFrame>().Where(IsEquipmentDonationAttack))
        {
            var index = _resolutionStackOperations._resolutionStack.FindIndex(f => f.Id == root.Id);
            if (damageWindowId is { } id && !_resolutionStackOperations._resolutionStack.Skip(index + 1).Any(f => f.Id == id && f is DamageTriggerWindowFrame))
                continue;
            var aligned = true;
            for (var child = index + 1; child < _resolutionStackOperations._resolutionStack.Count; child++)
            {
                if (!_coreProgramChildResolutionOperations.ProgramChildResolutionEdge(child))
                {
                    aligned = false;
                    break;
                }

                if (_resolutionStackOperations._resolutionStack[child] is DyingFrame dying && (_coreParticipantHandDamageRidesOperations.IsPaidHandRepaymentRescueRide(child, dying) || _coreParticipantHandProgramRescueRidesOperations.IsPaidHandRepaymentProgramAlcoholRide(child, dying) || _coreUnrespondableCounterspellsOperations.PolicyCounterspellVirtualAlcoholRide(child, dying)))
                    break;
            }

            if (aligned)
                return true;
        }

        return false;
    }
    [ProgramDyingProof(ProgramDyingProofPhase.Runtime, 520)]
    internal bool IsEquipmentDonationProgramDying() => _coreDyingCursorRuntimeOperations.Value.ActiveDying is { ResumesProgramSkill: true } && (HasEquipmentDonationDamageObserver() || _resolutionStackOperations._resolutionStack.OfType<ProgramSkillFrame>().Any(f => (f.EquipmentDonation is not null || f.ActualEndedEquipment is not null) && f.AttackAttempt is null && EquipmentDonationObserverRoot(f.Id)is not null));
}
