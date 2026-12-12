#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreGameEngineResponseEntityExchangeRuntime
{
    [ProgramTargetWindow(ProgramTargetWindowStage.FinalizedAfterCategory, 110)]
    internal bool ResponseEntityExchangeFinalizedAfterCategoryTargetWindow(ProgramTargetCardWindowQuery query) => _contentRegistryOperations._contentRegistry.ProgramDependencies.HasTriggerOperation(SkillProgramEffectOp.ExchangeRespondedCardEntities) && CoreNativeCardClassificationsRuntime.IsOrdinaryTrick(query.Kind);
    internal IEnumerable<IGameEvent> ResponseExchangeHistory() => _coreCommandJournalStorageEventsPendingEventsAccess._events.Select(e => e.Payload).Concat(_coreCommandJournalStorageEventsPendingEventsAccess._pendingEvents);
    internal bool HasResponseEntityExchangeObservers() => _coreMatchParticipantsPlayersAccess._players.Any(p => p.IsAlive && (_coreNationalSkillsOperations.GetSkillBindingShard(p)?.GetInstanceTriggers(SkillProgramTriggerWindow.CardResponseAccepted) ?? []).Any(b => b.Trigger.Effects.Any(e => e.Op == SkillProgramEffectOp.ExchangeRespondedCardEntities)));
    internal IReadOnlyList<ProgramResponseExchangeStateSnapshot>? GetResponseExchangeStateSnapshots()
    {
        var states = _coreMatchParticipantsPlayersAccess._players.SelectMany(p => (_coreNationalSkillsOperations.GetSkillBindingShard(p)?.GetInstanceTriggers(SkillProgramTriggerWindow.CardResponseAccepted) ?? []).SelectMany(b => b.Trigger.Effects.Where(e => e.Op == SkillProgramEffectOp.ExchangeRespondedCardEntities).Select(e => new ProgramResponseExchangeStateSnapshot(p.Seat, b.SkillId, b.SkillInstanceId, e.StateId!, ResponseExchangeUpgraded(p.Seat, b.SkillId, b.SkillInstanceId, e.StateId!))))).Distinct().ToArray();
        return states.Length == 0 ? null : Array.AsReadOnly(states);
    }

    internal IReadOnlyList<TurnProhibitedPhysicalCardsSnapshot>? GetResponseEntityRestrictionSnapshots()
    {
        var states = ResponseExchangeHistory().OfType<ProgramResponseEntityClaimedEvent>()
            .Where(e => e.Restricted && e.TurnNumber == _coreActualTurnProgressCurrentSeatTurnNumberAccess._turnNumber &&
                e.TurnSeat == _coreActualTurnProgressCurrentSeatTurnNumberAccess._currentSeat)
            .Select(e => new TurnProhibitedPhysicalCardsSnapshot(e.RecipientSeat, e.OwnerSeat, e.SkillId, e.SkillInstanceId,
                Array.AsReadOnly(e.HandDeliveries.Select(move => move.CardId).ToArray()), e.TurnNumber, e.TurnSeat)).ToArray();
        return states.Length == 0 ? null : Array.AsReadOnly(states);
    }

    internal bool ResponseExchangeUpgraded(int owner, string skill, string instance, string state) => ResponseExchangeHistory().OfType<ProgramResponseExchangeUpgradedEvent>().Any(e => e.OwnerSeat == owner && e.SkillId == skill && e.SkillInstanceId == instance && e.StateId == state);
    internal bool IsExchangedCardClaim(long actionId, int cardId) =>
        _resolutionStackOperations._resolutionStack.OfType<CardUseFrame>().SingleOrDefault(use => use.Action?.ActionId == actionId) is { } use
            ? _nativeMaterialClaims.HasRelinquishedMaterial(use.Id, cardId)
            : _resolutionStackOperations._resolutionStack.OfType<CardUseFrame>().Any(incoming =>
                incoming.ResponseDeliveries?.Any(delivery => delivery.ActionId == actionId && delivery.CardId == cardId) == true) ||
              ResponseExchangeHistory().OfType<ProgramResponseEntityClaimedEvent>().Any(e => e.ClaimedActionId == actionId && e.CardIds.Contains(cardId));
    internal bool IsResponseEntityRestricted(int seat, int id)
    {
        foreach (var claim in _coreProgramEventHistoryOperations.Value.ProgramEventHistory<ProgramResponseEntityClaimedEvent>())
            if (claim.Restricted && claim.RecipientSeat == seat && claim.TurnNumber == _coreActualTurnProgressCurrentSeatTurnNumberAccess._turnNumber &&
                claim.TurnSeat == _coreActualTurnProgressCurrentSeatTurnNumberAccess._currentSeat && claim.HandDeliveries.Any(move => move.CardId == id))
                return true;
        return false;
    }

    internal Card EntityAtCurrentLocation(int id) => _cardZonesOperations._cardZones.CardsAt(_cardZonesOperations._cardZones.GetLocation(id)).Single(c => c.Id == id);

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, 3)]
    internal void CaptureAcceptedResponseExchangeMaterials(CardActionAcceptedEvent accepted)
    {
        var response = accepted.Action;
        if (response.Type != CardActionType.Response || response.PhysicalCards.Count == 0)
            return;
        if (!_contentRegistryOperations._contentRegistry.ProgramDependencies.HasTriggerOperation(SkillProgramEffectOp.ExchangeRespondedCardEntities))
            return;

        var parent = response.EffectiveKind == CardKind.Nullification
            ? _coreNativeCardContinuationCursorsOperations.ActiveNullificationWindow
            : _resolutionStackOperations._resolutionStack.LastOrDefault();
        if (parent is null || parent.ResponseExchangeAcceptedMaterials?.ActionId == response.ActionId)
            return;
        var entries = new List<ResponseExchangeMaterialEntry>(response.PhysicalCards.Count);
        foreach (var cost in response.PhysicalCards)
        {
            var location = _cardZonesOperations._cardZones.GetLocation(cost.CardId);
            if (location.Zone is CardZoneKind.Processing or CardZoneKind.DiscardPile &&
                _zoneEntries.CurrentEntry(location, cost.CardId) is { } sequence && sequence > 0)
                entries.Add(new(cost.CardId, location, (int)sequence));
        }

        var depth = parent is NullificationWindowFrame { ResponseRuleNode: { } node } counterspell &&
            node.Action.ActionId == response.ActionId && node.ChainDepth == counterspell.ChainDepth
            ? counterspell.ChainDepth : (int?)null;
        var previous = parent.ResponseExchangeAcceptedMaterials;
        _coreRuntimeOperations.ReplaceRuntimeFrame(parent.Id, parent with
        {
            ResponseExchangeAcceptedMaterials = new(response.ActionId, entries.AsReadOnly())
            {
                CounterspellDepth = depth,
                AnsweredCounterspell = depth is > 1 && previous is not null && previous.CounterspellDepth == depth - 1
                    ? new(previous.ActionId, previous.Entries) : null
            }
        });
    }

    private bool IsCurrentResponseEntry(ResponseExchangeMaterialEntry entry) =>
        _zoneEntries.CurrentEntry(entry.Location, entry.CardId) == entry.EntrySequence;

    private IReadOnlyList<ResponseExchangeMaterialEntry> CurrentAcceptedResponseEntries(ProgramCardTriggerWindowFrame window)
    {
        if (_resolutionStackOperations._resolutionStack.SingleOrDefault(parent => parent.Id == window.ParentFrameId)
                ?.ResponseExchangeAcceptedMaterials is not { } accepted || accepted.ActionId != window.Action.ActionId)
            return [];
        var canFinishBeforeWindow = window.Continuation == ProgramCardContinuation.NullificationResponse &&
            window.Action.ConversionChain.Count != 0;
        return Array.AsReadOnly(accepted.Entries.Select(entry => CurrentResponseEntry(entry, canFinishBeforeWindow))
            .OfType<ResponseExchangeMaterialEntry>().ToArray());
    }

    private ResponseExchangeMaterialEntry? CurrentResponseEntry(ResponseExchangeMaterialEntry entry, bool canFinishBeforeWindow)
    {
        if (IsCurrentResponseEntry(entry))
            return entry;
        // Extended counterspells accept their materials before synchronously finishing them.
        if (!canFinishBeforeWindow || entry.Location != CardLocation.Processing ||
            _zoneEntries.CurrentEntry(CardLocation.DiscardPile, entry.CardId) is not { } discardSequence ||
            discardSequence <= entry.EntrySequence)
            return null;
        var finish = _movementHistory.Last(move => move.CardId == entry.CardId && move.Sequence == discardSequence);
        if (finish is null || finish.From != CardLocation.Processing || finish.To != CardLocation.DiscardPile ||
            finish.Reason != CardMoveReasons.ResponseFinished)
            return null;
        var previous = _movementHistory.Last(move => move.CardId == entry.CardId && move.From != move.To && move.Sequence < discardSequence);
        return previous?.Sequence == entry.EntrySequence ? new(entry.CardId, CardLocation.DiscardPile, finish.Sequence) : null;
    }

    private bool DeliversOriginalResponseExchangeCard(int owner, string skill, string instance, SkillProgramEffect effect) =>
        effect.ResponseExchangeMode != ProgramResponseExchangeMode.ClaimResponseOnly &&
        !ResponseExchangeUpgraded(owner, skill, instance, effect.StateId!);

    private bool IsAnsweredCounterspellCurrent(CardActionContext response, CardActionContext original)
    {
        if (_coreNativeCardContinuationCursorsOperations.ActiveNullificationWindow is not
                { ChainDepth: > 1, ResponseRuleNode: { } node, ResponseExchangeAcceptedMaterials: { AnsweredCounterspell: { } answered } accepted } window ||
            node.Action.ActionId != response.ActionId || node.ChainDepth != window.ChainDepth ||
            accepted.ActionId != response.ActionId || accepted.CounterspellDepth != window.ChainDepth || answered.ActionId != original.ActionId)
            return false;

        return answered.Entries.Count == original.PhysicalCards.Count && original.PhysicalCards.All(cost =>
            answered.Entries.Any(entry => entry.CardId == cost.CardId && CurrentResponseEntry(entry, original.ConversionChain.Count != 0) is not null));
    }

    internal CardActionContext? ActualRespondedAction(CardActionContext response)
    {
        if (response.Type != CardActionType.Response)
            return null;
        // The old ParentActionId remains the outer trick for compatibility. In a
        // counterspell chain, the directly answered action is the prior counterspell.
        if (response.EffectiveKind == CardKind.Nullification && _coreNativeCardContinuationCursorsOperations.ActiveNullificationWindow is { ChainDepth: > 1 })
            return ResponseExchangeHistory().OfType<CardActionAcceptedEvent>().Select(e => e.Action).LastOrDefault(a => a.ActionId != response.ActionId && a.Type == CardActionType.Response && a.EffectiveKind == CardKind.Nullification && a.ParentActionId == response.ParentActionId);
        if (response.ParentActionId is not { } parentId)
            return null;
        return ResponseExchangeHistory().OfType<CardActionAcceptedEvent>().Select(e => e.Action).LastOrDefault(a => a.ActionId == parentId);
    }

    internal bool CanExchangeResponseEntities(int owner, string skill, string instance, SkillProgramEffect effect, CardActionContext response)
    {
        var original = ActualRespondedAction(response);
        if (original is null || original.ActorSeat != owner || response.ActorSeat == owner || original.Type != CardActionType.Use && original.EffectiveKind != CardKind.Nullification || response.PhysicalCards.Count == 0 || response.ConversionChain.Any(_coreWushuangJinzhiOperations.IsWushuangJinzhiSource) || response.PhysicalCards.Any(c => IsExchangedCardClaim(response.ActionId, c.CardId) || _cardZonesOperations._cardZones.GetLocation(c.CardId).Zone is not (CardZoneKind.Processing or CardZoneKind.DiscardPile)))
            return false;
        if (!DeliversOriginalResponseExchangeCard(owner, skill, instance, effect))
            return true;
        return _coreMatchParticipantsPlayersAccess._players[response.ActorSeat].IsAlive && !original.ConversionChain.Any(_coreWushuangJinzhiOperations.IsWushuangJinzhiSource) && original.PhysicalCards.Count > 0 &&
            (original.Type == CardActionType.Use || IsAnsweredCounterspellCurrent(response, original)) &&
            original.PhysicalCards.All(c => !IsExchangedCardClaim(original.ActionId, c.CardId) && _cardZonesOperations._cardZones.GetLocation(c.CardId).Zone is CardZoneKind.Processing or CardZoneKind.DiscardPile);
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, 70)]
    internal bool CanOfferResponseExchange(ProgramTriggerCandidate candidate, SkillProgramTrigger trigger, ProgramSkillWindowContext context)
    {
        var effect = trigger.Effects.FirstOrDefault(e => e.Op == SkillProgramEffectOp.ExchangeRespondedCardEntities);
        if (effect is null)
            return true;
        if (_resolutionStackOperations._resolutionStack.OfType<ProgramCardTriggerWindowFrame>().SingleOrDefault(frame => frame.Id == context.ParentFrameId) is not { } window ||
            window.Action.ActionId != context.CardUse?.CardActionId ||
            !CanExchangeResponseEntities(candidate.OwnerSeat, candidate.SkillId, candidate.SkillInstanceId, effect, window.Action))
            return false;
        return CurrentAcceptedResponseEntries(window).Count == window.Action.PhysicalCards.Count;
    }

    internal SkillProgramStepOutcome BeginResponseEntityExchange(ProgramSkillFrame frame, SkillProgramEffect effect)
    {
        var window = _resolutionStackOperations._resolutionStack.OfType<ProgramCardTriggerWindowFrame>().Single(w => w.Id == frame.WindowContext!.ParentFrameId);
        var response = window.Action;
        var original = ActualRespondedAction(response);
        if (original is null || !CanExchangeResponseEntities(frame.OwnerSeat, frame.SkillId, frame.SkillInstanceId, effect, response))
            return SkillProgramStepOutcome.Continue;
        var entries = CurrentAcceptedResponseEntries(window);
        if (entries.Count != response.PhysicalCards.Count)
            return SkillProgramStepOutcome.Continue;
        var originals = DeliversOriginalResponseExchangeCard(frame.OwnerSeat, frame.SkillId, frame.SkillInstanceId, effect)
            ? original.PhysicalCards.Select(c => c.CardId).ToArray() : [];
        _coreRuntimeOperations.ReplaceRuntimeTop(frame = frame with
        {
            ResponseEntityExchange = new(original.ActionId, response.ActionId, response.ActorSeat, originals, response.PhysicalCards.Select(c => c.CardId).ToArray(), effect.StateId!, 1)
            {
                ResponseEntries = entries
            }
        });
        ClaimResponseEntities(frame, original.ActionId, response.ActorSeat, originals, true);
        if (_coreBoundCardMovementContinuationOperations.AwaitProgramBoundCardMovements(frame.Id, frame.OwnerSeat) == SkillProgramStepOutcome.Continue)
            _coreRuntimeOperations.AdvanceRuntimeProgram(frame.Id);
        return SkillProgramStepOutcome.AwaitChild;
    }

    internal void ClaimResponseEntities(ProgramSkillFrame frame, long action, int recipient, IReadOnlyList<int> ids, bool restricted)
    {
        if (ids.Count == 0 || !_coreMatchParticipantsPlayersAccess._players[recipient].IsAlive)
            return;
        var draft = frame.ResponseEntityExchange!;
        if (ids.Any(id => IsExchangedCardClaim(action, id) || _cardZonesOperations._cardZones.GetLocation(id).Zone is not (CardZoneKind.Processing or CardZoneKind.DiscardPile)))
            throw new InvalidOperationException("A response entity exchange lost its exact public cost.");
        var nativeUse = _resolutionStackOperations._resolutionStack.OfType<CardUseFrame>()
            .SingleOrDefault(use => use.Action?.ActionId == action);
        if (nativeUse is not null)
            _nativeMaterialClaims.AcceptClaim(nativeUse.Id, frame.Id, frame.InstructionIndex, ids);
        var turnNumber = _coreActualTurnProgressCurrentSeatTurnNumberAccess._turnNumber;
        var turnSeat = _coreActualTurnProgressCurrentSeatTurnNumberAccess._currentSeat;
        var hand = CardLocation.Hand(recipient);
        var delivered = new List<CardMovementRecord>(ids.Count);
        foreach (var id in ids)
            _corePhysicalMovementFacadesOperations.MoveCard(EntityAtCurrentLocation(id), _cardZonesOperations._cardZones.GetLocation(id), hand, new CardMoveReason("skill-program.response-entity-exchange"),
                beforeFact: move =>
                {
                    if (nativeUse is not null && move.From != move.To)
                        _nativeMaterialClaims.CaptureDelivery(nativeUse.Id, [move]);
                    if (move.To == hand)
                        delivered.Add(move);
                });
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new ProgramResponseEntityClaimedEvent(
            frame.OwnerSeat, frame.SkillId, frame.SkillInstanceId, draft.RespondedActionId, draft.ResponseActionId,
            action, recipient, ids.ToArray(), turnNumber, turnSeat, restricted && delivered.Count > 0)
        { HandDeliveries = delivered.AsReadOnly() });
    }

    internal SkillProgramStepOutcome BeginPublicSuitEscalatingDiscard(ProgramSkillFrame frame, SkillProgramEffect effect)
    {
        var target = frame.SelectedTargetSeats.Single();
        if (target == frame.OwnerSeat || !_coreMatchParticipantsPlayersAccess._players[target].IsAlive)
            return SkillProgramStepOutcome.Continue;
        var previous = ResponseExchangeHistory().OfType<ProgramEscalatingDiscardStartedEvent>().Count(e => e.OwnerSeat == frame.OwnerSeat && e.SkillId == frame.SkillId && e.StateId == effect.StateId);
        if (effect.PublicSuitDiscardMode is not null)
        {
            _coreRuntimeOperations.ReplaceRuntimeTop(frame = frame with { PublicSuitDiscard = new(target, checked(previous + 1), effect.StateId!, effect.SkillIds.Single()) });
            PublishPublicSuitChoice(frame);
            return SkillProgramStepOutcome.AwaitChild;
        }

        return StartPublicSuitDraw(frame, effect.Suits.Single(), previous, previous);
    }

    internal SkillProgramStepOutcome StartPublicSuitDraw(ProgramSkillFrame frame, Suit suit, int previous, int required)
    {
        var effect = ProgramInstructionResolver.Default.Resolve(frame, _contentRegistryOperations._contentRegistry.GetSkill(frame.SkillId).Program!).GetPausedInstruction(frame.InstructionIndex).Effect;
        var target = frame.SelectedTargetSeats.Single();
        var draw = _coreMatchParticipantsPlayersAccess._players.Where(p => p.IsAlive).Sum(p => _corePhysicalOwnedCardQueriesOperations.GetEquipment(p).Concat(_corePhysicalOwnedCardQueriesOperations.GetJudgment(p)).Count(c => _coreNativeCardAppearanceOperations.EffectiveSuit(p, c) == suit));
        if (effect.PublicSuitDiscardMode is not null)
            draw = Math.Min(5, draw);
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new ProgramEscalatingDiscardStartedEvent(frame.OwnerSeat, frame.SkillId, frame.SkillInstanceId, effect.StateId!, previous, target, draw));
        _coreRuntimeOperations.ReplaceRuntimeTop(frame = frame with { PublicSuitDiscard = new(target, required, effect.StateId!, effect.SkillIds.Single(), 1) { ChosenSuit = effect.PublicSuitDiscardMode is null ? null : suit, DrawCount = effect.PublicSuitDiscardMode is null ? null : draw } });
        _corePhysicalDrawFacadesOperations.DrawCards(_coreMatchParticipantsPlayersAccess._players[target], draw, true, new CardMoveReason("skill-program.public-suit-escalating-draw"));
        if (_coreBoundCardMovementContinuationOperations.AwaitProgramBoundCardMovements(frame.Id, frame.OwnerSeat) == SkillProgramStepOutcome.Continue)
            _coreRuntimeOperations.AdvanceRuntimeProgram(frame.Id);
        return SkillProgramStepOutcome.AwaitChild;
    }

    internal void PublishPublicSuitChoice(ProgramSkillFrame frame)
    {
        var skill = _contentRegistryOperations._contentRegistry.GetSkill(frame.SkillId);
        var choices = new[]
        {
            Suit.Spade,
            Suit.Heart,
            Suit.Club,
            Suit.Diamond
        }.Select(s => new PromptChoice(new ChoiceId($"public-suit-choice.{(frame.Id)}.{(s)}"), CoreNativeCardClassificationsRuntime.GetSuitDisplayName(s), [], [], new Dictionary<string, string> { ["program-action"] = "public-suit-choice", ["suit"] = s.ToString() })).ToArray();
        _corePendingDecisionPolicyPipelineOperations._pendingDecision = new(DecisionKind.ProgramTrigger, frame.OwnerSeat, $"{(skill.Name)}：选择场上牌的花色。", [], [], frame.PublicSuitDiscard!.TargetSeat)
        {
            PromptId = _coreNativePromptBoundaryOperations.CreatePromptId(),
            IsPrivate = false,
            Choices = choices,
            SkillPrompt = new(frame.SkillId, skill.Name, skill.Name, skill.Description)
        };
        _coreMatchOutcomeStatusAccess._status = _coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat].IsHuman ? EngineStatus.AwaitingHumanResponse : EngineStatus.Running;
    }

    [ProgramAnswer("public-suit-choice")]
    internal void ResolvePublicSuitChoice(PromptChoice choice)
    {
        var frame = (ProgramSkillFrame)_resolutionStackOperations._resolutionStack[^1];
        var draft = frame.PublicSuitDiscard!;
        if (draft.Stage != 0 || !Enum.TryParse<Suit>(choice.Parameters.GetValueOrDefault("suit"), out var suit) || suit is not (Suit.Spade or Suit.Heart or Suit.Club or Suit.Diamond))
            throw new InvalidOperationException("The public-suit choice lost its original escalating discard.");
        _coreNativePromptBoundaryOperations.ClearPendingDecision();
        StartPublicSuitDraw(frame, suit, draft.Required - 1, draft.Required);
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, 990)]
    internal bool TryResumeResponseEntityExchange(long id)
    {
        if (_resolutionStackOperations._resolutionStack.LastOrDefault()is not ProgramSkillFrame frame || frame.Id != id || frame.PendingMovementContinuation is not null)
            return false;
        if (frame.ResponseEntityExchange is { } exchange)
        {
            if (exchange.Stage == 1)
            {
                _coreRuntimeOperations.ReplaceRuntimeTop(frame = frame with { ResponseEntityExchange = exchange with { Stage = 2 } });
                if (_coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat].IsAlive)
                {
                    var current = (exchange.ResponseEntries ?? [])
                        .Where(entry => IsCurrentResponseEntry(entry) && !IsExchangedCardClaim(exchange.ResponseActionId, entry.CardId))
                        .Select(entry => entry.CardId).ToArray();
                    ClaimResponseEntities(frame, exchange.ResponseActionId, frame.OwnerSeat, current, false);
                }
                if (_coreBoundCardMovementContinuationOperations.AwaitProgramBoundCardMovements(frame.Id, frame.OwnerSeat) == SkillProgramStepOutcome.Continue)
                    _coreRuntimeOperations.AdvanceRuntimeProgram(frame.Id);
            }
            else
            {
                _coreRuntimeOperations.ReplaceRuntimeTop(frame with { ResponseEntityExchange = null });
                _coreRuntimeOperations.AdvanceRuntimeProgram(frame.Id);
            }

            return true;
        }

        if (frame.PublicSuitDiscard is { } discard)
        {
            if (discard.Stage == 0)
            {
                PublishPublicSuitChoice(frame);
                return true;
            }

            if (discard.Stage == 1)
            {
                var cards = _corePhysicalOwnedCardQueriesOperations.GetHand(_coreMatchParticipantsPlayersAccess._players[discard.TargetSeat]).Concat(_corePhysicalOwnedCardQueriesOperations.GetEquipment(_coreMatchParticipantsPlayersAccess._players[discard.TargetSeat])).ToArray();
                if (!_coreMatchParticipantsPlayersAccess._players[discard.TargetSeat].IsAlive || discard.Required == 0 || cards.Length == 0)
                {
                    FinishPublicSuitDiscard(frame);
                    return true;
                }

                _coreRuntimeOperations.ReplaceRuntimeTop(frame = frame with { PublicSuitDiscard = discard with { Required = Math.Min(discard.Required, cards.Length), Stage = 2, SelectedIds = [] } });
                PublishPublicSuitDiscard(frame);
                return true;
            }

            if (discard.Stage == 2)
            {
                PublishPublicSuitDiscard(frame);
                return true;
            }

            FinishPublicSuitDiscard(frame);
            return true;
        }

        return false;
    }

    internal void FinishPublicSuitDiscard(ProgramSkillFrame frame)
    {
        var draft = frame.PublicSuitDiscard!;
        var policy = ProgramInstructionResolver.Default.Resolve(frame, _contentRegistryOperations._contentRegistry.GetSkill(frame.SkillId).Program!).GetPausedInstruction(frame.InstructionIndex).Effect.PublicSuitDiscardMode;
        if (draft.Exhausted)
        {
            var sourceIds = _coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat].SkillGrants.Grants.Where(g => g.SkillId == frame.SkillId && g.SkillInstanceId == frame.SkillInstanceId).Select(g => g.SourceId).ToHashSet();
            foreach (var grant in _coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat].SkillGrants.Grants.Where(g => g.SkillId == draft.UpgradeSkillId && g.IsEnabled && sourceIds.Contains(g.SourceId)))
                if (policy is null || !ResponseExchangeUpgraded(frame.OwnerSeat, grant.SkillId, grant.SkillInstanceId, draft.StateId))
                    _coreProgramSkillChangesOperations.CommitProgramSkillChangeFact(frame, new ProgramResponseExchangeUpgradedEvent(frame.OwnerSeat, frame.SkillId, frame.SkillInstanceId, grant.SkillId, grant.SkillInstanceId, draft.StateId));
            if (policy is null)
                foreach (var grant in _coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat].SkillGrants.Grants.Where(g => g.SkillId == frame.SkillId && g.SkillInstanceId == frame.SkillInstanceId))
                    _coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat].SkillGrants.RemoveGrant(grant.GrantId);
        }

        _coreRuntimeOperations.ReplaceRuntimeTop(frame with { PublicSuitDiscard = null });
        _coreRuntimeOperations.AdvanceRuntimeProgram(frame.Id);
    }

    internal void PublishPublicSuitDiscard(ProgramSkillFrame frame)
    {
        var draft = frame.PublicSuitDiscard!;
        var skill = _contentRegistryOperations._contentRegistry.GetSkill(frame.SkillId);
        var cards = _corePhysicalOwnedCardQueriesOperations.GetHand(_coreMatchParticipantsPlayersAccess._players[draft.TargetSeat]).Concat(_corePhysicalOwnedCardQueriesOperations.GetEquipment(_coreMatchParticipantsPlayersAccess._players[draft.TargetSeat])).Where(c => !draft.SelectedIds!.Contains(c.Id)).ToArray();
        var choices = cards.Select(c => new PromptChoice(new ChoiceId($"public-suit-discard.{(frame.Id)}.{(c.Id)}"), $"弃置【{(c.DisplayName)}】{(CoreNativeCardClassificationsRuntime.GetSuitDisplayName(c.Suit))}{(c.RankText)}", [c.Id], [], new Dictionary<string, string> { ["program-action"] = "public-suit-discard" })).ToArray();
        _corePendingDecisionPolicyPipelineOperations._pendingDecision = new(DecisionKind.ProgramTrigger, draft.TargetSeat, $"{(skill.Name)}：选择弃置 {(draft.Required)} 张手牌或装备牌。", cards.Select(c => c.Id).ToArray(), [], draft.TargetSeat)
        {
            PromptId = _coreNativePromptBoundaryOperations.CreatePromptId(),
            IsPrivate = true,
            Choices = choices,
            SkillPrompt = new(frame.SkillId, skill.Name, skill.Name, skill.Description)
        };
        _coreMatchOutcomeStatusAccess._status = _coreMatchParticipantsPlayersAccess._players[draft.TargetSeat].IsHuman ? EngineStatus.AwaitingHumanResponse : EngineStatus.Running;
    }

    [ProgramAnswer("public-suit-discard")]
    internal void ResolvePublicSuitDiscard(PromptChoice choice)
    {
        var frame = (ProgramSkillFrame)_resolutionStackOperations._resolutionStack[^1];
        var draft = frame.PublicSuitDiscard!;
        var id = choice.Cards.Single();
        var available = _corePhysicalOwnedCardQueriesOperations.GetHand(_coreMatchParticipantsPlayersAccess._players[draft.TargetSeat]).Concat(_corePhysicalOwnedCardQueriesOperations.GetEquipment(_coreMatchParticipantsPlayersAccess._players[draft.TargetSeat])).ToArray();
        if (!_coreMatchParticipantsPlayersAccess._players[draft.TargetSeat].IsAlive || available.All(c => c.Id != id) || draft.SelectedIds!.Contains(id))
            throw new InvalidOperationException("The selected escalating discard is no longer owned.");
        _coreNativePromptBoundaryOperations.ClearPendingDecision();
        var selected = draft.SelectedIds!.Append(id).ToArray();
        if (selected.Length < draft.Required)
        {
            _coreRuntimeOperations.ReplaceRuntimeTop(frame with { PublicSuitDiscard = draft with { SelectedIds = selected } });
            PublishPublicSuitDiscard((ProgramSkillFrame)_resolutionStackOperations._resolutionStack[^1]);
            return;
        }

        var effect = ProgramInstructionResolver.Default.Resolve(frame, _contentRegistryOperations._contentRegistry.GetSkill(frame.SkillId).Program!).GetPausedInstruction(frame.InstructionIndex).Effect;
        var hand = _corePhysicalOwnedCardQueriesOperations.GetHand(_coreMatchParticipantsPlayersAccess._players[draft.TargetSeat]).Select(c => c.Id).ToArray();
        var exhausted = effect.PublicSuitDiscardMode is null ? selected.Length > 0 && selected.Length == available.Length : hand.Length > 0 && hand.All(selected.Contains);
        _coreRuntimeOperations.ReplaceRuntimeTop(frame = frame with { PublicSuitDiscard = draft with { Stage = 3, SelectedIds = selected, Exhausted = exhausted, PaidHandIds = effect.PublicSuitDiscardMode is null ? null : hand } });
        var logicalDiscard = _coreNativeLogicalDiscardsOperations.CaptureNativeLogicalDiscardInvocation(frame.OwnerSeat, draft.TargetSeat, selected, new("skill-program.public-suit-escalating-discard"), frame.Id);
        foreach (var cardId in selected)
            _corePhysicalMovementFacadesOperations.MoveCard(EntityAtCurrentLocation(cardId), _cardZonesOperations._cardZones.GetLocation(cardId), CardLocation.DiscardPile, new CardMoveReason("skill-program.public-suit-escalating-discard"));
        _coreNativeLogicalDiscardsOperations.CompleteNativeLogicalDiscardInvocation(logicalDiscard);
        if (_coreBoundCardMovementContinuationOperations.AwaitProgramBoundCardMovements(frame.Id, frame.OwnerSeat) == SkillProgramStepOutcome.Continue)
            _coreRuntimeOperations.AdvanceRuntimeProgram(frame.Id);
    }

    SkillProgramStepOutcome IResponseExchangeProgramHost.ExchangeRespondedCardEntities(ProgramSkillFrame frame, SkillProgramEffect effect) => BeginResponseEntityExchange(frame, effect);
    SkillProgramStepOutcome IResponseExchangeProgramHost.DrawPublicSuitThenEscalatingDiscard(ProgramSkillFrame frame, SkillProgramEffect effect) => BeginPublicSuitEscalatingDiscard(frame, effect);
}
