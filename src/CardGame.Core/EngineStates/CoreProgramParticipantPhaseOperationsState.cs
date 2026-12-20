#nullable enable
namespace CardGame.Core.EngineStates;
internal sealed class CoreProgramParticipantPhaseOperationsState : Contracts.ICoreProgramParticipantPhaseOperationsFullDiscardPhaseSuitTurnFullDiscardPhaseSuitsAccess
{
    private int _fullDiscardPhaseSuitTurn = -1;

    private List<Suit> _fullDiscardPhaseSuits = [];

    ref int Contracts.ICoreProgramParticipantPhaseOperationsFullDiscardPhaseSuitTurnFullDiscardPhaseSuitsAccess._fullDiscardPhaseSuitTurn => ref _fullDiscardPhaseSuitTurn;

    ref readonly List<Suit> Contracts.ICoreProgramParticipantPhaseOperationsFullDiscardPhaseSuitTurnFullDiscardPhaseSuitsAccess._fullDiscardPhaseSuits => ref _fullDiscardPhaseSuits;
}
