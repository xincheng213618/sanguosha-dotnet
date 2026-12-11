#nullable enable
namespace CardGame.Core.NativeOwners;
internal readonly struct AttackRangeQueryFacts(EngineStates.CoreMatchDefinitionState matchDefinitionState, EngineStates.CoreActualTurnProgressState actualTurnProgressState, Func<RuntimeEntries.CoreGameEngineFieldEquipmentEntries> getFieldEquipment, Func<EquipmentContentRegistry> getEquipmentContentRegistry, Func<RuntimeEntries.CoreGameEngineAdvancedLifecycleEntries> getCoreGameEngineAdvancedLifecycleRuntime, Func<ProgramDistanceRules> getProgramDistanceRules, Func<RuntimeEntries.CoreGameEngineTurnDefaultStatsEntries> getCoreGameEngineTurnDefaultStatsRuntime, Func<RuntimeEntries.CoreGameEngineRuleQueriesEntries> getCoreGameEngineRuleQueriesRuntime, Func<RuntimeEntries.DeferredRuntime<EngineOwners.CharacterZhangRenMobileShiRuntime>> getCharacterZhangRenMobileShiRuntime, Func<TurnCardUseEffectStore> getTurnCardUseEffectStore, Func<ActualDiscardRecoveryPhaseKey?> getActualPhase, CharacterState player) : IMatchAttackRangeQuery
{
    public string ModeId => matchDefinitionState.ReferenceToModeDefinition.Id;
    public int Seat => player.Seat;
    public int TurnNumber => actualTurnProgressState.ReferenceToTurnNumber;
    public IReadOnlyList<Card> EffectiveEquipment => getFieldEquipment().GetEquipmentWithPrintedEffects(player);

    public EquipmentDefinition EquipmentDefinition(CardKind kind) => getEquipmentContentRegistry().Get(kind);
    public int WeaponAttackRange(Card weapon) => getCoreGameEngineAdvancedLifecycleRuntime().GetWeaponAttackRange(player, weapon);
    public void AddBaseTerms(int? excludedEquipmentId, EquipmentSlot? excludedEquipmentSlot, List<RuleQueryBaseTerm> terms) => getProgramDistanceRules().AddAttackRangeBaseTerms(new(player, excludedEquipmentId, excludedEquipmentSlot), terms);
    public int? AssignedRange => getCoreGameEngineTurnDefaultStatsRuntime().GetCurrentTurnDefaultStat(player.Seat, SkillRuleQuery.AttackRange);
    public IEnumerable<RuleQueryContribution> Contributions => getCoreGameEngineRuleQueriesRuntime().CollectNumericRuleContributions(player, SkillRuleQuery.AttackRange);
    public int YinXianRangeBonus => getCharacterZhangRenMobileShiRuntime().Value.ShiZrYinXianRangeBonus(player);
    public bool FuanBaseZeroed => getCharacterZhangRenMobileShiRuntime().Value.ShiZrFuanBaseZeroed(player);

    public void AddContributions(List<RuleQueryContribution> contributions) => getProgramDistanceRules().AddAttackRangeContributions(player, contributions);
    public IReadOnlyList<TurnRuleModifier> TurnModifiers
    {
        get
        {
            var activePlay = actualTurnProgressState.ReferenceToPhase == TurnPhase.Play &&
                getActualPhase() is { Kind: ActualDiscardRecoveryPhaseKind.Play } play ? play : null;
            return getTurnCardUseEffectStore().GetRuleModifiers(actualTurnProgressState.ReferenceToTurnNumber,
                actualTurnProgressState.ReferenceToCurrentSeat, player.Seat, SkillRuleQuery.AttackRange,
                activePlayPhase: activePlay);
        }
    }

    public RuleQueryEvaluation Project(RuleQueryEvaluation evaluation) => getProgramDistanceRules().ProjectAttackRange(player, evaluation);
}
