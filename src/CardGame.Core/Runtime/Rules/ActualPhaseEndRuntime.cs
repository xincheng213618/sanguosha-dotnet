namespace CardGame.Core;

// The actual phase producer remains the sole owner of pending progress. This
// runtime owns issuance, exact typed returns and final continuation selection.
[ProgramRuntimeModule,ProgramCapability]
internal sealed class ActualPhaseEndRuntime(IProgramRuntimeFrames frames, INativeFrameRoutingFacts nativeFrames,
    IProgramRuntimePrompts prompts, IProgramRuntimeEvents events, IProgramEventJournalQueries history,
    IMatchParticipantStateAccess participants, INativeFactDemand demand, IProgramTurnQueries turn,
    ICardMovementBatchQueue movementBatches, IProgramMovementWindows movementWindows,
    IProgramWindowCandidateQueries candidates, IProgramWindowCursors cursors, IProgramContentQueries content,
    IActualDiscardRecoveryPhaseQueries actualPhases, IActualDiscardRecoveryPhaseOperations phaseOperations,
    IProgramPhaseScheduleState schedule, RuntimeEntries.CoreGameEngineDeferredCardsEntries deposits,
    IActualPhaseEndFacts facts, IActualPhaseEndIssuedItems issuedItems, IActualPhaseEndNativeReturns native,
    IQuHuangPhaseEndQueries quHuang, IPlayDamageHandLimitPhaseEnd damageHandLimits,
    RuntimeEntries.DeferredRuntime<ProgramDrawDiscardWindowEntryRuntime> discardWindows,
    RuntimeEntries.DeferredRuntime<ProgramPhaseSchedulingRuntime> endingPhases)
    : IActualPhaseEndQueries, IActualPhaseEndOperations
{
    private readonly Dictionary<ActualDiscardRecoveryPhaseKey, List<ActualPhaseEndItem>> _playGiftsWithoutDamage = [];

    public bool Tracks => demand.RequiresFact(ProgramTrackedFact.ActualPhaseEnd);

    public void IssueAfterPhaseOwnerGift(ProgramSkillFrame frame, string endingBinding)
    {
        if (actualPhases.Current() is not { Kind: ActualDiscardRecoveryPhaseKind.Play } phase ||
            frame.WindowContext is not { Window: SkillProgramTriggerWindow.PlayPhaseStarting } context ||
            context.SourceSeat != phase.ActorSeat || context.OwnerSeat != frame.OwnerSeat || frame.OwnerSeat == phase.ActorSeat ||
            frames.ActiveProgram(frame.Id).InstructionIndex != frame.InstructionIndex ||
            frames.ParentOf(frame.Id) is not PlayPhaseStartingBoundaryFrame parent || parent.Id != context.ParentFrameId ||
            parent.OwnerSeat != phase.ActorSeat || parent.ScopedPlayPhase != phase)
            throw new InvalidOperationException("A Play-end consequence requires the original phase owner's committed Give.");

        if (facts.Winner != Winner.None || !participants.At(frame.OwnerSeat).IsAlive ||
            candidates.Capture(participants.At(phase.ActorSeat)).PlayPhaseDamageDealtByTurnOwner > 0)
            return;

        foreach (var expired in _playGiftsWithoutDamage.Keys.Where(key => key.TurnNumber < phase.TurnNumber).ToArray())
            _playGiftsWithoutDamage.Remove(expired);

        var program = content.Skill(frame.SkillId).Program!;
        var ending = program.Triggers.Single(trigger => trigger.Id == endingBinding);
        var candidate = new ProgramTriggerCandidate(frame.OwnerSeat, frame.SkillId, endingBinding,
            frame.SkillInstanceId, frame.GameplayHash, ending.Priority, 0);
        if (!_playGiftsWithoutDamage.TryGetValue(phase, out var items))
            _playGiftsWithoutDamage.Add(phase, items = []);
        if (items.Any(item => item.EntitlementId == frame.Id))
            throw new InvalidOperationException("A committed gift cannot issue the same Play-end consequence twice.");
        items.Add(new(candidate, frame.Id) { RetainAfterSkillLoss = true });
    }

    internal bool HasUndamagedPlayGifts(ActualDiscardRecoveryPhaseKey phase) => _playGiftsWithoutDamage.ContainsKey(phase);

    [ProgramRuleObserver(ProgramRulePhase.AfterEvent, 18003)]
    internal void ObservePhaseActorDamage(DamageAppliedEvent damage)
    {
        if (_playGiftsWithoutDamage.Count > 0 && damage is { SourceLess: false, Amount: > 0 } &&
            actualPhases.Current() is { Kind: ActualDiscardRecoveryPhaseKind.Play } phase && damage.SourceSeat == phase.ActorSeat)
            _playGiftsWithoutDamage.Remove(phase);
    }

    public void ConfirmActualDiscardPhaseExecution()
    {
        if (Tracks && actualPhases.Current() is { Kind: ActualDiscardRecoveryPhaseKind.Discard } phase &&
            !history.Complete().OfType<ActualDiscardPhaseExecutionConfirmedEvent>().Any(e => e.Phase == phase))
            events.AdvanceFact(new ActualDiscardPhaseExecutionConfirmedEvent(phase));
    }

    public bool TryBeginActualPhaseEnd(ActualDiscardRecoveryPhaseKind kind, ActualPhaseEndContinuation continuation,
        int delayedEffects = 0, bool afterNormalDrawProgramsCompleted = false,
        bool drawPhaseEndedProgramsCompleted = false, bool actualDrawCompletionCompleted = false,
        long? parentFrameId = null, IReadOnlyList<ProgramAdditionalEndingPhase>? additionalEndingPhases = null) =>
        TryBegin(kind, continuation, delayedEffects, afterNormalDrawProgramsCompleted,
            drawPhaseEndedProgramsCompleted, actualDrawCompletionCompleted, parentFrameId,
            additionalEndingPhases: additionalEndingPhases);

    internal bool TryBeginAfterAutomaticDiscard(int ownerSeat, IReadOnlyList<CardMovementBatchContext> paidBatches)
    {
        if (!Tracks || paidBatches.Count == 0 ||
            actualPhases.Current() is not { Kind: ActualDiscardRecoveryPhaseKind.Discard } phase ||
            phase.ActorSeat != ownerSeat || phase.TurnNumber != turn.TurnNumber ||
            phase.ActualTurnOwnerSeat != turn.TurnOwnerSeat)
            return false;
        ConfirmActualDiscardPhaseExecution();
        return TryBegin(ActualDiscardRecoveryPhaseKind.Discard, ActualPhaseEndContinuation.Discard,
            automaticDiscardBatches: Array.AsReadOnly(paidBatches.Select(batch => batch.Id).ToArray()));
    }

    private bool TryBegin(ActualDiscardRecoveryPhaseKind kind, ActualPhaseEndContinuation continuation,
        int delayedEffects = 0, bool afterNormalDrawProgramsCompleted = false,
        bool drawPhaseEndedProgramsCompleted = false, bool actualDrawCompletionCompleted = false,
        long? parentFrameId = null, IReadOnlyList<long>? automaticDiscardBatches = null,
        IReadOnlyList<ProgramAdditionalEndingPhase>? additionalEndingPhases = null)
    {
        if (!Tracks || actualPhases.Current() is not { } phase || phase.Kind != kind ||
            phase.TurnNumber != turn.TurnNumber || phase.ActualTurnOwnerSeat != turn.TurnOwnerSeat ||
            history.Complete().OfType<ActualPhaseEndedEvent>().Any(e => e.Phase == phase) ||
            kind == ActualDiscardRecoveryPhaseKind.Discard &&
                !history.Complete().OfType<ActualDiscardPhaseExecutionConfirmedEvent>().Any(e => e.Phase == phase)) return false;
        if (prompts.Current is not null || (parentFrameId is null ? nativeFrames.FrameCount != 0 :
                frames.Top is not DrawPhaseObligationFrame draw || draw.Id != parentFrameId ||
                draw.Stage != DrawPhaseObligationStage.ConsumeMarker || draw.Skipped || draw.DiscardRecoveryPhase != phase))
            throw new InvalidOperationException("An actual phase end lost its clean native producer boundary.");
        var frame = new ActualPhaseEndFrame(frames.NextId(), phase, continuation,
            Array.AsReadOnly(Array.Empty<ActualPhaseEndItem>()), automaticDiscardBatches ??
                Array.AsReadOnly(InheritableMovementBatchIds(parentFrameId).ToArray()),
            DelayedEffects: delayedEffects, AfterNormalDrawProgramsCompleted: afterNormalDrawProgramsCompleted,
            DrawPhaseEndedProgramsCompleted: drawPhaseEndedProgramsCompleted,
            ActualDrawCompletionCompleted: actualDrawCompletionCompleted, ParentFrameId: parentFrameId)
        {
            PendingDiscardPhaseEndedWindow = automaticDiscardBatches is not null,
            AdditionalEndingPhases = additionalEndingPhases
        };
        frames.Push(frame); frames.Advance(frame.Id); return true;
    }

    [NativeFrameAutomaticStep(NativeFrameAutomaticPhase.AfterOpening, 160, NativeFrameAutomaticPending.RequireNoneAfterFrame, NativeFrameAutomaticPublish.AfterAdvance)]
    [NativeFrameRoute(typeof(ActualPhaseEndFrame), 370)]
    internal void ContinueActualPhaseEnd(long frameId)
    {
        if (frames.Top is not ActualPhaseEndFrame frame || frame.Id != frameId ||
            frame.ActiveWindowFrameId is not null || prompts.Current is not null)
            throw new InvalidOperationException("An actual phase end cannot advance before its exact child returns.");
        if (!frame.ItemsCaptured)
        {
            if (movementWindows.Begin(frame.Id)) return;
            if (frame.PendingDiscardPhaseEndedWindow)
            {
                frames.ReplaceTop(frame = frame with { PendingDiscardPhaseEndedWindow = false });
                if (facts.Winner == Winner.None &&
                    discardWindows.Value.TryBeginDiscardPhaseEnded(participants.At(frame.Phase.ActorSeat), frame.Id))
                    return;
                frames.ReplaceTop(frame = InheritRemainingPhaseMovements(frame));
                if (movementWindows.Begin(frame.Id)) return;
            }
            // Drain this phase's removals before capturing end items. The original deposit
            // has already been retired if a movement observer returns to this boundary.
            if (frame.Phase.Kind == ActualDiscardRecoveryPhaseKind.Play && deposits.DiscardPlayDeposits(frame.Phase))
            {
                frames.ReplaceTop(frame = InheritRemainingPhaseMovements(frame));
                if (movementWindows.Begin(frame.Id)) return;
            }
            events.AdvanceFact(new ActualPhaseEndingEvent(frame.Id, frame.Phase));
            var playGifts = _playGiftsWithoutDamage.Remove(frame.Phase, out var pending) ? pending : [];
            var items = Array.AsReadOnly(damageHandLimits.CollectRecovery(frame.Phase).Concat(playGifts).Concat(issuedItems.Qingya(frame.Phase)).Concat(quHuang.CollectNishouPhaseEndCandidates(frame.Phase))
                .Concat(issuedItems.MouSimaShi(frame.Phase)).Concat(issuedItems.ShiHuangZu(frame.Phase))
                .Concat(issuedItems.ShiLuYuSheng(frame.Phase)).ToArray());
            frames.ReplaceTop(frame with { Items = items, ItemsCaptured = true });
            frame = (ActualPhaseEndFrame)frames.Top!;
        }
        var withLateNishou = AppendNishouLatePhaseItems(frame);
        if (!ReferenceEquals(withLateNishou, frame)) frames.ReplaceTop(frame = withLateNishou);
        if (frame.ItemIndex >= frame.Items.Count)
        {
            events.AdvanceFact(new ActualPhaseEndedEvent(frame.Id, frame.Phase));
            frames.Pop(frame.Id, ResolutionFrameKind.ActualPhaseEnd);
            ReturnActualPhaseEnd(frame); return;
        }
        var item = frame.Items[frame.ItemIndex];
        var context = new ActualPhaseEndContext(frame.Phase, item.EntitlementId, frame.Id);
        var window = new ProgramLifecycleTriggerWindowFrame(frames.NextId(), frame.Phase.ActorSeat,
            SkillProgramTriggerWindow.ActualPhaseEnded, Array.AsReadOnly(new[] { item.Candidate }),
            ProgramLifecycleContinuation.ResumeActualPhaseEnd, candidates.Capture(participants.Players[item.Candidate.OwnerSeat]))
        { ActualPhaseEnd = context };
        if (item.RetainAfterSkillLoss)
            window = window with { InvocationAuthorizations = [new(window.Id, frame.Id, window.Window, item.Candidate)] };
        frames.ReplaceTop(frame with { ActiveWindowFrameId = window.Id });
        frames.Push(window); frames.Advance(window.Id);
    }

    [ProgramTriggerProof(ProgramTriggerProofPhase.NativeWindow, 10, SkillProgramTriggerWindow.ActualPhaseEnded)]
    public bool IsExactActualPhaseEndCandidate(ProgramTriggerCandidate candidate, ProgramSkillWindowContext context)
    {
        if (context.Window != SkillProgramTriggerWindow.ActualPhaseEnded || context.ActualPhaseEnd is not { } issued ||
            frames.OfType<ProgramLifecycleTriggerWindowFrame>().LastOrDefault() is not { } window ||
            window.Id != context.ParentFrameId || window.Window != context.Window || window.ActualPhaseEnd != issued ||
            window.Continuation != ProgramLifecycleContinuation.ResumeActualPhaseEnd || window.Candidates.Count != 1 ||
            window.CandidateIndex != 0 || window.Candidates[0] != candidate || context.OwnerSeat != candidate.OwnerSeat ||
            frames.OfType<ActualPhaseEndFrame>().LastOrDefault() is not { } parent ||
            parent.Id != issued.BoundaryFrameId || parent.ActiveWindowFrameId != window.Id || parent.Phase != issued.Phase ||
            !parent.ItemsCaptured || parent.ItemIndex < 0 || parent.ItemIndex >= parent.Items.Count ||
            parent.Items[parent.ItemIndex].Candidate != candidate || parent.Items[parent.ItemIndex].EntitlementId != issued.EntitlementId ||
            parent.Phase.TurnNumber != turn.TurnNumber || parent.Phase.ActualTurnOwnerSeat != turn.TurnOwnerSeat) return false;
        var wi = FindFrameIndex(window.Id);
        return wi > 0 && nativeFrames.FrameAt(wi - 1).Id == parent.Id;
    }

    public void ReturnActualPhaseEndWindow(ProgramLifecycleTriggerWindowFrame window)
    {
        if (frames.Top is not ActualPhaseEndFrame parent ||
            parent.ActiveWindowFrameId != window.Id || window.ActualPhaseEnd is not { } context ||
            context.BoundaryFrameId != parent.Id || context.Phase != parent.Phase ||
            window.CandidateIndex != 1 || window.Candidates.Count != 1 ||
            parent.ItemIndex >= parent.Items.Count || parent.Items[parent.ItemIndex].Candidate != window.Candidates[0] ||
            parent.Items[parent.ItemIndex].EntitlementId != context.EntitlementId)
            throw new InvalidOperationException("An actual phase item lost its exact mother-frame return.");
        events.AdvanceFact(new ActualPhaseEndItemResolvedEvent(parent.Id, parent.Phase,
            context.EntitlementId, window.Candidates[0].OwnerSeat));
        frames.ReplaceTop(parent with { ItemIndex = parent.ItemIndex + 1, ActiveWindowFrameId = null });
        frames.Advance(parent.Id);
    }

    public void ReturnDiscardPhaseEndedWindow(ProgramLifecycleTriggerWindowFrame window)
    {
        if (frames.Top is not ActualPhaseEndFrame parent || parent.Id != window.ResumeDiscardActualPhaseEndFrameId ||
            parent.ActiveWindowFrameId != window.Id || parent.Phase.Kind != ActualDiscardRecoveryPhaseKind.Discard ||
            parent.Phase.ActorSeat != window.OwnerSeat || parent.Phase != actualPhases.Current() ||
            parent.ItemsCaptured || parent.PendingDiscardPhaseEndedWindow ||
            window.Window != SkillProgramTriggerWindow.DiscardPhaseEnded ||
            window.CandidateIndex != window.Candidates.Count)
            throw new InvalidOperationException("Discard phase ended lost its original actual phase return.");
        frames.ReplaceTop(InheritRemainingPhaseMovements(parent with { ActiveWindowFrameId = null }));
        frames.Advance(parent.Id);
    }

    [ProgramWindowReturn(SkillProgramTriggerWindow.ActualPhaseEnded)]
    internal void ReturnActualPhaseEndedBinding(ProgramSkillFrame frame, bool completed)
    {
        var context = frame.WindowContext ?? throw new InvalidOperationException("Actual phase binding lost its context.");
        if (frames.Top is not ProgramLifecycleTriggerWindowFrame parent ||
            parent.Id != context.ParentFrameId || parent.CandidateIndex != 0 || parent.Candidates.Count != 1 ||
            !RuntimeSkills.RuntimeRules_Core_DamageTargetMountObserver.MountObserverCandidateMatches(frame, parent.Candidates[0]) ||
            !IsExactActualPhaseEndCandidate(parent.Candidates[0], context))
            throw new InvalidOperationException("An actual phase binding lost its current issued item.");
        cursors.AdvanceProgramLifecycleCursor(parent); frames.Advance(parent.Id);
    }

    private void ReturnActualPhaseEnd(ActualPhaseEndFrame frame)
    {
        if (frame.Continuation != ActualPhaseEndContinuation.OwnedDraw &&
            (facts.Winner != Winner.None || !participants.Players[frame.Phase.ActorSeat].IsAlive))
        {
            if (frame.Continuation == ActualPhaseEndContinuation.Play)
            { native.CompletePlayPhaseAfterProgramWindow(); return; }
            if (schedule.Current is not null && native.ResumeScheduledProgramPhase()) return;
            if (facts.Winner != Winner.None) { native.AdvanceRulesAndPublishState(); return; }
            // Death during the issued phase-ending use finishes the actual turn;
            // it does not manufacture a Draw, Play or Ending phase for its corpse.
            phaseOperations.Clear();
            native.FinalizeEndTurn(frame.Phase.ActualTurnOwnerSeat); return;
        }
        switch (frame.Continuation)
        {
            case ActualPhaseEndContinuation.Preparation:
                native.BeginTurnStartAfterProgramLifecycle(frame.Phase.ActorSeat); break;
            case ActualPhaseEndContinuation.Judgment:
                native.CompleteTurnStart(frame.Phase.ActorSeat, frame.DelayedEffects); break;
            case ActualPhaseEndContinuation.Draw:
                native.CompleteTurnStartAfterDraw(frame.Phase.ActorSeat, frame.DelayedEffects,
                    frame.AfterNormalDrawProgramsCompleted, frame.DrawPhaseEndedProgramsCompleted, frame.ActualDrawCompletionCompleted); break;
            case ActualPhaseEndContinuation.Play:
                native.CompletePlayPhaseAfterProgramWindow(); break;
            case ActualPhaseEndContinuation.Discard:
                native.EndTurn(); break;
            case ActualPhaseEndContinuation.Ending:
                if (!endingPhases.Value.TryBeginAdditionalEndingPhases(frame))
                    native.FinalizeEndTurn(frame.Phase.ActorSeat);
                break;
            case ActualPhaseEndContinuation.OwnedDraw:
                if (frames.Top is not DrawPhaseObligationFrame draw || draw.Id != frame.ParentFrameId ||
                    draw.DiscardRecoveryPhase != frame.Phase || draw.Stage != DrawPhaseObligationStage.ConsumeMarker)
                    throw new InvalidOperationException("Actual Draw end lost its owning phase producer.");
                frames.Advance(draw.Id); break;
            default: throw new InvalidOperationException("Unknown actual phase continuation.");
        }
    }

    private ActualPhaseEndFrame AppendNishouLatePhaseItems(ActualPhaseEndFrame frame)
    {
        if (!quHuang.HasCapability || !frame.ItemsCaptured) return frame;
        var extra = quHuang.CollectNishouPhaseEndCandidates(frame.Phase).Where(i => !frame.Items.Any(old => old.EntitlementId == i.EntitlementId)).ToArray();
        return extra.Length == 0 ? frame : frame with { Items = Array.AsReadOnly(frame.Items.Concat(extra).ToArray()) };
    }

    private int FindFrameIndex(long id)
    {
        for (var index = 0; index < nativeFrames.FrameCount; index++)
            if (nativeFrames.FrameAt(index).Id == id) return index;
        return -1;
    }

    private IEnumerable<CardMovementBatchContext> PendingBatches()
    {
        for (var index = 0; index < movementBatches.PendingBatchCount; index++)
            yield return movementBatches.PendingBatchAt(index);
    }

    private IEnumerable<long> InheritableMovementBatchIds(long? parentFrameId) =>
        PendingBatches().Where(batch => batch.TurnNumber == turn.TurnNumber && batch.AwaitingProgramFrameId is null &&
            (batch.ParentFrameId is not { } parent || parent == parentFrameId || frames.Find(parent) is null))
            .Select(batch => batch.Id);

    private ActualPhaseEndFrame InheritRemainingPhaseMovements(ActualPhaseEndFrame frame) =>
        frame with { InheritedMovementBatchIds = Array.AsReadOnly(frame.InheritedMovementBatchIds
            .Concat(InheritableMovementBatchIds(frame.Id)).Distinct().ToArray()) };
}
