namespace CardGame.Core;

internal sealed partial class ProgramEventHistoryIndex
{
    // These are derived versions of journal facts, never a second resolution state.
    private sealed class CardUseFactStream(int turn, int owner)
    {
        internal readonly int Turn = turn, Owner = owner;
        internal long? RetiredAt;
        internal readonly List<(long Cursor, CardUseHistoryFact Fact)> Versions = [];
    }
    private readonly Dictionary<long, CardUseFactStream> _factActions = [];
    private readonly Dictionary<long, CardUseFactStream> _factNativeUses = [];
    private readonly Dictionary<(int Turn, int Owner), List<(CardUseFactStream Stream, long FromCursor)>> _factUsesByTurn = [];
    private readonly Dictionary<(int Turn, int Owner), List<(long Cursor, CardUseHistoryFact Fact)>> _factObservations = [];
    private readonly Dictionary<(int Turn, int Owner), List<(long Cursor, CardUseHistoryFact Fact)>> _factConfirmations = [];
    private readonly Dictionary<long, List<(long Cursor, CardUseHistoryFact Fact)>> _factAcceptedActions = [];
    private readonly Dictionary<(int Turn, int Owner), List<long>> _factAcceptedByTurn = [];
    private readonly Dictionary<(int Turn, int Owner), List<(long Cursor, CardUseHistoryFact Fact)>> _factFinalizations = [];
    private readonly Dictionary<(int Turn, int Owner), List<(long Cursor, CardUseHistoryFact Fact)>> _factActualUses = [];
    private readonly Dictionary<(int Turn, int Owner), long> _actualTurnStartCursors = [];
    private readonly Dictionary<(int Turn, int Owner), CardUseHistoryPoint> _actualTurnEndPoints = [];
    private long _actualRoundStartCursor;

    public long CardUseHistoryCursor => Cursor;

    public CardUseHistoryPoint? FindTurnEndPoint(int actualTurn, int turnOwnerSeat)
    {
        SynchronizeNativeHistory();
        return _actualTurnEndPoints.GetValueOrDefault((actualTurn, turnOwnerSeat));
    }

    public IReadOnlyList<CardUseHistoryFact> ReadCardUseFacts(CardUseHistoryPoint point, CardUseHistoryView view)
    {
        SynchronizeNativeHistory();
        var key = (point.ActualTurn, point.TurnOwnerSeat);
        if (view == CardUseHistoryView.ActualUses)
        {
            if (!_factActualUses.TryGetValue(key, out var actualUses)) return [];
            var start = _actualTurnStartCursors.GetValueOrDefault(key);
            return Array.AsReadOnly(actualUses.Where(item => item.Cursor > start && item.Cursor <= point.Cursor)
                .Select(item => item.Fact.NativeUseId is { } id && _factNativeUses.TryGetValue(id, out var stream) &&
                    FactAt(stream.Versions, point.Cursor) is { } current
                        ? item.Fact with { EffectiveKind = current.EffectiveKind } : item.Fact).ToArray());
        }
        // Accepted membership/order is fixed at acceptance. Actor/Targets are observed as of the
        // cutoff; PrimaryTargets is the latest finalized/completed stage result by that cutoff.
        // Finalizations instead exposes immutable first-finalization snapshots in fact order.
        if (view == CardUseHistoryView.Accepted)
            return _factAcceptedByTurn.TryGetValue(key, out var accepted)
                ? Array.AsReadOnly(accepted.Select(id => FactAt(_factAcceptedActions[id], point.Cursor)).OfType<CardUseHistoryFact>().ToArray()) : [];
        if (view == CardUseHistoryView.Finalizations)
            return _factFinalizations.TryGetValue(key, out var finalized)
                ? Array.AsReadOnly(finalized.TakeWhile(item => item.Cursor <= point.Cursor).Select(item => item.Fact).ToArray()) : [];
        if (view is CardUseHistoryView.Observations or CardUseHistoryView.Confirmations)
            return (view == CardUseHistoryView.Confirmations ? _factConfirmations : _factObservations).TryGetValue(key, out var observations)
                ? Array.AsReadOnly(observations.TakeWhile(item => item.Cursor <= point.Cursor).Select(item => item.Fact).ToArray()) : [];
        if (!_factUsesByTurn.TryGetValue(key, out var streams)) return [];
        var result = new List<CardUseHistoryFact>();
        foreach (var membership in streams.Where(item => item.FromCursor <= point.Cursor &&
                     (item.Stream.RetiredAt is null || item.Stream.RetiredAt > point.Cursor)))
        {
            if (FactAt(membership.Stream.Versions, point.Cursor) is { } fact) result.Add(fact);
        }
        return Array.AsReadOnly(result.OrderBy(fact => fact.DeclarationCursor).ToArray());
    }

