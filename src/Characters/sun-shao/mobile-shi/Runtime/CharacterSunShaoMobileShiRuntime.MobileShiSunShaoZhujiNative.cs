#nullable enable

namespace CardGame.Core.EngineOwners;

internal sealed partial class CharacterSunShaoMobileShiRuntime
{
    private bool CanContinueShiSsZhuji(ProgramSkillFrame frame) =>
        _coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat].IsAlive &&
        _coreMatchOutcomeStatusWinnerAccess._winner == Winner.None;

    private void BeginShiSsZhujiGain(ProgramSkillFrame frame)
    {
        if (!CanContinueShiSsZhuji(frame) || frame.SunShao!.DiscardedCount == 0)
        {
            FinishShiSsOperation(frame);
            return;
        }

        var receipt = frame.SunShao!;
        var candidates = _cardZonesOperations._cardZones.CardsAt(CardLocation.DrawPile)
            .Where(card => _coreEquipmentContentOperations.EquipmentRules.IsEquipment(card.Kind) && card.Suit == receipt.StrikeSuit).ToArray();
        if (candidates.Length == 0)
        {
            OfferShiSsZhujiBonus(frame);
            return;
        }

        var gained = candidates[_randomOperations._random.Next(candidates.Length)];
        _coreRuntimeOperations.ReplaceRuntimeTop(frame with
        {
            SunShao = receipt with { Stage = ShiSsStage.ZhujiGainChildren, EquipmentCardId = gained.Id },
            PendingMovementContinuation = new(frame.OwnerSeat, 0, null)
        });
        _corePhysicalMovementFacadesOperations.MoveCard(gained, CardLocation.DrawPile, CardLocation.Hand(frame.OwnerSeat),
            ShiSunShaoComposition.ZhujiGainReason(frame.SkillId));
        ResumeShiSs(frame.Id);
    }

    private void BeginShiSsZhujiEquipmentUse(ProgramSkillFrame frame)
    {
        var receipt = frame.SunShao!;
        var owner = _coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat];
        var card = _corePhysicalOwnedCardQueriesOperations.GetHand(owner).SingleOrDefault(item => item.Id == receipt.EquipmentCardId);
        if (!CanContinueShiSsZhuji(frame) || card is null || !_coreNativeLegalActionsOperations.BuildLegalActions(owner,
                includeProgramActions: false, selectedPhysicalCardId: receipt.EquipmentCardId)
            .Any(action => action is { Kind: LegalActionKind.Equip, TargetSeat: null, ConversionSource: null } && action.CardId == card.Id))
        {
            OfferShiSsZhujiBonus(frame);
            return;
        }

        _coreRuntimeOperations.ReplaceRuntimeTop(frame with
        {
            SunShao = receipt with { Stage = ShiSsStage.ZhujiEquipmentUse },
            PendingMovementContinuation = new(frame.OwnerSeat, 0, null)
        });
        var useId = _coreNativeCardUseOperations.BeginCardUse(card, frame.OwnerSeat, [], conversionSource: ShiSsSource(frame));
        var waiting = _resolutionStackOperations._resolutionStack.OfType<ProgramSkillFrame>().Single(parent => parent.Id == frame.Id);
        _coreRuntimeOperations.ReplaceRuntimeFrame(waiting.Id, waiting with { SunShao = waiting.SunShao! with { UseId = useId } });
        _corePhysicalMovementFacadesOperations.MoveCard(card, CardLocation.Hand(frame.OwnerSeat), CardLocation.Processing,
            CardMoveReasons.EquipmentUse, disclosure: CardMovementDisclosure.FaceUp);
        if (!_coreFinalizedCardTargetsOperations.TryBeginEquipmentTargetPrograms(owner, card, useId))
            _coreNativeEquipmentUseOperations.CompleteEquipmentUse(owner, card, useId);
    }

    private static bool MatchesShiSsZhujiEquipmentUse(ProgramSkillFrame parent, CardUseFrame use) =>
        parent.SunShao is { Stage: ShiSsStage.ZhujiEquipmentUse } receipt && receipt.UseId == use.Id &&
        use.RuntimeOrigin?.ParentId == parent.Id && receipt.EquipmentCardId == use.CardId &&
        use.Action is { Type: CardActionType.Use, PhysicalCards: [var cost] } action &&
        action.ActorSeat == parent.OwnerSeat && action.ProviderSeat == parent.OwnerSeat && action.EffectiveKind == cost.CardKind &&
        cost.CardId == receipt.EquipmentCardId && cost.From == CardLocation.Hand(parent.OwnerSeat) &&
        action.ConversionChain.Contains(ShiSsSource(parent));

    [NativeUseValidation(68400)]
    internal void ValidateShiSsZhujiEquipment(CardUseFrame use)
    {
        var parent = _resolutionStackOperations._resolutionStack.OfType<ProgramSkillFrame>()
            .SingleOrDefault(frame => frame.SunShao is { Stage: ShiSsStage.ZhujiEquipmentUse } receipt && receipt.UseId == use.Id);
        if (parent is not null && (use.Step != ResolutionFrameStep.Completed || !MatchesShiSsZhujiEquipmentUse(parent, use)))
            throw new InvalidOperationException("Zhuji lost the native use of its gained equipment.");
    }

    [ProgramRuleObserver(ProgramRulePhase.AfterEvent, 68400)]
    internal void RecordShiSsZhujiEquipment(EquipmentChangedEvent changed)
    {
        var stack = _resolutionStackOperations._resolutionStack;
        if (stack.Count >= 2 && stack[^1] is CardUseFrame use && stack[^2] is ProgramSkillFrame parent &&
            changed.ResolutionId == use.Id && changed.CardId == use.CardId && changed.PlayerSeat == parent.OwnerSeat &&
            MatchesShiSsZhujiEquipmentUse(parent, use))
        {
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new ShiSsZhujiEquippedEvent(parent.Id,
                parent.OwnerSeat, parent.SunShao!.ActualTurn, changed.CardId, changed.ReplacedCardId));
        }
    }

    [NativeUseReturn(68400)]
    internal bool ReturnShiSsZhujiEquipment(CardUseFrame use)
    {
        if (_resolutionStackOperations._resolutionStack.LastOrDefault() is not ProgramSkillFrame parent ||
            !MatchesShiSsZhujiEquipmentUse(parent, use))
            return false;

        _coreRuntimeOperations.ReplaceRuntimeTop(parent with
        {
            SunShao = parent.SunShao! with { Stage = ShiSsStage.ZhujiEquipmentChildren }
        });
        ResumeShiSs(parent.Id);
        return true;
    }

    private void OfferShiSsZhujiBonus(ProgramSkillFrame frame)
    {
        if (!CanContinueShiSsZhuji(frame) || !ShiSsZhujiBonusQualified(frame))
        {
            FinishShiSsOperation(frame);
            return;
        }

        _coreRuntimeOperations.ReplaceRuntimeTop(frame with
        {
            SunShao = frame.SunShao! with { Stage = ShiSsStage.ZhujiBonus },
            PendingMovementContinuation = null
        });
        ContinueShiSs(frame.Id);
    }

    [ProgramNativeDrawReturn(SkillProgramEffectOp.ResolveShiSsZhuji)]
    internal void ReturnShiSsZhujiDraw(ProgramSkillFrame supplied, NativeDrawOutcome outcome)
    {
        var frame = _coreProgramLifecycleOperations.GetActiveProgramFrame(supplied.Id);
        if (frame.SunShao is not { Stage: ShiSsStage.ZhujiDrawing } receipt || frame.NativeDraw is not null ||
            outcome.RecipientSeat != frame.OwnerSeat || outcome.RequestedCount != 2 || ShiSsCompletedZhujiDraw(frame) != outcome)
            throw new InvalidOperationException("Zhuji lost the native Draw for its accepted reward.");

        _coreRuntimeOperations.ReplaceRuntimeTop(frame with
        {
            SunShao = receipt with { Stage = ShiSsStage.ZhujiDrawChildren },
            PendingMovementContinuation = new(frame.OwnerSeat, 0, null)
        });
        ResumeShiSs(frame.Id);
    }

    private static NativeDrawOutcome? ShiSsCompletedZhujiDraw(ProgramSkillFrame frame) =>
        NativeDrawProducerRuntime.CompletedOperationDraw(frame, frame.InstructionIndex, SkillProgramEffectOp.ResolveShiSsZhuji,
            ShiSunShaoComposition.ZhujiDrawReason(frame.SkillId));

    private void FinishShiSsZhujiDraw(ProgramSkillFrame frame)
    {
        var outcome = ShiSsCompletedZhujiDraw(frame) ?? throw new InvalidOperationException("Zhuji cannot repeat a Draw reward.");
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new ShiSsZhujiBonusEvent(frame.Id, frame.OwnerSeat,
            frame.SunShao!.ActualTurn, "draw", outcome.ActualDrawIds.Count + outcome.ReplacementGainedIds.Count));
        FinishShiSsOperation(frame);
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, 68400)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, 68400)]
    internal bool KeepPaidShiSsZhuji(ProgramSkillFrame frame) => frame.SunShao?.Stage is
        ShiSsStage.ZhujiDiscardChildren or ShiSsStage.ZhujiGainChildren or ShiSsStage.ZhujiEquipmentUse or
        ShiSsStage.ZhujiEquipmentChildren or ShiSsStage.ZhujiBonus or ShiSsStage.ZhujiRecovery or
        ShiSsStage.ZhujiDrawing or ShiSsStage.ZhujiDrawChildren;
}
