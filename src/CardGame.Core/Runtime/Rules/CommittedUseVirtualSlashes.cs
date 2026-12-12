using System.Text.Json.Serialization;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

public sealed record CommittedUseSlash(long ParentActionId, int ActorSeat, int TargetSeat,
    long UseId = 0, long ActionId = 0)
{
    // A directional follow-up inherits its direction from the issuing frame, never from distance.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Direction { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool CountsTowardLimit { get; init; }
}

public sealed partial record ProgramSkillFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CommittedUseSlash? CommittedUseSlash { get; init; }
}

internal interface ICommittedUseVirtualSlashes : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Begin(ProgramSkillFrame frame, SkillProgramEffect effect);
    SkillProgramStepOutcome Follow(ProgramSkillFrame frame, int direction, int target);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class CommittedUseVirtualSlashes(IProgramRuntimeFrames frames,
    IMatchParticipantStateAccess participants, INativeCursorSuspensions cursors,
    CoreGameEngineProgramTurnPhaseEntries turn, CoreGameEngineCardUseDebitsEntries debits,
    IProgramTurnQueries current, IProgramPhaseQueries phase,
    CoreGameEngineProgramAttackAttemptEntries attacks, CoreNativeCardContinuationCursorsEntries continuations,
    CoreNativeTargetLegalityEntries legality, CoreGameEngineProgramVirtualSlashOffersEntries slashes)
    : ICommittedUseVirtualSlashes
{
    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame, SkillProgramEffect effect)
    {
        frame = frames.ActiveProgram(frame.Id);
        var window = CommittedUseWindow.Require(frames, frame);
        if (frame.CommittedUseSlash is not null || effect.Target != SkillProgramEffectTarget.Owner ||
            effect.ResultBind is not null || !UseVirtualSlashProgramOperationDescriptor.IsCommittedUseSlash(effect))
            throw new InvalidOperationException("A committed-use Slash requires a single unissued direction.");
        var source = window.Action.ActorSeat;
        var (actor, target) = effect.ActorReference is null ? (frame.OwnerSeat, source) : (source, frame.OwnerSeat);
        if (!participants.At(actor).IsAlive ||
            !legality.CanUseVirtualSlashTarget(participants.At(actor), participants.At(target), CardKind.Slash,
                physicalSuit: Suit.None, effectiveColor: null, effectiveRank: 0, physicalCardIds: [],
                ignoreDistance: true, countsTowardLimit: false))
            return SkillProgramStepOutcome.Continue;

        Suspend(window.ParentFrameId, frame.Id);
        frame = frame with { CommittedUseSlash = new(window.Action.ActionId, actor, target) };
        frames.ReplaceTop(frame);
        slashes.BeginOfferedProgramVirtualSlash(frame, actor, target, standardZeroEntityAttackCompletion: true);
        return SkillProgramStepOutcome.AwaitChild;
    }

    public SkillProgramStepOutcome Follow(ProgramSkillFrame frame, int direction, int target)
    {
        frame = frames.ActiveProgram(frame.Id);
        var window = CommittedUseWindow.Require(frames, frame, SkillProgramTriggerWindow.CardUseCompleted);
        var source = window.Action.ActorSeat;
        if (source != frame.OwnerSeat || direction is not (1 or -1) || frame.CommittedUseSlash is not null ||
            frames.Find(window.ParentFrameId) is not CardUseFrame { Step: ResolutionFrameStep.Completed } original ||
            original.Action?.ActionId != window.Action.ActionId || original.TargetSeats.Count != 1)
            throw new InvalidOperationException("A follow-up requires a completed single-target use by its owner.");

        // Another skill may already have refunded this action. The new declaration has its own quota.
        if (debits.GetCardUseDebit(window.Action.ActionId) is { } debit)
            debits.TryRefundCardUseDebit(debit);
        var counted = phase.Phase == TurnPhase.Play && current.CurrentSeat == source;
        Suspend(original.Id, frame.Id);
        var issued = frame with
        {
            SelectedTargetSeats = Array.AsReadOnly(new[] { target }),
            CommittedUseSlash = new(window.Action.ActionId, source, target)
                { Direction = direction, CountsTowardLimit = counted }
        };
        frames.ReplaceTop(issued);
        var outcome = turn.BeginProgramVirtualSlash(issued, issued.SelectedTargetSeats);
        if (outcome == SkillProgramStepOutcome.Continue)
        {
            // A separate prohibition can still prevent the new use after the refund.
            cursors.Release(frame.Id);
            frames.ReplaceTop(frame);
        }
        return outcome;
    }

    private void Suspend(long parentId, long issuerId)
    {
        // The original card may still own its attack, Duel or response cursor.
        // Suspending one visible attempt can expose an older attempt below it.
        if (frames.Find(parentId) is CardUseFrame original)
            cursors.Suspend(original.Id, issuerId, NativeCursorScope.AttackAndContinuations);
        while (attacks.CurrentDamageAttempt is { } attempt)
            cursors.Suspend(attempt.ResolutionId, issuerId, NativeCursorScope.AttackAndContinuations);
        while (continuations.ActiveDuel is { } duel)
            cursors.Suspend(duel.OwnerFrameId, issuerId, NativeCursorScope.AttackAndContinuations);
        while (continuations.ActiveNullificationWindow is { } counter)
            cursors.Suspend(counter.Id, issuerId, NativeCursorScope.Nullification);
    }

    private long ParentAction(ProgramSkillFrame frame, CommittedUseSlash issued) =>
        CommittedUseWindow.Require(frames, frame, issued.Direction == 0
            ? SkillProgramTriggerWindow.CardUseCommitted : SkillProgramTriggerWindow.CardUseCompleted).Action.ActionId;

    [NativeUseValidation(82200)]
    internal void ValidateUse(CardUseFrame use)
    {
        if (!use.UsesStandardZeroEntityAttackCompletion ||
            frames.ParentOf(use.Id) is not ProgramSkillFrame { CommittedUseSlash: { } issued } frame)
            return;
        if (use.Id != issued.UseId || use.Step != ResolutionFrameStep.Completed ||
            use.CardId != 0 || use.PhysicalCardIds is not { Count: 0 } ||
            use.Action is not { Type: CardActionType.Use, PhysicalCards.Count: 0 } action ||
            action.ActionId != issued.ActionId || action.ParentActionId != issued.ParentActionId ||
            action.ActorSeat != issued.ActorSeat || ParentAction(frame, issued) != issued.ParentActionId)
            throw new InvalidOperationException("A committed-use Slash must return its own zero-entity action.");
    }

    // Attack cleanup clears the visible attack and Duel. Only now may the original
    // card's cursors become visible to its waiting program again.
    [NativeAttackReturn(NativeAttackReturnPhase.BeforeParentResume, 82200)]
    internal bool ReturnAttack(GameEngine.AttackCompletionReceipt completion)
    {
        if (frames.Top is not ProgramSkillFrame { CommittedUseSlash: { } issued } frame)
            return false;
        if (completion.ProgramFrameId != frame.Id || completion.ResolutionId != issued.UseId ||
            frames.Find(issued.UseId) is not null || ParentAction(frame, issued) != issued.ParentActionId)
            throw new InvalidOperationException("A committed-use Slash returned to a different action.");
        cursors.Release(frame.Id);
        frames.ReplaceTop(frame with { CommittedUseSlash = null });
        frames.AdvanceProgram(frame.Id);
        return true;
    }
}
