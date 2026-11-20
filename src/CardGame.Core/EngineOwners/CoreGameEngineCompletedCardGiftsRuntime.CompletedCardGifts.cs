#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreGameEngineCompletedCardGiftsRuntime
{
    internal const string CompletedGiftFactionResultBind = "completed-card-gift-slash";
    private CardUseFrame CompletedGiftUse(ProgramSkillFrame frame)
    {
        var context = frame.WindowContext;
        if (context is not { Window: SkillProgramTriggerWindow.CardUseCompleted, CardUse: { } use } || use.ActorSeat != frame.OwnerSeat)
            throw new InvalidOperationException("A completed-card gift requires the owner's completed use.");
        return _resolutionStackOperations._resolutionStack.OfType<CardUseFrame>().Single(native => native.Id == use.ParentCardUseFrameId &&
            native.Step == ResolutionFrameStep.Completed && native.Action?.ActionId == use.CardActionId);
    }

    internal IReadOnlyList<CardActionContext> CompletedGiftSources(ProgramSkillFrame frame)
    {
        var use = CompletedGiftUse(frame);
        var action = use.Action!;
        var sources = new List<CardActionContext>();
        if (action.PhysicalCards.Count > 0 && action.PhysicalCards.All(cost =>
                (_cardZonesOperations._cardZones.GetLocation(cost.CardId).Zone is CardZoneKind.Processing or CardZoneKind.DiscardPile) &&
                !_nativeMaterialClaims.HasRelinquishedMaterial(use.Id, cost.CardId)))
            sources.Add(action);

        foreach (var response in use.NativeDodgeResponses ?? [])
        {
            if (response.Action.ResponderSeat is not { } responder || !action.EffectiveDesignatedTargetSeats.Contains(responder))
                continue;
            if (response.Action.PhysicalCards.All(cost =>
                {
                    var currentEntry = _zoneEntries.CurrentEntry(CardLocation.DiscardPile, cost.CardId);
                    return response.Entries.Any(entry => entry.CardId == cost.CardId && entry.Sequence == currentEntry);
                }))
                sources.Add(response.Action);
        }
        return sources;
    }

    internal int[] CompletedGiftSlashTargets(ProgramSkillFrame frame, int actorSeat) => _coreMatchParticipantsPlayersAccess._players.Where(target => _coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat].IsAlive && _coreMatchParticipantsPlayersAccess._players[actorSeat].IsAlive && target.IsAlive && target.Seat != actorSeat && target.Seat != frame.OwnerSeat && _attackRanges.IsWithinAttackRange(frame.OwnerSeat, target.Seat)).Select(target => target.Seat).ToArray();
    internal SkillProgramStepOutcome OfferProgramCompletedCardGift(ProgramSkillFrame frame)
    {
        var action = CompletedGiftUse(frame).Action!;
        if (frame.CompletedCardGiftDraft is not null)
            throw new InvalidOperationException("A completed gift was offered twice.");
        if (!CoreNativeCardClassificationsRuntime.IsSlashCard(action.EffectiveKind) || CompletedGiftSources(frame).Count == 0 || !_coreMatchParticipantsPlayersAccess._players.Any(player => player.IsAlive && player.Seat != frame.OwnerSeat))
            return SkillProgramStepOutcome.Continue;
        frame = frame with
        {
            CompletedCardGiftDraft = new(action.ActionId)
        };
        _coreRuntimeOperations.ReplaceRuntimeTop(frame);
        PublishCompletedCardGiftPrompt(frame, CompletedCardGiftChoices(frame));
        return SkillProgramStepOutcome.AwaitChoice;
    }

    internal IReadOnlyList<PromptChoice> CompletedCardGiftChoices(ProgramSkillFrame frame)
    {
        var draft = frame.CompletedCardGiftDraft ?? throw new InvalidOperationException("Completed gift lost its draft.");
        Dictionary<string, string> Parameters(string option) => new()
        {
            ["program-action"] = "completed-card-gift",
            ["gift-option"] = option,
            ["frame-id"] = frame.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)
        };
        var choices = new List<PromptChoice>();
        if (draft.RecipientSeat is null)
        {
            foreach (var source in CompletedGiftSources(frame))
                foreach (var recipient in _coreMatchParticipantsPlayersAccess._players.Where(player => player.IsAlive && player.Seat != frame.OwnerSeat))
                    choices.Add(new(new ChoiceId($"completed-gift.{(frame.Id)}.{(source.ActionId)}.{(recipient.Seat)}"), $"交给 {(recipient.Name)}【{(CardCatalog.Get(source.EffectiveKind).DisplayName)}】", source.PhysicalCards.Select(card => card.CardId).ToArray(), [recipient.Seat], Parameters("give")));
        }
        else
        {
            var actor = _coreMatchParticipantsPlayersAccess._players[draft.RecipientSeat.Value];
            var targets = CompletedGiftSlashTargets(frame, actor.Seat);
            if (_coreProgramFactionPoliciesOperations.GetFactionResponsePolicy(actor, CardKind.Slash)is { } policy)
                foreach (var target in targets.Where(target => _coreAssistedFactionSlashOperations.CanRequestAssistedProgramFactionSlash(actor.Seat, target, ignoreDistance: true, rangeOwnerSeat: frame.OwnerSeat)))
                {
                    var parameters = Parameters("faction");
                    parameters["skill"] = policy.SkillId;
                    choices.Add(new(new ChoiceId($"completed-gift.{(frame.Id)}.faction.{(target)}"), $"请求同势力角色提供杀，对 {(_coreMatchParticipantsPlayersAccess._players[target].Name)} 使用", [], [target], parameters));
                }

            foreach (var target in targets)
                foreach (var card in _corePhysicalOwnedCardQueriesOperations.GetPlayableCards(actor).Concat(_corePhysicalOwnedCardQueriesOperations.GetEquipment(actor)).Concat(_coreOwnPublicPileConversionsOperations.GetOwnPublicPileConversionCards(actor)).DistinctBy(card => card.Id))
                    foreach (var kind in CoreGameEngineDirectedCardPolicyQueriesDefinitions.SlashKinds)
                        foreach (var conversion in _coreActionQueriesOperations.GetProgramViewAsConversions(actor, card, kind, forResponse: false))
                        {
                            if (_coreCardUseModulesOperations.IsTurnHandCardRestricted(actor, card) || !_coreNativeTargetLegalityOperations.CanUseSlashTarget(actor, _coreMatchParticipantsPlayersAccess._players[target], card, conversion, kind, ignoreDistance: true))
                                continue;
                            var parameters = Parameters("slash");
                            parameters["effective-kind"] = kind.ToString();
                            CoreGameEngineCardConversionsRuntime.AddConversionParameters(parameters, conversion);
                            choices.Add(new(new ChoiceId($"completed-gift.{(frame.Id)}.typed.{(kind)}.{(conversion.SkillId)}.{(conversion.BindingId)}.{(card.Id)}.{(target)}"), $"将牌当【{(CardCatalog.Get(kind).DisplayName)}】对 {(_coreMatchParticipantsPlayersAccess._players[target].Name)} 使用", [card.Id], [target], parameters));
                        }

            foreach (var target in targets)
                foreach (var pair in _coreNativeResponseMaterialQueriesOperations.EnumerateZhangbaSlashPairs(actor))
                {
                    if (!_coreNativeTargetLegalityOperations.CanUseSlashTarget(actor, _coreMatchParticipantsPlayersAccess._players[target], pair[0], effectiveKind: CardKind.Slash, ignoreDistance: true))
                        continue;
                    var parameters = Parameters("slash");
                    parameters["effective-kind"] = CardKind.Slash.ToString();
                    parameters["equipment"] = CardKind.ZhangbaSerpentSpear.ToString();
                    var ids = pair.Select(card => card.Id).ToArray();
                    choices.Add(new(new ChoiceId($"completed-gift.{(frame.Id)}.zhangba.{(string.Join('-', ids))}.{(target)}"), $"使用丈八蛇矛对 {(_coreMatchParticipantsPlayersAccess._players[target].Name)} 使用杀", ids, [target], parameters));
                }

            foreach (var target in targets)
                foreach (var card in _coreActionQueriesOperations.GetSlashUseCards(actor))
                {
                    var identity = _coreActionQueriesOperations.GetProgramCardIdentityMatches(actor, card).FirstOrDefault(item => CoreNativeCardClassificationsRuntime.IsSlashCard(item.Identity.OutputKind));
                    var baseKind = identity?.Identity.OutputKind ?? _coreOwnPublicPileConversionsOperations.PhysicalSlashUseBaseKind(actor, card);
                    foreach (var kind in _coreNativeTargetLegalityOperations.GetSlashUseKinds(actor, baseKind))
                    {
                        if (!_coreNativeTargetLegalityOperations.CanUseSlashTarget(actor, _coreMatchParticipantsPlayersAccess._players[target], card, effectiveKind: kind, ignoreDistance: true))
                            continue;
                        var parameters = Parameters("slash");
                        parameters["effective-kind"] = kind.ToString();
                        choices.AddRange(_coreCardConversionsOperations.CreateConversionChoiceVariants(actor, card, kind, false, $"completed-gift.{(frame.Id)}.slash.{(card.Id)}.{(kind)}.{(target)}", $"对 {(_coreMatchParticipantsPlayersAccess._players[target].Name)} 使用【{(CardCatalog.Get(kind).DisplayName)}】", [card.Id], [target], parameters));
                    }
                }

            foreach (var target in targets)
                foreach (var kind in CoreGameEngineDirectedCardPolicyQueriesDefinitions.SlashKinds)
                    foreach (var selection in _coreCardConversionsOperations.GetProgramMultiCardViewAsSelections(actor, kind, false).Where(item => _corePlayCardHistoryOperations.ViewAsRule(item.Source)is { RoundDistinctBasicUse: null, LeiluanBasicUse: null } || item.OutputKind == kind))
                    {
                        if (!_coreNativeTargetLegalityOperations.CanUseSlashTarget(actor, _coreMatchParticipantsPlayersAccess._players[target], selection.Cards[0], selection.Source, kind, ignoreDistance: true))
                            continue;
                        var parameters = Parameters("slash");
                        parameters["effective-kind"] = kind.ToString();
                        CoreGameEngineCardConversionsRuntime.AddConversionParameters(parameters, selection.Source);
                        var ids = selection.Cards.Select(card => card.Id).ToArray();
                        choices.Add(new(new ChoiceId($"completed-gift.{(frame.Id)}.multi.{(selection.Source.SkillId)}.{(selection.Source.BindingId)}.{(string.Join('-', ids))}.{(target)}"), $"对 {(_coreMatchParticipantsPlayersAccess._players[target].Name)} 使用【{(CardCatalog.Get(kind).DisplayName)}】", ids, [target], parameters));
                    }
        }

        choices.Add(new(new ChoiceId($"completed-gift.{(frame.Id)}.decline"), draft.RecipientSeat is null ? "不交出牌" : "不使用杀", [], [], Parameters("decline")));
        return choices.Where(c => draft.RecipientSeat is not { } actorSeat || c.Parameters.GetValueOrDefault("gift-option") != "slash" || !_coreWuJingQueriesOperations.IsTurnSlashChoiceUseForbidden(actorSeat, c)).ToArray();
    }

    private void PublishCompletedCardGiftPrompt(ProgramSkillFrame frame, IReadOnlyList<PromptChoice> choices)
    {
        var chooser = frame.CompletedCardGiftDraft!.RecipientSeat ?? frame.OwnerSeat;
        var skill = _contentRegistryOperations._contentRegistry.GetSkill(frame.SkillId);
        _coreRuntimeOperations.ReplaceRuntimeTop(frame with { Step = ResolutionFrameStep.AwaitingResponse });
        _corePendingDecisionPolicyPipelineOperations._pendingDecision = new(DecisionKind.ProgramTrigger, chooser, chooser == frame.OwnerSeat ? "将本次杀或目标响应的闪交给一名其他角色。" : "可以对技能拥有者攻击范围内的角色使用一张杀。", choices.SelectMany(choice => choice.Cards).Distinct().ToArray(), choices.SelectMany(choice => choice.Targets).Distinct().ToArray(), frame.OwnerSeat)
        {
            PromptId = _coreNativePromptBoundaryOperations.CreatePromptId(),
            IsPrivate = true,
            TargetSeat = chooser,
            Choices = choices,
            SkillPrompt = new(frame.SkillId, skill.Name, skill.Name, skill.Description)
        };
        _coreMatchOutcomeStatusAccess._status = _coreMatchParticipantsPlayersAccess._players[chooser].IsHuman ? EngineStatus.AwaitingHumanResponse : EngineStatus.Running;
    }

    [ProgramAnswer("completed-card-gift")]
    internal void ResolveCompletedCardGiftChoice(PromptChoice selected)
    {
        var frame = _resolutionStackOperations._resolutionStack.LastOrDefault() as ProgramSkillFrame ?? throw new InvalidOperationException("Completed gift lost its frame.");
        var draft = frame.CompletedCardGiftDraft ?? throw new InvalidOperationException("Completed gift lost its draft.");
        selected = CompletedCardGiftChoices(frame).SingleOrDefault(choice => choice.Id == selected.Id) ?? throw new InvalidOperationException("Completed gift option is no longer available.");
        var instruction = ProgramInstructionResolver.Default.Resolve(frame, _contentRegistryOperations._contentRegistry.GetSkill(frame.SkillId).Program!).GetPausedInstruction(frame.InstructionIndex).Effect;
        if (instruction.Op != SkillProgramEffectOp.OfferCompletedCardGift || _corePendingDecisionPolicyPipelineOperations._pendingDecision?.PlayerSeat != (draft.RecipientSeat ?? frame.OwnerSeat))
            throw new InvalidOperationException("Completed gift lost its frozen instruction or chooser.");
        _coreNativePromptBoundaryOperations.ClearPendingDecision();
        if (selected.Parameters["gift-option"] == "decline" || !_coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat].IsAlive || !_coreProgramLifecycleOperations.CanInvokeProgramSkill(frame))
        {
            CompleteProgramCardGift(frame);
            return;
        }

        if (draft.RecipientSeat is null)
        {
            var recipient = selected.Targets.Single();
            var cards = selected.Cards.Select(id =>
            {
                var from = _cardZonesOperations._cardZones.GetLocation(id);
                return _cardZonesOperations._cardZones.CardsAt(from).Single(card => card.Id == id);
            }).ToArray();
            var hand = CardLocation.Hand(recipient);
            _coreRuntimeOperations.ReplaceRuntimeTop(frame = frame with
            {
                CompletedCardGiftDraft = draft with { RecipientSeat = recipient, GiftChildrenPending = true },
                SelectedTargetSeats = [recipient],
                Step = ResolutionFrameStep.ResolvingEffect
            });
            int[] delivered = [];
            _coreProgramAtomicCardMovesOperations.MoveProgramCardsFromMultipleSources(selected.Cards, hand, new($"skill-program.{frame.SkillId}.completed-card-gift"),
                afterRequestSettled: settlement => delivered = settlement.Movements.Where(move => move.To == hand).Select(move => move.CardId).ToArray());
            var red = delivered.Length == cards.Length && cards.All(card => card.Suit is Suit.Heart or Suit.Diamond);
            frame = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
            _coreRuntimeOperations.ReplaceRuntimeTop(frame with { CompletedCardGiftDraft = frame.CompletedCardGiftDraft! with { GiftWasRed = red } });
            if (delivered.Length > 0)
                _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new CompletedCardGiftedEvent(frame.Id, draft.CardActionId, frame.OwnerSeat, recipient, Array.AsReadOnly(delivered), red));
            _coreRuntimeOperations.AdvanceRuntimeProgram(frame.Id);
            return;
        }

        var actor = _coreMatchParticipantsPlayersAccess._players[draft.RecipientSeat.Value];
        var target = selected.Targets.Single();
        if (selected.Parameters["gift-option"] == "faction")
        {
            _coreRuntimeOperations.ReplaceRuntimeTop(frame = frame with { CompletedCardGiftDraft = draft with { RequestTargetSeat = target } });
            _coreAssistedFactionSlashOperations.BeginAssistedProgramFactionSlashRequest(frame, actor.Seat, target, CompletedGiftFactionResultBind, ignoreDistance: true, rangeOwnerSeat: frame.OwnerSeat);
            return;
        }

        var kind = Enum.Parse<CardKind>(selected.Parameters["effective-kind"]);
        CoreGameEngineCardConversionsRuntime.TryReadConversionSource(selected.Parameters, out var conversion);
        IReadOnlyList<Card> paid;
        if (selected.Cards.Count == 1 && !_characterKongShuOlOperations.IsLeiluanSource(conversion))
            paid = [_corePhysicalOwnedCardQueriesOperations.GetPlayableCards(actor).Concat(_corePhysicalOwnedCardQueriesOperations.GetEquipment(actor)).Concat(_coreOwnPublicPileConversionsOperations.GetOwnPublicPileConversionCards(actor)).Single(card => card.Id == selected.Cards[0])];
        else if (selected.Parameters.GetValueOrDefault("equipment") == CardKind.ZhangbaSerpentSpear.ToString())
        {
            var pair = _coreNativeResponseMaterialQueriesOperations.FindZhangbaSlashPair(actor, selected.Cards);
            if (pair is null || !pair.Select(card => card.Id).SequenceEqual(selected.Cards))
                throw new InvalidOperationException("Sequence contains no matching element");
            paid = pair;
        }
        else
            paid = _coreCardConversionsOperations.FindProgramMultiCardViewAsSelection(actor, selected.Cards, kind, false, conversion!)?.Cards ?? throw new InvalidOperationException("Completed gift Slash lost its physical payment.");
        if (!CompletedGiftSlashTargets(frame, actor.Seat).Contains(target) || !_coreNativeTargetLegalityOperations.CanUseSlashTarget(actor, _coreMatchParticipantsPlayersAccess._players[target], paid[0], conversion, kind, ignoreDistance: true))
            throw new InvalidOperationException("Completed gift Slash target is no longer legal.");
        _slashRequests.Accept(frame, actor.Seat, target);
        _coreNativeSlashUseOperations.ResolveSlashCore(actor, _coreMatchParticipantsPlayersAccess._players[target], paid[0], kind, actor.Seat, physicalCards: paid, countsTowardSlashLimit: false, usesZhuqueFan: kind == CardKind.FireSlash && (paid[0].Kind == CardKind.Slash || _coreOwnPublicPileConversionsOperations.IsOwnPublicPileSlashMaterial(actor, paid[0])) && _coreNativeTargetLegalityOperations.HasZhuqueFan(actor), conversionSource: conversion, programSkillCardUseFrameId: frame.Id);
    }

    internal void CompleteProgramCardGift(ProgramSkillFrame frame)
    {
        _slashRequests.Close(frame);
        frame = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
        _coreRuntimeOperations.ReplaceRuntimeTop(frame with { CompletedCardGiftDraft = null });
        _coreRuntimeOperations.AdvanceRuntimeProgram(frame.Id);
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, 825)]
    internal bool ResumeCompletedGift(long id)
    {
        if (_resolutionStackOperations._resolutionStack.LastOrDefault() is not ProgramSkillFrame { CompletedCardGiftDraft: { } draft } frame || frame.Id != id)
            return false;

        if (draft is { GiftChildrenPending: true, RecipientSeat: { } recipient })
        {
            if (_children.Begin(id, PostEventContinuation.Program))
                return true;

            if (draft.GiftWasRed && _outcome._winner == Winner.None && _coreProgramLifecycleOperations.CanInvokeProgramSkill(frame))
            {
                frame = _coreProgramLifecycleOperations.GetActiveProgramFrame(id);
                var choices = CompletedCardGiftChoices(frame);
                if (choices.Any(choice => choice.Parameters["gift-option"] != "decline"))
                {
                    _coreRuntimeOperations.ReplaceRuntimeTop(frame = frame with { CompletedCardGiftDraft = draft with { GiftChildrenPending = false } });
                    _slashRequests.Issue(frame, recipient,
                        new(ProgramSlashRequestTargetSource.AllOtherLiving, ResultBind: CompletedGiftFactionResultBind,
                            IgnoreDistance: true, RangeOwnerSeat: frame.OwnerSeat, FailureReturnPolicy: ProgramSlashRequestFailureReturnPolicy.ResumeOriginalInstruction));
                    PublishCompletedCardGiftPrompt(_coreProgramLifecycleOperations.GetActiveProgramFrame(id), choices);
                    return true;
                }
            }

            CompleteProgramCardGift(_coreProgramLifecycleOperations.GetActiveProgramFrame(id));
            return true;
        }

        if (_slashRequests.TakeFailure(frame) is null)
            return false;
        CompleteProgramCardGift(_coreProgramLifecycleOperations.GetActiveProgramFrame(id));
        return true;
    }

    SkillProgramStepOutcome ICompletedCardGiftProgramHost.OfferCompletedCardGift(ProgramSkillFrame frame) => OfferProgramCompletedCardGift(frame);
}
