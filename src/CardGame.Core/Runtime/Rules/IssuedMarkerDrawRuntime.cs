namespace CardGame.Core;

internal sealed class DrawForIssuedMarkersDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.DrawForIssuedMarkers;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(1));

    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target", "marker");
        return new(Op, FilterBoundCardsProgramOperationDescriptor.Owner(reader), 0, reader.Condition(),
            marker: reader.RequiredEnum<PlayerMarkerKind>("marker"));
    }

    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.DrawPhaseEnded)];

    internal static bool IsSettlement(SkillProgramTrigger trigger) => trigger is
    {
        Window: SkillProgramTriggerWindow.DrawPhaseEnded, Subject: SkillProgramTriggerSubject.Owner,
        TurnOwnerScope: SkillProgramTurnOwnerScope.OtherLiving, Optional: false,
        Condition.Kind: SkillProgramTriggerConditionKind.Always, UsageScope: null, UsageLimit: null,
        ChoiceGroup: null, OrderGroup: null, MarkerCost: null,
        Effects: [{ Op: SkillProgramEffectOp.DrawForIssuedMarkers, Target: SkillProgramEffectTarget.Owner,
            Marker: not null, TargetReference: null, ActorReference: null, Condition.Kind: SkillProgramConditionKind.Always }]
    };

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IIssuedMarkerDraws>().Begin(frame, targetSeat, effect.Marker!.Value);
}

internal interface IIssuedMarkerDraws : IProgramRuntimeOperations
{
    bool HasObserver(CharacterState owner);
    IReadOnlyList<ProgramTriggerCandidate> IncludeObservers(CharacterState owner,
        IReadOnlyList<ProgramTriggerCandidate> existing, out IReadOnlyList<DrawPhaseIssuedMarker>? issued);
    void ValidateObservers(DrawPhaseObligationFrame draw, ProgramLifecycleTriggerWindowFrame window);
    SkillProgramStepOutcome Begin(ProgramSkillFrame frame, int seat, PlayerMarkerKind marker);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class IssuedMarkerDrawRuntime(IProgramRuntimeFrames frames, IProgramTurnQueries turn,
    IProgramPhaseQueries phase, IMatchParticipantStateAccess participants, IProgramContentQueries content,
    IProgramWindowCandidateQueries candidates, IProgramBindingFacts bindings, IOwnedDrawPhaseFacts facts,
    RuntimeEntries.CoreGameEngineAttributedMarkerEventsEntries markers, IProgramOperationDraws draws,
    IProgramChildWindows children) : IIssuedMarkerDraws
{
    private const SkillProgramEffectOp Operation = SkillProgramEffectOp.DrawForIssuedMarkers;
    private const SkillProgramTriggerWindow Window = SkillProgramTriggerWindow.DrawPhaseEnded;
    private const int Order = 924279;

    private IEnumerable<CharacterState> Sources(CharacterState owner)
    {
        foreach (var source in participants.Players)
            if (source.Seat != owner.Seat && source.IsAlive &&
                owner.MarkerSourceCounts.Keys.Any(key => key.SkillOwnerSeat == source.Seat) &&
                candidates.Shard(source).GetInstanceTriggers(Window).Any(binding =>
                    binding.Trigger.Effects is [{ Op: Operation, Marker: { } marker }] &&
                    owner.MarkerSourceCounts.GetValueOrDefault((marker, source.Seat)) > 0))
                yield return source;
    }

    public bool HasObserver(CharacterState owner) =>
        owner.MarkerSourceCounts.Count > 0 && content.HasTriggerOperation(Operation) && Sources(owner).Any();

    // A marker identifies an issuer seat, not an individual grant of that issuer's skill.
    // Freeze one settlement per issuer and marker before the first Draw-ended child.
    public IReadOnlyList<ProgramTriggerCandidate> IncludeObservers(CharacterState owner,
        IReadOnlyList<ProgramTriggerCandidate> existing, out IReadOnlyList<DrawPhaseIssuedMarker>? issued)
    {
        issued = null;
        if (!content.HasTriggerOperation(Operation)) return existing;
        var extra = new List<ProgramTriggerCandidate>();
        var amounts = new List<DrawPhaseIssuedMarker>();
        foreach (var source in Sources(owner))
        {
            var seat = source.Seat;
            foreach (var candidate in candidates.Eligible(source, Window, candidates.Capture(source)))
            {
                if (bindings.Trigger(candidate).Effects is not [{ Op: Operation, Marker: { } marker }] ||
                    amounts.Any(entry => entry.SourceSeat == seat && entry.Marker == marker)) continue;
                var count = owner.MarkerSourceCounts.GetValueOrDefault((marker, seat));
                if (count <= 0) continue;
                extra.Add(candidate);
                amounts.Add(new(seat, marker, count));
            }
        }
        if (extra.Count == 0) return existing;
        issued = amounts.AsReadOnly();
        return Array.AsReadOnly(existing.Concat(extra)
            .OrderBy(candidate => facts.RelativeTableOrder(owner.Seat, candidate.OwnerSeat))
            .ThenByDescending(candidate => candidate.Priority).ThenBy(candidate => candidate.SkillId, StringComparer.Ordinal)
            .ThenBy(candidate => candidate.BindingId, StringComparer.Ordinal).ToArray());
    }

    public void ValidateObservers(DrawPhaseObligationFrame draw, ProgramLifecycleTriggerWindowFrame window)
    {
        if (draw.IssuedMarkerDraws is not { } issued) return;
        if (window.Window != Window || draw.Skipped || draw.DrawCount <= 0 || issued.Count == 0 ||
            issued.DistinctBy(entry => (entry.SourceSeat, entry.Marker)).Count() != issued.Count ||
            issued.Any(entry => entry.SourceSeat == draw.OwnerSeat || entry.Count <= 0 ||
                !window.Candidates.Any(candidate => candidate.OwnerSeat == entry.SourceSeat &&
                    bindings.Trigger(candidate).Effects is [{ Op: Operation, Marker: { } marker }] && marker == entry.Marker)))
            throw new InvalidOperationException("A frozen marker count must belong to a matching foreign Draw observer.");
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.Collection, Order, Operation)]
    internal bool IsForeignObserver(ProgramTriggerCandidate candidate, SkillProgramTrigger trigger) =>
        candidate.OwnerSeat != turn.CurrentSeat && DrawForIssuedMarkersDescriptor.IsSettlement(trigger);

