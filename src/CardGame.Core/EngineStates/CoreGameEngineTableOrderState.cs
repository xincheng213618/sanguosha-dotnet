#nullable enable
namespace CardGame.Core.EngineStates;
internal sealed class CoreGameEngineTableOrderState : Contracts.ICoreGameEngineTableOrderCachedTableMovementCachedTableOrderAccess
{
    private TableSeatMovedEvent? _cachedTableMovement = default !;

    private IReadOnlyList<int>? _cachedTableOrder = default !;

    ref IReadOnlyList<int>? Contracts.ICoreGameEngineTableOrderCachedTableMovementCachedTableOrderAccess._cachedTableOrder => ref _cachedTableOrder;

    ref TableSeatMovedEvent? Contracts.ICoreGameEngineTableOrderCachedTableMovementCachedTableOrderAccess._cachedTableMovement => ref _cachedTableMovement;
}
