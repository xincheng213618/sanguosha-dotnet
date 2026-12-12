using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class DrawJulianDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.DrawJulian;
    public override ISkillProgramEffectHandler Handler => this;
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(1));
    public override ProgramFactRequirements FactRequirements => new(Triggered:
        ProgramTrackedFact.ActualDiscardRecoveryPhase | ProgramTrackedFact.NativeDrawInvocation);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardsGained)];
    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int seat,
        ISkillProgramEffectHost host) => host.GetCapability<IProgramFrameOperation<DrawJulianDescriptor>>().Begin(frame);

    [ProgramCatalogValidation(925120)]
    internal static void Validate(string path, SkillProgram program)
    {
        const SkillProgramEffectOp draw = SkillProgramEffectOp.DrawJulian, collect = SkillProgramEffectOp.CollectJulian;
        if (program.Id != Julian.Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op is draw or collect)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op is draw or collect))) return;
        if (program.Id != Julian.Skill || program.Activations.Count != 0 || program.ViewAs.Count != 0 ||
            program.Triggers is not [
                { Id: "draw", Window: SkillProgramTriggerWindow.CardsGained, Subject: SkillProgramTriggerSubject.Owner,
                  Optional: true, UsageScope: SkillUsageScope.Turn, UsageLimit: 1, DestinationZones: [CardZoneKind.Hand],
                  MovementOccurrence: SkillProgramMovementOccurrence.PerBatch, Condition.Kind: SkillProgramTriggerConditionKind.Always,
                  Effects: [{ Op: draw, Target: SkillProgramEffectTarget.Owner }] },
                { Id: "collect", Window: SkillProgramTriggerWindow.TurnEnding, Subject: SkillProgramTriggerSubject.Owner,
                  Optional: true, UsageScope: null, TurnOwnerScope: SkillProgramTurnOwnerScope.Own,
                  Condition.Kind: SkillProgramTriggerConditionKind.Always,
                  Effects: [{ Op: collect, Target: SkillProgramEffectTarget.Owner }] }])
            throw new InvalidOperationException($"{path}: Julian requires a once-per-turn draw and an independent own ending.");
    }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed partial class Julian(IProgramRuntimeFrames frames, IProgramTriggerQueries triggers,
    IProgramContentQueries content, IProgramTurnQueries turn, IMatchParticipantStateAccess players,
    CoreMatchSetupDefinitionsEntries factions, CoreGameEngineLordSkillProjectionsEntries roles,
    INativeDrawInvoiceQueries invoices, IProgramOperationDraws draws, IProgramMovementWindows windows,
    CoreGameEngineTableOrderEntries table, IProgramRuntimePrompts prompts, ICardZoneQueries zones,
    IProgramBoundCardMovementOperations movements)
    : IProgramFrameOperation<DrawJulianDescriptor>, IProgramFrameOperation<CollectJulianDescriptor>
{
    internal const string Skill = "shan:julian";
    private const int Order = 925120;
    private static CardMoveReason ExtraDraw => new("skill-program.shan:julian.draw");

    private bool Qualified(int owner, string instance) => players.At(owner) is { IsAlive: true } holder &&
        roles.HasSkillRoleQualification(holder, Skill, instance, Role.Lord);

    private bool OtherQun(int owner, int seat) => owner != seat && players.At(seat) is { IsAlive: true } player &&
        factions.GetEffectiveFactionId(player) == "qun";

    private static bool IsDraw(ProgramTriggerCandidate candidate) => candidate is { SkillId: Skill, BindingId: "draw" };

    // A draw may produce several batches. Only its final actual material issues a decision.
    // A gain from another source, a replacement and the bonus draw itself never qualify.
    private bool MatchesDraw(CardMovementBatchContext batch, NativeDrawInvocationProof proof) =>
        proof.LastBatchId == batch.Id && proof.ParentFrameId == batch.ParentFrameId &&
        proof.ActualTurnNumber > 0 && proof.ActualTurnNumber == turn.TurnNumber && batch.TurnNumber == turn.TurnNumber &&
        proof.ActualTurnOwnerSeat == turn.TurnOwnerSeat && proof.OwnerSeat == proof.ActualTurnOwnerSeat &&
        !(proof.Phase?.Kind == ActualDiscardRecoveryPhaseKind.Draw && proof.PhaseActorSeat == proof.OwnerSeat) &&
        proof.DirectProducer?.SkillId != Skill && proof.ProgramOrigin?.Source.SkillId != Skill &&
        proof.Reason != ExtraDraw && proof.Materials is [.., var last] &&
        batch.Movements.Any(m => m.Sequence == last.MovementSequence && m.CardId == last.CardId &&
            m.From == CardLocation.DrawPile && m.To == CardLocation.Hand(proof.OwnerSeat) && m.Reason == proof.Reason);

    [ProgramPipelineHook(ProgramPipelinePhase.ExcludeOrdinaryMovementCandidate, Order)]
    internal bool Exclude(ProgramTriggerCandidate candidate, SkillProgramTrigger trigger) => IsDraw(candidate);

    [ProgramPipelineHook(ProgramPipelinePhase.CollectMovementCandidates, Order)]
    internal void Include(CardMovementBatchContext batch, List<ProgramTriggerCandidate> candidates)
    {
        if (batch.NativeDrawInvocation is not { } proof || !content.HasTriggerOperation(SkillProgramEffectOp.DrawJulian) ||
            !MatchesDraw(batch, proof)) return;
        foreach (var holder in players.Players)
        {
            if (!holder.IsAlive || holder.Seat == proof.OwnerSeat) continue;
            foreach (var candidate in triggers.CollectProgramTriggerCandidates(holder.Seat, SkillProgramTriggerWindow.CardsGained))
                if (IsDraw(candidate) && Qualified(holder.Seat, candidate.SkillInstanceId) && OtherQun(holder.Seat, proof.OwnerSeat))
                    candidates.Add(candidate);
        }
    }

    [ProgramPipelineHook(ProgramPipelinePhase.CreateMovementContext, Order)]
    internal ProgramSkillWindowContext? Context(CardsMovedTriggerWindowFrame window, ProgramTriggerCandidate candidate)
    {
        if (!IsDraw(candidate)) return null;
        var proof = window.Batch.NativeDrawInvocation ?? throw new InvalidOperationException("Julian lost its draw.");
        return new(SkillProgramTriggerWindow.CardsGained, window.Id, candidate.OwnerSeat,
            SourceSeat: candidate.OwnerSeat, TargetSeat: proof.OwnerSeat, MovementBatch: window.Batch,
            Facts: triggers.CaptureProgramTriggerFacts(candidate.OwnerSeat) with
                { MovedCardCount = proof.ActualCount, MovementTiming = window.Batch.MovementTiming })
        {
            OptionalChooserSeat = proof.OwnerSeat, OptionalDrawToChooser = true
        };
    }

    private bool Eligible(CardsMovedTriggerWindowFrame window, ProgramTriggerCandidate candidate,
        ProgramSkillWindowContext context) =>
        window.Candidates.ElementAtOrDefault(window.CandidateIndex) == candidate &&
        context is { Window: SkillProgramTriggerWindow.CardsGained, OptionalDrawToChooser: true } &&
        context.ParentFrameId == window.Id && context.MovementBatch == window.Batch &&
        context.OwnerSeat == candidate.OwnerSeat && context.SourceSeat == candidate.OwnerSeat &&
        window.Batch.NativeDrawInvocation is { } proof && context.OptionalChooserSeat == proof.OwnerSeat &&
        context.TargetSeat == proof.OwnerSeat && MatchesDraw(window.Batch, proof) &&
        Qualified(candidate.OwnerSeat, candidate.SkillInstanceId) && OtherQun(candidate.OwnerSeat, proof.OwnerSeat) &&
        invoices.IsValid(proof);

    [ProgramTriggerProof(ProgramTriggerProofPhase.MovementOwner, Order, ProgramTriggerProofMatch.Decision)]
    internal bool? Prove(MovementTriggerProofRequest request)
    {
        if (!IsDraw(request.Candidate)) return null;
        return frames.Find(request.Context.ParentFrameId) is CardsMovedTriggerWindowFrame window &&
            window.Batch == request.Batch && Eligible(window, request.Candidate, request.Context);
    }

    SkillProgramStepOutcome IProgramFrameOperation<DrawJulianDescriptor>.Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frame is not { SkillId: Skill, TriggerId: "draw", InstructionIndex: 1,
                WindowContext: { OptionalChooserSeat: { } recipient } context } ||
            frames.ParentOf(frame.Id) is not CardsMovedTriggerWindowFrame window ||
            window.Candidates.ElementAtOrDefault(window.CandidateIndex) is not { } candidate ||
            !IsDraw(candidate) || candidate.SkillInstanceId != frame.SkillInstanceId || candidate.OwnerSeat != frame.OwnerSeat ||
            candidate.GameplayHash != frame.GameplayHash || !Eligible(window, candidate, context))
            throw new InvalidOperationException("Julian requires the original recipient's accepted draw opportunity.");
        return draws.BeginOperationProgramDraw(frame, recipient, 1, ExtraDraw);
    }

    [ProgramNativeDrawReturn(SkillProgramEffectOp.DrawJulian)]
    internal void ReturnDraw(ProgramSkillFrame supplied, NativeDrawOutcome outcome)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frame is not { SkillId: Skill, TriggerId: "draw", InstructionIndex: 1, NativeDraw: null } ||
            frame.WindowContext?.OptionalChooserSeat != outcome.RecipientSeat || outcome.RequestedCount != 1 ||
            NativeDrawProducerRuntime.CompletedOperationDraw(frame, frame.InstructionIndex,
                SkillProgramEffectOp.DrawJulian, ExtraDraw) != outcome)
            throw new InvalidOperationException("Julian lost the bonus draw return.");
        frames.ReplaceTop(frame with { PendingMovementContinuation = new(outcome.RecipientSeat, 0, null) });
        if (windows.Begin(frame.Id, outcome.RecipientSeat)) return;
        frames.ReplaceTop(frames.ActiveProgram(frame.Id) with { PendingMovementContinuation = null });
        frames.AdvanceProgram(frame.Id);
    }
}
