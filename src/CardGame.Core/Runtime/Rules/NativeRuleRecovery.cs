using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

// An already issued native effect owns its recovery attempt and the native HP
// observers. A return always resumes that same frame, even after source loss.
internal interface INativeRuleRecoveryFrame;

internal interface INativeRuleRecovery : IProgramRuntimeOperations
{
    bool Begin(ResolutionFrame owner, int sourceSeat, int targetSeat, int amount);
    bool Drain(ResolutionFrame owner);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class NativeRuleRecovery(IProgramRuntimeFrames frames, IMatchParticipantStateAccess participants,
    CoreRecoveryReplacementEntries replacement, CoreNativeRecoveryFramesEntries recovery,
    CoreGameEngineHpChangeProgramsEntries health, IProgramRuntimeEvents events) : INativeRuleRecovery
{
    public bool Begin(ResolutionFrame owner, int sourceSeat, int targetSeat, int amount)
    {
        if (owner is not INativeRuleRecoveryFrame || frames.Top?.Id != owner.Id || amount <= 0)
            throw new InvalidOperationException("Native recovery requires its live rule producer and a positive amount.");

        var target = participants.At(targetSeat);
        if (!target.IsAlive || !target.HasHpValue)
            return false;
        if (!replacement.TryQueueRecoveryReplacement(owner.Id, sourceSeat, targetSeat, amount,
                new(RecoveryAttemptProducer.NativeFrame)))
        {
            var count = Math.Min(amount, target.MaxHp - target.Hp);
            if (count <= 0)
                return false;
            var id = recovery.BeginRecovery(owner.Id, sourceSeat, targetSeat, count);
            var (before, after) = recovery.ApplyRecovery(id);
            events.AdvanceFact(new RecoveryAppliedEvent(sourceSeat, targetSeat, after - before, after));
            frames.Pop(id, ResolutionFrameKind.Recovery);
        }
        return Drain(owner);
    }

    public bool Drain(ResolutionFrame owner)
    {
        if (owner is not INativeRuleRecoveryFrame || frames.Top?.Id != owner.Id)
            throw new InvalidOperationException("Native recovery can only drain the active rule producer's observers.");

        return health.TryBeginHpChangedProgramWindow(owner.Id, PostEventContinuation.NativeRuleRecovery);
    }

    internal static bool OwnsReplacementReturn(ResolutionFrame owner, RecoveryReplacementFrame child) =>
        owner is INativeRuleRecoveryFrame && child.Id == child.Attempt.Id && child.ParentFrameId == owner.Id &&
        child.Return is { Continuation: PostEventContinuation.NativeRuleRecovery, CardId: null, CardKind: null } &&
        child.Return.ResumeFrameId == owner.Id &&
        (child.Attempt.Completion.Producer == RecoveryAttemptProducer.NativeFrame ||
         child.Attempt is { Amount: 1, Completion: { Producer: RecoveryAttemptProducer.SilverLion, MoveReason: not null } } &&
         child.Attempt.SourceSeat == child.Attempt.TargetSeat);
}
