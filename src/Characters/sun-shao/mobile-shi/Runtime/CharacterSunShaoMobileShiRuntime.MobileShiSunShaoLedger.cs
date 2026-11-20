#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterSunShaoMobileShiRuntime
{
    private bool HasShiSsGanjue => _contentRegistryOperations._contentRegistry.ProgramDependencies.HasActivationOperation(SkillProgramEffectOp.ResolveShiSsGanjue);

    private ProgramSkillFrame? ShiSsGanjueParent(long useId, out CardUseFrame? use)
    {
        use = null;
        if (!HasShiSsGanjue)
            return null;

        var frames = _resolutionStackOperations._resolutionStack;
        var index = frames.FindLastIndex(frame => frame.Id == useId);
        if (index <= 0 || frames[index] is not CardUseFrame { Action: { Type: CardActionType.Use } action } native ||
            frames[index - 1] is not ProgramSkillFrame { SkillId: ShiSsGanjue, SunShao: { } receipt } parent ||
            native.RuntimeOrigin?.ParentId != parent.Id || action.ActorSeat != parent.OwnerSeat ||
            action.ProviderSeat != parent.OwnerSeat || !action.ConversionChain.Contains(ShiSsSource(parent)) ||
            action.PhysicalCards is not [var cost] || cost.CardId != receipt.EquipmentCardId ||
            cost.From != CardLocation.Equipment(parent.OwnerSeat) || native.CardId != cost.CardId ||
            native.PhysicalCardIds is not [var material] || material != cost.CardId)
            return null;

        use = native;
        return parent;
    }

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, 68401)]
    internal void BindShiSsGanjueUse(CardUseDeclaredEvent declared)
    {
        if (declared.CardKind != CardKind.Slash ||
            ShiSsGanjueParent(declared.ResolutionId, out var use) is not
                { SunShao: { Stage: ShiSsStage.GanjueIssuing, UseId: 0 } receipt, SelectedTargetSeats: [var target] } parent ||
            use is not { Action: { EffectiveKind: CardKind.Slash } action } || !action.EffectiveDesignatedTargetSeats.Contains(target))
            return;

        _coreRuntimeOperations.ReplaceRuntimeFrame(parent.Id, parent with
        {
            SunShao = receipt with { Stage = ShiSsStage.GanjueIssued, UseId = use.Id }
        });
        _coreCardUseLifecycleOperations.IssueResponseRule(use.Id, new(forbid: true, targetSeat: target, actorSeat: parent.OwnerSeat,
            incomingKinds: CoreGameEngineDirectedCardPolicyQueriesDefinitions.SlashKinds,
            @while: new("==", ProgramExpressionType.Bool,
                [new("handPrintedSuitCount", ProgramExpressionType.Int,
                    [new("eventTarget", ProgramExpressionType.Participant, [], name: "eventTarget")], literal: (int)receipt.StrikeSuit),
                 new("int", ProgramExpressionType.Int, [], literal: 0)]),
            skillName: _contentRegistryOperations._contentRegistry.GetSkill(parent.SkillId).Name));
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new ShiSsGanjueIssuedEvent(parent.Id,
            parent.OwnerSeat, receipt.ActualTurn, use.Id, action.ActionId, receipt.EquipmentCardId, receipt.StrikeSuit, target));
    }

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, 68402)]
    internal void RecordShiSsGanjueDamage(DamageAppliedEvent damage)
    {
        if (damage.Amount <= 0 || damage.SourceCardUseResolutionId is not { } useId ||
            ShiSsGanjueParent(useId, out _) is not { SunShao: { Stage: ShiSsStage.GanjueIssued, Damaged: false } receipt } parent ||
            receipt.UseId != useId)
            return;

        _coreRuntimeOperations.ReplaceRuntimeFrame(parent.Id, parent with { SunShao = receipt with { Damaged = true } });
    }

    private bool IsShiSsGanjueStrikeUse(long useFrameId) =>
        ShiSsGanjueParent(useFrameId, out _)?.SunShao is { Stage: ShiSsStage.GanjueIssued, UseId: var issuedUseId } && issuedUseId == useFrameId;
    [ProgramDistanceRule(ProgramDistanceStage.CardUseExemption, 68400)]
    internal bool ShiSsGanjueUseDistance(ProgramCardDistanceQuery query) => query.CardUseFrameId is { } id && IsShiSsGanjueStrikeUse(id);
    [ProgramDistanceRule(ProgramDistanceStage.PhysicalSlash, 68400)]
    [ProgramDistanceRule(ProgramDistanceStage.VirtualSlash, 68400)]
    [ProgramDistanceRule(ProgramDistanceStage.ProvidedSlash, 68400)]
    [ProgramDistanceRule(ProgramDistanceStage.BorrowedSlash, 68400)]
    [ProgramDistanceRule(ProgramDistanceStage.BorrowedPhysicalSlash, 68400)]
    [ProgramDistanceRule(ProgramDistanceStage.BorrowedPaidWeaponSlash, 68400)]
    [ProgramDistanceRule(ProgramDistanceStage.SpecificSlashExemption, 68400)]
    internal bool ShiSsGanjueSlashDistance(ProgramSlashDistanceQuery query) => query.ExistingUseFrameId is { } id && IsShiSsGanjueStrikeUse(id);
}