    public CardKind? FindLatestActualUseKind(int declarerSeat, Predicate<CardKind> acceptsKind)
    {
        SynchronizeNativeHistory();
        var cutoff = Cursor;
        var latestCursor = 0L;
        CardKind? latest = null;
        foreach (var (turn, uses) in _factActualUses)
        {
            var minimumCursor = Math.Max(latestCursor, _actualTurnStartCursors.GetValueOrDefault(turn));
            for (var index = uses.Count - 1; index >= 0 && uses[index].Cursor > minimumCursor; index--)
            {
                var (cursor, fact) = uses[index];
                if (cursor > cutoff || fact.DeclarerSeat != declarerSeat ||
                    ActualUseEffectiveKind(fact, cutoff) is not { } kind || !acceptsKind(kind)) continue;
                latestCursor = cursor;
                latest = kind;
                break;
            }
        }
        return latest;
    }

    public IReadOnlyList<int>? FindPreviousActualUseTargets(long nativeUseId, int declarerSeat, long? atCursor = null)
    {
        SynchronizeNativeHistory();
        if (!_nativeUses.TryGetValue(nativeUseId, out var current) ||
            !_factActualUses.TryGetValue((current.ActualTurn, current.TurnOwnerSeat), out var currentTurn) ||
            currentTurn.Find(item => item.Fact.NativeUseId == nativeUseId) is not { Fact: not null } declaration)
            return null;
        var cutoff = atCursor ?? Cursor;
        if (cutoff < declaration.Cursor || cutoff > Cursor)
            return null;

        var previous = FindPreviousActualUse(declaration.Cursor, declarerSeat);
        // Use membership comes from declarations and genuine self-supplied responses.
        // The target set is the previous use's latest accepted or confirmed target set.
        if (previous?.ActionId is { } actionId && _factAcceptedActions.TryGetValue(actionId, out var accepted) &&
            FactAt(accepted, cutoff)?.PrimaryTargets is { } primary)
            return primary;
        return previous?.NativeUseId is { } previousId && _factNativeUses.TryGetValue(previousId, out var stream)
            ? FactAt(stream.Versions, cutoff)?.PrimaryTargets : null;
    }

    public bool MatchesPreviousActualUse(long actionId, int declarerSeat)
    {
        if (ActualDeclaration(actionId, declarerSeat) is not { } current) return false;
        var previous = FindPreviousActualUse(current.DeclarationCursor, declarerSeat);
        return previous is not null &&
            (current.DeclaredSuit is { } suit && suit != Suit.None && previous.DeclaredSuit == suit ||
             current.DeclaredRank is > 0 and var rank && previous.DeclaredRank == rank);
    }

