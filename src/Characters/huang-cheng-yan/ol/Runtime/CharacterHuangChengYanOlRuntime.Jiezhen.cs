#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterHuangChengYanOlRuntime
{
    internal SkillProgramStepOutcome JiezhenProgramReplaceSkills(ProgramSkillFrame frame, SkillProgramEffect effect)
    {
        var active = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
        if (active.SelectedTargetSeats is not [var targetSeat] || targetSeat == active.OwnerSeat)
        {
            _coreProgramLifecycleOperations.CancelProgramBindingAndCleanup(_coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id), "解阵没有可选的其他角色，剩余结算取消。");
            return SkillProgramStepOutcome.AwaitChild;
        }

        var target = _coreMatchParticipantsPlayersAccess._players[targetSeat];
        if (!target.IsAlive || _characterHuangChengYanOlJiezhenConversionsAccess._jiezhenConversions.ContainsKey(targetSeat))
        {
            _coreProgramLifecycleOperations.CancelProgramBindingAndCleanup(_coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id), _characterHuangChengYanOlJiezhenConversionsAccess._jiezhenConversions.ContainsKey(targetSeat) ? "该角色的技能已被“解阵”替换，剩余结算取消。" : "解阵的目标角色已失效，剩余结算取消。");
            return SkillProgramStepOutcome.AwaitChild;
        }

        var replaceable = _coreNationalSkillsOperations.EnabledContentSkillIds(target).Where(skillId => (_contentRegistryOperations._contentRegistry!.GetSkill(skillId).Tags & (SkillTag.Locked | SkillTag.Limited | SkillTag.Lord)) == 0).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        foreach (var skillId in replaceable)
            foreach (var grant in target.SkillGrants.Grants.Where(grant => grant.IsEnabled && grant.SkillId == skillId).ToArray())
                target.SkillGrants.SetEnabled(grant.GrantId, false);
        var sourceSkillId = $"jiezhen:{(targetSeat)}";
        var bazhenGrantId = $"acquired:{(sourceSkillId)}:classic:bazhen";
        _coreCharacterHostOperations.AcquireRuntimeSkills(target, sourceSkillId, ["classic:bazhen"]);
        _characterHuangChengYanOlJiezhenConversionsAccess._jiezhenConversions[targetSeat] = new(active.OwnerSeat, replaceable, bazhenGrantId);
        _coreMatchLogOperations.AddLog("SkillTriggered", replaceable.Length == 0 ? $"{(target.Name)} 的技能已被替换为“八阵”。" : $"{(target.Name)} 的【{(string.Join("】【", replaceable.Select(GetSkillDisplayName)))}】被替换为“八阵”。", active.OwnerSeat, targetSeat);
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new ProgramJiezhenConvertedEvent(active.Id, active.SkillId, CoreGameEngineProgramLifecycleRuntime.GetProgramBindingId(active), active.OwnerSeat, targetSeat, replaceable));
        _coreRuntimeOperations.AdvanceRuntimeProgram(active.Id);
        return SkillProgramStepOutcome.Continue;
    }

    internal SkillProgramStepOutcome JiezhenProgramRestoreSkills(ProgramSkillFrame frame, SkillProgramEffect effect)
    {
        var active = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
        if (active.WindowContext?.Window == SkillProgramTriggerWindow.TurnStartBeforeNormalFlow)
        {
            if (active.JiezhenTurnRestoration is not null || !IsJiezhenTurnRestorationBinding(active))
                throw new InvalidOperationException("Jiezhen requires its original single turn-start restoration instruction.");
            var targets = _characterHuangChengYanOlJiezhenConversionsAccess._jiezhenConversions
                .Where(pair => pair.Value.OwnerSeat == active.OwnerSeat).Select(pair => pair.Key).ToArray();
            if (targets.Length == 0)
                return SkillProgramStepOutcome.Continue;

            _coreRuntimeOperations.ReplaceRuntimeTop(active with
            {
                JiezhenTurnRestoration = new(_coreActualTurnProgressTurnNumberAccess._turnNumber, targets)
            });
            ResumeJiezhenTurnRestoration(active.Id);
            return SkillProgramStepOutcome.AwaitChild;
        }

        if (active.WindowContext is not { Window: SkillProgramTriggerWindow.JudgmentFinalized, Judgment: { } judgment } ||
            !_characterHuangChengYanOlJiezhenConversionsAccess._jiezhenConversions.TryGetValue(judgment.SubjectSeat, out var state) ||
            state.OwnerSeat != active.OwnerSeat)
            return SkillProgramStepOutcome.Continue;

        var takenCardId = RestoreJiezhenTarget(active, judgment.SubjectSeat, state);
        if (takenCardId >= 0 && !_coreCardMovementProgramsOperations.TryBeginCardsMovedProgramWindow())
            _coreRuntimeOperations.AdvanceRuntimeProgram(active.Id);
        return takenCardId >= 0 ? SkillProgramStepOutcome.AwaitChild : SkillProgramStepOutcome.Continue;
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, 94310)]
    internal bool ResumeJiezhenTurnRestoration(long id)
    {
        if (_programFrames.Top is not ProgramSkillFrame { JiezhenTurnRestoration: not null } current || current.Id != id)
            return false;
        if (!CanContinueJiezhenTurnRestoration(current))
            throw new InvalidOperationException("Jiezhen lost its original turn-start restoration cursor.");

        while (_programFrames.Top?.Id == id)
        {
            // The child may return synchronously and reenter this same cursor.
            if (_programChildWindows.Begin(id, PostEventContinuation.Program))
                return true;
            if (_programFrames.Top is not ProgramSkillFrame { JiezhenTurnRestoration: { } restore } active || active.Id != id)
                return true;
            if (restore.NextIndex == restore.Targets.Count)
            {
                // This registered binding has one instruction. Its paid restoration can finish after source loss.
                _coreRuntimeOperations.ReplaceRuntimeTop(active = active with { JiezhenTurnRestoration = null });
                _coreSkillProgramsOperations.FinishProgramSkill(active, true);
                return true;
            }

            var seat = restore.Targets[restore.NextIndex];
            _coreRuntimeOperations.ReplaceRuntimeTop(active = active with { JiezhenTurnRestoration = restore with { NextIndex = restore.NextIndex + 1 } });
            if (_characterHuangChengYanOlJiezhenConversionsAccess._jiezhenConversions.TryGetValue(seat, out var state) &&
                state.OwnerSeat == active.OwnerSeat)
                RestoreJiezhenTarget(active, seat, state);
        }

        return true;
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, 94310)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, 94310)]
    internal bool CanContinueJiezhenTurnRestoration(ProgramSkillFrame frame) =>
        frame.JiezhenTurnRestoration is { Targets.Count: > 0, NextIndex: >= 0 } restore &&
        restore.TurnNumber == _coreActualTurnProgressTurnNumberAccess._turnNumber && restore.NextIndex <= restore.Targets.Count &&
        IsJiezhenTurnRestorationBinding(frame);

    private bool IsJiezhenTurnRestorationBinding(ProgramSkillFrame frame)
    {
        if (frame is not { SkillId: "ol:jiezhen", TriggerId: "jiezhen-restore-turn", InstructionIndex: 1,
            WindowContext: { Window: SkillProgramTriggerWindow.TurnStartBeforeNormalFlow } context } ||
            frame.ActivationId != frame.TriggerId ||
            context.OwnerSeat != frame.OwnerSeat || context.SourceSeat != frame.OwnerSeat || context.TargetSeat != frame.OwnerSeat ||
            _programFrames.ParentOf(frame.Id) is not ProgramLifecycleTriggerWindowFrame { Continuation: ProgramLifecycleContinuation.NormalTurnStart } parent ||
            parent.Id != context.ParentFrameId || parent.Window != context.Window || parent.OwnerSeat != frame.OwnerSeat ||
            (uint)parent.CandidateIndex >= (uint)parent.Candidates.Count ||
            !CoreGameEngineDamageTargetMountObserverRuntime.MountObserverCandidateMatches(frame, parent.Candidates[parent.CandidateIndex]))
            return false;

        return _coreProgramLifecycleOperations.GetProgramTrigger(frame).Effects is
            [{ Op: SkillProgramEffectOp.JiezhenRestoreSkills, Target: SkillProgramEffectTarget.Owner, Condition.Kind: SkillProgramConditionKind.Always }];
    }

    private int RestoreJiezhenTarget(ProgramSkillFrame active, int seat, GameEngine.JiezhenConversionState state)
    {
        var target = _coreMatchParticipantsPlayersAccess._players[seat];
        foreach (var skillId in state.ReplacedSkillIds)
            foreach (var grant in target.SkillGrants.Grants.Where(grant => !grant.IsEnabled && grant.SkillId == skillId && grant.GrantId != state.BazhenGrantId).ToArray())
                target.SkillGrants.SetEnabled(grant.GrantId, true);
        if (target.SkillGrants.Grants.Any(grant => grant.GrantId == state.BazhenGrantId))
            target.SkillGrants.RemoveGrant(state.BazhenGrantId);
        _characterHuangChengYanOlJiezhenConversionsAccess._jiezhenConversions.Remove(seat);
        var takenCardId = JiezhenTakeOneCardFromZones(active, seat);
        _coreMatchLogOperations.AddLog("SkillTriggered", $"{(target.Name)} 失去“八阵”并获得原技能。", active.OwnerSeat, seat);
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new ProgramJiezhenRestoredEvent(active.Id, active.SkillId, CoreGameEngineProgramLifecycleRuntime.GetProgramBindingId(active), active.OwnerSeat, seat, state.ReplacedSkillIds, takenCardId));
        return takenCardId;
    }

    internal int JiezhenTakeOneCardFromZones(ProgramSkillFrame frame, int targetSeat)
    {
        var target = _coreMatchParticipantsPlayersAccess._players[targetSeat];
        if (!target.IsAlive || !_coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat].IsAlive)
            return -1;
        var candidates = _corePhysicalOwnedCardQueriesOperations.GetHand(target).Select(card => (Card: card, Location: CardLocation.Hand(target.Seat))).Concat(_corePhysicalOwnedCardQueriesOperations.GetEquipment(target).Select(card => (Card: card, Location: CardLocation.Equipment(target.Seat)))).Concat(_corePhysicalOwnedCardQueriesOperations.GetJudgment(target).Select(card => (Card: card, Location: CardLocation.Judgment(target.Seat)))).OrderBy(entry => entry.Card.Id).ToArray();
        if (candidates.Length == 0)
            return -1;
        var pick = candidates[_randomOperations._random.Next(candidates.Length)];
        var reason = new CardMoveReason($"skill-program.{(frame.SkillId)}.jiezhen-take");
        _corePhysicalMovementFacadesOperations.MoveCard(pick.Card, pick.Location, CardLocation.Processing, reason, movement => _characterBianFuRenOlOperations.RecordBianFuRenOwnedTransferProducer(movement, frame.OwnerSeat, frame.Id));
        var continued = false;
        _ownedCardAcquisitions.Deliver(frame.Id, pick.Card, pick.Location, frame.OwnerSeat, reason,
            () => continued = _coreAdvancedWeaponsOperations.MoveProcessingCardUnlessDestroyed(pick.Card, CardLocation.Hand(frame.OwnerSeat), reason));
        if (!continued)
            return -1;
        _coreMatchLogOperations.AddLog("CardGained", $"{(_coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat].Name)} 获得 {(target.Name)} 区域里的【{(pick.Card.DisplayName)}】。", frame.OwnerSeat, targetSeat);
        return pick.Card.Id;
    }
}
