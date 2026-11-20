#nullable enable

namespace CardGame.Core.EngineOwners;
[Core.ProgramRuntimeModule, Core.ProgramCapability]
internal sealed partial class CharacterGaoLanOlRuntime(
    IKernelContentRegistryAccess _contentRegistryOperations,
    RuntimeEntries.CoreGameEngineProgramLifecycleEntries _coreProgramLifecycleOperations,
    RuntimeEntries.CoreGameEngineProgramRecoveryReceiptsEntries _coreProgramRecoveryReceiptsOperations,
    RuntimeEntries.CoreGameEngineRuntimeEntries _coreRuntimeOperations,
    RuntimeEntries.CoreGameEngineTreatedWoundedEntries _coreTreatedWoundedOperations,
    IKernelCreateProgramSkillHostOperations _kernelCoreGameEngineAdvancedLifecycleHostOperations,
    EngineStates.Contracts.ICoreMatchParticipantsPlayersAccess _coreMatchParticipantsPlayersAccess,
    EngineStates.Contracts.ICoreMatchOutcomeWinnerAccess _coreMatchOutcomeWinnerAccess) : IGaoLanProgramHost
{
}
