#nullable enable
namespace CardGame.Core.EngineStates;
internal sealed class CorePlayerDecisionState : Contracts.ICorePlayerDecisionNextPromptIdAccess, Contracts.ICorePlayerDecisionPendingDecisionBackingAccess
{
    private long _nextPromptId = default !;

    private PendingDecision? _pendingDecisionBacking = default !;

    ref long Contracts.ICorePlayerDecisionNextPromptIdAccess._nextPromptId => ref _nextPromptId;

    ref PendingDecision? Contracts.ICorePlayerDecisionPendingDecisionBackingAccess._pendingDecisionBacking => ref _pendingDecisionBacking;
}
