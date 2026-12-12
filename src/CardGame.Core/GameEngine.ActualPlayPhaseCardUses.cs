namespace CardGame.Core;
/// <summary>Immutable content opt-in, independent of any general identity.</summary>
internal interface IActualPlayPhaseUseLedgerOperation
{
}

internal interface IActualPlaySuitCounts : IProgramSelectionQuery
{
    int CountUses(int seat, Suit suit);
}

internal readonly record struct ActualPlayPhaseUse(int Ordinal, Suit EffectiveSuit, CardKind EffectiveKind);

public sealed record ActualPlayPhaseCardUseState(int ActorSeat, int TurnNumber, int PhaseInstanceId, int UseCount);
public sealed record ActualPlayPhaseCardUseRecordedEvent(ActualPlayPhaseCardUseState State, long CardActionId) : IGameEvent
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public CardKind? EffectiveCardKind { get; init; }
}
