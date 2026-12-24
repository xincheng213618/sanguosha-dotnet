#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreDyingCursorRuntimeRuntime
{
    // A committed rescue can itself cost another living character their last HP.
    // Keep the paid card, responder and pending recovery on the original frames.
    internal bool PrepareProgramHpLossDying(long issuerId, int victimSeat)
    {
        var active = ActiveDying;
        if (active?.VictimSeat == victimSeat) return false;
        var stack = _resolutionStackOperations._resolutionStack;
        for (var index = stack.Count - 4; index >= 0; index--)
        {
            if (stack[index] is DyingFrame rescue && rescue.VictimSeat == victimSeat &&
                _nativeCursorSuspensions.OwnsSuspension(rescue.Id, stack[index + 3].Id, NativeCursorScope.Dying) &&
                IsCommittedRescueObserver(index, rescue, stack[index + 3].Id))
                return false;
        }
        if (active is not null && IsCommittedRescueObserver(stack.Count - 4, active, issuerId))
            _nativeCursorSuspensions.Suspend(active.Id, issuerId, NativeCursorScope.Dying);
        return true;
    }

    internal void ReturnProgramDyingToRescue(long issuerId)
    {
        var stack = _resolutionStackOperations._resolutionStack;
        if (stack.Count >= 4 && stack[^4] is DyingFrame rescue &&
            _nativeCursorSuspensions.OwnsSuspension(rescue.Id, issuerId, NativeCursorScope.Dying) &&
            IsCommittedRescueObserver(stack.Count - 4, rescue, issuerId))
            _nativeCursorSuspensions.Release(issuerId, NativeCursorScope.Dying);
    }

    private bool IsCommittedRescueObserver(int index, DyingFrame rescue, long issuerId)
    {
        var stack = _resolutionStackOperations._resolutionStack;
        if (index < 0 || stack[index].Id != rescue.Id || rescue.Step != ResolutionFrameStep.ResolvingEffect ||
            (uint)rescue.ResponderIndex >= (uint)rescue.ResponderSeats.Count ||
            stack[index + 1] is not CardUseFrame { ProgramUseCommitted: true, DyingResponse: { UsedPeach: true } reply,
                Action: { Type: CardActionType.Use, EffectiveKind: CardKind.Peach, TargetSeats: [var target] } action } use ||
            reply.ResolutionId != rescue.Id || reply.ResponderSeat != rescue.ResponderSeat ||
            action.ActorSeat != reply.ResponderSeat || target != rescue.VictimSeat ||
            stack[index + 2] is not ProgramCardTriggerWindowFrame { Activated: true, Continuation: ProgramCardContinuation.CommittedSimpleCard,
                SimpleContinuation.Effect: SimpleCardUseEffect.Recovery } window ||
            window.ParentFrameId != use.Id || window.Action.ActionId != action.ActionId ||
            (uint)window.CandidateIndex >= (uint)window.Candidates.Count ||
            stack[index + 3] is not ProgramSkillFrame { WindowContext: { Window: SkillProgramTriggerWindow.CardUseCommitted,
                CardUse: { } committed } context } program || program.Id != issuerId || context.ParentFrameId != window.Id ||
            committed.ParentCardUseFrameId != use.Id || committed.CardActionId != action.ActionId)
            return false;
        var candidate = window.Candidates[window.CandidateIndex];
        return candidate.OwnerSeat == program.OwnerSeat && candidate.SkillId == program.SkillId &&
            candidate.TriggerId == program.TriggerId && candidate.SkillInstanceId == program.SkillInstanceId &&
            candidate.GameplayHash == program.GameplayHash;
    }

    internal DyingFrame? ActiveDying
    {
        get
        {
            for (var index = _resolutionStackOperations._resolutionStack.Count - 1; index >= 0; index--)
                if (_resolutionStackOperations._resolutionStack[index] is DyingFrame frame && !_coreProgramDamageInsertionRuntimeOperations.Value.IsOriginalDyingSuspendedByProgramInsertion(frame) && !(_coreDyingSuitsAndHistoricalUseObserversOperations.IsOriginalDyingSuspendedByDyingSuits(frame) || _coreRecipientCategoryMarkContinuationsOperations.Value.IsOriginalDyingSuspendedByRecipientCategoryMark(frame) || _characterYangBiaoAnniversaryOperations.IsOriginalDyingSuspendedByAnniversaryYangBiao(frame)) && !_coreOwnedDeathBenefitReturnsOperations.Value.IsOriginalDyingSuspendedByOwnedDeathBenefit(frame) && !_coreProgramOwnerDeathDamageOperations.IsOriginalDyingSuspendedByOwnerDeathDamage(frame) && !_characterDianWeiHappyGodOperations.Value.IsOriginalDyingSuspendedByHappyGuardElai(frame) && !_coreDeathGrowthSkillObserversOperations.Value.IsOriginalDyingSuspendedByDeathGrowth(frame) && !_characterHeJinOlOperations.IsOriginalDyingSuspendedByHeJinYanhuo(frame) && !_coreHellKingProgramsOperations.Value.IsOriginalDyingSuspendedByHellKing(frame) && !_coreWenhePoisonOperations.IsOriginalDyingSuspendedByWenhePoison(frame) && !_coreNativeRecoveryDamageOperations.IsOriginalDyingSuspendedByRecoveryDamage(frame) && !_coreNativeDrawThresholdDyingOperations.Value.IsOriginalDyingSuspendedByNativeDrawThresholdDamage(frame) && !_characterJiangWeiMobileGodOperations.IsOriginalDyingSuspendedByMobileJwShenpei(frame) && !_nativeCursorSuspensions.IsSuspended(frame.Id, NativeCursorScope.Dying) && !_characterZhangFeiWumiaoOperations.IsOriginalDyingSuspendedByWuZishengMovement(frame))
                    return frame;
            return null;
        }
    }
}
