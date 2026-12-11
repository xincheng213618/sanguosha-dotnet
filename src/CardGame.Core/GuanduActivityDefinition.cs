namespace CardGame.Core;

public enum GuanduBattleEvent
{
    TenWinsTenLosses, WuchaoFire, GrainShortage, SlayTheGenerals, HoldTheLine,
    Standoff, SlowAdvance, Underdog, Arrogance
}
public enum GuanduSeatRole { General, Commander }
public enum GuanduRuleSet { Legacy, Activity2026 }

/// <summary>Fixed-commander activity setup and edition-specific match policies.</summary>
public sealed record GuanduActivityDefinition(
    IReadOnlyDictionary<string, IReadOnlyList<string>> GeneralPools,
    IReadOnlyDictionary<string, string> Commanders,
    IReadOnlyList<GuanduBattleEvent> Events,
    IReadOnlyList<IReadOnlyList<string>> SeatLayouts,
    int PlayerTier = 5, int CandidateCount = 6)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public GuanduRuleSet RuleSet { get; init; }
}

public sealed record GuanduActivitySnapshot(GuanduBattleEvent Event, int RoundNumber,
    int PlayerCommanderSeat, int OpponentCommanderSeat, bool DeckExhausted,
    string PlayerTeamId, GuanduSeatRole HumanRole, int LayoutIndex);

public sealed record GuanduBattleConfiguredEvent(GuanduBattleEvent Event, int LayoutIndex,
    int CaoCommanderSeat, int YuanCommanderSeat, string PlayerTeamId, GuanduSeatRole HumanRole) : IGameEvent;
public sealed record GuanduDeckExhaustedEvent(int ActualTurnNumber) : IGameEvent;
