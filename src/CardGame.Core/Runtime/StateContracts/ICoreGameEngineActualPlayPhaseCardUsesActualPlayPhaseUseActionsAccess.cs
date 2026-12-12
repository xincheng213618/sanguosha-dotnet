#nullable enable
namespace CardGame.Core.EngineStates.Contracts;
internal interface ICoreGameEngineActualPlayPhaseCardUsesActualPlayPhaseUseActionsAccess : IProgramRuntimeOperations
{
    ref readonly Dictionary<long, int> _actualPlayPhaseUseActions { get; }
}
