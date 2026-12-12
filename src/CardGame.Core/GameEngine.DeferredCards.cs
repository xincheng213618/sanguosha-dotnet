namespace CardGame.Core;
public sealed record DeferredPublicPileDeposit(long FrameId, int OwnerSeat, int ProviderSeat, string SkillId, string SkillInstanceId, IReadOnlyList<int> CardIds, int CreatedTurn)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ActualDiscardRecoveryPhaseKey? PlayPhase { get; init; }
}
public sealed record DeferredPublicPileDepositedEvent(DeferredPublicPileDeposit Deposit) : IGameEvent;
public sealed record DeferredPublicPileObtainedEvent(int OwnerSeat, int ProviderSeat, IReadOnlyList<int> CardIds) : IGameEvent;
