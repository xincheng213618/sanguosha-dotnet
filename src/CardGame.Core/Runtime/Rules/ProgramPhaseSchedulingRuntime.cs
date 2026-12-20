namespace CardGame.Core;

/// <summary>
/// Detaches an issued program and its exact parent while an inserted phase runs,
/// then restores that same paid continuation. The existing schedule is the only
/// pending state; native phase producers retain their own effects and receipts.
/// </summary>
[ProgramRuntimeModule, ProgramCapability]
internal sealed class ProgramPhaseSchedulingRuntime(IProgramRuntimeFrames frames, IProgramRuntimeEvents events,
    IProgramWindowCursors cursors, IProgramTurnQueries turn, IProgramPhaseQueries phaseQueries, ISelectionParticipantQueries participants,
    IProgramPhaseSchedulingFacts facts, IProgramPhaseScheduleState state, IProgramPhaseNativeEntries entries,
    IProgramPhaseNativeReturns returns, IProgramPhasePipelineHooks hooks,
    IActualDiscardRecoveryPhaseQueries actualPhases, IActualDiscardRecoveryPhaseOperations phaseOperations,
    IActualPhaseHistoryQueries phaseHistory,
    RuntimeEntries.DeferredRuntime<OwnedDrawPhaseRuntime> drawPhases)
    : IProgramEndingPhaseReplay, IProgramAdditionalEndingPhaseSchedule, IProgramScheduledPlayStartQueries
{
    public bool IsOwnTurnStartPlayStarting(ProgramTriggerCandidate candidate, ProgramSkillWindowContext context)
    {
        var owner = candidate.OwnerSeat;
        if (facts.Winner != Winner.None || owner != turn.CurrentSeat || owner != turn.TurnOwnerSeat ||
            phaseQueries.Phase != TurnPhase.Play ||
            context is not { Window: SkillProgramTriggerWindow.PlayPhaseStarting } || context.OwnerSeat != owner ||
            context.SourceSeat != owner || context.TargetSeat != owner || context.OccurrenceIndex != candidate.OccurrenceIndex ||
            state.Current is not { Phase: TurnPhase.Play, Continuation: SkillProgramPhaseContinuation.BeforeNormalPreparation,
                Frame: var origin, ParentFrame: { Window: SkillProgramTriggerWindow.TurnStartBeforeNormalFlow } originalWindow,
                StartedOwnTurnPlayPhase: { Kind: ActualDiscardRecoveryPhaseKind.Play } phase } ||
            origin.OwnerSeat != owner || originalWindow.OwnerSeat != owner || origin.SkillId != candidate.SkillId ||
            origin.SkillInstanceId != candidate.SkillInstanceId || origin.GameplayHash != candidate.GameplayHash ||
            origin.WindowContext is not { Window: SkillProgramTriggerWindow.TurnStartBeforeNormalFlow } originalContext ||
            originalContext.ParentFrameId != originalWindow.Id || originalContext.OwnerSeat != owner ||
            phase.TurnNumber != turn.TurnNumber || phase.ActualTurnOwnerSeat != owner || phase.ActorSeat != owner ||
            phase != actualPhases.Current() || !actualPhases.IsRecorded(phase))
            return false;

        return frames.Find(context.ParentFrameId) is PlayPhaseStartingBoundaryFrame boundary &&
            boundary.OwnerSeat == owner && (boundary.ScopedPlayPhase is null || boundary.ScopedPlayPhase == phase) &&
            (uint)boundary.ItemIndex < (uint)boundary.Items.Count && boundary.Items[boundary.ItemIndex].Candidate == candidate;
    }

    public void Queue(ProgramSkillFrame frame, IReadOnlyList<TurnPhase> phases)
    {
        if (frames.Top != frame || frames.ParentOf(frame.Id) is not TurnEndingBoundaryFrame parent ||
            frames.ParentOf(parent.Id) is not null || !MatchesEndingBinding(frame, parent) ||
            actualPhases.Current() is not { Kind: ActualDiscardRecoveryPhaseKind.Ending } ending ||
            ending.TurnNumber != turn.TurnNumber || ending.ActualTurnOwnerSeat != turn.TurnOwnerSeat ||
            ending.ActorSeat != parent.OwnerSeat ||
            phases is not ([TurnPhase.Draw] or [TurnPhase.Play] or [TurnPhase.Draw, TurnPhase.Play]))
            throw new InvalidOperationException("An additional phase grant requires the owner's accepted original Ending binding.");

        var issued = parent.AdditionalPhases ?? [];
        frames.Replace(parent.Id, parent with
        {
            AdditionalPhases = Array.AsReadOnly(issued.Concat(phases.Select(phase =>
                new ProgramAdditionalEndingPhase(frame, phase))).ToArray())
        });
    }

    internal bool TryBeginAdditionalEndingPhases(ActualPhaseEndFrame finishedEnding)
    {
        if (finishedEnding.AdditionalEndingPhases is not { Count: > 0 } phases)
            return false;
        var ending = finishedEnding.Phase;
        if (finishedEnding.Continuation != ActualPhaseEndContinuation.Ending ||
            ending.Kind != ActualDiscardRecoveryPhaseKind.Ending || actualPhases.Current() != ending ||
            ending.TurnNumber != turn.TurnNumber || ending.ActorSeat != turn.CurrentSeat ||
            ending.ActualTurnOwnerSeat != turn.TurnOwnerSeat || frames.Top is not null || state.Current is not null)
            throw new InvalidOperationException("Additional phases lost their completed original Ending.");

        StartAdditionalEndingPhase(new(ending, phases, 0, 0, phaseQueries.Phase, state.DelayedEffects));
        return true;
    }

    private void StartAdditionalEndingPhase(ProgramAdditionalEndingPhaseReturn issued)
    {
        phaseOperations.Clear();
        var ending = issued.Ending;
        if (facts.Winner != Winner.None)
        {
            RestoreAdditionalEndingPhase(issued);
            returns.PublishState();
            return;
        }
        if (issued.Index == issued.Phases.Count || !participants.IsAlive(ending.ActorSeat))
        {
            RestoreAdditionalEndingPhase(issued);
            returns.FinalizeEndTurn(ending.ActorSeat);
            return;
        }

        var grant = issued.Phases[issued.Index];
        if (grant.Source.OwnerSeat != ending.ActorSeat || grant.Source.TriggerId is null ||
            grant.Source.WindowContext is not { Window: SkillProgramTriggerWindow.TurnEnding } ||
            grant.Phase is not (TurnPhase.Draw or TurnPhase.Play))
            throw new InvalidOperationException("An additional phase lost its issued original owner and phase.");
        state.Current = new ProgramPhaseSchedule(grant.Source, null, grant.Phase,
            SkillProgramPhaseContinuation.DuringActualTurnEnding)
        {
            AdditionalEndingReturn = issued with { OccurrenceId = frames.NextId() }
        };
        RecordAdditionalPhase(grant.Source, grant.Phase, started: true);
        state.DelayedEffects = 0;
        if (grant.Phase == TurnPhase.Draw)
        {
            state.RestorePhase(TurnPhase.Draw);
            if (!drawPhases.Value.TryBeginScheduledDraw(ending.ActorSeat))
                throw new InvalidOperationException("An additional Ending Draw must use the native Draw producer.");
        }
        else
            entries.EnterPlayPhase(ending.ActorSeat);
    }

    private bool ReturnAdditionalEndingPhase(ProgramPhaseSchedule schedule, ProgramAdditionalEndingPhaseReturn issued)
    {
        if (frames.Top is not null || schedule.EndingReturn is not null || schedule.SuspendedSchedule is not null ||
            schedule.ParentFrame is not null || schedule.Continuation != SkillProgramPhaseContinuation.DuringActualTurnEnding ||
            issued.Ending.Kind != ActualDiscardRecoveryPhaseKind.Ending || issued.Ending.TurnNumber != turn.TurnNumber ||
            issued.Ending.ActorSeat != turn.CurrentSeat || issued.Ending.ActualTurnOwnerSeat != turn.TurnOwnerSeat ||
            (uint)issued.Index >= (uint)issued.Phases.Count ||
            issued.Phases[issued.Index] is not { } phase || phase.Source != schedule.Frame || phase.Phase != schedule.Phase)
            throw new InvalidOperationException("An additional phase lost its original Ending return and issuance.");
        state.Current = null;
        RecordAdditionalPhase(schedule.Frame, schedule.Phase, started: false);
        StartAdditionalEndingPhase(issued with { Index = issued.Index + 1 });
        return true;
    }

    private void RestoreAdditionalEndingPhase(ProgramAdditionalEndingPhaseReturn issued)
    {
        state.DelayedEffects = issued.DelayedEffects;
        state.RestorePhase(issued.PreviousPhase);
    }

    private void RecordAdditionalPhase(ProgramSkillFrame source, TurnPhase phase, bool started) =>
        events.AdvanceFact(new ProgramPhaseScheduledEvent(source.Id, source.SkillId, source.TriggerId!, source.OwnerSeat,
            phase, started) { AdditionalEndingPhase = true });

    public bool Start(ProgramSkillFrame frame, ActualDiscardRecoveryPhaseKind kind)
    {
        var phase = CoarseReplayPhase(kind);
        if (phase is null || state.Current is not null || facts.Winner != Winner.None ||
            frames.Top != frame || !participants.IsAlive(frame.OwnerSeat) ||
            frames.ParentOf(frame.Id) is not TurnEndingBoundaryFrame parent || frames.ParentOf(parent.Id) is not null ||
            !MatchesEndingBinding(frame, parent) ||
            actualPhases.Current() is not { Kind: ActualDiscardRecoveryPhaseKind.Ending } ending ||
            ending.TurnNumber != turn.TurnNumber || ending.ActorSeat != frame.OwnerSeat ||
            ending.ActualTurnOwnerSeat != turn.TurnOwnerSeat || !actualPhases.IsRecorded(ending) ||
            phaseHistory.CountPhases(turn.TurnNumber, turn.TurnOwnerSeat, frame.OwnerSeat, kind,
                ActualPhaseHistoryOutcome.Skipped, long.MaxValue) == 0)
            return false;

        var replay = new ProgramEndingPhaseReturn(parent, phaseQueries.Phase, kind, state.DelayedEffects);
        frames.Pop(frame.Id, ResolutionFrameKind.ProgramSkill);
        frames.Pop(parent.Id, ResolutionFrameKind.TurnEndingBoundary);
        state.Current = new ProgramPhaseSchedule(frame, null, phase.Value, SkillProgramPhaseContinuation.DuringActualTurnEnding)
        {
            EndingReturn = replay,
            DiscardRecoveryReturnPhase = ending
        };
        state.DelayedEffects = 0;
        events.AdvanceFact(new ProgramPhaseScheduledEvent(
            frame.Id, frame.SkillId, frame.TriggerId!, frame.OwnerSeat, phase.Value, Started: true)
        { RepeatedPhase = kind });
        switch (kind)
        {
            case ActualDiscardRecoveryPhaseKind.Judgment:
                state.RestorePhase(phase.Value);
                entries.EnterRepeatedJudgmentPhase(frame.OwnerSeat);
                break;
            case ActualDiscardRecoveryPhaseKind.Draw:
                state.RestorePhase(phase.Value);
                if (!drawPhases.Value.TryBeginScheduledDraw(frame.OwnerSeat) &&
                    !entries.TryBeginDrawPhaseProgramWindow(frame.OwnerSeat))
                {
                    drawPhases.Value.ResolveDrawWithoutAttempt(frame.OwnerSeat);
                    entries.CompleteTurnStartAfterDraw(frame.OwnerSeat);
                }
                break;
            case ActualDiscardRecoveryPhaseKind.Play:
                entries.EnterPlayPhase(frame.OwnerSeat);
                break;
            case ActualDiscardRecoveryPhaseKind.Discard:
                entries.EnterRepeatedDiscardPhase(frame.OwnerSeat);
                break;
        }
        return true;
    }

    private static TurnPhase? CoarseReplayPhase(ActualDiscardRecoveryPhaseKind kind) => kind switch
    {
        ActualDiscardRecoveryPhaseKind.Judgment or ActualDiscardRecoveryPhaseKind.Draw => TurnPhase.Draw,
        ActualDiscardRecoveryPhaseKind.Play => TurnPhase.Play,
        ActualDiscardRecoveryPhaseKind.Discard => TurnPhase.Discard,
        _ => null
    };

    private bool MatchesEndingBinding(ProgramSkillFrame frame, TurnEndingBoundaryFrame parent)
    {
        if (parent.OwnerSeat != frame.OwnerSeat || parent.TurnNumber != turn.TurnNumber ||
            parent.OwnerSeat != turn.CurrentSeat || parent.OwnerSeat != turn.TurnOwnerSeat ||
            frame.WindowContext is not { Window: SkillProgramTriggerWindow.TurnEnding } context ||
            context.ParentFrameId != parent.Id || context.OwnerSeat != parent.OwnerSeat ||
            context.SourceSeat != parent.OwnerSeat || context.TargetSeat != parent.OwnerSeat ||
            (uint)parent.ItemIndex >= (uint)parent.Items.Count ||
            parent.Items[parent.ItemIndex] is not { Kind: TurnEndingBoundaryItemKind.Program, Candidate: { } candidate })
            return false;
        return candidate == new ProgramTriggerCandidate(frame.OwnerSeat, frame.SkillId, frame.TriggerId!,
            frame.SkillInstanceId, frame.GameplayHash, parent.Items[parent.ItemIndex].Priority, context.OccurrenceIndex);
    }

    private bool ReturnEndingPhaseReplay(ProgramPhaseSchedule schedule, ProgramEndingPhaseReturn replay)
    {
        if (schedule.ParentFrame is not null || schedule.AfterTurnEndedReturn is not null ||
            schedule.SuspendedSchedule is not null ||
            schedule.Continuation != SkillProgramPhaseContinuation.DuringActualTurnEnding ||
            schedule.Phase != CoarseReplayPhase(replay.PhaseKind) ||
            schedule.DiscardRecoveryReturnPhase is not { Kind: ActualDiscardRecoveryPhaseKind.Ending } ||
            frames.Top is not null || !MatchesEndingBinding(schedule.Frame, replay.Parent))
            throw new InvalidOperationException("The repeated phase lost its original ending boundary and program.");

        state.Current = null;
        state.DelayedEffects = replay.DelayedEffects;
        state.RestorePhase(replay.PreviousPhase);
        events.AdvanceFact(new ProgramPhaseScheduledEvent(schedule.Frame.Id, schedule.Frame.SkillId,
            schedule.Frame.TriggerId!, schedule.Frame.OwnerSeat, schedule.Phase, Started: false)
        { RepeatedPhase = replay.PhaseKind });
        phaseOperations.Restore(schedule);
        frames.Push(replay.Parent);
        frames.Push(schedule.Frame);
        frames.AdvanceProgram(schedule.Frame.Id);
        return true;
    }

    internal SkillProgramStepOutcome ScheduleProgramPhase(ProgramSkillFrame frame, TurnPhase phase,
        SkillProgramPhaseContinuation continuation, int? beneficiarySeat = null)
    {
        var playEndingGrant = frame.WindowContext?.Window == SkillProgramTriggerWindow.PlayEnding;
        var suspended = state.Current;
        if (phase is not (TurnPhase.Play or TurnPhase.Draw) || continuation != SkillProgramPhaseContinuation.BeforeNormalPreparation ||
            frame.WindowContext is not { } context ||
            context.Window is not (SkillProgramTriggerWindow.TurnStartBeforeNormalFlow or SkillProgramTriggerWindow.PlayEnding) ||
            context.OwnerSeat != frame.OwnerSeat || suspended is not null && (!playEndingGrant || suspended.Phase != TurnPhase.Play) ||
            frames.ActiveProgram(frame.Id) != frame ||
            playEndingGrant && (phase != TurnPhase.Play || phaseQueries.Phase != TurnPhase.Play || beneficiarySeat is null))
            throw new InvalidOperationException("The configured phase insertion does not match a clean turn-start or play-ending boundary.");
        // A play-ending grant belongs to the living current turn player; a
        // turn-start insertion keeps inserting for the program owner itself.
        var beneficiary = playEndingGrant ? beneficiarySeat!.Value : frame.OwnerSeat;
        if (playEndingGrant && (beneficiary != turn.CurrentSeat || !participants.IsAlive(beneficiary)))
            throw new InvalidOperationException("A play-ending phase insertion requires the living current turn player.");

        if (frames.ParentOf(frame.Id) is not ProgramLifecycleTriggerWindowFrame parent ||
            parent.Id != context.ParentFrameId || parent.Window != context.Window)
            throw new InvalidOperationException("The inserted phase lost its lifecycle parent window.");
        var returnPhase = actualPhases.Current();
        if (playEndingGrant &&
            (parent.Continuation != ProgramLifecycleContinuation.CompletePlayPhase || parent.OwnerSeat != beneficiary ||
             frames.ParentOf(parent.Id) is not null ||
             suspended?.IsPartOfEndingPhaseInsertion == true && returnPhase is null ||
             suspended?.StartedOwnTurnPlayPhase is { } opening && opening != returnPhase ||
             returnPhase is { } play && (play.Kind != ActualDiscardRecoveryPhaseKind.Play || play.ActorSeat != beneficiary ||
                 play.ActualTurnOwnerSeat != turn.TurnOwnerSeat || play.TurnNumber != turn.TurnNumber ||
                 !actualPhases.IsRecorded(play))))
            throw new InvalidOperationException("A Play-ending grant lost the actual phase it suspends.");
        // The child resets Play counters. Freeze any issued trailer against its
        // own phase now, and resume it only after the remaining ending candidates.
        if (suspended is not null)
        {
            var frozen = returns.FreezeGrantedEntityPhaseEnd(suspended.Frame);
            if (!ReferenceEquals(frozen, suspended.Frame))
                suspended = suspended with { Frame = frozen };
        }
        frames.Pop(frame.Id, ResolutionFrameKind.ProgramSkill);
        frames.Pop(parent.Id, ResolutionFrameKind.ProgramLifecycleTriggerWindow);
        state.Current = new ProgramPhaseSchedule(frame, parent, phase, continuation)
        { DiscardRecoveryReturnPhase = returnPhase, SuspendedSchedule = suspended };
        events.AdvanceFact(new ProgramPhaseScheduledEvent(
            frame.Id, frame.SkillId, frame.TriggerId!, frame.OwnerSeat, phase, Started: true));
        if (phase == TurnPhase.Play) entries.EnterPlayPhase(beneficiary);
        else if (!drawPhases.Value.TryBeginScheduledDraw(beneficiary) && !entries.TryBeginDrawPhaseProgramWindow(beneficiary))
        {
            drawPhases.Value.ResolveDrawWithoutAttempt(beneficiary);
            entries.CompleteTurnStartAfterDraw(beneficiary);
        }
        return SkillProgramStepOutcome.AwaitChild;
    }

    internal bool IsEndOwnedExtraPlayPhase() =>
        phaseQueries.Phase == TurnPhase.Play && state.Current is
            { Phase: TurnPhase.Play, Continuation: SkillProgramPhaseContinuation.AfterActualTurnEnd, ParentFrame: null,
              AfterTurnEndedReturn: { } parent, Frame: { ZhangYi: { Stage: ZhangYiStage.DianjunExtraPlay } receipt } frame } &&
        parent.TurnNumber == turn.TurnNumber && parent.OwnerSeat == turn.CurrentSeat && frame.OwnerSeat == turn.CurrentSeat &&
        receipt.ParentWindowId == parent.Id && receipt.ActualTurnNumber == turn.TurnNumber &&
        frame.WindowContext is { Window: SkillProgramTriggerWindow.AfterTurnEnded } context && context.ParentFrameId == parent.Id &&
        parent.AfterTurnEnded?.CurrentChild?.FrameId == frame.Id;

    internal void ExpireEndOwnedPlayEffects(ProgramSkillFrame frame)
    {
        if (frames.ActiveProgram(frame.Id) != frame ||
            frame.ZhangYi is not { Stage: ZhangYiStage.DianjunCleanupChildren } receipt ||
            receipt.ActualTurnNumber != turn.TurnNumber || phaseQueries.Phase != TurnPhase.Finished ||
            frames.ParentOf(frame.Id) is not DeferredTurnEndFrame parent ||
            !facts.MatchesAfterTurnEndedChild(parent, frame, frame.WindowContext!))
            throw new InvalidOperationException("An end-owned phase cleanup lost its original turn and paid child.");
        returns.ExpireActualTurnEndEffects(frame.OwnerSeat);
        returns.ExpirePlayPhaseSkillGrantsForEndedTurn(turn.TurnNumber);
        returns.ExpireActualTurnSkillGrants(turn.TurnNumber, turn.CurrentSeat);
    }

    internal bool TryBeginZhangYiDianjunExtraPlay(ProgramSkillFrame frame)
    {
        if (state.Current is not null || frame.ZhangYi is not { Stage: ZhangYiStage.DianjunExtraPlay } receipt ||
            phaseQueries.Phase != TurnPhase.Finished || frame.OwnerSeat != turn.CurrentSeat || !participants.IsAlive(frame.OwnerSeat) ||
            receipt.ActualTurnNumber != turn.TurnNumber || frames.Top != frame ||
            frames.ParentOf(frame.Id) is not DeferredTurnEndFrame parent || frames.ParentOf(parent.Id) is not null ||
            !facts.MatchesAfterTurnEndedChild(parent, frame, frame.WindowContext!)) return false;
        frames.Pop(frame.Id, ResolutionFrameKind.ProgramSkill);
        frames.Pop(parent.Id, ResolutionFrameKind.DeferredTurnEnd);
        state.Current = new ProgramPhaseSchedule(frame, null, TurnPhase.Play, SkillProgramPhaseContinuation.AfterActualTurnEnd)
        { AfterTurnEndedReturn = parent };
        events.AdvanceFact(new ProgramPhaseScheduledEvent(
            frame.Id, frame.SkillId, frame.TriggerId!, frame.OwnerSeat, TurnPhase.Play, Started: true));
        entries.EnterPlayPhase(frame.OwnerSeat);
        return true;
    }

    internal bool ResumeScheduledProgramPhase()
    {
        if (state.Current is { AdditionalEndingReturn: { } additional } newPhase)
            return ReturnAdditionalEndingPhase(newPhase, additional);
        if (state.Current is { EndingReturn: { } endingReplay } repeated)
            return ReturnEndingPhaseReplay(repeated, endingReplay);
        if (hooks.ResumeScheduledPhase()) return true;
        if (returns.TryResumeZhangShiPingHongjiPhase()) return true;
        if (state.Current is not { } schedule) return false;
        var frame = returns.FreezeGrantedEntityPhaseEnd(schedule.Frame);
        state.Current = schedule.SuspendedSchedule;
        events.AdvanceFact(new ProgramPhaseScheduledEvent(
            frame.Id, frame.SkillId, frame.TriggerId!, frame.OwnerSeat, schedule.Phase, Started: false));
        if (schedule.AfterTurnEndedReturn is { } ended)
        {
            if (schedule.ParentFrame is not null || schedule.Continuation != SkillProgramPhaseContinuation.AfterActualTurnEnd ||
                schedule.Phase != TurnPhase.Play || frames.Top is not null ||
                frame.ZhangYi is not { Stage: ZhangYiStage.DianjunExtraPlay } receipt ||
                receipt.ParentWindowId != ended.Id || receipt.ActualTurnNumber != turn.TurnNumber ||
                ended.OwnerSeat != turn.CurrentSeat || ended.TurnNumber != turn.TurnNumber)
                throw new InvalidOperationException("The completed end-owned phase lost its typed actual-turn return.");
            phaseOperations.Clear();
            state.RestorePhase(TurnPhase.Finished);
            frames.Push(ended);
            if (!facts.MatchesAfterTurnEndedChild(ended, frame, frame.WindowContext!))
                throw new InvalidOperationException("The completed phase lost its original after-turn child cursor.");
            frames.Push(frame);
            returns.ResumeZhangYiDianjunExtraPlay(frame.Id);
            return true;
        }
        var parent = schedule.ParentFrame ?? throw new InvalidOperationException("An inserted phase lost its lifecycle return.");
        var interruptedActor = parent.Window == SkillProgramTriggerWindow.PlayEnding ? parent.OwnerSeat : frame.OwnerSeat;
        if (facts.Winner != Winner.None || !participants.IsAlive(interruptedActor))
        {
            phaseOperations.Clear();
            returns.CompleteDetachedProgramBinding(frame, completed: false);
            if (schedule.SuspendedSchedule is not null)
                return ResumeScheduledProgramPhase();
            return true;
        }
        phaseOperations.Restore(schedule);
        // Turn-start insertion temporarily entered Play. Restore its original
        // coarse phase before normal draw and after-draw triggers resume.
        if (parent.Window == SkillProgramTriggerWindow.TurnStartBeforeNormalFlow)
            state.RestorePhase(TurnPhase.Draw);
        frames.Push(parent);
        if (!facts.HasRuntimeSkillInstance(frame.OwnerSeat, frame.SkillId, frame.SkillInstanceId) &&
            !facts.IsReturningGrantedEntityPhase(frame) && !hooks.ContinueDetachedProgramBinding(frame))
        {
            returns.CompleteDetachedProgramBinding(frame, completed: false);
            cursors.AdvanceProgramLifecycleCursor(parent);
            frames.AdvanceTop<ProgramLifecycleTriggerWindowFrame>();
            return true;
        }
        frames.Push(frame);
        frames.AdvanceProgram(frame.Id);
        return true;
    }

    internal void CancelScheduledProgramPhase()
    {
        if (state.Current is { AdditionalEndingReturn: { } issued } additional)
        {
            state.Current = null;
            phaseOperations.Clear();
            RecordAdditionalPhase(additional.Frame, additional.Phase, started: false);
            RestoreAdditionalEndingPhase(issued);
            return;
        }
        if (state.Current is { EndingReturn: { } endingReplay } repeated)
        {
            ReturnEndingPhaseReplay(repeated, endingReplay);
            return;
        }
        if (hooks.CancelScheduledPhase()) return;
        if (returns.TryCancelZhangShiPingHongjiPhase()) return;
        if (state.Current is not { } schedule) return;
        state.Current = schedule.SuspendedSchedule;
        phaseOperations.Clear();
        events.AdvanceFact(new ProgramPhaseScheduledEvent(
            schedule.Frame.Id,
            schedule.Frame.SkillId,
            schedule.Frame.TriggerId!,
            schedule.Frame.OwnerSeat,
            schedule.Phase,
            Started: false));
        returns.CompleteDetachedProgramBinding(schedule.Frame, completed: false);
        if (schedule.SuspendedSchedule is not null)
            CancelScheduledProgramPhase();
    }
}
