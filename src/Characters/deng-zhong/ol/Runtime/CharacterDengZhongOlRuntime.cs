namespace CardGame.Core;

[ProgramRuntimeModule]
[ProgramPassiveFactRequirements(CharacterDengZhongOlRuntime.Gengzhan, ProgramTrackedFact.ActualPlayPhase)]
internal static class CharacterDengZhongOlRuntime
{
    private const string Gengzhan = "ol:gengzhan";
    private const string Release = "gengzhan-release";

    [ProgramPipelineHook(ProgramPipelinePhase.BindSlashAllowanceToPlayPhase, 79920)]
    internal static bool IsGengzhanPlayAllowance(ProgramSkillFrame frame) => frame is
        {
            SkillId: Gengzhan, TriggerId: Release, ActivationId: Release,
            WindowContext: { Window: SkillProgramTriggerWindow.PlayPhaseStarting, ParentFrameId: > 0 } context
        } && context.OwnerSeat == frame.OwnerSeat && context.SourceSeat == frame.OwnerSeat && context.TargetSeat == frame.OwnerSeat;
}
