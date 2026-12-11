#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreGameEngineProgramRecoveryReceiptsRuntime
{
    SkillProgramStepOutcome IRecoverProgramResultHost.RecoverWithResult(ProgramSkillFrame frame, int targetSeat, int amount)
    {
        _coreTypedRecoveryDamageCursorOperations.HealthContinuations.BeginBoundOperationRecovery(frame, targetSeat, amount);
        var host = _programHostOperations.CreateProgramSkillHost();
        if (host.GetActor(targetSeat).IsAlive)
            host.Recover(frame.Id, frame.OwnerSeat, targetSeat, amount, null, null);
        FinishSynchronousOperationRecovery(frame.Id);
        _frames.AdvanceProgram(frame.Id);
        return SkillProgramStepOutcome.AwaitChild;
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, 71631)]
    internal bool ResumeBoundOperationRecovery(ProgramSkillFrame frame)
    {
        var health = _coreTypedRecoveryDamageCursorOperations.HealthContinuations;
        if (!health.OwnsBoundOperationRecovery(frame))
            return false;
        if (_programHostOperations.CreateProgramSkillHost().TryStartPostInstructionWindow(frame.Id))
            return true;

        health.CompleteBoundOperationRecovery(frame.Id);
        _frames.AdvanceProgram(frame.Id);
        return true;
    }

    internal void RecordProgramRecoveryRequest(ResolutionFrame? parent, RecoveryAttempt attempt) => _coreTypedRecoveryDamageCursorOperations.HealthContinuations.RecordProgramRecoveryRequest(parent, attempt);
    internal bool ProgramRecoveryReplacementReceiptMatches(ProgramSkillFrame owner, RecoveryReplacementFrame recovery) => _coreTypedRecoveryDamageCursorOperations.HealthContinuations.ProgramRecoveryReplacementReceiptMatches(owner, recovery);
    internal void RecordProgramRecoveryApplication(RecoveryFrame recovery, HpChangeContext change) => _coreTypedRecoveryDamageCursorOperations.HealthContinuations.RecordProgramRecoveryApplication(recovery, change);
    internal void FinishSynchronousOperationRecovery(long ownerId) => _coreTypedRecoveryDamageCursorOperations.HealthContinuations.FinishSynchronousOperationRecovery(ownerId);
    internal void ReturnOperationRecovery(RecoveryReplacementFrame completed) => _coreTypedRecoveryDamageCursorOperations.HealthContinuations.ReturnOperationRecovery(completed);
    internal bool ProgramRecoveryReceiptMatches(ProgramSkillFrame owner, HpChangedTriggerWindowFrame hp) => _coreTypedRecoveryDamageCursorOperations.HealthContinuations.ProgramRecoveryReceiptMatches(owner, hp);
    internal void ClearProgramRecoveryApplication(HpChangeContext change) => _coreTypedRecoveryDamageCursorOperations.HealthContinuations.ClearProgramRecoveryApplication(change);
}
