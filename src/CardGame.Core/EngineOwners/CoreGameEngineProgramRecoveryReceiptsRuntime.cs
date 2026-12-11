#nullable enable

namespace CardGame.Core.EngineOwners;
[Core.ProgramRuntimeModule, Core.ProgramCapability]
internal sealed partial class CoreGameEngineProgramRecoveryReceiptsRuntime(
    RuntimeEntries.CoreGameEngineTypedRecoveryDamageCursorEntries _coreTypedRecoveryDamageCursorOperations,
    IKernelCreateProgramSkillHostOperations _programHostOperations,
    IProgramRuntimeFrames _frames) : IRecoverProgramResultHost
{
}
