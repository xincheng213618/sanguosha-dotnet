#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterLiuQiOlRuntime
{
    internal const string WenjiGiftReason = "skill-program.wenji.gift";
    internal static CardConversionSource LiuQiSource(ProgramSkillFrame f) => RuntimeSkills.RuntimeRules_liu_qi_ol_LiuQiPrograms.LiuQiSource(f);
    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeGainQualification, 380)]
    internal bool CanOfferLiuQi(ProgramTriggerCandidate candidate, SkillProgramTrigger trigger, ProgramSkillWindowContext context)
    {
        if (ProgramInstructionResolver.Default.Features(trigger).HasOperation(SkillProgramEffectOp.ReceiveWenjiGiftAndArmTurnName))
            return _coreDragonBoatGeneralsOperations.WenjiEligibleGiftRecipients(candidate.OwnerSeat, candidate.SkillId).Any();
        return true;
    }

    internal SkillProgramStepOutcome BeginLiuQi(ProgramSkillFrame supplied, SkillProgramEffect e)
    {
        var f = _coreProgramLifecycleOperations.GetActiveProgramFrame(supplied.Id);
        if (e.Op != SkillProgramEffectOp.ReceiveWenjiGiftAndArmTurnName || f.LiuQi is not null || f.InstructionIndex != 1 || f.OwnerSeat != _coreActualTurnProgressCurrentSeatPhaseTurnNumberAccess._currentSeat || f.TriggerId is null || f.WindowContext is not { Window: SkillProgramTriggerWindow.PlayPhaseStarting } w || !_coreMatchParticipantsPlayersAccess._players[f.OwnerSeat].IsAlive || !_coreProgramLifecycleOperations.CanInvokeProgramSkill(f))
            throw new InvalidOperationException("Wenji requires its current unpaid own native Play phase trigger.");
        var r = new LiuQiReceipt(LiuQiSource(f), f.GameplayHash, f.InstructionIndex, _coreActualTurnProgressCurrentSeatPhaseTurnNumberAccess._turnNumber, w.ParentFrameId, LiuQiStage.ChooseRecipient);
        _coreRuntimeOperations.ReplaceRuntimeTop(f with { LiuQi = r });
        PublishWenjiChoice(_coreProgramLifecycleOperations.GetActiveProgramFrame(f.Id));
        return SkillProgramStepOutcome.AwaitChoice;
    }

    internal IReadOnlyList<PromptChoice> LiuQiChoices(ProgramSkillFrame f)
    {
        var r = f.LiuQi!;
        if (r.Stage == LiuQiStage.ChooseRecipient)
            return Array.AsReadOnly(_coreDragonBoatGeneralsOperations.WenjiEligibleGiftRecipients(f.OwnerSeat, f.SkillId).Select(p => new PromptChoice(new($"wenji.{(f.Id)}.recipient.{(p.Seat)}"), p.Name, [], [p.Seat], new Dictionary<string, string> { { "program-action", "wenji" }, { "step", "recipient" } })).ToArray());
        if (r.Stage != LiuQiStage.ChooseGift || r.RecipientSeat is not { } seat)
            return[];
        return Array.AsReadOnly(_coreProgramCardPaymentsOperations.BuildOwnedCardPaymentChoices(f.Id, seat, seat, [CardZoneKind.Hand, CardZoneKind.Equipment], OwnedCardMoveIntent.Transfer, canSelect: (_, c) => !c.IsGeneralWeapon).Select(c => new PromptChoice(new($"wenji.{(f.Id)}.gift.{(c.Cards.Single())}"), c.Label, c.Cards, [], new Dictionary<string, string> { { "program-action", "wenji" }, { "step", "gift" } })).ToArray());
    }

    [ProgramAiChoice(SkillProgramEffectOp.ReceiveWenjiGiftAndArmTurnName)]
    internal PromptChoice LiuQiAiChoice(ProgramSkillFrame f) => LiuQiChoices(f).First();
    internal void FinishLiuQi(ProgramSkillFrame f)
    {
        _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { LiuQi = null, PendingMovementContinuation = null });
        _coreSkillProgramsOperations.FinishProgramSkill(f, true);
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, 23300)]
    internal bool ResumeLiuQi(long id)
    {
        if (_resolutionStackOperations._resolutionStack.LastOrDefault()is not ProgramSkillFrame { LiuQi.Stage: LiuQiStage.GiftChildren } f || f.Id != id)
            return false;
        RequireLiuQi(f);
        if (_coreRecoveryReplacementOperations.TryBeginQueuedRecoveryReplacement(f.Id, PostEventContinuation.AwaitedProgramMovement) || _coreCharacterStateProgramsOperations.TryBeginCharacterStateProgramWindow(f.Id, CharacterStateContinuation.Program) || _coreHpChangeProgramsOperations.TryBeginHpChangedProgramWindow(f.Id, PostEventContinuation.AwaitedProgramMovement) || _coreCardMovementProgramsOperations.TryBeginCardsMovedProgramWindow(f.Id) || _coreSkillOwnershipWindowsOperations.TryBeginAdvancedSkillsChanged(f.Id))
            return true;
        FinishLiuQi(f);
        return true;
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, 23300)]
    internal bool ReturnLiuQiMovement(ProgramSkillFrame f) => f.LiuQi is not null && ResumeLiuQi(f.Id);
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, 160)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, 160)]
    internal bool CanContinueLiuQi(ProgramSkillFrame f)
    {
        if (f.LiuQi is not { Stage: LiuQiStage.GiftChildren })
            return false;
        RequireLiuQi(f);
        return true;
    }
    internal void RequireLiuQi(ProgramSkillFrame f)
    {
        if (f.LiuQi is not { } r || r.Source != LiuQiSource(f) || r.GameplayHash != f.GameplayHash ||
            r.InstructionIndex != f.InstructionIndex || r.ActualTurn != _coreActualTurnProgressCurrentSeatPhaseTurnNumberAccess._turnNumber ||
            r.WindowId != f.WindowContext?.ParentFrameId)
            throw new InvalidOperationException("LiuQi lost its exact source/hash/actual window invoice.");
        if (r.Stage is LiuQiStage.ChooseRecipient or LiuQiStage.ChooseGift)
        {
            if (f.PendingMovementContinuation is not null || r.GiftSettlement is not null || r.After != 0 ||
                r.Stage == LiuQiStage.ChooseGift && (r.RecipientSeat is not { } seat || seat == f.OwnerSeat || !_coreTableSeatQueriesOperations.IsValidPlayerSeat(seat)))
                throw new InvalidOperationException("Wenji choice cannot masquerade as paid movement.");
            return;
        }

        if (r.Stage != LiuQiStage.GiftChildren ||
            f.PendingMovementContinuation is not { SubjectSeat: var actor, BeforeCount: 0, CoverageResultBind: null } || actor != f.OwnerSeat ||
            !MatchesWenjiGiftSettlement(f, r))
            throw new InvalidOperationException("Wenji lost the native settlement for its original gift.");
    }

    private static bool MatchesWenjiGiftSettlement(ProgramSkillFrame frame, LiuQiReceipt gift)
    {
        if (gift is not { CardId: { } cardId, Name: { } kind, From: { } source, RecipientSeat: { } donor, GiftSettlement: { } settlement } ||
            source.OwnerSeat != donor || source.Zone is not (CardZoneKind.Hand or CardZoneKind.Equipment) ||
            settlement.ProducerFrameId != frame.Id || settlement.SequenceBefore != gift.Before || settlement.Reason.Value != WenjiGiftReason)
            return false;

        if (settlement.Movements is [var move])
            return settlement.MovementBatchId == move.BatchId && settlement.RetainedGains.Count == 0 &&
                move.CardId == cardId && move.CardKind == kind && move.From == source && move.Sequence == gift.After;

        return settlement.Movements.Count == 0 && settlement.MovementBatchId is null && gift.After == gift.Before &&
            settlement.RetainedGains is [var retained] && retained.ProducerFrameId == frame.Id &&
            retained.Plan.CardId == cardId && retained.Plan.PrintedKind == kind && retained.Plan.From == source;
    }

    SkillProgramStepOutcome ILiuQiProgramHost.BeginLiuQi(ProgramSkillFrame f, SkillProgramEffect e) => BeginLiuQi(f, e);
}