    public bool IsFirstCategoryUseThisRound(long actionId, int declarerSeat)
    {
        if (ActualDeclaration(actionId, declarerSeat) is not { EffectiveKind: { } kind } current ||
            _actualRoundStartCursor == 0 || current.DeclarationCursor <= _actualRoundStartCursor) return false;

        // Declaration order survives nested uses that finish first. Both ordinary
        // and delayed tricks belong to the same one of the three broad categories.
        static CardUseCategories Category(CardKind kind) => CardUseCategoryCatalog.Get(kind) switch
        {
            CardUseCategories.DelayedTrick => CardUseCategories.InstantTrick,
            var value => value
        };
        var category = Category(kind);
        foreach (var (turn, uses) in _factActualUses)
        {
            var start = Math.Max(_actualRoundStartCursor, _actualTurnStartCursors.GetValueOrDefault(turn));
            for (var i = uses.Count - 1; i >= 0 && uses[i].Cursor > start; i--)
            {
                var (cursor, fact) = uses[i];
                if (cursor < current.DeclarationCursor && fact.DeclarerSeat == declarerSeat &&
                    fact.EffectiveKind is { } previous && Category(previous) == category) return false;
            }
        }
        return true;
    }

    public int? FindPreviousActualUseRank(int declarerSeat, long? beforeActionId = null)
    {
        // A prospective material has no action yet. Once declared, exclude this
        // action and every later one, including a nested use by the same actor.
        long cutoff;
        if (beforeActionId is { } id)
        {
            if (ActualDeclaration(id, declarerSeat) is not { } current) return null;
            cutoff = current.DeclarationCursor;
        }
        else
        {
            SynchronizeNativeHistory();
            cutoff = Cursor + 1;
        }
        // A rankless use occupies the immediately preceding slot.
        return FindPreviousActualUse(cutoff, declarerSeat)?.DeclaredRank;
    }

    private CardUseHistoryFact? ActualDeclaration(long actionId, int declarerSeat)
    {
        SynchronizeNativeHistory();
        if (!_factActions.TryGetValue(actionId, out var stream) ||
            !_factActualUses.TryGetValue((stream.Turn, stream.Owner), out var uses))
            return null;
        var nativeId = stream.Versions[^1].Fact.NativeUseId;
        var declaration = uses.Find(item => item.Fact.ActionId == actionId ||
            nativeId is not null && item.Fact.NativeUseId == nativeId);
        if (declaration.Fact?.DeclarerSeat != declarerSeat ||
            declaration.Cursor <= _actualTurnStartCursors.GetValueOrDefault((stream.Turn, stream.Owner)))
            return null;

        return declaration.Fact;
    }

    private CardUseHistoryFact? FindPreviousActualUse(long declarationCursor, int declarerSeat)
    {
        CardUseHistoryFact? previous = null;
        long previousCursor = 0;
        foreach (var (turn, uses) in _factActualUses)
        {
            var minimumCursor = Math.Max(previousCursor, _actualTurnStartCursors.GetValueOrDefault(turn));
            for (var index = uses.Count - 1; index >= 0 && uses[index].Cursor > minimumCursor; index--)
            {
                var (cursor, fact) = uses[index];
                if (cursor >= declarationCursor || fact.DeclarerSeat != declarerSeat)
                    continue;
                (previousCursor, previous) = (cursor, fact);
                break;
            }
        }

        return previous;
    }

    private CardKind? ActualUseEffectiveKind(CardUseHistoryFact fact, long cursor) =>
        fact.NativeUseId is { } id && _factNativeUses.TryGetValue(id, out var stream) &&
        FactAt(stream.Versions, cursor) is { } current ? current.EffectiveKind : fact.EffectiveKind;

    private static CardUseHistoryFact? FactAt(IReadOnlyList<(long Cursor, CardUseHistoryFact Fact)> versions, long cursor)
    {
        var low = 0; var high = versions.Count;
        while (low < high)
        {
            var middle = low + (high - low) / 2;
            if (versions[middle].Cursor <= cursor) low = middle + 1;
            else high = middle;
        }
        return low == 0 ? null : versions[low - 1].Fact;
    }

    private void ClearCardUseFacts()
    {
        _factActions.Clear(); _factNativeUses.Clear(); _factUsesByTurn.Clear(); _factObservations.Clear(); _factConfirmations.Clear();
        _factAcceptedActions.Clear(); _factAcceptedByTurn.Clear(); _factFinalizations.Clear();
        _factActualUses.Clear(); _actualTurnStartCursors.Clear(); _actualTurnEndPoints.Clear();
        _actualRoundStartCursor = 0;
    }

