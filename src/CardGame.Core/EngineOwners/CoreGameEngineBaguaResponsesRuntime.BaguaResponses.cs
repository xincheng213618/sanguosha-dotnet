#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreGameEngineBaguaResponsesRuntime
{
    internal static PromptChoice BaguaSkipChoice(bool factionDefense = false) => RuntimeSkills.RuntimeRules_Core_BaguaResponses.BaguaSkipChoice(factionDefense);
    internal void SkipBaguaResponseCore()
    {
        _coreNativePromptBoundaryOperations.RequireHumanDecision(DecisionKind.RespondDodge);
        var decision = _corePendingDecisionPolicyPipelineOperations._pendingDecision!;
        var responder = _coreMatchParticipantsPlayersAccess._players[decision.PlayerSeat];
        var defense = _coreNativeCardContinuationCursorsOperations.ActiveFactionDefense;
        var cards = _coreNativeResponseMaterialQueriesOperations.GetResponseCards(responder, CardKind.Dodge)
            .Where(card => decision.ValidCardIds.Contains(card.Id)).ToArray();
        var includeFactionDefense = decision.Choices.Any(choice => choice.Parameters.GetValueOrDefault("response") == "faction-defense-request");
        _corePendingDecisionPolicyPipelineOperations._pendingDecision = decision with
        {
            PromptId = _coreNativePromptBoundaryOperations.CreatePromptId(),
            Prompt = defense is null ? "你未发动【八卦阵】，是否打出【闪】？" :
                $"你未发动【八卦阵】，是否替{_coreMatchParticipantsPlayersAccess._players[defense.OwnerSeat].Name}打出【闪】？",
            ValidCardIds = cards.Select(card => card.Id).ToArray(),
            Choices = defense is not null
                ? _coreNativeFactionDefenseOperations.CreateFactionDefenseResponseChoices(responder, defense, cards, includeBagua: false)
                : _coreNativePromptBoundaryOperations.CreateResponseChoices(cards, CardKind.Dodge, decision.IncomingCard,
                    includeFactionDefense: includeFactionDefense, responder: responder)
        };
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceRulesAndPublishState();
        if (_coreMatchDefinitionOptionsAccess._options.AdvanceAfterHumanCommands)
            _kernelCoreGameEngineRuntimeOperations.AdvanceToHumanBoundary();
    }

    internal void PublishFailedBaguaResponse(NativeOwners.CardAttackHandle attack)
    {
        var defense = _coreNativeCardContinuationCursorsOperations.ActiveFactionDefense;
        var responder = _coreMatchParticipantsPlayersAccess._players[defense?.CurrentCandidateSeat ?? attack.TargetSeat];
        var cards = _coreNativeResponseMaterialQueriesOperations.GetResponseCards(responder, CardKind.Dodge);
        if (defense is null && _coreConvertedSlashResponseOperations.Value.ConvertedSlashSameColorResponseColor(attack)is { } requireRed)
            cards = cards.Where(card => CoreNativeCardClassificationsRuntime.IsRedSuit(_coreNativeCardAppearanceOperations.EffectiveSuit(responder, card)) == requireRed).ToList();
        if (defense is null)
            _coreNativeResponseWindowsOperations.PushResponseWindow(attack.ResolutionId, attack.SourceSeat, responder.Seat, attack.EffectiveCardKind ?? CardKind.Slash, CardKind.Dodge);
        var choices = defense is not null ? _coreNativeFactionDefenseOperations.CreateFactionDefenseResponseChoices(responder, defense, cards, includeBagua: false) : _coreNativePromptBoundaryOperations.CreateResponseChoices(cards, CardKind.Dodge, attack.EffectiveCardKind, includeBagua: false, includeFactionDefense: _coreNativeEquipmentAndFactionQueriesOperations.CanRequestFactionDefense(responder, attack), responder: responder);
        _corePendingDecisionPolicyPipelineOperations._pendingDecision = new PendingDecision(DecisionKind.RespondDodge, responder.Seat, "【八卦阵】判定失败，是否继续打出【闪】？", cards.Select(card => card.Id).ToArray(), [], attack.SourceSeat, attack.EffectiveCardKind)
        {
            PromptId = _coreNativePromptBoundaryOperations.CreatePromptId(),
            RequiredCardKind = CardKind.Dodge,
            TargetSeat = defense?.OwnerSeat,
            Choices = choices
        };
        _coreMatchOutcomeStatusAccess._status = responder.IsHuman ? EngineStatus.AwaitingHumanResponse : EngineStatus.Running;
    }
}
