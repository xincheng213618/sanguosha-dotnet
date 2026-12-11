#nullable enable

using System.Globalization;

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreGameEngineOutsidePhaseDrawDiscardRuntime
{
    internal bool TracksNativeDrawInvocations => _nativeDrawInvoiceOperations.Get().TracksInvocations;
    internal long OutsidePhaseMovementSequence => _coreCardMovementJournalCardMovementsAccess._cardMovements.LastOrDefault()?.Sequence ?? 0;

    internal static bool IsOutsidePhaseOperation(SkillProgramEffectOp op) => RuntimeSkills.RuntimeRules_Core_OutsidePhaseDrawDiscard.IsOutsidePhaseOperation(op);
    internal static string OutsidePhaseMovementReason(ProgramSkillFrame f, bool draw) => RuntimeSkills.RuntimeRules_Core_OutsidePhaseDrawDiscard.OutsidePhaseMovementReason(f, draw);
    internal NativeDrawInvocationDraft? CaptureNativeDrawInvocation(int owner, int requested, CardMoveReason reason, CardConversionSource? directProducer) => _nativeDrawInvoiceOperations.Get().Capture(owner, requested, reason, directProducer);
    internal NativeDrawProgramOrigin? CaptureNativeDrawProgramOrigin(ProgramSkillFrame frame) => _nativeDrawInvoiceOperations.Get().CaptureProgramOrigin(frame);
    internal void CompleteNativeDrawInvocation(NativeDrawInvocationDraft? draft, IReadOnlyList<int> actualIds) => _nativeDrawInvoiceOperations.Get().Complete(draft, actualIds);
    internal bool ValidNativeDrawInvocation(NativeDrawInvocationProof proof) => _nativeDrawInvoiceOperations.Get().IsValid(proof);
    internal int[] MatchingOutsideDrawIndexes(CardMovementBatchContext batch, ProgramTriggerCandidate candidate)
    {
        if (batch.NativeDrawInvocation is not { } proof || proof.LastBatchId != batch.Id || proof.OwnerSeat != candidate.OwnerSeat || proof.ParentFrameId != batch.ParentFrameId || proof.ActualTurnNumber != batch.TurnNumber || proof.Phase?.Kind == ActualDiscardRecoveryPhaseKind.Draw || !ValidNativeDrawInvocation(proof) || proof.DirectProducer is { } source && source.OwnerSeat == candidate.OwnerSeat && source.SkillId == candidate.SkillId)
            return[];
        var last = proof.Materials[^1];
        return batch.Movements.Select((m, i) => (m, i)).Where(x => x.m.Sequence == last.MovementSequence && x.m.CardId == last.CardId && x.m.CardKind == last.PrintedKind && x.m.From == CardLocation.DrawPile && x.m.To == CardLocation.Hand(candidate.OwnerSeat) && x.m.Reason == proof.Reason).Select(x => x.i).ToArray();
    }

    internal int[] MatchingOutsideDiscardIndexes(CardMovementBatchContext batch, ProgramTriggerCandidate candidate)
    {
        if (batch.TurnNumber < 1 || batch.DiscardRecoveryPhase?.Kind == ActualDiscardRecoveryPhaseKind.Discard || batch.DiscardRecoveryPhase is { } phase && (!_coreActualDiscardRecoveryPhasesOperations.IsRecordedActualDiscardRecoveryPhase(phase) || phase.TurnNumber != batch.TurnNumber))
            return[];
        return batch.Movements.Select((move, index) => (Move: move, Index: index))
            .Where(entry => OutsideDiscardSource(entry.Move) is
                { OwnerSeat: { } owner, Zone: CardZoneKind.Hand or CardZoneKind.Equipment or CardZoneKind.Judgment } &&
                owner == candidate.OwnerSeat && _coreCardMovementJournalCardMovementsAccess._cardMovements.Contains(entry.Move))
            .Select(entry => entry.Index).ToArray();
    }

    private CardLocation? OutsideDiscardSource(CardMovementRecord movement) =>
        movement.To == CardLocation.DiscardPile && movement.From != movement.To
            ? movement.NativeDiscard?.From ?? _coreProgramDiscardOriginsOperations.GetProgramDiscardSource(movement)
            : null;

    internal DiscardRecoveryEntity[] OutsideDiscardEntries(CardMovementBatchContext batch, IReadOnlyList<int> indexes) =>
        indexes.Select(index => batch.Movements[index])
            .Select(move => new DiscardRecoveryEntity(move.CardId, move.Sequence, OutsideDiscardSource(move)!.Value))
            .ToArray();

    internal ProgramSkillWindowContext CreateOutsideDiscardContext(CardsMovedTriggerWindowFrame frame, ProgramTriggerCandidate candidate)
    {
        var indexes = MatchingOutsideDiscardIndexes(frame.Batch, candidate);
        if (indexes.Length == 0)
            throw new InvalidOperationException("An outside-discard context lost its real own discard material.");
        return new(SkillProgramTriggerWindow.DiscardPileReceived, frame.Id, candidate.OwnerSeat, SourceSeat: candidate.OwnerSeat, TargetSeat: candidate.OwnerSeat, OccurrenceIndex: candidate.OccurrenceIndex, Facts: _coreCardMovementProgramsOperations.CaptureCardsMovedTriggerFacts(_coreMatchParticipantsPlayersAccess._players[candidate.OwnerSeat], indexes.Length, new(CardLocation.DiscardPile, 0, 0), SkillProgramTriggerWindow.DiscardPileReceived, frame.Batch.MovementTiming), MovementBatch: frame.Batch, MovementIndex: indexes[0]);
    }

    internal bool ExactOutsidePhaseParent(ProgramTriggerCandidate candidate, ProgramSkillWindowContext context, out CardsMovedTriggerWindowFrame parent)
    {
        parent = _resolutionStackOperations._resolutionStack.OfType<CardsMovedTriggerWindowFrame>().LastOrDefault(w => w.Id == context.ParentFrameId)!;
        return parent is not null && parent.CandidateIndex >= 0 && parent.CandidateIndex < parent.Candidates.Count && parent.Candidates[parent.CandidateIndex] == candidate && context.MovementBatch is { } batch && batch.Id == parent.Batch.Id && batch.Movements.SequenceEqual(parent.Batch.Movements);
    }

    internal OutsidePhaseDiscardMaterial[] OutsidePhaseDiscardMaterials(int owner)
    {
        var result = new List<OutsidePhaseDiscardMaterial>();
        foreach (var target in _coreMatchParticipantsPlayersAccess._players.Where(p => p.IsAlive && p.Seat != owner))
            foreach (var zone in new[]
            {
                CardZoneKind.Hand,
                CardZoneKind.Equipment,
                CardZoneKind.Judgment
            }

            )
            {
                var from = new CardLocation(zone, target.Seat);
                var cards = _cardZonesOperations._cardZones.CardsAt(from);
                for (var slot = 0; slot < cards.Count; slot++)
                    if (!_coreForeignEquipmentDiscardPoliciesOperations.IsForeignEquipmentDiscardPrevented(owner, cards[slot], from, OwnedCardMoveIntent.Discard))
                        result.Add(new(cards[slot].Id, cards[slot].Kind, from, slot, cards[slot].IsGeneralWeapon));
            }

        return result.ToArray();
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeGainQualification, 1040)]
    internal bool CanRunOutsidePhaseDrawDiscardTrigger(ProgramTriggerCandidate candidate, SkillProgramTrigger trigger, ProgramSkillWindowContext context)
    {
        if (!trigger.Effects.Any(e => IsOutsidePhaseOperation(e.Op)))
            return true;
        if (_coreMatchOutcomeStatusWinnerAccess._winner != Winner.None || _coreMatchOutcomeStatusWinnerAccess._status == EngineStatus.Completed || !_coreMatchParticipantsPlayersAccess._players[candidate.OwnerSeat].IsAlive || !ExactOutsidePhaseParent(candidate, context, out var parent))
            return false;
        return trigger.Effects[0].Op == SkillProgramEffectOp.DrawAfterActualOutsideDraw ? context.Window == SkillProgramTriggerWindow.CardsGained && MatchingOutsideDrawIndexes(parent.Batch, candidate).Length == 1 : context.Window == SkillProgramTriggerWindow.DiscardPileReceived && MatchingOutsideDiscardIndexes(parent.Batch, candidate).Length > 0 && OutsidePhaseDiscardMaterials(candidate.OwnerSeat).Length > 0;
    }

    internal SkillProgramStepOutcome BeginOutsidePhaseDrawDiscard(ProgramSkillFrame supplied, SkillProgramEffectOp op)
    {
        var f = _coreProgramLifecycleOperations.GetActiveProgramFrame(supplied.Id);
        if (f.OutsidePhaseDrawDiscard is not null || !IsOutsidePhaseOperation(op))
            throw new InvalidOperationException("An outside-phase obligation cannot be issued twice.");
        if (_coreMatchOutcomeStatusWinnerAccess._winner != Winner.None || !_coreMatchParticipantsPlayersAccess._players[f.OwnerSeat].IsAlive || !_coreProgramLifecycleOperations.CanInvokeProgramSkill(f))
            return SkillProgramStepOutcome.Continue;
        var context = f.WindowContext ?? throw new InvalidOperationException("Outside-phase draw/discard needs its real movement parent.");
        var parent = _resolutionStackOperations._resolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(w => w.Id == context.ParentFrameId);
        var candidate = parent.Candidates[parent.CandidateIndex];
        var trigger = _coreProgramLifecycleOperations.GetProgramTrigger(f);
        if (!CoreGameEngineDamageTargetMountObserverRuntime.MountObserverCandidateMatches(f, candidate) || trigger.Effects[0].Op != op || !CanRunOutsidePhaseDrawDiscardTrigger(candidate, trigger, context))
            throw new InvalidOperationException("Outside-phase draw/discard lost its exact current movement candidate.");
        var draw = op == SkillProgramEffectOp.DrawAfterActualOutsideDraw;
        var indexes = draw ? MatchingOutsideDrawIndexes(parent.Batch, candidate) : MatchingOutsideDiscardIndexes(parent.Batch, candidate);
        var r = new ProgramOutsidePhaseDrawDiscardReceipt
        {
            InstructionIndex = f.InstructionIndex,
            Source = new(f.SkillId, CoreGameEngineProgramLifecycleRuntime.GetProgramBindingId(f), f.OwnerSeat, f.SkillInstanceId),
            GameplayHash = f.GameplayHash,
            Op = op,
            WindowFrameId = parent.Id,
            OriginalBatchId = parent.Batch.Id,
            OriginalMovementIndex = indexes[0],
            OriginalPhase = draw ? parent.Batch.NativeDrawInvocation!.Phase : parent.Batch.DiscardRecoveryPhase,
            OriginalDraw = draw ? parent.Batch.NativeDrawInvocation : null,
            OriginalDiscards = draw ? [] : OutsideDiscardEntries(parent.Batch, indexes),
            Stage = OutsidePhaseDrawDiscardStage.Choosing,
            EligibleTargets = draw ? _coreMatchParticipantsPlayersAccess._players.Where(p => p.IsAlive).Select(p => p.Seat).ToArray() : [],
            EligibleMaterials = draw ? [] : OutsidePhaseDiscardMaterials(f.OwnerSeat)
        };
        _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { OutsidePhaseDrawDiscard = r });
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new OutsidePhaseDrawDiscardStartedEvent(f.Id, r.Source, r.GameplayHash, op, r.WindowFrameId, r.OriginalBatchId, r.OriginalDraw?.InvocationId));
        PublishOutsidePhaseDrawDiscardChoice(f);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    internal IReadOnlyList<PromptChoice> OutsidePhaseDrawDiscardChoices(ProgramSkillFrame f)
    {
        var r = f.OutsidePhaseDrawDiscard!;
        var draw = r.Op == SkillProgramEffectOp.DrawAfterActualOutsideDraw;
        Dictionary<string, string> Parameters(string branch) => new()
        {
            ["program-action"] = "outside-phase-draw-discard",
            ["frame-id"] = f.Id.ToString(CultureInfo.InvariantCulture),
            ["branch"] = branch
        };
        if (draw)
            return Array.AsReadOnly(r.EligibleTargets.Select(seat => new PromptChoice(new($"outside-phase.{(f.Id)}.draw.{(seat)}"), $"令 {(_coreMatchParticipantsPlayersAccess._players[seat].Name)} 摸一张牌。", [], [seat], Parameters("draw-target"))).ToArray());
        return Array.AsReadOnly(r.EligibleMaterials.Select(m =>
        {
            var hidden = m.From.Zone == CardZoneKind.Hand;
            var parameters = Parameters("discard-card");
            parameters["card-owner-seat"] = m.From.OwnerSeat!.Value.ToString(CultureInfo.InvariantCulture);
            parameters["source-zone"] = m.From.Zone.ToString();
            parameters["slot-index"] = m.Slot.ToString(CultureInfo.InvariantCulture);
            return new PromptChoice(new($"outside-phase.{(f.Id)}.discard.{(m.From.OwnerSeat)}.{(m.From.Zone)}.{(m.Slot)}"), hidden ? $"弃置 {(_coreMatchParticipantsPlayersAccess._players[m.From.OwnerSeat.Value].Name)} 的第 {(m.Slot + 1)} 个暗置手牌牌位。" : $"弃置 {(_coreMatchParticipantsPlayersAccess._players[m.From.OwnerSeat.Value].Name)} 的【{(_coreAdvancedLifecycleOperations.GetAdvancedCard(m.CardId).DisplayName)}】。", hidden ? [] : [m.CardId], [m.From.OwnerSeat.Value], parameters);
        }).ToArray());
    }

    internal void PublishOutsidePhaseDrawDiscardChoice(ProgramSkillFrame f)
    {
        var choices = OutsidePhaseDrawDiscardChoices(f);
        var skill = _contentRegistryOperations._contentRegistry.GetSkill(f.SkillId);
        _corePendingDecisionPolicyPipelineOperations._pendingDecision = new(DecisionKind.ProgramTrigger, f.OwnerSeat, f.OutsidePhaseDrawDiscard!.Op == SkillProgramEffectOp.DrawAfterActualOutsideDraw ? "令一名角色摸一张牌。" : "弃置一名其他角色的一张牌。", choices.SelectMany(c => c.Cards).Distinct().ToArray(), choices.SelectMany(c => c.Targets).Distinct().ToArray(), f.OwnerSeat)
        {
            PromptId = _coreNativePromptBoundaryOperations.CreatePromptId(),
            IsPrivate = true,
            Choices = choices,
            SkillPrompt = new(f.SkillId, skill.Name, skill.Name, skill.Description)
        };
        _coreMatchOutcomeStatusWinnerAccess._status = _coreMatchParticipantsPlayersAccess._players[f.OwnerSeat].IsHuman ? EngineStatus.AwaitingHumanResponse : EngineStatus.Running;
    }

    [ProgramAnswer("outside-phase-draw-discard")]
    internal void ResolveOutsidePhaseDrawDiscardChoice(PromptChoice choice)
    {
        var f = _resolutionStackOperations._resolutionStack.LastOrDefault() as ProgramSkillFrame ?? throw new InvalidOperationException("Outside-phase choice lost its owner.");
        var r = f.OutsidePhaseDrawDiscard!;
        if (r.Stage != OutsidePhaseDrawDiscardStage.Choosing || !OutsidePhaseDrawDiscardChoices(f).Any(c => c.Id == choice.Id && c.Cards.SequenceEqual(choice.Cards) && c.Targets.SequenceEqual(choice.Targets) && c.Parameters.OrderBy(x => x.Key).SequenceEqual(choice.Parameters.OrderBy(x => x.Key))))
            throw new InvalidOperationException("Outside-phase choice changed its exact published opaque material or target.");
        _coreNativePromptBoundaryOperations.ClearPendingDecision();
        if (_coreMatchOutcomeStatusWinnerAccess._winner != Winner.None || !_coreMatchParticipantsPlayersAccess._players[f.OwnerSeat].IsAlive || !_coreProgramLifecycleOperations.CanInvokeProgramSkill(f))
        {
            _coreProgramLifecycleOperations.CancelProgramBindingAndCleanup(f, "卫戍在发行摸牌或弃牌前失去原技能资格。");
            return;
        }

        var draw = r.Op == SkillProgramEffectOp.DrawAfterActualOutsideDraw;
        var seat = choice.Targets.Single();
        if (!_coreMatchParticipantsPlayersAccess._players[seat].IsAlive)
        {
            _coreProgramLifecycleOperations.CancelProgramBindingAndCleanup(f, "卫戍的原目标已失效，未发行动作。");
            return;
        }

        OutsidePhaseDiscardMaterial? material = null;
        if (!draw)
        {
            material = r.EligibleMaterials.Single(m => m.From.OwnerSeat == seat && m.From.Zone.ToString() == choice.Parameters["source-zone"] && m.Slot.ToString(CultureInfo.InvariantCulture) == choice.Parameters["slot-index"]);
            if (!OutsidePhaseDiscardMaterials(f.OwnerSeat).Contains(material))
                throw new InvalidOperationException("Outside-phase discard must remove its original still-owned legal opaque slot.");
        }

        var before = OutsidePhaseMovementSequence;
        _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { OutsidePhaseDrawDiscard = r with { Stage = OutsidePhaseDrawDiscardStage.MovementChildren, MovementIssued = true, ParticipantSeat = seat, PaidMaterial = material, SequenceBefore = before, SequenceAfter = before }, PendingMovementContinuation = new(seat, 0, null) });
        if (draw)
        {
            var actual = _corePhysicalDrawFacadesOperations.DrawCards(_coreMatchParticipantsPlayersAccess._players[seat], 1, true, new(OutsidePhaseMovementReason(f, true)), r.Source).Count;
            var current = _coreProgramLifecycleOperations.GetActiveProgramFrame(f.Id);
            _coreRuntimeOperations.ReplaceRuntimeTop(current with { OutsidePhaseDrawDiscard = current.OutsidePhaseDrawDiscard!with { ActualCount = actual, SequenceAfter = OutsidePhaseMovementSequence } });
            RecordOutsidePhaseIssued(_coreProgramLifecycleOperations.GetActiveProgramFrame(f.Id));
        }
        else
        {
            var paid = material!;
            var reason = new CardMoveReason(OutsidePhaseMovementReason(f, false));
            _coreNativeLogicalDiscardsOperations.MoveProgramLogicalDiscard(f, f.OwnerSeat, [paid.CardId], reason, (batch, records) =>
            {
                if (records is not [var move] || !MatchesOutsideDiscardPayment(move, paid, reason, batch, before))
                    throw new InvalidOperationException("Outside-phase discard did not pay its single real frozen foreign card.");
                _characterBianFuRenOlOperations.RecordBianFuRenForeignDiscardProducer(move, f.OwnerSeat, f.Id);
                var current = _coreProgramLifecycleOperations.GetActiveProgramFrame(f.Id);
                _coreRuntimeOperations.ReplaceRuntimeTop(current with
                {
                    OutsidePhaseDrawDiscard = current.OutsidePhaseDrawDiscard! with
                    {
                        ActualCount = 1,
                        SequenceAfter = move.Sequence,
                        BatchId = batch,
                        PaidDiscardMovement = move
                    }
                });
                RecordOutsidePhaseIssued(_coreProgramLifecycleOperations.GetActiveProgramFrame(f.Id));
            });
        }

        _coreRuntimeOperations.AdvanceRuntimeProgram(f.Id);
    }

    internal void RecordOutsidePhaseIssued(ProgramSkillFrame f)
    {
        var r = f.OutsidePhaseDrawDiscard!;
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new OutsidePhaseDrawDiscardMovementIssuedEvent(f.Id, r.Op, r.ParticipantSeat!.Value, r.ActualCount, r.SequenceBefore, r.SequenceAfter, r.BatchId, r.PaidMaterial));
    }

    internal static bool MatchesOutsideDiscardPayment(CardMovementRecord move, OutsidePhaseDiscardMaterial material,
        CardMoveReason reason, long batchId, long sequenceBefore) =>
        batchId > 0 && move.BatchId == batchId && move.Sequence > sequenceBefore &&
        move.CardId == material.CardId && move.CardKind == material.PrintedKind &&
        move.From == material.From && move.To != move.From && move.Reason == reason;

    [ProgramContinuation(ProgramContinuationKind.Resume, 100)]
    internal bool ResumeOutsidePhaseDrawDiscard(long frameId)
    {
        if (_resolutionStackOperations._resolutionStack.LastOrDefault()is not ProgramSkillFrame f || f.Id != frameId || f.OutsidePhaseDrawDiscard is not { } r)
            return false;
        if (r.Stage == OutsidePhaseDrawDiscardStage.Choosing)
        {
            if (_corePendingDecisionPolicyPipelineOperations._pendingDecision is null)
                PublishOutsidePhaseDrawDiscardChoice(f);
            return true;
        }

        if (r.Stage == OutsidePhaseDrawDiscardStage.MovementChildren)
        {
            if (_coreRecoveryReplacementOperations.TryBeginQueuedRecoveryReplacement(frameId, PostEventContinuation.AwaitedProgramMovement) || _coreCharacterStateProgramsOperations.TryBeginCharacterStateProgramWindow(frameId, CharacterStateContinuation.Program) || _coreHpChangeProgramsOperations.TryBeginHpChangedProgramWindow(frameId, PostEventContinuation.AwaitedProgramMovement) || _coreCardMovementProgramsOperations.TryBeginCardsMovedProgramWindow(frameId) || _coreSkillOwnershipWindowsOperations.TryBeginAdvancedSkillsChanged(frameId))
                return true;
            _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { OutsidePhaseDrawDiscard = r with { Stage = OutsidePhaseDrawDiscardStage.Complete }, PendingMovementContinuation = null });
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new OutsidePhaseDrawDiscardCompletedEvent(f.Id, r.ActualCount));
        }

        _coreSkillProgramsOperations.FinishProgramSkill(f, true);
        return true;
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, 80)]
    internal bool ReturnOutsidePhaseDrawDiscardMovement(ProgramSkillFrame f)
    {
        if (f.OutsidePhaseDrawDiscard is not { MovementIssued: true, Stage: OutsidePhaseDrawDiscardStage.MovementChildren })
            return false;
        if (f.PendingMovementContinuation is null)
            throw new InvalidOperationException("Outside-phase child lost its owning movement return.");
        _coreRuntimeOperations.AdvanceRuntimeProgram(f.Id);
        return true;
    }
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, 600)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, 620)]
    internal bool CanContinueOutsidePhaseDrawDiscard(ProgramSkillFrame f) => f.OutsidePhaseDrawDiscard is { MovementIssued: true } && _coreOutsidePhaseDrawDiscardObserversOperations.Value.ValidOutsidePhaseDrawDiscardReceipt(f);
    [ProgramAiChoice(SkillProgramEffectOp.DrawAfterActualOutsideDraw, SkillProgramEffectOp.DiscardAfterActualOutsideDiscard)]
    internal PromptChoice SelectAiOutsidePhaseDrawDiscard(PendingDecision decision, ProgramSkillFrame f)
    {
        if (f.OutsidePhaseDrawDiscard!.Op == SkillProgramEffectOp.DrawAfterActualOutsideDraw)
            return decision.Choices.OrderByDescending(c => c.Targets.Single() == f.OwnerSeat).ThenBy(c => c.Targets.Single()).First();
        var(choice, thought) = _coreAiBrainsAiBrainsAccess._aiBrains[decision.PlayerSeat].ChooseOtherOwnedCardDiscard(_corePlayerViewProjectionOperations.CreateSnapshot(decision.PlayerSeat), decision.Choices, _contentRegistryOperations._contentRegistry.GetSkill(f.SkillId).Name, ++_coreAiDiagnosticsThoughtSequenceAccess._thoughtSequence);
        _coreNativeAiDecisionsOperations.AddThought(thought);
        return choice;
    }

    SkillProgramStepOutcome IOutsidePhaseDrawDiscardProgramHost.OutsidePhaseDrawDiscard(ProgramSkillFrame f, SkillProgramEffectOp op) => BeginOutsidePhaseDrawDiscard(f, op);
    [ProgramPipelineHook(ProgramPipelinePhase.CreateMovementContext, 4200)]
    internal ProgramSkillWindowContext? TryCreateOutsideDiscardContext(CardsMovedTriggerWindowFrame frame, ProgramTriggerCandidate candidate)
    {
        var trigger = _coreProgramLifecycleOperations.GetProgramTrigger2(candidate);
        var features = ProgramInstructionResolver.Default.Features(trigger);
        if (features.HasOperation(SkillProgramEffectOp.DiscardAfterActualOutsideDiscard))
            return CreateOutsideDiscardContext(frame, candidate);
        return null;
    }

    [ProgramPipelineHook(ProgramPipelinePhase.SelectLegacyMovementIndexes, 200)]
    internal int[]? SelectWindowIndexes_MatchingOutsideDrawIndexes(CardMovementBatchContext batch, ProgramTriggerCandidate candidate, SkillProgramTrigger trigger, CardLocation location)
    {
        var features = ProgramInstructionResolver.Default.Features(trigger);
        if (features.HasOperation(SkillProgramEffectOp.DrawAfterActualOutsideDraw))
            return MatchingOutsideDrawIndexes(batch, candidate);
        return null;
    }

    [ProgramPipelineHook(ProgramPipelinePhase.SelectLegacyDiscardIndexes, 400)]
    internal int[]? SelectWindowIndexes_MatchingOutsideDiscardIndexes(CardMovementBatchContext batch, ProgramTriggerCandidate candidate, SkillProgramTrigger trigger)
    {
        var features = ProgramInstructionResolver.Default.Features(trigger);
        if (features.HasOperation(SkillProgramEffectOp.DiscardAfterActualOutsideDiscard))
            return MatchingOutsideDiscardIndexes(batch, candidate);
        return null;
    }
}