    private void IndexCardUseFacts(IGameEvent payload, long cursor)
    {
        if (payload is RoundStartedEvent)
        {
            _actualRoundStartCursor = cursor;
            return;
        }
        if (payload is TurnStartedEvent started)
        {
            var key = (started.TurnNumber, started.ActorSeat);
            _actualTurnStartCursors[key] = cursor;
            _actualTurnEndPoints.Remove(key);
            return;
        }
        if (payload is TurnEndedEvent ended)
        {
            var key = (ended.TurnNumber, ended.ActorSeat);
            if (ended.TurnNumber > 0 && _actualTurnStartCursors.ContainsKey(key))
                _actualTurnEndPoints.TryAdd(key, new(ended.TurnNumber, ended.ActorSeat, cursor));
            return;
        }
        if (payload is CardResponseCompletedEvent response)
        {
            if (_factAcceptedActions.TryGetValue(response.ActionId, out var versions))
            {
                var completed = versions[^1].Fact with { Finalized = true, Completed = true, PrimaryTargets = Array.Empty<int>() };
                versions.Add((cursor, completed));
                AppendLatestStageStatus(response.ActionId, completed, cursor);
            }
            return;
        }
        if (payload is CardUseFinishedEvent finished)
        {
            if (_completedNativeActions.TryGetValue(finished.ResolutionId, out var completedActionId) &&
                _factAcceptedActions.TryGetValue(completedActionId, out var versions))
            {
                var completed = versions[^1].Fact with { Completed = true };
                versions.Add((cursor, completed));
                AppendLatestStageStatus(completedActionId, completed, cursor);
            }
            return;
        }
        int turn, owner; long? nativeId, actionId; CardActionContext? action;
        IReadOnlyList<int> targets; bool established, selfResponse = false;
        switch (payload)
        {
            case ActualCardActionRecordedEvent accepted:
                turn = accepted.ActualTurn; owner = accepted.TurnOwner;
                nativeId = null; action = accepted.Action; actionId = action.ActionId;
                targets = action.EffectiveDesignatedTargetSeats; established = false;
                selfResponse = accepted.IsSelfNativeResponseUse;
                break;
            case NativeCardUseHistoryRecordedEvent native:
                turn = native.ActualTurn ?? native.Snapshot.ActualTurn;
                owner = native.TurnOwnerSeat ?? native.Snapshot.TurnOwnerSeat;
                nativeId = native.Snapshot.NativeUseId; actionId = native.Snapshot.ActionId; action = null;
                targets = native.Snapshot.DesignatedTargets; established = false;
                break;
            case ActualCardUseTargetsFinalizedEvent finalized:
                turn = finalized.ActualTurn; owner = finalized.TurnOwner;
                nativeId = finalized.NativeUseId; action = finalized.Action; actionId = action.ActionId;
                targets = action.EffectiveDesignatedTargetSeats; established = true;
                break;
            case ActualCardUseTargetsCompletedEvent completed:
                turn = completed.ActualTurn; owner = completed.TurnOwner;
                nativeId = completed.NativeUseId; action = completed.Action; actionId = action.ActionId;
                targets = action.EffectiveDesignatedTargetSeats; established = true;
                break;
            case ActualCardUseActionUpdatedEvent updated:
                turn = updated.ActualTurn; owner = updated.TurnOwner;
                nativeId = updated.NativeUseId; action = updated.Action; actionId = action.ActionId;
                targets = action.EffectiveDesignatedTargetSeats; established = false;
                break;
            default: return;
        }
        _factActions.TryGetValue(actionId ?? -1, out var acceptedStream);
        _factNativeUses.TryGetValue(nativeId ?? -1, out var nativeStream);
        var stream = nativeStream ?? acceptedStream;
        if (stream is null)
        {
            stream = new(turn, owner);
            if (!_factUsesByTurn.TryGetValue((turn, owner), out var uses)) _factUsesByTurn[(turn, owner)] = uses = [];
            uses.Add((stream, cursor));
        }
        if (nativeStream is not null && acceptedStream is not null && nativeStream != acceptedStream)
        {
            // The alias becomes known here. Do not rewrite either identity's
            // earlier versions or make earlier as-of reads depend on the future.
            acceptedStream.RetiredAt = cursor;
            if (stream.Turn != acceptedStream.Turn || stream.Owner != acceptedStream.Owner)
                _factUsesByTurn[(acceptedStream.Turn, acceptedStream.Owner)].Add((stream, cursor));
        }
        if (actionId is { } id) _factActions[id] = stream;
        if (nativeId is { } useId) _factNativeUses[useId] = stream;
        var previous = stream.Versions.LastOrDefault().Fact;
        var acceptedFact = acceptedStream?.Versions.FirstOrDefault().Fact;
        var actor = action?.ActorSeat ?? ((NativeCardUseHistoryRecordedEvent)payload).Snapshot.ActorSeat;
        var nativeFact = payload as NativeCardUseHistoryRecordedEvent;
        var confirmation = nativeFact?.Confirmation;
        var effectiveKind = action?.EffectiveKind ?? nativeFact!.Snapshot.EffectiveKind;
        var fact = new CardUseHistoryFact(nativeId ?? previous?.NativeUseId, actionId ?? previous?.ActionId,
            actor, acceptedFact?.DeclarerSeat ?? previous?.DeclarerSeat ?? actor, action?.Type ?? acceptedFact?.Type ?? previous?.Type ?? CardActionType.Use,
            selfResponse || acceptedFact?.IsSelfNativeResponseUse == true || previous?.IsSelfNativeResponseUse == true, targets,
            established || previous?.Established == true, stream.Versions.Count == 0 ? cursor : stream.Versions[0].Fact.DeclarationCursor)
        {
            DeclaredKind = nativeFact?.Snapshot.DeclaredKind ?? previous?.DeclaredKind,
            EffectiveKind = effectiveKind,
            DeclaredSuit = nativeFact?.Snapshot.DeclaredSuit ?? previous?.DeclaredSuit ??
                (action is null ? null : action.EffectiveSuit ?? Suit.None),
            DeclaredRank = nativeFact?.Snapshot.DeclaredRank ?? previous?.DeclaredRank ??
                (selfResponse && action?.EffectiveRank is > 0 ? action.EffectiveRank : null),
            Phase = confirmation?.Phase ?? previous?.Phase,
            ConfirmedTargets = confirmation?.Targets ?? previous?.ConfirmedTargets,
            PrimaryTargets = confirmation is not null
                ? ActualCardUseTargets.PrincipalTargets(effectiveKind, actor, confirmation.Targets, confirmation.Targets)
                : previous?.PrimaryTargets,
            ConfirmationCursor = confirmation is null ? previous?.ConfirmationCursor : cursor
        };
        fact = IndexAcceptedStage(payload, cursor, fact);
        stream.Versions.Add((cursor, fact));
        // Native declarations occupy their actual declaration position, even
        // without an Action. Accepted-only requests do not occupy a use slot.
        // A genuine self-supplied native response is itself a real use at its
        // accepted response boundary. Later role changes cannot change its actor.
        if (payload is NativeCardUseHistoryRecordedEvent declaration &&
                !_nativeUses.ContainsKey(declaration.Snapshot.NativeUseId) ||
            payload is ActualCardActionRecordedEvent { Action.Type: CardActionType.Response,
                IsSelfNativeResponseUse: true } acceptedResponse && !_actualActions.ContainsKey(acceptedResponse.Action.ActionId))
        {
            if (!_factActualUses.TryGetValue((turn, owner), out var uses)) _factActualUses[(turn, owner)] = uses = [];
            uses.Add((cursor, fact with { DeclarationCursor = cursor }));
        }
        if (!_factObservations.TryGetValue((turn, owner), out var observations)) _factObservations[(turn, owner)] = observations = [];
        observations.Add((cursor, fact));
        if (confirmation is not null)
        {
            if (!_factConfirmations.TryGetValue((turn, owner), out var confirmations)) _factConfirmations[(turn, owner)] = confirmations = [];
            // A confirmation observes its original native target payload. It
            // does not replace the latest stream's designated-target relation.
            confirmations.Add((cursor, fact with { Targets = confirmation.Targets }));
        }
    }

