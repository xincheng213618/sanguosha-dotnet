#nullable enable
namespace CardGame.Core.EngineStates;
internal sealed class CorePhysicalCardPopulationState : Contracts.ICorePhysicalCardPopulationInitialCardCountAccess
{
    private int _initialCardCount = default !;

    ref int Contracts.ICorePhysicalCardPopulationInitialCardCountAccess._initialCardCount => ref _initialCardCount;
}
