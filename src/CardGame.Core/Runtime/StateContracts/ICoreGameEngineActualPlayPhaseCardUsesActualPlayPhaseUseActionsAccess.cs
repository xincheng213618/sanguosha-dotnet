#nullable enable
namespace CardGame.Core.EngineStates.Contracts;
internal interface ICoreGameEngineActualPlayPhaseCardUsesActualPlayPhaseUseActionsAccess : IProgramRuntimeOperations
{
    ref readonly Dictionary<long, ActualPlayPhaseUse> _actualPlayPhaseUseActions { get; }
}
