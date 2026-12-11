#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreGameEnginePlacedEquipmentBenefitObserversRuntime
{
    internal bool ValidPlacedEquipmentBenefit(ProgramSkillFrame f)
    {
        if (!_corePlacedEquipmentBenefitsOperations.Value.PlacedEquipmentParentMatches(f) || f.PlacedEquipmentBenefit is not { } r || !Enum.IsDefined(r.Stage) || r.InstructionIndex != 1 || r.InstructionIndex != f.InstructionIndex || r.Source != new CardConversionSource(f.SkillId, CoreGameEngineProgramLifecycleRuntime.GetProgramBindingId(f), f.OwnerSeat, f.SkillInstanceId) || r.GameplayHash != f.GameplayHash || r.TurnNumber != _coreActualTurnProgressCurrentSeatTurnNumberAccess._turnNumber || r.TurnOwnerSeat != _coreActualTurnProgressCurrentSeatTurnNumberAccess._currentSeat || r.EndingFrameId != f.WindowContext!.ParentFrameId || r.OccurrenceIndex != f.WindowContext.OccurrenceIndex || string.IsNullOrWhiteSpace(r.Source.SkillInstanceId) || _coreAlternatingBenefitsOperations.CompleteProgramEventHistory().OfType<PlacedEquipmentBenefitStartedEvent>().Count(e => e.ProgramFrameId == f.Id && e.Source == r.Source && e.GameplayHash == r.GameplayHash && e.TurnNumber == r.TurnNumber && e.TurnOwnerSeat == r.TurnOwnerSeat && e.EndingFrameId == r.EndingFrameId && e.OccurrenceIndex == r.OccurrenceIndex) != 1)
            return false;
        if ((r.SelectedCardId is null) != (r.SelectedFrom is null) || r.SelectedCardId is { } selected && (selected <= 0 || r.SelectedFrom!.Value.OwnerSeat != f.OwnerSeat || r.SelectedFrom.Value.Zone is not (CardZoneKind.Hand or CardZoneKind.Equipment)))
            return false;
        var history = _coreAlternatingBenefitsOperations.CompleteProgramEventHistory().ToArray();
        var placementFacts = history.OfType<PlacedEquipmentBenefitPaidEvent>().Where(e => e.ProgramFrameId == f.Id).ToArray();
        if (r.Placement is not { } p)
            return r.Stage is PlacedEquipmentBenefitStage.EquipmentChoice or PlacedEquipmentBenefitStage.RecipientChoice && (r.Stage == PlacedEquipmentBenefitStage.EquipmentChoice ? r.SelectedCardId is null : r.SelectedCardId is not null) && r.PlacementMovements is null && placementFacts.Length == 0 && r.Discard is null && r.DiscardMovement is null && r.Draw is null && !r.RecoveryIssued && r.ActualRecoveryRequest == 0 && r.WeaponTargetSeat is null && f.PendingMovementContinuation is null;
        if (r.Stage is PlacedEquipmentBenefitStage.EquipmentChoice or PlacedEquipmentBenefitStage.RecipientChoice || p.CardId != r.SelectedCardId || p.From != r.SelectedFrom || !_coreTableSeatQueriesOperations.IsValidPlayerSeat(p.RecipientSeat) || p.CardId <= 0 || !_coreEquipmentContentOperations.EquipmentRules.IsEquipment(p.PrintedKind) || p.Slot != _coreEquipmentContentOperations.EquipmentRules.Get(p.PrintedKind).Slot || p.From == CardLocation.Equipment(p.RecipientSeat) || p.SequenceBefore < 0 || p.SequenceAfter <= p.SequenceBefore || placementFacts is not [var placementFact] || placementFact.Payment != p || r.PlacementMovements is not { } moves || !ValidPlacedEquipmentLedger(p, moves))
            return false;
        if (r.WeaponTargetSeat is { } target && (!_coreTableSeatQueriesOperations.IsValidPlayerSeat(target) || target == p.RecipientSeat) || r.Stage is PlacedEquipmentBenefitStage.WeaponTarget or PlacedEquipmentBenefitStage.WeaponCard or PlacedEquipmentBenefitStage.DiscardChildren && p.Slot != EquipmentSlot.Weapon || r.Stage is PlacedEquipmentBenefitStage.WeaponCard or PlacedEquipmentBenefitStage.DiscardChildren && r.WeaponTargetSeat is null || r.Stage == PlacedEquipmentBenefitStage.DrawChildren && (p.Slot != EquipmentSlot.Armor || r.Draw is null) || r.Stage == PlacedEquipmentBenefitStage.RecoveryChildren && (p.Slot is not (EquipmentSlot.OffensiveHorse or EquipmentSlot.DefensiveHorse) || !r.RecoveryIssued))
            return false;
        var discardFacts = history.OfType<PlacedEquipmentBenefitDiscardedEvent>().Where(e => e.ProgramFrameId == f.Id).ToArray();
        if (r.Discard is { } d)
        {
            if (r.Stage != PlacedEquipmentBenefitStage.DiscardChildren || d.TargetSeat != r.WeaponTargetSeat || d.CardId <= 0 || d.From.OwnerSeat != d.TargetSeat || d.From.Zone is not (CardZoneKind.Hand or CardZoneKind.Equipment or CardZoneKind.Judgment) || d.SequenceBefore < p.SequenceAfter || d.SequenceAfter <= d.SequenceBefore || discardFacts is not [var fact] || fact.Payment != d)
                return false;
            if (r.DiscardMovement is not { } paid || !CoreGameEnginePlacedEquipmentBenefitsRuntime.MatchesPlacedEquipmentDiscard(d, paid) ||
                !_coreCardMovementJournalCardMovementsAccess._cardMovements.Contains(paid) ||
                _coreAdvancedLifecycleOperations.GetAdvancedCard(d.CardId).IsGeneralWeapon != d.GeneralWeapon)
                return false;
        }
        else if (r.DiscardMovement is not null || r.Stage == PlacedEquipmentBenefitStage.DiscardChildren || discardFacts.Length != 0)
            return false;
        var drawFacts = history.OfType<PlacedEquipmentBenefitDrawnEvent>().Where(e => e.ProgramFrameId == f.Id).ToArray();
        if (r.Draw is { } draw)
        {
            if (r.Stage != PlacedEquipmentBenefitStage.DrawChildren || draw.RecipientSeat != p.RecipientSeat || draw.ActualCount is < 0 or > 1 || draw.SequenceBefore < p.SequenceAfter || draw.SequenceAfter < draw.SequenceBefore || drawFacts is not [var fact] || fact.Invoice != draw)
                return false;
            var ledger = _coreCardMovementJournalCardMovementsAccess._cardMovements.Where(m => m.Sequence > draw.SequenceBefore && m.Sequence <= draw.SequenceAfter).ToArray();
            if (ledger.Count(m => m.From == CardLocation.DrawPile && m.To == CardLocation.Hand(p.RecipientSeat) && m.Reason.Value == "skill-program.placed-equipment-benefit.draw") != draw.ActualCount || ledger.Any(m => !(m.From == CardLocation.DrawPile && m.To == CardLocation.Hand(p.RecipientSeat) && m.Reason.Value == "skill-program.placed-equipment-benefit.draw") && !(m.From == CardLocation.DiscardPile && m.To == CardLocation.DrawPile && m.Reason == CardMoveReasons.Reshuffle)))
                return false;
        }
        else if (drawFacts.Length != 0)
            return false;
        var recoverFacts = history.OfType<PlacedEquipmentBenefitRecoveryIssuedEvent>().Where(e => e.ProgramFrameId == f.Id).ToArray();
        if (r.RecoveryIssued ? r.Stage != PlacedEquipmentBenefitStage.RecoveryChildren || r.ActualRecoveryRequest is < 0 or > 1 || recoverFacts is not [var recovery] || recovery.RecipientSeat != p.RecipientSeat || recovery.RequestedAmount != r.ActualRecoveryRequest : r.ActualRecoveryRequest != 0 || recoverFacts.Length != 0)
            return false;
        return true;
    }

    private bool ValidPlacedEquipmentLedger(PlacedEquipmentPayment p, EquipmentPlacementMovements moves)
    {
        var journal = _coreCardMovementJournalCardMovementsAccess._cardMovements;
        if (_coreAdvancedLifecycleOperations.GetAdvancedCard(p.CardId).IsGeneralWeapon ||
            moves.Entry.CardKind != p.PrintedKind ||
            !moves.Matches(p.CardId, p.From, CardLocation.Equipment(p.RecipientSeat), CardMoveReasons.EquipmentEnter,
                p.ReplacedCardId, p.SequenceBefore, p.SequenceAfter, journal))
            return false;

        if (moves.Replacement is { } replacement
            ? !_coreEquipmentContentOperations.EquipmentRules.IsEquipment(replacement.CardKind) ||
              _coreAdvancedLifecycleOperations.GetAdvancedCard(replacement.CardId).IsGeneralWeapon != p.ReplacedGeneralWeapon
            : p.ReplacedGeneralWeapon)
            return false;

        return journal.Where(m => m.Sequence > p.SequenceBefore && m.Sequence <= p.SequenceAfter).All(moves.IncludesMovement);
    }

    internal bool PlacedEquipmentFirstObserver(int index, ProgramSkillFrame root)
    {
        var r = root.PlacedEquipmentBenefit!;
        var child = _resolutionStackOperations._resolutionStack[index + 1];
        var p = r.Placement!;
        if (r.Stage == PlacedEquipmentBenefitStage.RecoveryChildren)
        {
            if (child is RecoveryReplacementFrame replacement)
                return _coreRecoveryReplacementDamageRidesOperations.RecoveryReplacementFrameRidesOn(replacement, root) && replacement.Return.Continuation == PostEventContinuation.Program && replacement.Attempt.SourceSeat == root.OwnerSeat && replacement.Attempt.TargetSeat == p.RecipientSeat && replacement.Attempt.Amount == r.ActualRecoveryRequest && replacement.Attempt.Completion.Producer == RecoveryAttemptProducer.Program;
            return child is HpChangedTriggerWindowFrame hp && hp.ResumeFrameId == root.Id && hp.Continuation == PostEventContinuation.Program && hp.Change.ParentFrameId == root.Id && hp.Change.Kind == HpChangeKind.Recovery && hp.Change.SourceSeat == root.OwnerSeat && hp.Change.TargetSeat == p.RecipientSeat && hp.Change.Amount == r.ActualRecoveryRequest && r.ActualRecoveryRequest > 0;
        }

        if (root.PendingMovementContinuation is not { BeforeCount: 0, CoverageResultBind: null } pending || pending.SubjectSeat != root.OwnerSeat)
            return false;
        long before, after;
        EquipmentPlacementMovements? placementMovement = null;
        CardMovementRecord? discardMovement = null;
        if (r.Stage == PlacedEquipmentBenefitStage.PlacementChildren && r.PlacementMovements is { } paidPlacement)
        {
            before = p.SequenceBefore;
            after = p.SequenceAfter;
            placementMovement = paidPlacement;
        }
        else if (r.Stage == PlacedEquipmentBenefitStage.DiscardChildren && r.Discard is { } discarded &&
                 r.DiscardMovement is { } paidDiscard)
        {
            before = discarded.SequenceBefore;
            after = discarded.SequenceAfter;
            discardMovement = paidDiscard;
        }
        else if (r.Stage == PlacedEquipmentBenefitStage.DrawChildren && r.Draw is { } drawn)
        {
            before = drawn.SequenceBefore;
            after = drawn.SequenceAfter;
        }
        else
            return false;
        var journal = _coreCardMovementJournalCardMovementsAccess._cardMovements;
        if (child is CardsMovedTriggerWindowFrame moved)
        {
            var batch = moved.Batch;
            var ownsBatch = discardMovement is null && placementMovement is null
                ? batch.ParentFrameId == root.Id && (batch.AwaitingProgramFrameId is null || batch.AwaitingProgramFrameId == root.Id) &&
                  batch.OriginSkillId == root.SkillId && batch.OriginSkillInstanceId == root.SkillInstanceId && batch.OriginOwnerSeat == root.OwnerSeat
                : RuntimeSkills.RuntimeRules_Core_CommonRules.ProgramMovementReturnMatches(root, moved);
            if (!ownsBatch || batch.Movements.Count == 0 ||
                !batch.Movements.All(m => journal.Contains(m) && m.Sequence > before && m.Sequence <= after))
                return false;
            if (discardMovement is not { } paid)
                return placementMovement is null || placementMovement.IncludesBatch(batch);
            return (batch.Id == paid.BatchId && batch.Movements is [var movement] && movement == paid) ||
                (paid.CardKind == CardKind.WoodenOx && paid.From is { Zone: CardZoneKind.Equipment, OwnerSeat: { } holder } &&
                 batch.ParentBatchId == paid.BatchId && batch.Movements.All(m => m.BatchId == batch.Id &&
                     m.Sequence > paid.Sequence && m.From == CardLocation.WoodenOxGrain(holder) &&
                     m.To == CardLocation.DiscardPile && m.Reason == CardMoveReasons.WoodenOxGrainDiscard));
        }

        IEnumerable<CardMovementRecord> possibleRemovals = discardMovement is { } departure
            ? [departure]
            : journal.Where(m => m.Sequence > before && m.Sequence <= after);
        var removals = possibleRemovals.Where(m => m.CardKind == CardKind.SilverLion &&
            m.From.Zone == CardZoneKind.Equipment && m.From.OwnerSeat is not null && m.To != m.From).ToArray();
        if (child is RecoveryReplacementFrame silver)
            return _coreRecoveryReplacementDamageRidesOperations.RecoveryReplacementFrameRidesOn(silver, root) && silver.Return.Continuation == PostEventContinuation.AwaitedProgramMovement && silver.Attempt.Completion.Producer == RecoveryAttemptProducer.SilverLion && silver.Attempt.Amount == 1 && silver.Attempt.SourceSeat == silver.Attempt.TargetSeat && removals.Any(m => m.From.OwnerSeat == silver.Attempt.TargetSeat && silver.Attempt.Completion.MoveReason == m.Reason);
        return child is HpChangedTriggerWindowFrame lion && lion.ResumeFrameId == root.Id && lion.Continuation == PostEventContinuation.AwaitedProgramMovement && lion.Change.ParentFrameId == root.Id && lion.Change.Kind == HpChangeKind.Recovery && lion.Change.Amount == 1 && lion.Change.SourceSeat == lion.Change.TargetSeat && removals.Any(m => m.From.OwnerSeat == lion.Change.TargetSeat);
    }

    internal ProgramSkillFrame? PlacedEquipmentObserverRoot(long? damageWindowId = null)
    {
        foreach (var root in _resolutionStackOperations._resolutionStack.OfType<ProgramSkillFrame>().Where(f => f.PlacedEquipmentBenefit is not null))
        {
            if (!ValidPlacedEquipmentBenefit(root))
                continue;
            var index = _resolutionStackOperations._resolutionStack.FindIndex(f => f.Id == root.Id);
            if (damageWindowId is { } id && !_resolutionStackOperations._resolutionStack.Skip(index + 1).Any(f => f.Id == id && f is DamageTriggerWindowFrame or BeforeDamageProgramWindowFrame))
                continue;
            if (index == _resolutionStackOperations._resolutionStack.Count - 1)
                return root;
            if (root.PlacedEquipmentBenefit!.Placement is null || !PlacedEquipmentFirstObserver(index, root))
                continue;
            var valid = true;
            // The incoming first edge was proved against this new receipt and actual payment ledger above.
            for (var child = index + 2; child < _resolutionStackOperations._resolutionStack.Count; child++)
            {
                if (!_corePaidColorDamageClaimObserversOperations.Value.PaidColorDamageClaimObserverEdge(child))
                {
                    valid = false;
                    break;
                }

                if (_resolutionStackOperations._resolutionStack[child] is DyingFrame dying && (_coreParticipantHandDamageRidesOperations.IsPaidHandRepaymentRescueRide(child, dying) || _coreParticipantHandProgramRescueRidesOperations.IsPaidHandRepaymentProgramAlcoholRide(child, dying) || _coreUnrespondableCounterspellsOperations.PolicyCounterspellVirtualAlcoholRide(child, dying) || _coreHalfHandPhaseDebtDamageObserversOperations.PaidObserverDamageVirtualAlcoholRide(child, dying) || _coreLegacyDyingAlcoholReturnsOperations.Value.ExactLegacyDyingAlcoholReturnRide(child, dying)))
                    break;
            }

            if (valid)
                return root;
        }

        return null;
    }
    [ProgramDyingProof(ProgramDyingProofPhase.Runtime, 310)]
    internal bool IsPlacedEquipmentBenefitProgramDying() => _coreDyingCursorRuntimeOperations.Value.ActiveDying is { } dying && PlacedEquipmentObserverRoot(_coreDamageCursorRuntimeOperations.Value.ActiveDamageTrigger?.Id)is { } root && _resolutionStackOperations._resolutionStack.FindIndex(f => f.Id == dying.Id) > _resolutionStackOperations._resolutionStack.FindIndex(f => f.Id == root.Id);
}