    private CardUseHistoryFact IndexAcceptedStage(IGameEvent payload, long cursor, CardUseHistoryFact fact)
    {
        if (fact.ActionId is not { } actionId) return fact;
        if (payload is ActualCardActionRecordedEvent accepted && !_factAcceptedActions.ContainsKey(actionId))
        {
            var issued = fact with
            {
                DeclarerSeat = accepted.Action.ActorSeat,
                AcceptedActualTurn = accepted.ActualTurn, AcceptedTurnOwnerSeat = accepted.TurnOwner,
                AcceptedPhase = accepted.Phase, AcceptedPlayPhaseInstanceId = accepted.PlayPhaseInstanceId,
                AcceptedCursor = cursor, PrimaryTargets = null
            };
            _factAcceptedActions.Add(actionId, [(cursor, issued)]);
            if (!_factAcceptedByTurn.TryGetValue((accepted.ActualTurn, accepted.TurnOwner), out var actions))
                _factAcceptedByTurn[(accepted.ActualTurn, accepted.TurnOwner)] = actions = [];
            actions.Add(actionId);
            return WithAcceptedStage(fact, issued);
        }
        if (!_factAcceptedActions.TryGetValue(actionId, out var versions)) return fact;
        var previous = versions[^1].Fact;
        var stage = WithAcceptedStage(fact, previous) with { PrimaryTargets = previous.PrimaryTargets };
        if (payload is ActualCardUseTargetsFinalizedEvent finalized && !_finalizedActions.ContainsKey(finalized.NativeUseId))
        {
            var finalizedFact = stage with { Finalized = true, PrimaryTargets = finalized.PrimaryTargets };
            var key = (stage.AcceptedActualTurn!.Value, stage.AcceptedTurnOwnerSeat!.Value);
            if (!_factFinalizations.TryGetValue(key, out var finalizations)) _factFinalizations[key] = finalizations = [];
            finalizations.Add((cursor, finalizedFact));
            stage = _completedActualActions.ContainsKey(actionId) ? stage with { Finalized = true } : finalizedFact;
        }
        else if (payload is ActualCardUseTargetsCompletedEvent completed && !_completedActualActions.ContainsKey(actionId))
            stage = stage with { Finalized = true, Completed = _completedNativeUses.Contains(completed.NativeUseId),
                PrimaryTargets = completed.PrimaryTargets };
        versions.Add((cursor, stage));
        return WithAcceptedStage(fact, stage);
    }

    private static CardUseHistoryFact WithAcceptedStage(CardUseHistoryFact fact, CardUseHistoryFact stage) => fact with
    {
        DeclarerSeat = stage.DeclarerSeat, AcceptedActualTurn = stage.AcceptedActualTurn,
        AcceptedTurnOwnerSeat = stage.AcceptedTurnOwnerSeat, AcceptedPhase = stage.AcceptedPhase,
        AcceptedPlayPhaseInstanceId = stage.AcceptedPlayPhaseInstanceId, AcceptedCursor = stage.AcceptedCursor,
        Finalized = stage.Finalized, Completed = stage.Completed
    };

    private void AppendLatestStageStatus(long actionId, CardUseHistoryFact stage, long cursor)
    {
        if (_factActions.TryGetValue(actionId, out var stream) && stream.Versions.Count > 0)
            stream.Versions.Add((cursor, WithAcceptedStage(stream.Versions[^1].Fact, stage)));
    }

}
