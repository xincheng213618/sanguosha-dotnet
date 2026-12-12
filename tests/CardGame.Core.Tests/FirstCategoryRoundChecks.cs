using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class FirstCategoryRoundChecks
{
    private static NativeCardUseHistoryRecordedEvent Use(long id, int turn, int owner, int actor, CardKind kind) =>
        new(new(100 + id, turn, owner, actor, kind, id, []));

    public static void Categories()
    {
        var history = new ProgramEventHistoryIndex([], []);
        IActualCardUseHistoryQueries query = history;
        history.Append(new RoundStartedEvent(1, 0));
        history.Append(new TurnStartedEvent(1, 0));
        history.Append(new ActualCardActionRecordedEvent(
            new(1, null, CardActionType.Use, 0, 0, null, null, null, CardKind.Slash, [], [], []),
            1, 0, TurnPhase.Play, 1, false));
        Require(!query.IsFirstCategoryUseThisRound(1, 0) && !query.IsFirstCategoryUseThisRound(999, 0),
            "Acceptance alone or an unknown action cannot occupy the first declaration.");
        history.Append(Use(1, 1, 0, 0, CardKind.Slash));
        history.Append(Use(2, 1, 0, 0, CardKind.Indulgence));
        history.Append(Use(3, 1, 0, 0, CardKind.Duel));
        history.Append(Use(4, 1, 0, 0, CardKind.Crossbow));
        Require(query.IsFirstCategoryUseThisRound(1, 0) && !query.IsFirstCategoryUseThisRound(1, 1) &&
            query.IsFirstCategoryUseThisRound(2, 0) && !query.IsFirstCategoryUseThisRound(3, 0) &&
            query.IsFirstCategoryUseThisRound(4, 0),
            "Basic, trick and equipment are independent per declarer. The delayed trick preceded the Duel.");

        void Respond(long id, CardKind kind, bool responseUse) => history.Append(new ActualCardActionRecordedEvent(
            new(id, null, CardActionType.Response, 1, 1, null, 1, null, kind, [], [], []),
            1, 0, TurnPhase.Play, 1, responseUse));
        Respond(5, CardKind.Slash, false);
        Respond(6, CardKind.Dodge, true);
        Respond(7, CardKind.Nullification, true);
        history.Append(new TurnEndedEvent(1, 0));
        history.Append(new TurnStartedEvent(2, 1));
        history.Append(Use(8, 2, 1, 1, CardKind.Peach));
        history.Append(Use(9, 2, 1, 1, CardKind.SupplyShortage));
        Require(!query.IsFirstCategoryUseThisRound(5, 1) && query.IsFirstCategoryUseThisRound(6, 1) &&
            query.IsFirstCategoryUseThisRound(7, 1) && !query.IsFirstCategoryUseThisRound(8, 1) &&
            !query.IsFirstCategoryUseThisRound(9, 1),
            "A played Slash does not count. Native Dodge and Nullification uses still count on the next turn.");
        history.Append(new NativeCardUseHistoryRecordedEvent(new(110, 2, 1, 1, CardKind.Crossbow, null, [])));
        history.Append(Use(11, 2, 1, 1, CardKind.Crossbow));
        Require(!query.IsFirstCategoryUseThisRound(11, 1),
            "A native declaration without an action ID still used the category.");
    }

    public static void RoundBoundary()
    {
        var committed = new List<EventEnvelope>();
        var pending = new List<IGameEvent>();
        var history = new ProgramEventHistoryIndex(committed, pending);
        history.Append(new RoundStartedEvent(1, 0));
        history.Append(new TurnStartedEvent(1, 0));
        history.Append(Use(1, 1, 0, 0, CardKind.Slash));
        history.Append(new TurnEndedEvent(1, 0));
        foreach (var fact in pending)
            committed.Add(new(new(committed.Count + 1), null, 100 + committed.Count, 1, "round", fact));
        history.ClearPending();
        history.Append(new RoundStartedEvent(2, 0));
        history.Append(new TurnStartedEvent(2, 0));
        history.Append(Use(2, 2, 0, 0, CardKind.Alcohol));
        Require(!history.IsFirstCategoryUseThisRound(1, 0) && history.IsFirstCategoryUseThisRound(2, 0),
            "The pending round start excludes earlier declarations, including queries for the old action itself.");
        pending[0] = new ActualTurnCursorReturnedEvent(1, 0);
        Require(history.IsFirstCategoryUseThisRound(1, 0) && !history.IsFirstCategoryUseThisRound(2, 0),
            "Replacing only the boundary with a same-round turn return reinstates the committed basic use.");
        history.ClearPending();
        Require(history.IsFirstCategoryUseThisRound(1, 0) && !history.IsFirstCategoryUseThisRound(2, 0) &&
            history.FindNativeUse(102) is null,
            "Rolling back the pending tail removes its declaration and preserves the committed round.");
    }
}
