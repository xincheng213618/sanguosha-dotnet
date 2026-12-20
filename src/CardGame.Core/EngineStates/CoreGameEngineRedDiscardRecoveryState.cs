#nullable enable
namespace CardGame.Core.EngineStates;
internal sealed class CoreGameEngineRedDiscardRecoveryState : Contracts.ICoreGameEngineRedDiscardRecoveryTurnRedDiscardCountTurnRedDiscardTurnAccess
{
    private int _turnRedDiscardCount = default !;

    private int _turnRedDiscardTurn = -1;

    ref int Contracts.ICoreGameEngineRedDiscardRecoveryTurnRedDiscardCountTurnRedDiscardTurnAccess._turnRedDiscardTurn => ref _turnRedDiscardTurn;

    ref int Contracts.ICoreGameEngineRedDiscardRecoveryTurnRedDiscardCountTurnRedDiscardTurnAccess._turnRedDiscardCount => ref _turnRedDiscardCount;
}
