using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class ResolveZheruiLossDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveZheruiLoss;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Damage,
        static (_, context) => context.PublicControlValue(1));
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardsMoved)];
    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IProgramFrameOperation<ResolveZheruiLossDescriptor>>().Begin(frame);
}

internal sealed record ZheruiLossReceipt(int Sequence, bool EarnedDraw, bool Drawing = false);

public sealed partial record ProgramSkillFrame
{
    internal ZheruiLossReceipt? ZheruiLoss { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class ZheruiLoss(IProgramRuntimeFrames frames, IProgramTriggerQueries triggers,
    IMatchParticipantStateAccess participants, IProgramContentQueries content, IMarkedEquipment equipment,
    IMobileJiAlliance alliance, CoreGameEngineSkillProgramsEntries damage, IProgramOperationDraws draws,
    ICoreMatchOutcomeWinnerAccess outcome) : IProgramFrameOperation<ResolveZheruiLossDescriptor>
{
    private const int Order = 924630;
    private static CardMoveReason Reward => new("skill-program.mobile:ji-yue-jin-heyu.draw");
    private const string Skill = "mobile:zherui", Mark = "mobile:xianjian", Binding = "loss";
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.ResolveZheruiLoss;

    private static bool IsLoss(ProgramTriggerCandidate candidate) =>
        candidate.SkillId == Skill && candidate.BindingId == Binding;

    // Each marked departure has its own occurrence, including a departure from
    // Yue Jin's equipment. The ordinary source-owner pass would duplicate it.
    [ProgramPipelineHook(ProgramPipelinePhase.ExcludeOrdinaryMovementCandidate, Order)]
    internal bool ExcludeOrdinary(ProgramTriggerCandidate candidate, SkillProgramTrigger trigger) => IsLoss(candidate);

    [ProgramPipelineHook(ProgramPipelinePhase.CollectMovementCandidates, Order)]
    internal void Collect(CardMovementBatchContext batch, List<ProgramTriggerCandidate> candidates)
    {
        if (!content.HasTriggerOperation(Op)) return;
        for (var index = 0; index < batch.Movements.Count; index++)
        {
            if (!IsDeparture(batch.Movements[index])) continue;
            foreach (var owner in participants.Players.Where(player => player.IsAlive))
            foreach (var candidate in triggers.CollectProgramTriggerCandidates(owner.Seat, SkillProgramTriggerWindow.CardsMoved))
                if (IsLoss(candidate)) candidates.Add(candidate with { OccurrenceIndex = index });
        }
    }

    private bool IsDeparture(CardMovementRecord move) =>
        move.From is { Zone: CardZoneKind.Equipment, OwnerSeat: { } holder } && move.From != move.To &&
        (uint)holder < (uint)participants.Players.Count && equipment.WasMarked(move, Mark);

    [ProgramPipelineHook(ProgramPipelinePhase.CreateMovementContext, Order)]
    internal ProgramSkillWindowContext? Context(CardsMovedTriggerWindowFrame window, ProgramTriggerCandidate candidate)
    {
        if (!IsLoss(candidate)) return null;
        var index = candidate.OccurrenceIndex;
        var move = window.Batch.Movements[index];
        return new(SkillProgramTriggerWindow.CardsMoved, window.Id, candidate.OwnerSeat, SourceSeat: move.From.OwnerSeat,
            TargetSeat: candidate.OwnerSeat, OccurrenceIndex: index, Facts: triggers.CaptureProgramTriggerFacts(candidate.OwnerSeat)
                with { MovedCardCount = 1, MovementTiming = window.Batch.MovementTiming },
            MovementBatch: window.Batch, MovementIndex: index);
    }

    [ProgramTriggerProof(ProgramTriggerProofPhase.MovementOwner, Order, ProgramTriggerProofMatch.Decision)]
    internal bool? Prove(MovementTriggerProofRequest request)
    {
        var candidate = request.Candidate;
        if (!IsLoss(candidate)) return null;
        var index = candidate.OccurrenceIndex;
        return request.Context is { MovementIndex: { } movement, SourceSeat: { } source } context &&
            movement == index && context.OccurrenceIndex == index && context.TargetSeat == candidate.OwnerSeat &&
            (uint)index < (uint)request.Batch.Movements.Count &&
            frames.Find(context.ParentFrameId) is CardsMovedTriggerWindowFrame parent && parent.Batch == request.Batch &&
            parent.Candidates.ElementAtOrDefault(parent.CandidateIndex) == candidate &&
            request.Batch.Movements[index].From.OwnerSeat == source && IsDeparture(request.Batch.Movements[index]);
    }

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frame.SkillId != Skill || frame.TriggerId != Binding || frame.InstructionIndex != 1 ||
            frame.ZheruiLoss is not null || frame.WindowContext is not
                { SourceSeat: { } holder, MovementBatch: { } batch, MovementIndex: { } index } ||
            (uint)index >= (uint)batch.Movements.Count || batch.Movements[index].From.OwnerSeat != holder ||
            !IsDeparture(batch.Movements[index]))
            throw new InvalidOperationException("Zherui requires the original marked equipment departure.");

        var move = batch.Movements[index];
        // A nested equipment loss must not move the first-loss draw to a later card.
        var reward = alliance.Active(frame.OwnerSeat, MobileJiGeneral.LiDian) && equipment.IsFirstDeparture(move, Mark);
        frames.ReplaceTop(frame = frame with { ZheruiLoss = new(move.Sequence, reward) });
        if (participants.At(holder).IsAlive)
            return damage.BeginProgramSkillDamage(frame, holder, 1);
        Resume(frame.Id);
        return SkillProgramStepOutcome.AwaitChild;
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long id)
    {
        if (frames.Top is not ProgramSkillFrame { ZheruiLoss: { } state } frame || frame.Id != id) return false;
        if (frame.AttackAttempt is not null || frame.NativeDraw is not null) return true;
        if (state.Drawing || frame.WindowContext is not { MovementBatch: { } batch, MovementIndex: { } index } ||
            batch.Movements[index].Sequence != state.Sequence)
            throw new InvalidOperationException("Zherui lost the original movement or its native draw return.");
        if (state.EarnedDraw && participants.At(frame.OwnerSeat).IsAlive && outcome._winner == Winner.None)
        {
            frames.ReplaceTop(frame = frame with { ZheruiLoss = state with { Drawing = true } });
            draws.BeginOperationProgramDraw(frame, frame.OwnerSeat, 1, Reward);
        }
        else Finish(frame);
        return true;
    }

    [ProgramNativeDrawReturn(Op)]
    internal void DrawReturned(ProgramSkillFrame frame, NativeDrawOutcome result)
    {
        frame = frames.ActiveProgram(frame.Id);
        if (frame.ZheruiLoss is not { EarnedDraw: true, Drawing: true } || frame.NativeDraw is not null ||
            result.RecipientSeat != frame.OwnerSeat || result.RequestedCount != 1 ||
            NativeDrawProducerRuntime.CompletedOperationDraw(frame, frame.InstructionIndex, Op, Reward) != result)
            throw new InvalidOperationException("Heyu requires one draw on the first Zherui loss.");
        Finish(frame);
    }

    private void Finish(ProgramSkillFrame frame)
    {
        frames.ReplaceTop(frame with { ZheruiLoss = null });
        frames.AdvanceProgram(frame.Id);
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    internal bool Drain(ProgramSkillFrame frame) => frame.ZheruiLoss is not null;
}
