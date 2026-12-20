#nullable enable
namespace CardGame.Core.EngineStates;
internal sealed class CoreGameEngineActualPlayPhaseCardUsesState : Contracts.ICoreGameEngineActualPlayPhaseCardUsesActualPlayPhaseUseActionsAccess
{
    private Dictionary<long, ActualPlayPhaseUse> _actualPlayPhaseUseActions = [];

    ref readonly Dictionary<long, ActualPlayPhaseUse> Contracts.ICoreGameEngineActualPlayPhaseCardUsesActualPlayPhaseUseActionsAccess._actualPlayPhaseUseActions => ref _actualPlayPhaseUseActions;
}
