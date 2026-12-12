#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreGameEngineRuleQueriesRuntime
{
    internal int GetLivingFactionCount() => _coreMatchParticipantsPlayersAccess._players.Where(player => player.IsAlive).Select(_coreMatchSetupDefinitionsOperations.GetEffectiveFactionId).OfType<string>().Distinct(StringComparer.Ordinal).Count();
    internal int GetLivingPlayersMinHp() => _coreMatchParticipantsPlayersAccess._players.Where(player => player.IsAlive && player.HasHpValue).Select(player => player.Hp).DefaultIfEmpty().Min();
    internal RuleQueryEvaluation CalculateDistance(CharacterState source, CharacterState target, int? excludedEquipmentId = null, EquipmentSlot? excludedEquipmentSlot = null) => _matchDistanceQueriesOperations.Get().CalculateDistance(_kernelCoreGameEngineRuleQueriesOperations.CreateDistanceQueryFacts(source, target), excludedEquipmentId, excludedEquipmentSlot);
    internal RuleQueryEvaluation CalculateAttackRange(CharacterState player, int? excludedEquipmentId = null, EquipmentSlot? excludedEquipmentSlot = null) => _matchDistanceQueriesOperations.Get().CalculateAttackRange(_kernelCoreGameEngineRuleQueriesOperations.CreateAttackRangeQueryFacts(player), excludedEquipmentId, excludedEquipmentSlot);
    internal RuleQueryEvaluation EvaluateDrawCount(CharacterState player) => _matchTurnNumericQueriesOperations.Get().EvaluateDrawCount(_kernelCoreGameEngineRuleQueriesOperations.CreateDrawCountQueryFacts(player));
    internal RuleQueryEvaluation CalculateSlashUseLimit(CharacterState player, int? excludedEquipmentId = null, EquipmentSlot? excludedEquipmentSlot = null) => _matchTurnNumericQueriesOperations.Get().CalculateSlashUseLimit(_kernelCoreGameEngineRuleQueriesOperations.CreateSlashLimitQueryFacts(player), excludedEquipmentId, excludedEquipmentSlot);
    internal RuleQueryEvaluation EvaluateHandLimit(CharacterState player, bool suppressHanSongYinbi = false) => _matchHandLimitQueriesOperations.Get().EvaluateHandLimit(_kernelCoreGameEngineRuleQueriesOperations.CreateHandLimitQueryFacts(player), suppressHanSongYinbi);
    internal RuleQueryEvaluation EvaluateCardTargetCount(CharacterState player, CardKind effectiveCardKind, long? declaredUseFrameId = null) => _matchCardTargetQueriesOperations.Get().TargetCount(_kernelCoreGameEngineRuleQueriesOperations.CreateCardTargetCountQueryFacts(player, effectiveCardKind, declaredUseFrameId));
    internal int GetCardUseDistanceLimit(CharacterState player, CardKind effectiveCardKind) => _matchCardTargetQueriesOperations.Get().UseDistanceLimit(_kernelCoreGameEngineRuleQueriesOperations.CreateCardUseDistanceQueryFacts(player, effectiveCardKind));
    internal IReadOnlyList<RuleQueryContribution> CollectNumericRuleContributions(CharacterState player, SkillRuleQuery query, CardKind? effectiveCardKind = null) => _programNumericContributionOperations.Get().Collect(_kernelCoreGameEngineRuleQueriesOperations.CreateNumericContributionQueryFacts(player, query), query, effectiveCardKind);
    internal static void AddFiniteContribution(ICollection<RuleQueryContribution> contributions, string sourceId, int value) => RuntimeSkills.RuntimeRules_Core_RuleQueries.AddFiniteContribution(contributions, sourceId, value);
    internal static int ConvertRuleValue(RuleQueryEvaluation evaluation) => RuntimeSkills.RuntimeRules_Core_RuleQueries.ConvertRuleValue(evaluation);
    internal int GetSlashUseLimit(CharacterState player, int? excludedEquipmentId = null, EquipmentSlot? excludedEquipmentSlot = null) => ConvertRuleValue(_coreActionQueriesOperations.EvaluateSlashUseLimit(player, excludedEquipmentId, excludedEquipmentSlot));
    internal bool CanSpendSlashUse(CharacterState player, CharacterState target, bool ignoresCount, CardKind effectiveKind = CardKind.Slash, Card? physicalCard = null, int? effectiveRank = null, int? excludedEquipmentId = null, IReadOnlyList<int>? physicalCardIds = null, EquipmentSlot? excludedEquipmentSlot = null, bool ignoreMoQuanyu = false, Suit? effectiveSuit = null, CardConversionSource? conversionSource = null)
    {
        if (_coreCardUseModulesOperations.IsCardUseForbidden(player.Seat, effectiveKind, CardActionType.Use) ||
            physicalCard is not null && _coreDeckEquipmentProgramsOperations.HasBeneficiarySuitShield(player.Seat, target.Seat, _coreNativeCardAppearanceOperations.EffectiveSuit(player, physicalCard)) ||
            _coreDirectedTurnCardPoliciesOperations.IsDirectedCardTargetProhibited(player.Seat, target.Seat, effectiveKind, conversionSource: conversionSource))
            return false;
        if (_coreActualTurnProgressCurrentSeatPhaseAccess._phase != TurnPhase.Play ||
            player.Seat != _coreActualTurnProgressCurrentSeatPhaseAccess._currentSeat || ignoresCount ||
            _characterDaQiaoXiaoQiaoHappyGodOperations.IsHappyQiaoShutuCardQuery(player, physicalCard?.Id))
            return true;
        // Extra permissions only add allowances. Ordinary remaining quota needs
        // no material- or frame-specific permission; those reads keep their
        // original order when the ordinary allowance is exhausted.
        if (_coreCurrentTurnStatisticsSlashCountThisTurnAccess._slashCountThisTurn < GetSlashUseLimit(player, excludedEquipmentId, excludedEquipmentSlot))
            return true;
        var query = new ProgramSlashQuotaQuery(player, target, effectiveKind, physicalCard, effectiveRank,
            excludedEquipmentId, physicalCardIds, excludedEquipmentSlot, ignoreMoQuanyu, effectiveSuit, conversionSource);
        return _coreProgramTargetRulesOperations.TargetRules.HasSlashQuotaBeforeLimit(query) ||
            _coreProgramTargetRulesOperations.TargetRules.HasSlashQuotaAfterLimit(query);
    }
}