    [ProgramTriggerProof(ProgramTriggerProofPhase.ForeignDrawEnd, Order)]
    internal bool HasIssuedMarkers(ProgramTriggerCandidate candidate, ProgramSkillWindowContext context) =>
        bindings.Trigger(candidate).Effects is [{ Op: Operation, Marker: { } marker }] &&
        participants.At(turn.CurrentSeat).IsAlive && participants.At(candidate.OwnerSeat).IsAlive &&
        Settlement(context, candidate, marker) is { } issued &&
        participants.At(turn.CurrentSeat).MarkerSourceCounts.GetValueOrDefault((marker, candidate.OwnerSeat)) >= issued.Count;

    private DrawPhaseIssuedMarker? Settlement(ProgramSkillWindowContext context, ProgramTriggerCandidate candidate,
        PlayerMarkerKind marker)
    {
        if (phase.Phase != TurnPhase.Draw || context.Window != Window || context.OwnerSeat != candidate.OwnerSeat ||
            candidate.OwnerSeat == turn.CurrentSeat || context.SourceSeat != turn.CurrentSeat || context.TargetSeat != turn.CurrentSeat ||
            frames.Find(context.ParentFrameId) is not ProgramLifecycleTriggerWindowFrame
                { Window: Window, Continuation: ProgramLifecycleContinuation.CompleteDrawPhaseEnded } window ||
            window.OwnerSeat != turn.CurrentSeat || window.CandidateIndex < 0 || window.CandidateIndex >= window.Candidates.Count ||
            window.Candidates[window.CandidateIndex] != candidate ||
            frames.ParentOf(window.Id) is not DrawPhaseObligationFrame
                { Stage: DrawPhaseObligationStage.ConsumeMarker, Skipped: false, DrawCount: > 0 } draw ||
            draw.Id != window.ResumeDrawPhaseObligationFrameId || draw.ActiveWindowFrameId != window.Id ||
            draw.OwnerSeat != window.OwnerSeat || draw.ActualTurnNumber != turn.TurnNumber)
            return null;
        return draw.IssuedMarkerDraws?.SingleOrDefault(entry => entry.SourceSeat == candidate.OwnerSeat &&
            entry.Marker == marker && entry.Count > 0);
    }

