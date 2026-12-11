#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreGameEngineNextSlashProgramsRuntime
{
    internal bool HasNextSlashDamageCapability => _contentRegistryOperations._contentRegistry.ProgramDependencies.HasTriggerOperation(SkillProgramEffectOp.ReserveNextSlashDamage);

    void INextSlashProgramHost.RecoverToMaximum(ProgramSkillFrame frame) => RecoverProgramToMaximum(frame);
    void INextSlashProgramHost.DrawRecoveryReceipt(ProgramSkillFrame frame) => DrawProgramRecoveryReceipt(frame);
    void INextSlashProgramHost.ReserveNextSlashDamage(ProgramSkillFrame frame, bool consumeOnDamage) => ReserveProgramNextSlashDamage(frame, consumeOnDamage);
    internal void RecoverProgramToMaximum(ProgramSkillFrame frame)
    {
        var active = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
        if (active.WindowContext?.Window != SkillProgramTriggerWindow.TurnStartBeforeNormalFlow || active.RecoveryReceipt is not null)
            throw new InvalidOperationException("Maximum recovery requires one fresh preparation receipt.");
        var target = _coreMatchParticipantsPlayersAccess._players[active.OwnerSeat];
        var recovered = target.IsAlive ? Math.Max(0, target.MaxHp - target.Hp) : 0;
        var recoveryId = 0L;
        if (recovered > 0 && _coreRecoveryReplacementOperations.TryQueueRecoveryReplacement(active.Id, active.OwnerSeat, active.OwnerSeat, recovered, new(RecoveryAttemptProducer.ProgramMaximum, active.InstructionIndex)))
            return;
        if (recovered > 0)
        {
            recoveryId = _coreNativeRecoveryFramesOperations.BeginRecovery(active.Id, active.OwnerSeat, active.OwnerSeat, recovered);
            target.Hp += recovered;
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new RecoveryAppliedEvent(active.OwnerSeat, active.OwnerSeat, recovered, target.Hp));
            _coreRuntimeOperations.PopResolutionFrame(recoveryId, ResolutionFrameKind.Recovery);
        }

        _coreRuntimeOperations.ReplaceRuntimeTop(_coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id)with { RecoveryReceipt = new(recoveryId, active.InstructionIndex, active.OwnerSeat, recovered) });
    }

    internal void DrawProgramRecoveryReceipt(ProgramSkillFrame frame)
    {
        var active = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
        var receipt = active.RecoveryReceipt ?? throw new InvalidOperationException("Recovery draw requires the owner's completed recovery receipt.");
        if (receipt.Drawn || receipt.TargetSeat != active.OwnerSeat || receipt.InstructionIndex != active.InstructionIndex - 1)
            throw new InvalidOperationException("Recovery receipt must be drawn once by its next instruction.");
        _coreRuntimeOperations.ReplaceRuntimeTop(active with { RecoveryReceipt = receipt with { Drawn = true } });
        if (receipt.Recovered > 0 && _coreMatchParticipantsPlayersAccess._players[active.OwnerSeat].IsAlive && _coreMatchOutcomeWinnerAccess._winner == Winner.None)
            _coreProgramLifecycleOperations.DrawProgramCards(active.Id, active.OwnerSeat, receipt.Recovered, null, null, SkillProgramCardSetVisibility.Private, CardMoveReasons.Draw);
    }

    private void ReserveProgramNextSlashDamage(ProgramSkillFrame frame, bool consumeOnDamage)
    {
        var active = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
        if (active.WindowContext is not { Window: SkillProgramTriggerWindow.SlashFullyDodged, CardUse: { } context } || _coreCardUseLifecycleOperations.LifecycleCardUse(context.ParentCardUseFrameId)is not { Action: { Type: CardActionType.Use } action } use || action.ActorSeat != active.OwnerSeat || use.CardAttack is not { } attack || _coreActiveNativeAttackQueriesOperations.ActiveCardAttack is not { } actualAttack || actualAttack.ResolutionId != use.Id || attack.SuccessfulDodgeResponses < attack.RequiredDodgeResponses)
            throw new InvalidOperationException("Next Slash damage requires the actual user's fully dodged Slash owner.");
        if (_coreSlashSuitDiscardOperations.Value.IsSlashDodgeCancellationPrevented(actualAttack))
            return;
        var cancellation = new NamedSlashCancellation(active.SkillId, active.OwnerSeat, attack.TargetSeat);
        if (use.NamedSlashCancellations?.Contains(cancellation) == true)
            return;
        _coreRuntimeOperations.ReplaceRuntimeFrame(use.Id, use with { NamedSlashCancellations = Array.AsReadOnly((use.NamedSlashCancellations ?? []).Append(cancellation).ToArray()) });
        var damageSource = consumeOnDamage
            ? new CardUseEffectSource(active.SkillId, CoreGameEngineProgramLifecycleRuntime.GetProgramBindingId(active), active.OwnerSeat, active.SkillInstanceId)
            : null;
        var index = _coreGameEngineNextSlashProgramsNamedNextSlashReservesAccess._namedNextSlashReserves.FindIndex(item => item.OwnerSeat == active.OwnerSeat && item.SkillId == active.SkillId && item.DamageSource == damageSource && item.TurnNumber == _coreActualTurnProgressCurrentSeatTurnNumberAccess._turnNumber && item.TurnSeat == _coreActualTurnProgressCurrentSeatTurnNumberAccess._currentSeat);
        if (index < 0)
            _coreGameEngineNextSlashProgramsNamedNextSlashReservesAccess._namedNextSlashReserves.Add(new(active.OwnerSeat, active.SkillId, _coreActualTurnProgressCurrentSeatTurnNumberAccess._turnNumber, _coreActualTurnProgressCurrentSeatTurnNumberAccess._currentSeat, 1) { DamageSource = damageSource });
        else
            _coreGameEngineNextSlashProgramsNamedNextSlashReservesAccess._namedNextSlashReserves[index] = _coreGameEngineNextSlashProgramsNamedNextSlashReservesAccess._namedNextSlashReserves[index] with
            {
                Amount = checked(_coreGameEngineNextSlashProgramsNamedNextSlashReservesAccess._namedNextSlashReserves[index].Amount + 1)
            };
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new NextSlashDamageReservedEvent(active.OwnerSeat, active.SkillId, _coreActualTurnProgressCurrentSeatTurnNumberAccess._turnNumber, _coreActualTurnProgressCurrentSeatTurnNumberAccess._currentSeat, use.Id, attack.TargetSeat, 1));
    }

    internal void FreezeNextSlashDamage(long frameId)
    {
        var use = _coreCardUseLifecycleOperations.LifecycleCardUse(frameId) ?? throw new InvalidOperationException("Next Slash damage lost its card owner.");
        if (use.NextSlashDamageFrozen || use.Action is not { Type: CardActionType.Use } action || !CoreNativeCardClassificationsRuntime.IsSlashCard(action.EffectiveKind))
            return;
        var matching = CurrentSlashDamageReserves(action.ActorSeat).Where(item => item.DamageSource is null).ToArray();
        var amount = matching.Sum(item => item.Amount);
        // Do not mark unrelated uses when this registry has never issued this capability.
        if (amount == 0 && !HasNextSlashDamageCapability)
            return;
        _coreRuntimeOperations.ReplaceRuntimeFrame(frameId, use with { NextSlashDamageFrozen = true });
        _coreCardUseLifecycleOperations.IssueCardDamageAdjustment(frameId, amount, cardKinds: [CardKind.Slash, CardKind.FireSlash, CardKind.ThunderSlash, CardKind.ColdSlash]);
        if (amount == 0)
            return;
        ConsumeSlashDamageReserves(matching, action.ActorSeat, frameId, amount);
    }

    [ProgramDamageHook(ProgramDamagePhase.FactModifiers, 35)]
    internal IEnumerable<(CardUseEffectSource Source, int Amount)> ConsumeNextDirectSlashDamageReserves(GameEngine.IDamageAttempt attempt)
    {
        if (_coreGameEngineNextSlashProgramsNamedNextSlashReservesAccess._namedNextSlashReserves.Count == 0 ||
            attempt is not NativeOwners.CardAttackHandle { IsChainPropagation: false, IsProgramSkillDamage: false,
                IsDelayedJudgmentDamage: false, IsProgramJudgmentDamage: false, IsSourceLess: false } attack ||
            attack.EffectiveCardKind is not { } kind || !CoreNativeCardClassificationsRuntime.IsSlashCard(kind) ||
            _coreCardUseLifecycleOperations.LifecycleCardUse(attack.ResolutionId)?.Action is not { Type: CardActionType.Use } action ||
            action.ActorSeat != attack.SourceSeat || action.ActorSeat != attack.CardUserSeat || action.EffectiveKind != kind)
            return [];

        var owner = _coreMatchParticipantsPlayersAccess._players[action.ActorSeat];
        var matching = CurrentSlashDamageReserves(owner.Seat).Where(item => item.DamageSource is { } source && owner.IsAlive &&
            nationalSkills.HasRuntimeSkillInstance(owner, source.SkillId, source.SkillInstanceId)).ToArray();
        if (matching.Length == 0)
            return [];

        ConsumeSlashDamageReserves(matching, owner.Seat, attack.ResolutionId, matching.Sum(item => item.Amount));
        return matching.Select(item => (item.DamageSource!, item.Amount)).ToArray();
    }

    private IEnumerable<GameEngine.NamedNextSlashReserve> CurrentSlashDamageReserves(int owner) =>
        _coreGameEngineNextSlashProgramsNamedNextSlashReservesAccess._namedNextSlashReserves.Where(item => item.OwnerSeat == owner &&
            item.TurnNumber == _coreActualTurnProgressCurrentSeatTurnNumberAccess._turnNumber &&
            item.TurnSeat == _coreActualTurnProgressCurrentSeatTurnNumberAccess._currentSeat);

    private void ConsumeSlashDamageReserves(IReadOnlyList<GameEngine.NamedNextSlashReserve> reserves, int owner, long frameId, int amount)
    {
        foreach (var item in reserves)
            _coreGameEngineNextSlashProgramsNamedNextSlashReservesAccess._namedNextSlashReserves.Remove(item);
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new NextSlashDamageConsumedEvent(owner,
            _coreActualTurnProgressCurrentSeatTurnNumberAccess._turnNumber, _coreActualTurnProgressCurrentSeatTurnNumberAccess._currentSeat, frameId, amount));
    }

    internal void ExpireNextSlashDamage(int turnNumber, int turnSeat)
    {
        foreach (var item in _coreGameEngineNextSlashProgramsNamedNextSlashReservesAccess._namedNextSlashReserves.Where(item => item.TurnNumber == turnNumber && item.TurnSeat == turnSeat).ToArray())
        {
            _coreGameEngineNextSlashProgramsNamedNextSlashReservesAccess._namedNextSlashReserves.Remove(item);
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new NextSlashDamageExpiredEvent(item.OwnerSeat, item.SkillId, turnNumber, turnSeat, item.Amount));
        }
    }
}
