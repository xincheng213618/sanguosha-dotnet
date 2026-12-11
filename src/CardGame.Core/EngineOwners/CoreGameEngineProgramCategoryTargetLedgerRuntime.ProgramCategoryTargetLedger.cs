#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreGameEngineProgramCategoryTargetLedgerRuntime
{
    void IControlProgramEffectHost.ConsumeCategoryTargetLedger(ProgramSkillFrame frame, string usageId) => ConsumeProgramCategoryTargetLedger(frame, usageId);
    void IControlProgramEffectHost.ReplaceCurrentCardUseActor(ProgramSkillFrame frame, int actorSeat) => _coreProgramCardUseRolesOperations.ReplaceCurrentProgramCardUseActor(frame, actorSeat);
    SkillProgramStepOutcome IControlProgramEffectHost.AddCurrentCardUseTarget(ProgramSkillFrame frame, int targetSeat) => _coreProgramCardUseRolesOperations.AddCurrentProgramCardUseTarget(frame, targetSeat);
    void IControlProgramEffectHost.ReduceCurrentDamage(ProgramSkillFrame frame, int amount) => _coreProgramDamageReductionOperations.Value.ReduceProgramCurrentDamage(frame, amount);
    internal bool CanActivateCategoryTargetLedger(int ownerSeat, string skillId, string usageId, IReadOnlyList<int> cardIds, IReadOnlyList<int> targetSeats)
        => AvailableSelection(ownerSeat, skillId, usageId, cardIds, targetSeats) is not null;

    private (string CategoryKey, SkillUsageScope CategoryScope, string TargetKey)? AvailableSelection(
        int ownerSeat, string skillId, string usageId, IReadOnlyList<int> cardIds, IReadOnlyList<int> targetSeats)
    {
        if (cardIds is not [var cardId] || targetSeats is not [var targetSeat] ||
            (uint)targetSeat >= (uint)_coreMatchParticipantsPlayersAccess._players.Count ||
            !_coreMatchParticipantsPlayersAccess._players[targetSeat].IsAlive ||
            _contentRegistryOperations._contentRegistry.GetSkill(skillId).Program?.Activations.SingleOrDefault(activation =>
                activation.Id == usageId && activation.CategoryTargetLedgerId == usageId) is not { } ledger ||
            targetSeat == ownerSeat && ledger.TargetKind != SkillProgramTargetKind.AnyLiving)
            return null;
        var location = _cardZonesOperations._cardZones.GetLocation(cardId);
        if (location.OwnerSeat != ownerSeat || location.Zone is not (CardZoneKind.Hand or CardZoneKind.Equipment))
            return null;
        var card = _cardZonesOperations._cardZones.CardsAt(location).SingleOrDefault(card => card.Id == cardId);
        if (card is null)
            return null;
        var category = CoreGameEngineProgramCardPaymentsRuntime.GetProgramCardCategory(card.Kind);
        var categoryKey = $"{usageId}:category:{category}";
        var targetKey = $"{usageId}:target:{targetSeat}";
        var categoryScope = ledger.CategoryTargetLedgerCategoryScope ?? SkillUsageScope.Phase;
        var state = _skillRuntimeStateOperations._skillRuntimeState;
        return state.GetUsage(ownerSeat, skillId, categoryKey, categoryScope) == 0 &&
            state.GetUsage(ownerSeat, skillId, targetKey, SkillUsageScope.Phase) == 0
            ? (categoryKey, categoryScope, targetKey) : null;
    }

    internal void ConsumeProgramCategoryTargetLedger(ProgramSkillFrame program, string usageId)
    {
        var active = _coreProgramLifecycleOperations.GetActiveProgramFrame(program.Id);
        if (active.TriggerId is not null || active.ActivationId != usageId ||
            AvailableSelection(active.OwnerSeat, active.SkillId, usageId, active.SelectedCardIds, active.SelectedTargetSeats) is not { } selection)
            throw new InvalidOperationException("Category/target usage must be validated before any activation payment.");
        Consume(selection.CategoryKey, selection.CategoryScope, 1);
        Consume(selection.TargetKey, SkillUsageScope.Phase, 1);
        Consume(usageId, SkillUsageScope.Turn, int.MaxValue);
        void Consume(string key, SkillUsageScope scope, int limit)
        {
            if (!_skillRuntimeStateOperations._skillRuntimeState.TryConsumeUsage(active.OwnerSeat, active.SkillId, key, scope, limit))
                throw new InvalidOperationException("A validated category/target ledger could not advance.");
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new SkillUsageConsumedEvent(active.OwnerSeat, active.SkillId, key, scope, _skillRuntimeStateOperations._skillRuntimeState.GetUsage(active.OwnerSeat, active.SkillId, key, scope)));
        }
    }

    internal int GetProgramCategoryTargetTurnUsage(ProgramSkillFrame frame) => _skillRuntimeStateOperations._skillRuntimeState.GetUsage(frame.OwnerSeat, frame.SkillId, CoreGameEngineProgramLifecycleRuntime.GetProgramBindingId(frame), SkillUsageScope.Turn);
    internal int GetProgramPhaseSkillUsage(ProgramSkillFrame frame, string usageId) => _skillRuntimeStateOperations._skillRuntimeState.GetUsage(frame.OwnerSeat, frame.SkillId, usageId, SkillUsageScope.Phase);
}