    private (DrawPhaseIssuedMarker Issued, int Requested) ReadPayment(ProgramSkillFrame frame)
    {
        if (frames.Top?.Id != frame.Id || frame.InstructionIndex != 1 || frame.WindowContext is not { } context ||
            frames.ParentOf(frame.Id) is not ProgramLifecycleTriggerWindowFrame window || window.Id != context.ParentFrameId ||
            window.CandidateIndex < 0 || window.CandidateIndex >= window.Candidates.Count ||
            window.Candidates[window.CandidateIndex] is not { } candidate || candidate.OwnerSeat != frame.OwnerSeat ||
            candidate.SkillId != frame.SkillId || candidate.SkillInstanceId != frame.SkillInstanceId ||
            candidate.GameplayHash != frame.GameplayHash || candidate.BindingId != frame.TriggerId ||
            bindings.Trigger(candidate).Effects is not [{ Op: Operation, Marker: { } marker }] ||
            Settlement(context, candidate, marker) is not { } issued ||
            frames.ParentOf(window.Id) is not DrawPhaseObligationFrame draw)
            throw new InvalidOperationException("A marker draw requires its original issuer and the actual Draw-phase result.");
        return (issued, checked(draw.DrawCount * issued.Count));
    }

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame, int seat, PlayerMarkerKind marker)
    {
        frame = frames.ActiveProgram(frame.Id);
        var (issued, requested) = ReadPayment(frame);
        if (issued.Marker != marker || seat != issued.SourceSeat || frame.NativeDraw is not null ||
            frame.PendingMovementContinuation is not null || Completed(frame) is not null)
            throw new InvalidOperationException("A marker draw must issue exactly once to its source.");
        return draws.BeginOperationProgramDraw(frame, seat, requested, Reason(frame));
    }

    private static CardMoveReason Reason(ProgramSkillFrame frame) => new($"skill-program.{frame.SkillId}.{Operation}");
    private static NativeDrawOutcome? Completed(ProgramSkillFrame frame) =>
        frame.NativeOperationDrawReturns is [{ Operation: Operation }]
            ? NativeDrawProducerRuntime.CompletedOperationDraw(frame, frame.InstructionIndex, Operation, Reason(frame)) : null;

    [ProgramNativeDrawReturn(Operation)]
    internal void ReturnDraw(ProgramSkillFrame frame, NativeDrawOutcome outcome)
    {
        if (frame.NativeDraw is not null || frame.PendingMovementContinuation is not null || Completed(frame) != outcome)
            throw new InvalidOperationException("A marker draw lost its original native return.");
        frames.ReplaceTop(frame with { PendingMovementContinuation = new(frame.OwnerSeat, 0, null) });
        if (!Resume(frame.Id))
            throw new InvalidOperationException("The issued draw must return to its own marker settlement.");
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long id)
    {
        if (frames.Top is not ProgramSkillFrame { NativeDraw: null, PendingMovementContinuation: { } pending } frame ||
            frame.Id != id || Completed(frame) is not { } outcome) return false;
        var (issued, requested) = ReadPayment(frame);
        if (outcome.RecipientSeat != frame.OwnerSeat || outcome.RequestedCount != requested ||
            pending.SubjectSeat != frame.OwnerSeat || pending is not { BeforeCount: 0, CoverageResultBind: null })
            throw new InvalidOperationException("The marker draw return must match its frozen multiplier and source.");
        if (children.Begin(id, PostEventContinuation.AwaitedProgramMovement)) return true;
        frame = frames.ActiveProgram(id) with { PendingMovementContinuation = null };
        frames.ReplaceTop(frame);
        markers.RemoveIssuedMarkers(frame, turn.CurrentSeat, issued.Marker, issued.Count);
        frames.AdvanceProgram(id);
        return true;
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, Order)]
    internal bool ReturnMovement(ProgramSkillFrame frame) => Resume(frame.Id);

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    internal bool DrainIssuedDraw(ProgramSkillFrame frame) =>
        frame.NativeDraw?.Operation == Operation ||
        frame.PendingMovementContinuation is not null && Completed(frame) is not null;
}
