namespace CardGame.Core;

// The existing turn-start frame owns both the acting player's and other players' candidates.
// This runtime only retains match-local primitives and typed native returns.
[ProgramRuntimeModule]
internal sealed class ForeignActualTurnWindowRuntime(IProgramRuntimeFrames frames,    IProgramRuntimeEvents events,IProgramRuntimePrompts prompts,IProgramContentQueries content,    IProgramTurnQueries turn,ISelectionParticipantQueries participants,IProgramBindingFacts bindings,    IProgramBindingActions actions,IForeignActualTurnWindowFacts facts,IForeignActualTurnWindowReturns returns)
{
    private bool HasForeignTurnContests =>
        content.HasTriggerWindow(SkillProgramTriggerWindow.OtherActualTurnStarted) ||
        content.HasTriggerOperation(SkillProgramEffectOp.ResolveForeignTurnPindian) ||
        content.HasTriggerOperation(SkillProgramEffectOp.ResolveShenTaishiCiPowei) ||
        content.HasTriggerOperation(SkillProgramEffectOp.ResolveHappyTaishiCiChongwei) ||
        content.HasTriggerOperation(SkillProgramEffectOp.ResolveAnniversaryZhangLiaoCuixi) ||
        content.HasTriggerOperation(SkillProgramEffectOp.ResolveAnniversaryXiahouEnShiwu);

    internal bool TryBegin(int turnOwnerSeat)
    {
        var own = content.HasTriggerWindow(SkillProgramTriggerWindow.OwnActualTurnStarted);
        var foreign = HasForeignTurnContests;
        if ((!own && !foreign) || facts.Winner != Winner.None || !participants.IsAlive(turnOwnerSeat)) return false;
        if (frames.Top is not null || prompts.Current is not null || turnOwnerSeat != turn.CurrentSeat)
            throw new InvalidOperationException("Turn-start triggers require a clean actual turn boundary.");
        var entries = new List<(ProgramTriggerCandidate Candidate, SkillProgramTriggerFacts Facts)>();
        foreach (var ownerSeat in participants.Seats)
        {
            if (!(ownerSeat == turnOwnerSeat ? own : foreign) || !participants.IsAlive(ownerSeat)) continue;
            var window = ownerSeat == turnOwnerSeat
                ? SkillProgramTriggerWindow.OwnActualTurnStarted : SkillProgramTriggerWindow.OtherActualTurnStarted;
            var frozen = facts.CaptureTriggerFacts(ownerSeat);
            entries.AddRange(facts.CollectCandidates(ownerSeat, window, frozen).Select(candidate => (candidate, frozen)));
        }
        if (entries.Count == 0) return false;
        var sorted = entries.OrderByDescending(entry => entry.Candidate.Priority)
            .ThenBy(entry => entry.Candidate.OwnerSeat == turnOwnerSeat ? -1 : facts.RelativeTableOrder(0, entry.Candidate.OwnerSeat))
            .ThenBy(entry => entry.Candidate.SkillId, StringComparer.Ordinal)
            .ThenBy(entry => entry.Candidate.SkillInstanceId).ToArray();
        var id = frames.NextId();
        frames.Push(new ForeignActualTurnStartWindowFrame(id, turn.TurnNumber, turnOwnerSeat,
            sorted.Select(entry => entry.Candidate).ToArray(), sorted.Select(entry => new ProgramSkillWindowContext(
                bindings.Trigger(entry.Candidate).Window, id, entry.Candidate.OwnerSeat,
                SourceSeat: turnOwnerSeat, TargetSeat: turnOwnerSeat,
                OccurrenceIndex: entry.Candidate.OccurrenceIndex, Facts: entry.Facts)).ToArray()));
        frames.AdvanceTop<ForeignActualTurnStartWindowFrame>();
        return true;
    }

    [ProgramTriggerProof(ProgramTriggerProofPhase.NativeWindow, 924277, SkillProgramTriggerWindow.OwnActualTurnStarted)]
    internal bool CanRunTurnOwner(ProgramTriggerCandidate candidate, ProgramSkillWindowContext context) =>
        candidate.OwnerSeat == turn.CurrentSeat && participants.IsAlive(turn.CurrentSeat) &&
        context.Window == SkillProgramTriggerWindow.OwnActualTurnStarted &&
        context.SourceSeat == turn.CurrentSeat && context.TargetSeat == turn.CurrentSeat &&
        frames.Find(context.ParentFrameId) is ForeignActualTurnStartWindowFrame parent &&
        parent.OwnerSeat == turn.CurrentSeat && parent.ActualTurnNumber == turn.TurnNumber &&
        parent.CandidateIndex >= 0 && parent.CandidateIndex < parent.Candidates.Count &&
        parent.Candidates[parent.CandidateIndex] == candidate && parent.Contexts[parent.CandidateIndex] == context;

    [NativeFrameRoute(typeof(ForeignActualTurnStartWindowFrame), 220)]
    internal void ContinueWindow()
    {
        while (frames.Top is ForeignActualTurnStartWindowFrame parent)
        {
            if (parent.CandidateIndex >= parent.Candidates.Count || facts.Winner != Winner.None)
            {
                frames.Pop(parent.Id, ResolutionFrameKind.ForeignActualTurnStartWindow);
                ContinueOwnActualTurnStart(parent);
                return;
            }
            var candidate = parent.Candidates[parent.CandidateIndex];
            var context = parent.Contexts[parent.CandidateIndex];
            if (!bindings.CanRun(candidate, context))
            {
                AdvanceCandidate(parent, activated: false, completed: false);
                continue;
            }
            if (!bindings.Trigger(candidate).Optional) { actions.Begin(candidate, context); return; }
            frames.ReplaceTop(parent with { Step = ResolutionFrameStep.AwaitingResponse });
            actions.Expose(candidate, context);
            return;
        }
    }

    private void ContinueOwnActualTurnStart(ForeignActualTurnStartWindowFrame parent)
    {
        if (facts.Winner != Winner.None)
        {
            if (frames.Top is null && facts.Status != EngineStatus.Completed) returns.CompleteGame();
            return;
        }
        if (!participants.IsAlive(parent.OwnerSeat)) { returns.EndTurn(); return; }
        returns.AfterForeignActualContests(parent.OwnerSeat);
    }

    internal void AdvanceCandidate(ForeignActualTurnStartWindowFrame parent, bool activated, bool completed)
    {
        var candidate = parent.Candidates[parent.CandidateIndex];
        events.AdvanceFact(new ProgramBindingResolvedEvent(parent.Id, candidate.SkillId, candidate.BindingId,
            candidate.SkillInstanceId, candidate.OwnerSeat, parent.Contexts[parent.CandidateIndex].Window,
            activated, completed));
        frames.ReplaceTop(parent with { CandidateIndex = parent.CandidateIndex + 1, Step = ResolutionFrameStep.ResolvingEffect });
    }

    internal void CompleteBinding(ProgramSkillFrame child)
    {
        if (frames.Top is not ForeignActualTurnStartWindowFrame parent ||
            parent.Id != child.WindowContext?.ParentFrameId || parent.CandidateIndex >= parent.Candidates.Count ||
            !RuntimeSkills.RuntimeRules_Core_DamageTargetMountObserver.MountObserverCandidateMatches(child, parent.Candidates[parent.CandidateIndex]))
            throw new InvalidOperationException("A turn-start binding lost its exact typed parent.");
        frames.ReplaceTop(parent with { CandidateIndex = parent.CandidateIndex + 1, Step = ResolutionFrameStep.ResolvingEffect });
        frames.AdvanceTop<ForeignActualTurnStartWindowFrame>();
    }
}
