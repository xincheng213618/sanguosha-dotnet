#nullable enable
namespace CardGame.Core.NativeOwners;
internal readonly struct ProgramTriggerActionFactQueries(
    Func<RuntimeEntries.CoreGameEngineCurrentTurnUseKindsEntries> getCoreGameEngineCurrentTurnUseKindsRuntime,
    Func<RuntimeEntries.CoreGameEnginePlayCardHistoryEntries> getCoreGameEnginePlayCardHistoryRuntime,
    Func<RuntimeEntries.CoreNativeCardContinuationCursorsEntries> getNativeCardContinuationCursors) : IProgramTriggerActionFactQueries
{
    public bool TracksActualTurnUseOrdinal => getCoreGameEngineCurrentTurnUseKindsRuntime().TracksActualTurnUseOrdinal;

    public int? CapturedActualTurnActorUseOrdinal(CardActionContext action) => getCoreGameEngineCurrentTurnUseKindsRuntime().CapturedActualTurnActorUseOrdinal(action);
    public int? CardActionOpponentSeat(CardActionContext action) =>
        action is { Type: CardActionType.Response, EffectiveKind: CardKind.Nullification }
            ? getNativeCardContinuationCursors().ActiveNullificationWindow?.DirectlyAnsweredCounterspell(action.ActionId)?.ActorSeat ?? action.OpponentSeat
            : action.OpponentSeat;
    public bool TracksPlayCardHistory => getCoreGameEnginePlayCardHistoryRuntime().TracksPlayCardHistory;

    public bool MatchesPreviousPlayCard(CardActionContext action) => getCoreGameEnginePlayCardHistoryRuntime().MatchesPreviousPlayCard(action);
    public bool PreviousPlayCardIsBasic(CardActionContext action) => getCoreGameEnginePlayCardHistoryRuntime().PreviousPlayCardIsBasic(action);
}
