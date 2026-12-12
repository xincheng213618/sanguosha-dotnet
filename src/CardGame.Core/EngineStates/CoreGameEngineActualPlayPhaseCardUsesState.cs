#nullable enable
namespace CardGame.Core.EngineStates;
internal sealed class CoreGameEngineActualPlayPhaseCardUsesState : Contracts.ICoreGameEngineActualPlayPhaseCardUsesActualPlayPhaseUseActionsAccess
{
    private Dictionary<long, int> _actualPlayPhaseUseActions = [];
    internal ref readonly Dictionary<long, int> ReferenceToActualPlayPhaseUseActions => ref _actualPlayPhaseUseActions;

    ref readonly Dictionary<long, int> Contracts.ICoreGameEngineActualPlayPhaseCardUsesActualPlayPhaseUseActionsAccess._actualPlayPhaseUseActions => ref _actualPlayPhaseUseActions;
}
