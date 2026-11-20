#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterHuangQuanOlRuntime
{
    private static CardMoveReason DianhuDrawReason => new("program.dianhu.draw");

    internal CardConversionSource HuangQuanSource(ProgramSkillFrame f) => new(f.SkillId, CoreGameEngineProgramLifecycleRuntime.GetProgramBindingId(f), f.OwnerSeat, f.SkillInstanceId);
    internal SkillProgramStepOutcome IssueHuangQuanDraw(ProgramSkillFrame f, int target, string kind, DianhuOccurrence? occurrence)
    {
        if (f.HuangQuan is not null)
            throw new InvalidOperationException("Huang Quan cannot repay an issued native draw.");
        var before = _coreCardMovementJournalCardMovementsMovementSequenceAccess._movementSequence;
        var pending = new HuangQuanPending(HuangQuanSource(f), f.GameplayHash, f.InstructionIndex, kind, target, _coreActualTurnProgressCurrentSeatPhaseTurnNumberAccess._turnNumber, _coreActualTurnProgressCurrentSeatPhaseTurnNumberAccess._currentSeat, _coreGameEngineCardUseDebitsCardUseDebitPhaseInstanceIdAccess._cardUseDebitPhaseInstanceId, before, before, Array.AsReadOnly(Array.Empty<int>()), occurrence, "drawing");
        if (kind == "dianhu")
        {
            _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { HuangQuan = pending, PendingMovementContinuation = null });
            return _coreProgramNativeDrawOperations.BeginOperationProgramDraw(f, target, 1, DianhuDrawReason);
        }

        _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { HuangQuan = pending, PendingMovementContinuation = new(target, 0, null) });
        if (f.SkillId == "dragonboat:jianji")
        {
            _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { PendingMovementContinuation = null });
            return _coreProgramNativeDrawOperations.BeginOperationProgramDraw(f, target, 1, new("program.jianji.draw"));
        }

        _coreProgramLifecycleOperations.DrawProgramCards(f.Id, target, 1, null, null, SkillProgramCardSetVisibility.Private, new("program." + kind + ".draw"));
        var ids = _coreCardMovementJournalCardMovementsMovementSequenceAccess._cardMovements.Where(m => m.Sequence > before && m.Reason.Value == "program." + kind + ".draw" && m.To == CardLocation.Hand(target)).Select(m => m.CardId).ToArray();
        var after = _coreCardMovementJournalCardMovementsMovementSequenceAccess._movementSequence;
        f = _coreProgramLifecycleOperations.GetActiveProgramFrame(f.Id);
        _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { HuangQuan = f.HuangQuan!with { After = after, CardIds = Array.AsReadOnly(ids), Stage = "draw-paid" } });
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new HuangQuanDrawPaidEvent(f.Id, pending.Source, f.GameplayHash, kind, target, pending.ActualTurn, pending.TurnOwner, pending.ActualPhase, before, after, ids.Length, occurrence));
        _coreRuntimeOperations.AdvanceRuntimeProgram(f.Id);
        return SkillProgramStepOutcome.AwaitChild;
    }

    [ProgramNativeDrawReturn(SkillProgramEffectOp.DrawForDianhuActualOccurrence)]
    internal void ReturnDianhuDraw(ProgramSkillFrame supplied, NativeDrawOutcome outcome)
    {
        var f = _coreProgramLifecycleOperations.GetActiveProgramFrame(supplied.Id);
        if (f.HuangQuan is not { Kind: "dianhu", Stage: "drawing" } pending || !ValidDianhuDrawOrigin(f, pending) ||
            f.NativeDraw is not null || CompletedDianhuDraw(f, pending) != outcome ||
            outcome.SequenceAfter != _coreCardMovementJournalCardMovementsMovementSequenceAccess._movementSequence)
            throw new InvalidOperationException("Dianhu requires its exact original occurrence and completed native Draw return.");

        pending = pending with { Before = outcome.SequenceBefore, After = outcome.SequenceAfter, CardIds = outcome.ActualDrawIds, Stage = "draw-paid" };
        _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { HuangQuan = pending, PendingMovementContinuation = new(f.OwnerSeat, 0, null) });
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new HuangQuanDrawPaidEvent(f.Id, pending.Source,
            f.GameplayHash, pending.Kind, pending.RecipientSeat, pending.ActualTurn, pending.TurnOwner, pending.ActualPhase,
            pending.Before, pending.After, pending.CardIds.Count, pending.Occurrence));
        _coreRuntimeOperations.AdvanceRuntimeProgram(f.Id);
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, 24000)]
    internal bool ResumeHuangQuan(long id)
    {
        if (_resolutionStackOperations._resolutionStack.LastOrDefault()is not ProgramSkillFrame { HuangQuan: { } p } f || f.Id != id)
            return false;
        if (p.Stage == "draw-paid")
        {
            if (_coreRecoveryReplacementOperations.TryBeginQueuedRecoveryReplacement(id, PostEventContinuation.AwaitedProgramMovement) || _coreCharacterStateProgramsOperations.TryBeginCharacterStateProgramWindow(id, CharacterStateContinuation.Program) || _coreHpChangeProgramsOperations.TryBeginHpChangedProgramWindow(id, PostEventContinuation.AwaitedProgramMovement) || _coreCardMovementProgramsOperations.TryBeginCardsMovedProgramWindow(id) || _coreSkillOwnershipWindowsOperations.TryBeginAdvancedSkillsChanged(id))
                return true;
            f = _coreProgramLifecycleOperations.GetActiveProgramFrame(id);
            p = f.HuangQuan!;
            _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { PendingMovementContinuation = null });
            if (p.Kind == "dianhu" || !_coreMatchParticipantsPlayersAccess._players[p.RecipientSeat].IsAlive || _coreMatchOutcomeStatusWinnerAccess._winner != Winner.None || p.CardIds.Count != 1)
            {
                FinishHuangQuan(f);
                return true;
            }

            _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { HuangQuan = p with { Stage = "offer" } });
            PublishJianjiChoice(f);
            return true;
        }

        if (p.Stage == "offer")
        {
            if (_corePendingDecisionPolicyPipelineOperations._pendingDecision is null)
                PublishJianjiChoice(f);
            return true;
        }

        if (p.Stage == "returned")
        {
            FinishHuangQuan(f);
            return true;
        }

        return true;
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, 24000)]
    internal bool ReturnHuangQuanMovement(ProgramSkillFrame f) => f.HuangQuan is not null && ResumeHuangQuan(f.Id);
    internal void FinishHuangQuan(ProgramSkillFrame f)
    {
        if (_coreGuanduGeneralNativeCardsOperations.FinishGuanduYuanlveUse(f))
            return;
        var p = f.HuangQuan!;
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new HuangQuanCompletedEvent(f.Id, p.Source, p.Kind, p.NativeUse?.ActionId));
        _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { HuangQuan = null, PendingMovementContinuation = null });
        _coreSkillProgramsOperations.FinishProgramSkill(f, true);
    }

    SkillProgramStepOutcome IHuangQuanProgramHost.ArmDianhuRelation(ProgramSkillFrame f, int target) => ArmDianhuRelation(f, target);
    SkillProgramStepOutcome IHuangQuanProgramHost.DrawForDianhuActualOccurrence(ProgramSkillFrame f) => DrawForDianhuActualOccurrence(f);
    SkillProgramStepOutcome IHuangQuanProgramHost.DrawAndOfferJianjiExactCard(ProgramSkillFrame f, int target) => DrawAndOfferJianjiExactCard(f, target);
}
