#nullable enable

namespace CardGame.Core.EngineOwners;
[Core.ProgramRuntimeModule,
    Core.ProgramCapability]
internal sealed partial class CharacterLouGuiMobileShiRuntime(
    IKernelCardZoneStoreAccess _cardZonesOperations,
    IKernelContentRegistryAccess _contentRegistryOperations,
    IKernelMatchRandomAccess _randomOperations,
    IKernelFrameStoreAccess _resolutionStackOperations,
    RuntimeEntries.CoreGameEngineProgramContinuationsEntries _coreProgramContinuationsOperations,
    IActualDiscardRecoveryPhaseQueries phases,
    IOwnedCardMoveQueries moves,
    INativeLogicalDiscardOperations discards,
    IProgramRuntimeFrames frames,
    INativeCardUseAdmission admission,
    IBoundCardMovementContinuationHost movements,
    RuntimeEntries.CoreGameEngineProgramLifecycleEntries _coreProgramLifecycleOperations,
    RuntimeEntries.CoreGameEngineRuntimeEntries _coreRuntimeOperations,
    RuntimeEntries.CoreGameEngineSkillProgramsEntries _coreSkillProgramsOperations,
    RuntimeEntries.CoreMatchLogEntries _coreMatchLogOperations,
    RuntimeEntries.CoreNativePromptBoundaryEntries _coreNativePromptBoundaryOperations,
    RuntimeEntries.CorePendingDecisionPolicyPipelineEntries _corePendingDecisionPolicyPipelineOperations,
    RuntimeEntries.CorePhysicalMovementFacadesEntries _corePhysicalMovementFacadesOperations,
    RuntimeEntries.CorePhysicalOwnedCardQueriesEntries _corePhysicalOwnedCardQueriesOperations,
    IKernelAdvanceEventRulesAndQueueFactOperations _kernelCoreGameEngineRuleProgressionOperations,
    EngineStates.Contracts.ICoreActualTurnProgressTurnNumberAccess _coreActualTurnProgressTurnNumberAccess,
    EngineStates.Contracts.ICoreMatchOutcomeStatusWinnerAccess _coreMatchOutcomeStatusWinnerAccess,
    EngineStates.Contracts.ICoreMatchParticipantsPlayersAccess _coreMatchParticipantsPlayersAccess) : IShiLouGuiHost
{
}
