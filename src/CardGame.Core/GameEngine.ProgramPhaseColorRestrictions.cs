namespace CardGame.Core;
public sealed record ProgramPhaseColorRestriction(string SkillId, string SkillInstanceId, int OwnerSeat, int TargetSeat, int TurnNumber, bool IsRed, bool UsedSlash = false)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ActualDiscardRecoveryPhaseKey? PlayPhase { get; init; }
}
public sealed record ProgramPhaseColorRestrictionGrantedEvent(ProgramPhaseColorRestriction Restriction) : IGameEvent;
