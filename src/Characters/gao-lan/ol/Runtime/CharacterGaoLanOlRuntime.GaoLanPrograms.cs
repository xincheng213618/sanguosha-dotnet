#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterGaoLanOlRuntime
{
    SkillProgramStepOutcome IGaoLanProgramHost.XizhenResponseBenefit(ProgramSkillFrame frame)
    {
        var holders = _coreMatchParticipantsPlayersAccess._players.Where(player => player.IsAlive && player.Markers.ContainsKey(PlayerMarkerKind.XiZhen)).ToArray();
        if (holders is not [{ HasHpValue: true } holder])
            return SkillProgramStepOutcome.Continue;

        var active = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
        _coreRuntimeOperations.ReplaceRuntimeTop(active with
        {
            OperationRecovery = new(new(frame.Id, frame.InstructionIndex, frame.GameplayHash), frame.OwnerSeat, holder.Seat, 1)
        });
        _kernelCoreGameEngineAdvancedLifecycleHostOperations.CreateProgramSkillHost().Recover(frame.Id, frame.OwnerSeat, holder.Seat, 1, null, null);
        _coreProgramRecoveryReceiptsOperations.FinishSynchronousOperationRecovery(frame.Id);
        _coreRuntimeOperations.AdvanceRuntimeProgram(frame.Id);
        return SkillProgramStepOutcome.AwaitChild;
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, 71630)]
    internal bool ResumeXizhenProgramResponseBenefit(ProgramSkillFrame frame)
    {
        if (frame.OperationRecovery is not { } recovery ||
            ProgramInstructionResolver.Default.Resolve(frame, _contentRegistryOperations._contentRegistry.GetSkill(frame.SkillId).Program!)
                .GetPausedInstruction(frame.InstructionIndex).Effect.Op != SkillProgramEffectOp.XiZhenResponseBenefit)
            return false;
        if (!recovery.BelongsTo(frame) || recovery.SourceSeat != frame.OwnerSeat || recovery.RequestedAmount != 1)
            throw new InvalidOperationException("Xizhen lost its original recovery request.");
        if (_kernelCoreGameEngineAdvancedLifecycleHostOperations.CreateProgramSkillHost().TryStartPostInstructionWindow(frame.Id))
            return true;

        frame = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
        if (frame.OperationRecovery?.Result is null)
            throw new InvalidOperationException("Xizhen resumed before its recovery returned.");
        _coreRuntimeOperations.ReplaceRuntimeTop(frame with { OperationRecovery = null });
        if (_coreMatchOutcomeWinnerAccess._winner == Winner.None && _coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat].IsAlive)
        {
            var holder = _coreMatchParticipantsPlayersAccess._players[recovery.TargetSeat];
            var draw = _coreTreatedWoundedOperations.IsRuleWounded(holder) ? 1 : 2;
            _coreProgramLifecycleOperations.DrawProgramCards(frame.Id, frame.OwnerSeat, draw, null, null,
                SkillProgramCardSetVisibility.Private, new($"skill-program.{frame.SkillId}.xizhen"));
        }

        _coreRuntimeOperations.AdvanceRuntimeProgram(frame.Id);
        return true;
    }
}
