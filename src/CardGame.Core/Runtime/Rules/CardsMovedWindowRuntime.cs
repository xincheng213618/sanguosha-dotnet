namespace CardGame.Core;
[ProgramRuntimeModule,ProgramCapability]
internal sealed class CardsMovedWindowRuntime : IProgramMovementWindows
{
    private readonly RuntimeEntries.DeferredRuntime<EquipmentMovementRuntime> _equipment;
    private readonly RuntimeEntries.DeferredRuntime<ActualPhaseEndRuntime> _phaseEnds;
    private readonly ICardsMovedWindowNativeProofs _native;
    private readonly ICardsMovedWindowCardUseProofs _cardUse;
    private readonly ICardsMovedWindowNativeReturns _returns;
    private readonly ICardsMovedWindowCardUseContinuations _cardUseContinuations;
    private readonly ICardsMovedWindowSelections _selection;
    private readonly ICardsMovedWindowOperations _operations;
    private readonly ICardsMovedWindowFacts _facts;
    private readonly ICardsMovedWindowPipeline _pipeline;
    private readonly ICardMovementBatchQueue _batches;
    private readonly IProgramEventHistoryQueries _history;
    private readonly ICardZoneQueries _zones;
    private readonly ICardZoneEntryQueries _zoneEntries;
    private readonly INativeLogicalDiscardMovement _discardMovement;
    private readonly INativeLogicalDiscardOrigins _discardOrigins;
    private readonly IProgramRuntimeFrames _frames;
    private readonly IProgramRuntimeEvents _events;
    private readonly IProgramRuntimePrompts _prompts;
    private readonly IProgramWindowCursors _cursors;
    private readonly INativeGivenCardQueries _givenCards;
    internal CardsMovedWindowRuntime(ICardsMovedWindowNativeProofs native,ICardsMovedWindowCardUseProofs cardUse,ICardsMovedWindowNativeReturns returns,ICardsMovedWindowCardUseContinuations cardUseContinuations,ICardsMovedWindowSelections selection,ICardsMovedWindowOperations operations,ICardsMovedWindowFacts facts,ICardsMovedWindowPipeline pipeline,ICardMovementBatchQueue batches,IProgramEventHistoryQueries history,ICardZoneQueries zones,IProgramRuntimeFrames frames,IProgramRuntimeEvents events,IProgramRuntimePrompts prompts,IProgramWindowCursors cursors, RuntimeEntries.DeferredRuntime<EquipmentMovementRuntime> equipment, INativeGivenCardQueries givenCards, ICardZoneEntryQueries zoneEntries, INativeLogicalDiscardMovement discardMovement, INativeLogicalDiscardOrigins discardOrigins, RuntimeEntries.DeferredRuntime<ActualPhaseEndRuntime> phaseEnds)
    {
        _equipment = equipment;
        _phaseEnds = phaseEnds;
        _native = native;
        _cardUse = cardUse;
        _returns = returns;
        _cardUseContinuations = cardUseContinuations;
        _selection = selection;
        _operations = operations;
        _facts = facts;
        _pipeline = pipeline;
        _batches = batches;
        _history = history;
        _zones = zones;
        _zoneEntries = zoneEntries;
        _discardMovement = discardMovement;
        _discardOrigins = discardOrigins;
        _frames = frames;
        _events = events;
        _prompts = prompts;
        _cursors = cursors;
        _givenCards = givenCards;
    }

    internal CardsMovedTriggerWindowFrame? CreateWindow(CardMovementBatchContext batch, long? resumeProgramFrameId = null)
    {
        var candidates = CollectCardsMovedProgramCandidates(batch).Concat(CollectDiscardPileReceivedCandidates(batch)).Concat(_pipeline.CollectFirstDomainCandidates(batch)).ToArray();
        if (candidates.Length == 0 && !_pipeline.HasWenhePoisonDepartures(batch) && !_pipeline.HasMovementFollowUp(batch))
            return null;
        var initialSources = CollectInitialHandGainCandidates(batch).ToHashSet();
        var window = new CardsMovedTriggerWindowFrame(batch.Id, batch, Array.AsReadOnly(candidates), ResumeProgramFrameId: resumeProgramFrameId);
        return window with
        {
            InvocationAuthorizations = Array.AsReadOnly(candidates.Where(c => initialSources.Contains(c) || _equipment.Value.IsDeparture(batch, c))
                .Select(c => new ProgramInvocationAuthorization(window.Id, batch.ParentFrameId ?? 0,
                    initialSources.Contains(c) ? SkillProgramTriggerWindow.CardsGained : SkillProgramTriggerWindow.CardsMoved, c,
                    RetainOwnerDeath: initialSources.Contains(c) &&
                        _facts.GetProgramTrigger(c).Invocation?.OwnerDeath == SkillProgramInvocationOwnerDeath.Retain)).ToArray()),
            Contexts = Array.AsReadOnly(candidates.Select(c => CreateCardsMovedProgramContext(window, c)).ToArray())
        };
    }

    private IEnumerable<CardMovementBatchContext> PendingBatches()
    {
        for (var index = 0; index < _batches.PendingBatchCount; index++)
            yield return _batches.PendingBatchAt(index);
    }

    private static bool UsesNativeDrawThreshold(SkillProgramTrigger trigger) => trigger.Effects is [{ Op: SkillProgramEffectOp.DamageRandomEnemyAtDrawThreshold }];

    bool IProgramMovementWindows.Begin(long? instructionFrameId, int? subjectSeat) => TryBeginCardsMovedProgramWindow(instructionFrameId, subjectSeat);

    bool IProgramMovementWindows.BeginAfterAutomaticDiscard(int ownerSeat, int turnNumber,
        int paidCount, int quotaMultiplier, long beforePayment)
    {
        if (_frames.Top is not null || _prompts.Current is not null || _facts.Phase != TurnPhase.Discard ||
            _facts.CurrentSeat != ownerSeat || _facts.TurnNumber != turnNumber ||
            _facts.Winner != Winner.None || _facts.Status == EngineStatus.Completed)
            return false;

        // The payment already completed at the native phase boundary. Keep its
        // batch identities and create a continuation only for an actual child.
        var paidBatches = PendingBatches().Where(batch => batch.Id > beforePayment && batch.TurnNumber == turnNumber &&
            batch.ParentFrameId is null && batch.AwaitingProgramFrameId is null).OrderBy(batch => batch.Id).ToArray();
        if (paidBatches.Length != 0 && _phaseEnds.Value.TryBeginAfterAutomaticDiscard(ownerSeat, paidBatches))
            return true;
        for (var index = 0; index < paidBatches.Length; index++)
        {
            var batch = paidBatches[index];
            _batches.RemovePendingBatch(batch);
            if (CreateWindow(batch) is not { } window)
                continue;

            var discard = new ManualDiscardFrame(_frames.NextId(), ownerSeat, turnNumber, paidCount, RemainingCount: 0)
            {
                QuotaMultiplier = quotaMultiplier,
                PaidCount = paidCount,
                InheritedAutomaticMovementBatchIds = Array.AsReadOnly(paidBatches.Skip(index).Select(item => item.Id).ToArray())
            };
            _frames.Push(discard);
            _frames.Push(window with { ResumeManualDiscardFrameId = discard.Id });
            _frames.AdvanceTop<CardsMovedTriggerWindowFrame>();
            return true;
        }

        return false;
    }

    internal bool TryBeginCardsMovedProgramWindow(long? instructionFrameId = null, int? subjectSeat = null)
    {
        if (_frames.Top is { OwnsNativeMovementSettlement: true } nativeSettlement && nativeSettlement.Id == instructionFrameId)
            return TryBeginNativeMovementSettlement(nativeSettlement.Id);

        var shanheNullified = _frames.Top is NullificationWindowFrame claimed && claimed.Id == instructionFrameId && _native.IsShanheNullifiedClaimAwaitingMovement(claimed) ? claimed : null;
        var coldDamage = _frames.Top is ColdDamageReplacementFrame cold && cold.Id == instructionFrameId ? cold : null;
        var kemingEcho = _frames.Top is KemingSkillEchoFrame echo && echo.Id == instructionFrameId ? echo : null;
        var invocation = _frames.Top is SkillInvocationFrame skillInvocation && skillInvocation.Id == instructionFrameId ? skillInvocation : null;
        var drawFunded = _frames.Top is DrawFundedDistinctBasicFrame funded && funded.Id == instructionFrameId ? funded : null;
        var friendResponse = _frames.Top is FriendDuelResponseFrame friend && friend.Id == instructionFrameId ? friend : null;
        var factionRequestCost = _frames.Top is { PaidFactionRequestCostRecovery: not null } paidRequest && paidRequest.Id == instructionFrameId ? paidRequest : null;
        var awaitingFrame = factionRequestCost is null && _frames.Top is ProgramSkillFrame program && (RuntimeSkills.RuntimeRules_Core_SkillPrograms.IsAwaitingProgramMovement(program) || program.Id == instructionFrameId) ? program : null;
        var declaration = _frames.Top is CardDeclarationFrame declared && declared.Id == instructionFrameId && declared.Stage is CardDeclarationStage.Paying or CardDeclarationStage.Cleaning ? declared : null;
        var recoveryReplacement = _frames.Top is RecoveryReplacementFrame recovery && recovery.Id == instructionFrameId ? recovery : null;
        var huxinPlacement = _frames.Top is HuxinMirrorPlacementFrame mirrorPlacement && mirrorPlacement.Id == instructionFrameId ? mirrorPlacement : null;
        var equipmentRecast = _frames.Top is EquipmentRecastFrame recast && recast.Id == instructionFrameId ? recast : null;
        var drawPhase = _frames.Top is DrawPhaseObligationFrame draw && draw.Id == instructionFrameId ? draw : null;
        var manualDiscard = _frames.Top is ManualDiscardFrame discard && discard.Id == instructionFrameId ? discard : null;
        var roundEnding = _frames.Top is RoundEndingBoundaryFrame round && round.Id == instructionFrameId ? round : null;
        var actualPhaseEnd = _frames.Top is ActualPhaseEndFrame end && end.Id == instructionFrameId ? end : null;
        var colorFireAttack = _frames.Top is CardUseFrame { ColorFireAttack.PaidCardId: not null } fire && fire.Id == instructionFrameId ? fire : null;
        var mouFireAttack = _frames.Top is CardUseFrame { MouZhitianPayment: not null } mouFire && mouFire.Id == instructionFrameId ? mouFire : null;
        var counterspellPayment = _frames.Top is NullificationWindowFrame { CounterspellPayment: not null } counter && counter.Id == instructionFrameId ? counter : null;
        var denglouUse = _frames.Top is CardUseFrame { DenglouNative: not null, DenglouCostDrained: false } denglou && denglou.Id == instructionFrameId ? denglou : null;
        var guoSiUse = _frames.Top is CardUseFrame { GuoSiNative: not null, GuoSiCostDrained: false } guoSi && guoSi.Id == instructionFrameId ? guoSi : null;
        var historicalEnding = _frames.Top is CardUseFrame { EndingHistoricalUseReturn: not null, EndingHistoricalCostDrained: false } history && history.Id == instructionFrameId ? history : null;
        var roundPileAlcohol = _frames.Top is CardUseFrame { RoundPileAlcoholReturn: not null, RoundPileAlcoholCostDrained: false } wine && wine.Id == instructionFrameId ? wine : null;
        var paidCardUse = _frames.Top is CardUseFrame { RecoveryPaidContinuation: { } paidContinuation } paidUse && paidUse.Id == instructionFrameId && _cardUse.HasPaidCardUseMovementTail(paidUse, paidContinuation) ? paidUse : null;
        var incomingRangeDraw = _frames.Top is CardUseFrame { SoleIncomingRangeDraw.Stage: SoleIncomingRangeDrawStage.Children } incomingDraw && incomingDraw.Id == instructionFrameId ? incomingDraw : null;
        var nativeCardDraw = _frames.Top is CardUseFrame { NativeCardEffectDraw.Stage: NativeCardEffectDrawStage.DrawingChildren } nativeDraw && nativeDraw.Id == instructionFrameId ? nativeDraw : null;
        var guanduCard = _frames.Top is CardUseFrame { GuanduCardEffect.Stage: GuanduCardEffectStage.DrawingChildren } guandu && guandu.Id == instructionFrameId ? guandu : null;
        var wumiaoFlood = _frames.Top is CardUseFrame { WumiaoFlood.Stage: WumiaoFloodStage.DrawingChildren or WumiaoFloodStage.DiscardChildren } flood && flood.Id == instructionFrameId ? flood : null;
        var dragonBoatCard = _frames.Top is CardUseFrame { DragonBoatCardEffect.Stage: DragonBoatCardEffectStage.DrawingChildren or DragonBoatCardEffectStage.DiscardChildren } dragon && dragon.Id == instructionFrameId ? dragon : null;
        var wenheCard = _frames.Top is CardUseFrame { WenheCardEffect: { Applied: true, Stage: WenheCardEffectStage.Children } } wenhe && wenhe.Id == instructionFrameId ? wenhe : null;
        bool Eligible(CardMovementBatchContext batch) => huxinPlacement is not null ? batch.ParentFrameId == huxinPlacement.Id && batch.AwaitingProgramFrameId is null : shanheNullified is not null ? _native.IsShanheNullifiedClaimMovement(shanheNullified, batch) : coldDamage is not null ? batch.ParentFrameId == coldDamage.Id && batch.AwaitingProgramFrameId is null : manualDiscard is not null ? manualDiscard.OwnsMovementBatch(batch) : kemingEcho is not null ? _native.IsKemingEchoMovement(kemingEcho, batch) : invocation is not null ? _native.IsSkillInvocationMovementBatch(invocation, batch) : incomingRangeDraw is not null ? _cardUse.IsSoleIncomingRangeDrawMovement(incomingRangeDraw, batch) : wumiaoFlood is not null ? _cardUse.IsWumiaoFloodMovement(wumiaoFlood, batch) : guanduCard is not null ? _cardUse.IsGuanduCardEffectMovement(guanduCard, batch) : dragonBoatCard is not null ? _cardUse.IsDragonBoatCardEffectMovement(dragonBoatCard, batch) : wenheCard is not null ? _cardUse.IsWenheCardEffectMovement(wenheCard, batch) : nativeCardDraw is not null ? _cardUse.IsNativeCardEffectDrawMovement(nativeCardDraw, batch) : roundEnding is not null ? _native.IsRoundEndingMovement(roundEnding, batch) : actualPhaseEnd is not null ? actualPhaseEnd.InheritedMovementBatchIds.Contains(batch.Id) && batch.AwaitingProgramFrameId is null : friendResponse is not null ? batch.ParentFrameId == friendResponse.Id && batch.AwaitingProgramFrameId is null : paidCardUse is not null ? _cardUse.IsCardUsePaymentBatch(paidCardUse, batch) : awaitingFrame is not null && (_pipeline.IsProgramMovementSettlement(awaitingFrame, batch)) || (mouFireAttack is not null ? batch.ParentFrameId == mouFireAttack.Id && batch.AwaitingProgramFrameId is null : drawFunded is not null ? batch.ParentFrameId == drawFunded.Id && batch.AwaitingProgramFrameId is null : denglouUse is not null ? batch.ParentFrameId == denglouUse.Id && batch.AwaitingProgramFrameId is null : guoSiUse is not null ? batch.ParentFrameId == guoSiUse.Id && batch.AwaitingProgramFrameId is null : historicalEnding is not null ? batch.ParentFrameId == historicalEnding.Id && batch.AwaitingProgramFrameId is null : roundPileAlcohol is not null ? batch.ParentFrameId == roundPileAlcohol.Id && batch.AwaitingProgramFrameId is null : counterspellPayment is not null ? batch.ParentFrameId == counterspellPayment.Id && batch.AwaitingProgramFrameId is null : colorFireAttack is not null ? batch.ParentFrameId == colorFireAttack.Id && batch.AwaitingProgramFrameId is null : drawPhase is not null ? batch.ParentFrameId == drawPhase.Id || drawPhase.InheritedMovementBatchIds?.Contains(batch.Id) == true : factionRequestCost is not null ? batch.ParentFrameId == factionRequestCost.Id : equipmentRecast is not null ? batch.ParentFrameId == equipmentRecast.Id : recoveryReplacement is not null ? batch.ParentFrameId == recoveryReplacement.Id : declaration is not null ? batch.ParentFrameId == declaration.Id : awaitingFrame is null ? batch.AwaitingProgramFrameId is null : batch.AwaitingProgramFrameId == awaitingFrame.Id || batch.AwaitingProgramFrameId is null && batch.ParentFrameId == awaitingFrame.Id);
        if (_prompts.Current is not null || (_frames.Top is not null && huxinPlacement is null && shanheNullified is null && coldDamage is null && roundEnding is null && actualPhaseEnd is null && friendResponse is null && invocation is null && awaitingFrame is null && declaration is null && recoveryReplacement is null && equipmentRecast is null && factionRequestCost is null && drawPhase is null && manualDiscard is null && colorFireAttack is null && mouFireAttack is null && counterspellPayment is null && roundPileAlcohol is null && historicalEnding is null && guoSiUse is null && denglouUse is null && drawFunded is null && paidCardUse is null && incomingRangeDraw is null && nativeCardDraw is null && wenheCard is null && guanduCard is null && wumiaoFlood is null && dragonBoatCard is null) || _facts.Winner != Winner.None || _facts.Status == EngineStatus.Completed)
            return false;
        // Equipment removal may have completed a nested recovery before this movement finished.
        if (awaitingFrame is not null && RuntimeSkills.RuntimeRules_Core_SkillPrograms.IsAwaitingProgramMovement(awaitingFrame) && _operations.TryBeginHpChangedProgramWindow(awaitingFrame.Id, PostEventContinuation.AwaitedProgramMovement))
            return true;
        while (PendingBatches().Any(Eligible))
        {
            var batch = PendingBatches().Where(Eligible).OrderBy(item => item.Id).First();
            _batches.RemovePendingBatch(batch);
            var window = CreateWindow(batch, awaitingFrame is not null && !RuntimeSkills.RuntimeRules_Core_SkillPrograms.IsAwaitingProgramMovement(awaitingFrame) ? awaitingFrame.Id : null);
            if (window is null)
                continue;
            if (shanheNullified is not null)
                window = window with
                {
                    ResumeShanheNullifiedClaimWindowId = shanheNullified.Id,
                    ResumeProgramFrameId = null
                };
            if (coldDamage is not null)
                window = window with
                {
                    ResumeColdDamageReplacementFrameId = coldDamage.Id,
                    ResumeProgramFrameId = null
                };
            if (invocation is not null)
                window = window with
                {
                    ResumeSkillInvocationFrameId = invocation.Id,
                    ResumeProgramFrameId = null
                };
            if (kemingEcho is not null)
                window = window with
                {
                    ResumeKemingEchoFrameId = kemingEcho.Id,
                    ResumeProgramFrameId = null
                };
            if (awaitingFrame is not null && (_pipeline.IsProgramMovementSettlement(awaitingFrame, batch) || _native.IsNianRevivalMovementBatch(awaitingFrame, batch)))
                window = window with
                {
                    ResumeProgramFrameId = awaitingFrame.Id
                };
            if (recoveryReplacement is not null)
                window = window with
                {
                    ResumeRecoveryReplacementFrameId = recoveryReplacement.Id
                };
            if (paidCardUse is not null)
                window = window with
                {
                    ResumePaidCardUseFrameId = paidCardUse.Id
                };
            if (friendResponse is not null)
                window = window with
                {
                    ResumeFriendDuelResponseFrameId = friendResponse.Id,
                    ResumeProgramFrameId = null
                };
            if (huxinPlacement is not null)
                window = window with
                {
                    ResumeHuxinMirrorPlacementFrameId = huxinPlacement.Id,
                    ResumeProgramFrameId = null
                };
            if (equipmentRecast is not null)
                window = window with
                {
                    ResumeEquipmentRecastFrameId = equipmentRecast.Id
                };
            if (drawPhase is not null)
                window = window with
                {
                    ResumeDrawPhaseObligationFrameId = drawPhase.Id
                };
            if (manualDiscard is not null)
                window = window with
                {
                    ResumeManualDiscardFrameId = manualDiscard.Id
                };
            if (incomingRangeDraw is not null)
                window = window with
                {
                    ResumeSoleIncomingRangeDrawFrameId = incomingRangeDraw.Id,
                    ResumeProgramFrameId = null
                };
            if (nativeCardDraw is not null)
                window = window with
                {
                    ResumeNativeCardEffectDrawFrameId = nativeCardDraw.Id
                };
            if (wenheCard is not null)
                window = window with
                {
                    ResumeWenheCardEffectFrameId = wenheCard.Id,
                    ResumeProgramFrameId = null
                };
            if (guanduCard is not null)
                window = window with
                {
                    ResumeGuanduCardEffectFrameId = guanduCard.Id,
                    ResumeProgramFrameId = null
                };
            if (wumiaoFlood is not null)
                window = window with
                {
                    ResumeWumiaoFloodFrameId = wumiaoFlood.Id,
                    ResumeProgramFrameId = null
                };
            if (dragonBoatCard is not null)
                window = window with
                {
                    ResumeDragonBoatCardEffectFrameId = dragonBoatCard.Id,
                    ResumeProgramFrameId = null
                };
            if (roundEnding is not null)
            {
                window = window with
                {
                    ResumeRoundEndingBoundaryId = roundEnding.Id
                };
                _frames.ReplaceTop(roundEnding with { ActiveWindowFrameId = window.Id });
            }

            if (actualPhaseEnd is not null)
                window = window with
                {
                    ResumeActualPhaseEndFrameId = actualPhaseEnd.Id
                };
            if (colorFireAttack is not null)
                window = window with
                {
                    ResumeColorFireAttackFrameId = colorFireAttack.Id
                };
            if (mouFireAttack is not null)
                window = window with
                {
                    ResumeMouZhitianFireFrameId = mouFireAttack.Id
                };
            if (counterspellPayment is not null)
                window = window with
                {
                    ResumeCounterspellPaymentFrameId = counterspellPayment.Id
                };
            if (guoSiUse is not null)
                window = window with
                {
                    ResumeGuoSiUseFrameId = guoSiUse.Id
                };
            if (denglouUse is not null)
                window = window with
                {
                    ResumeDenglouUseFrameId = denglouUse.Id
                };
            if (historicalEnding is not null)
                window = window with
                {
                    ResumeHistoricalEndingUseFrameId = historicalEnding.Id
                };
            if (roundPileAlcohol is not null)
                window = window with
                {
                    ResumeRoundPileAlcoholUseFrameId = roundPileAlcohol.Id
                };
            if (factionRequestCost is not null)
                window = window with
                {
                    ResumeFactionRequestCostFrameId = factionRequestCost.Id,
                    ResumeProgramFrameId = null
                };
            if (drawFunded is not null)
            {
                window = window with
                {
                    ResumeDrawFundedDistinctBasicFrameId = drawFunded.Id,
                    ResumeProgramFrameId = null
                };
                _operations.BeginDrawFundedDistinctBasicChild(drawFunded.Id, window.Id);
            }

            if (declaration is not null)
            {
                window = window with
                {
                    ResumeDeclarationFrameId = declaration.Id
                };
                _frames.ReplaceTop(declaration with { ActiveChildFrameId = window.Id });
            }

            if (awaitingFrame?.SelectedCardPayment is { } payment && awaitingFrame.SelectedCardPaymentResult is null)
            {
                if (payment.ActiveChildFrameId is not null)
                    throw new InvalidOperationException("A selected-card payment already has an active child frame.");
                _frames.ReplaceTop(awaitingFrame with { SelectedCardPayment = payment with { ActiveChildFrameId = window.Id } });
            }

            _frames.Push(window);
            _frames.AdvanceTop<CardsMovedTriggerWindowFrame>();
            return true;
        }

        return false;
    }

    private bool TryBeginNativeMovementSettlement(long ownerId)
    {
        if (_prompts.Current is not null || _facts.Winner != Winner.None || _facts.Status == EngineStatus.Completed)
            return false;

        foreach (var batch in PendingBatches().Where(batch => IsNativeMovementSettlementBatch(batch, ownerId)).OrderBy(batch => batch.Id))
        {
            _batches.RemovePendingBatch(batch);
            if (CreateWindow(batch) is not { } window)
                continue;

            _frames.Push(window with { ResumeNativeMovementSettlement = true });
            _frames.AdvanceTop<CardsMovedTriggerWindowFrame>();
            return true;
        }

        return false;
    }

    private static bool IsNativeMovementSettlementBatch(CardMovementBatchContext batch, long ownerId) =>
        batch.ParentFrameId == ownerId && batch.AwaitingProgramFrameId is null;

    internal IReadOnlyList<ProgramTriggerCandidate> CollectCardsMovedProgramCandidates(CardMovementBatchContext batch)
    {
        var candidates = new List<ProgramTriggerCandidate>();
        foreach (var window in new[]
        {
            SkillProgramTriggerWindow.CardsMoved,
            SkillProgramTriggerWindow.CardsGained
        }

        )
            foreach (var(count, discardOriginOnly)in _facts.ProgramMovementSourceCounts(batch, window))
            {
                var ownerSeat = count.Location.OwnerSeat!.Value;
                if (!_facts.IsValidPlayerSeat(ownerSeat))
                    continue;
                foreach (var candidate in _facts.CollectProgramTriggerCandidates(ownerSeat, window)
                    .Concat(window == SkillProgramTriggerWindow.CardsMoved ? _equipment.Value.Departures(batch, ownerSeat) : [])
                    .Distinct())
                {
                    var trigger = _facts.GetProgramTrigger(candidate);
                    if (trigger.MovementOccurrence.IsOwnerAcquisition() ||
                        trigger.MovementOccurrence is SkillProgramMovementOccurrence.PerNativeGive or
                            SkillProgramMovementOccurrence.PerOtherOwnerLoss or SkillProgramMovementOccurrence.PerOffTurnLastHandLoss or
                            SkillProgramMovementOccurrence.PerOtherHandGainBatch)
                        continue;
                    if (trigger.Invocation?.Source == SkillProgramInvocationSource.InitialHandGain)
                        continue;
                    if (_pipeline.ExcludeOrdinaryMovementCandidate(candidate, trigger))
                        continue;
                    if (!RuntimeSkills.RuntimeRules_Core_CardMovementPrograms.IsGainPhaseQualified(trigger, ownerSeat, batch.MovementTiming))
                        continue;
                    if (discardOriginOnly && !trigger.MovementDiscardOnly)
                        continue;
                    if (!(window == SkillProgramTriggerWindow.CardsMoved ? trigger.SourceZones : trigger.DestinationZones).Contains(count.Location.Zone))
                        continue;
                    if (trigger.MovementOccurrence == SkillProgramMovementOccurrence.PerOwnerBatch)
                    {
                        if (window != SkillProgramTriggerWindow.CardsMoved || candidates.Any(item => item.OwnerSeat == candidate.OwnerSeat && item.SkillId == candidate.SkillId && item.BindingId == candidate.BindingId && item.SkillInstanceId == candidate.SkillInstanceId))
                            continue;
                        var matching = MatchingOwnerBatchMovementIndexes(batch, candidate, trigger);
                        var ownerBatchFacts = CaptureCardsMovedTriggerFacts(ownerSeat, matching.Length, new CardMovementSourceCount(count.Location, _facts.ProgramMovementSourceCounts(batch, window).Where(item => (!item.DiscardOriginOnly || trigger.MovementDiscardOnly) && item.Count.Location.OwnerSeat == ownerSeat && trigger.SourceZones.Contains(item.Count.Location.Zone)).Sum(item => item.Count.CountBefore), _facts.ProgramMovementSourceCounts(batch, window).Where(item => (!item.DiscardOriginOnly || trigger.MovementDiscardOnly) && item.Count.Location.OwnerSeat == ownerSeat && trigger.SourceZones.Contains(item.Count.Location.Zone)).Sum(item => item.Count.CountAfter)), window);
                        ownerBatchFacts = RuntimeSkills.RuntimeRules_Core_OwnerBatchEquipmentLoss.CaptureOwnerBatchEquipmentLoss(ownerBatchFacts, batch, candidate, trigger, matching);
                        if (matching.Length > 0 && (ProgramInstructionResolver.Default.Features(trigger).UsesCondition(SkillProgramTriggerConditionKind.Expression) ||
                            trigger.Condition.Evaluate(ownerBatchFacts, candidate.SkillId, candidate.SkillInstanceId)))
                            candidates.Add(candidate);
                        continue;
                    }

                    if (trigger.MovementOccurrence == SkillProgramMovementOccurrence.PerSourceOwner)
                    {
                        candidates.AddRange(_selection.CollectSourceOwnerGainCandidates(batch, candidate, trigger, count));
                        continue;
                    }

                    var indexes = MatchingMovementIndexes(batch, candidate, trigger, count.Location);
                    if (indexes.Length == 0)
                        continue;
                    var facts = CaptureCardsMovedTriggerFacts(ownerSeat, _selection.FriendManjuanMovedCount(batch, ownerSeat, trigger, indexes.Length), count, window, batch.MovementTiming, RuntimeSkills.RuntimeRules_Core_NativeDrawOrdinals.UsesNativeDrawOrdinal(trigger) ? batch : null);
                    // Expressions require the owning window's world. CanRun evaluates
                    // them before offering this candidate, with its frozen context.
                    if (!ProgramInstructionResolver.Default.Features(trigger).UsesCondition(SkillProgramTriggerConditionKind.Expression) &&
                        !trigger.Condition.Evaluate(facts, candidate.SkillId, candidate.SkillInstanceId))
                        continue;
                    // A judgment still in flight (for example while another skill replaces its
                    // card) owns its judgment zone churn; starting a second judgment from that
                    // movement would collide with the pending one and self-feedback the same
                    // judgment, so such triggers wait for a settled zone instead.
                    if (_facts.HasActiveJudgment && ProgramInstructionResolver.Default.Features(trigger).HasOperation(SkillProgramEffectOp.StartJudgment))
                        continue;
                    var occurrences = trigger.MovementOccurrence == SkillProgramMovementOccurrence.PerBatch ? new[]
                    {
                        count.Location.Zone == CardZoneKind.PrivatePersistentPile || trigger.Effects is [{ Op: SkillProgramEffectOp.RecoverAfterLastPublicRice }] ? indexes[0] : 0
                    }

                    : indexes;
                    if (UsesNativeDrawThreshold(trigger))
                        occurrences = Enumerable.Range(0, _selection.MatchingNativeDrawThresholdProgress(batch, candidate)?.Crossings ?? 0).ToArray();
                    candidates.AddRange(occurrences.Select(index => candidate with { OccurrenceIndex = index }));
                }
            }

        candidates.AddRange(CollectInitialHandGainCandidates(batch));
        CollectOtherHandGains(batch, candidates);
        candidates.AddRange(CollectNativeGiveCandidates(batch));
        if (batch.MovementTiming is not null)
            CollectOffTurnLastHandLosses(batch, candidates);
        candidates.AddRange(CollectOwnerCardsObtainedCandidates(batch));
        if (batch.CardLossGroups is not null && batch.MovementTiming is { ActualTurnOwnerSeat: var actor } &&
            _facts.IsAlive(actor) && batch.TurnNumber == _facts.TurnNumber)
        {
            foreach (var candidate in _facts.CollectProgramTriggerCandidates(actor, SkillProgramTriggerWindow.CardsMoved))
            {
                var trigger = _facts.GetProgramTrigger(candidate);
                if (trigger.MovementOccurrence != SkillProgramMovementOccurrence.PerOtherOwnerLoss) continue;
                foreach (var group in batch.CardLossGroups)
                    if (group.Seat != actor)
                        candidates.Add(candidate with { OccurrenceIndex = group.FirstIndex });
            }
        }
        _pipeline.CollectMovementCandidates(batch, candidates);
        return candidates.OrderBy(candidate => _selection.RelativeTableOrder(_facts.CurrentSeat, candidate.OwnerSeat)).ThenByDescending(candidate => candidate.Priority).ThenBy(candidate => candidate.SkillId, StringComparer.Ordinal).ThenBy(candidate => candidate.BindingId, StringComparer.Ordinal).ThenBy(candidate => candidate.SkillInstanceId, StringComparer.Ordinal).ThenBy(candidate => candidate.OccurrenceIndex).ToArray();
    }

    private void CollectOtherHandGains(CardMovementBatchContext batch, List<ProgramTriggerCandidate> candidates)
    {
        if (batch.HandGains is not { Count: > 0 } receipts) return;
        const SkillProgramTriggerWindow window = SkillProgramTriggerWindow.CardsGained;
        for (var owner = 0; owner < _facts.PlayerCount; owner++)
        {
            if (!_facts.IsAlive(owner)) continue;
            foreach (var candidate in _facts.CollectProgramTriggerCandidates(owner, window))
            {
                var trigger = _facts.GetProgramTrigger(candidate);
                if (trigger.MovementOccurrence != SkillProgramMovementOccurrence.PerOtherHandGainBatch) continue;
                foreach (var receipt in receipts)
                {
                    if (OtherHandGain(batch, candidate, trigger, receipt.RecipientSeat) is not { } gain) continue;
                    if (ProgramInstructionResolver.Default.Features(trigger).UsesCondition(SkillProgramTriggerConditionKind.Expression) ||
                        trigger.Condition.Evaluate(gain.Facts, candidate.SkillId, candidate.SkillInstanceId))
                        candidates.Add(candidate with { OccurrenceIndex = gain.Index });
                }
            }
        }
    }

    private (int Index, SkillProgramTriggerFacts Facts)? OtherHandGain(CardMovementBatchContext batch,
        ProgramTriggerCandidate candidate, SkillProgramTrigger trigger, int recipient)
    {
        // Native draws and draw replacements keep a single logical acquisition on their final batch.
        if (recipient == candidate.OwnerSeat || !_facts.IsValidPlayerSeat(recipient) || !_facts.IsAlive(recipient) ||
            batch.HandGains?.SingleOrDefault(g => g.RecipientSeat == recipient) is not { RecipientAlive: true } receipt ||
            !RuntimeSkills.RuntimeRules_Core_CardMovementPrograms.IsGainPhaseQualified(trigger, recipient, receipt.Timing))
            return null;
        var hand = CardLocation.Hand(recipient);
        var indexes = MatchingMovementIndexes(batch, candidate, trigger, hand)
            .Where(index => receipt.Incoming.Any(card => card.IsActualGain &&
                card.GainSequence == batch.Movements[index].Sequence)).ToArray();
        if (indexes.Length == 0) return null;
        var merged = receipt.NativeDrawInvocationId != null || receipt.NativeDrawAttemptId != null;
        var count = merged ? receipt.Incoming.Count(card => card.IsActualGain) : indexes.Length;
        var zone = batch.DestinationCounts!.Single(item => item.Location == hand);
        if (merged) zone = new(hand, receipt.PreviousHand.Count, zone.CountAfter);
        return (indexes[0], CaptureCardsMovedTriggerFacts(candidate.OwnerSeat, count, zone, trigger.Window, receipt.Timing));
    }

    [ProgramTriggerProof(ProgramTriggerProofPhase.MovementOwner, 927700, ProgramTriggerProofMatch.Decision)]
    private bool? MatchOtherHandGain(SkillProgramTrigger trigger, ProgramTriggerCandidate candidate,
        ProgramSkillWindowContext context, CardMovementBatchContext batch)
    {
        if (trigger.MovementOccurrence != SkillProgramMovementOccurrence.PerOtherHandGainBatch) return null;
        return _frames.Find(batch.Id) is CardsMovedTriggerWindowFrame active && active.Batch == batch &&
            active.Candidates.ElementAtOrDefault(active.CandidateIndex) == candidate &&
            context.TargetSeat is { } recipient && context.OccurrenceIndex == candidate.OccurrenceIndex &&
            context.MovementIndex == candidate.OccurrenceIndex &&
            OtherHandGain(batch, candidate, trigger, recipient) is { } gain && gain.Index == candidate.OccurrenceIndex &&
            context.Facts?.MovedCardCount == gain.Facts.MovedCardCount;
    }

    private IEnumerable<ProgramTriggerCandidate> CollectOwnerCardsObtainedCandidates(CardMovementBatchContext batch)
    {
        var owners = batch.Movements
            .Where(movement => movement.To.Zone == CardZoneKind.Hand)
            .Select(batch.OwnedAcquisitionSource)
            .Where(location => location.Zone is CardZoneKind.Hand or CardZoneKind.Equipment && location.OwnerSeat.HasValue)
            .Select(location => location.OwnerSeat!.Value).Distinct();
        foreach (var owner in owners)
        {
            if (!_facts.IsValidPlayerSeat(owner) || !_facts.IsAlive(owner))
                continue;
            foreach (var candidate in _facts.CollectProgramTriggerCandidates(owner, SkillProgramTriggerWindow.CardsMoved))
            {
                var trigger = _facts.GetProgramTrigger(candidate);
                if (!trigger.MovementOccurrence.IsOwnerAcquisition())
                    continue;
                foreach (var group in MatchingOwnerCardAcquisitions(batch, owner, trigger)
                             .GroupBy(index => batch.Movements[index].To.OwnerSeat!.Value))
                {
                    var first = group.First();
                    var facts = CaptureOwnedAcquisitionTriggerFacts(batch, owner, trigger, first, group.Count());
                    if (ProgramInstructionResolver.Default.Features(trigger).UsesCondition(SkillProgramTriggerConditionKind.Expression) ||
                        trigger.Condition.Evaluate(facts, candidate.SkillId, candidate.SkillInstanceId))
                        yield return candidate with { OccurrenceIndex = first };
                }
            }
        }
    }

    private IEnumerable<int> MatchingOwnerCardAcquisitions(CardMovementBatchContext batch, int owner, SkillProgramTrigger trigger)
    {
        var giftSequences = trigger.MovementOccurrence == SkillProgramMovementOccurrence.PerOwnerCardsObtained
            ? _givenCards.Read().Where(gift => gift.Giver == owner && gift.Turn == batch.TurnNumber)
                .SelectMany(gift => gift.Movements).Select(movement => movement.Sequence).ToHashSet()
            : null;
        for (var index = 0; index < batch.Movements.Count; index++)
        {
            var movement = batch.Movements[index];
            var source = batch.OwnedAcquisitionSource(movement);
            if (source.OwnerSeat == owner && trigger.SourceZones.Contains(source.Zone) &&
                movement.To is { Zone: CardZoneKind.Hand, OwnerSeat: { } recipient } &&
                recipient != owner && _facts.IsValidPlayerSeat(recipient) &&
                (trigger.MovementReasons.Count == 0 || trigger.MovementReasons.Contains(movement.Reason.Value)) &&
                !trigger.ExcludedMovementReasons.Contains(movement.Reason.Value) &&
                giftSequences?.Contains(movement.Sequence) != true)
                yield return index;
        }
    }

    private SkillProgramTriggerFacts CaptureOwnedAcquisitionTriggerFacts(CardMovementBatchContext batch, int owner,
        SkillProgramTrigger trigger, int first, int count)
    {
        var source = batch.OwnedAcquisitionSource(batch.Movements[first]);
        var sourceCount = batch.SourceCounts.FirstOrDefault(item => item.Location == source) ?? new(source, 0, 0);
        return CaptureCardsMovedTriggerFacts(owner, count, sourceCount, trigger.Window, batch.MovementTiming);
    }

    private void CollectOffTurnLastHandLosses(CardMovementBatchContext batch, List<ProgramTriggerCandidate> candidates)
    {
        foreach (var count in batch.SourceCounts)
        {
            if (OffTurnLastHandDeparture(batch, count) is not { } index) continue;
            for (var owner = 0; owner < _facts.PlayerCount; owner++)
            {
                if (!_facts.IsAlive(owner)) continue;
                foreach (var candidate in _facts.CollectProgramTriggerCandidates(owner, SkillProgramTriggerWindow.CardsMoved))
                    if (_facts.GetProgramTrigger(candidate).MovementOccurrence == SkillProgramMovementOccurrence.PerOffTurnLastHandLoss)
                        candidates.Add(candidate with { OccurrenceIndex = index });
            }
        }
    }

    private int? OffTurnLastHandDeparture(CardMovementBatchContext batch, CardMovementSourceCount count)
    {
        if (count.Location is not { Zone: CardZoneKind.Hand, OwnerSeat: { } holder } ||
            count.CountBefore <= 0 || count.CountAfter != 0 ||
            batch.TurnNumber <= 0 || batch.TurnNumber != _facts.TurnNumber ||
            batch.MovementTiming is not { ActualTurnOwnerSeat: var actor } || !_facts.IsValidPlayerSeat(actor) ||
            holder == actor || !_facts.IsValidPlayerSeat(holder) || !_facts.IsAlive(holder))
            return null;

        // All simultaneous departures from this hand form one opportunity, including the observer's own hand.
        for (var index = 0; index < batch.Movements.Count; index++)
            if (batch.Movements[index].From == count.Location && batch.Movements[index].To != count.Location)
                return index;
        return null;
    }

    [ProgramTriggerProof(ProgramTriggerProofPhase.MovementOwner, 926700, ProgramTriggerProofMatch.Decision)]
    private bool? MatchOffTurnLastHandLoss(SkillProgramTrigger trigger, ProgramTriggerCandidate candidate,
        ProgramSkillWindowContext context, CardMovementBatchContext batch)
    {
        if (trigger.MovementOccurrence != SkillProgramMovementOccurrence.PerOffTurnLastHandLoss) return null;
        return _frames.Find(batch.Id) is CardsMovedTriggerWindowFrame active && active.Batch == batch &&
            active.Candidates.ElementAtOrDefault(active.CandidateIndex) == candidate &&
            context.SourceSeat is { } holder && context.OccurrenceIndex == candidate.OccurrenceIndex &&
            context.MovementIndex == candidate.OccurrenceIndex && batch.SourceCounts.Any(count =>
                count.Location == CardLocation.Hand(holder) && OffTurnLastHandDeparture(batch, count) == candidate.OccurrenceIndex);
    }

    private IEnumerable<ProgramTriggerCandidate> CollectNativeGiveCandidates(CardMovementBatchContext batch)
    {
        for (var giver = 0; giver < _facts.PlayerCount; giver++)
        {
            if (!_facts.IsAlive(giver)) continue;
            var bindings = _facts.CollectProgramTriggerCandidates(giver, SkillProgramTriggerWindow.CardsMoved)
                .Where(candidate => _facts.GetProgramTrigger(candidate).MovementOccurrence == SkillProgramMovementOccurrence.PerNativeGive)
                .ToArray();
            if (bindings.Length == 0) continue;
            var gifts = _givenCards.GiftsForBatch(batch, giver);
            foreach (var candidate in bindings)
                for (var occurrence = 0; occurrence < gifts.Count; occurrence++)
                    yield return candidate with { OccurrenceIndex = occurrence };
        }
    }

    [ProgramTriggerProof(ProgramTriggerProofPhase.MovementOwner, 10, ProgramTriggerProofMatch.Decision)]
    private bool? MatchNativeGiveOccurrence(SkillProgramTrigger trigger, ProgramTriggerCandidate candidate,
        ProgramSkillWindowContext context, CardMovementBatchContext batch) =>
        trigger.MovementOccurrence == SkillProgramMovementOccurrence.PerNativeGive
            ? context.NativeGive is { } gift && gift.Giver == candidate.OwnerSeat &&
                _givenCards.GiftsForBatch(batch, candidate.OwnerSeat).Any(current => current.Id == gift.Id)
            : null;

    [ProgramTriggerProof(ProgramTriggerProofPhase.MovementOwner, 924268, ProgramTriggerProofMatch.Decision)]
    private bool? MatchOtherOwnerLoss(SkillProgramTrigger trigger, ProgramTriggerCandidate candidate,
        ProgramSkillWindowContext context, CardMovementBatchContext batch)
    {
        if (trigger.MovementOccurrence != SkillProgramMovementOccurrence.PerOtherOwnerLoss) return null;
        return _frames.Find(batch.Id) is CardsMovedTriggerWindowFrame active && active.Batch == batch &&
            active.Candidates.ElementAtOrDefault(active.CandidateIndex) == candidate &&
            batch.TurnNumber == _facts.TurnNumber && batch.MovementTiming?.ActualTurnOwnerSeat == candidate.OwnerSeat &&
            context.SourceSeat is { } source && source != candidate.OwnerSeat &&
            context.MovementIndex == candidate.OccurrenceIndex && context.OccurrenceIndex == candidate.OccurrenceIndex &&
            batch.CardLossGroups?.Any(group => group.Seat == source && group.FirstIndex == candidate.OccurrenceIndex &&
                group.Count == context.Facts?.MovedCardCount) == true;
    }

    [ProgramTriggerProof(ProgramTriggerProofPhase.MovementOwner, 15, ProgramTriggerProofMatch.Decision)]
    private bool? MatchOwnedAcquisitionOccurrence(SkillProgramTrigger trigger, ProgramTriggerCandidate candidate,
        ProgramSkillWindowContext context, CardMovementBatchContext batch)
    {
        if (!trigger.MovementOccurrence.IsOwnerAcquisition())
            return null;
        if (context.SourceSeat != candidate.OwnerSeat || context.TargetSeat is not { } recipient ||
            context.MovementIndex != candidate.OccurrenceIndex || context.OccurrenceIndex != candidate.OccurrenceIndex ||
            _frames.Find(batch.Id) is not CardsMovedTriggerWindowFrame active || active.Batch != batch ||
            active.Candidates.ElementAtOrDefault(active.CandidateIndex) != candidate)
            return false;
        var group = MatchingOwnerCardAcquisitions(batch, candidate.OwnerSeat, trigger)
            .Where(index => batch.Movements[index].To.OwnerSeat == recipient).ToArray();
        return group.Length > 0 && group[0] == candidate.OccurrenceIndex &&
            context.Facts?.MovedCardCount == group.Length &&
            (trigger.MovementOccurrence != SkillProgramMovementOccurrence.PerOwnerCardsReceived ||
                context.ReceivedCards?.SequenceEqual(group.Select(index => batch.Movements[index])) == true);
    }

    private IEnumerable<ProgramTriggerCandidate> CollectInitialHandGainCandidates(CardMovementBatchContext batch) =>
        (batch.HandGains ?? []).Where(gain => gain.InitiallyAlive)
            .SelectMany(gain => gain.InitialSources.Where(candidate => candidate.OwnerSeat == gain.RecipientSeat &&
                _facts.GetProgramTrigger(candidate).Invocation?.Source == SkillProgramInvocationSource.InitialHandGain))
            .GroupBy(candidate => (candidate.OwnerSeat, candidate.SkillId, candidate.BindingId))
            .Select(group => group.OrderByDescending(candidate => candidate.Priority)
                .ThenBy(candidate => candidate.SkillInstanceId, StringComparer.Ordinal).First());

    internal IReadOnlyList<ProgramTriggerCandidate> CollectDiscardPileReceivedCandidates(CardMovementBatchContext batch)
    {
        var additions = new List<ProgramTriggerCandidate>();
        for (var seat = 0; seat < _facts.PlayerCount; seat++)
        {
            if (!_facts.IsAlive(seat))
                continue;
            foreach (var candidate in _facts.CollectProgramTriggerCandidates(seat, SkillProgramTriggerWindow.DiscardPileReceived))
            {
                var trigger = _facts.GetProgramTrigger(candidate);
                if (trigger.Effects.Any(effect => effect.Op == SkillProgramEffectOp.ClaimLiubingUndamagingSlash))
                    continue;
                var indexes = MatchingDiscardPileIndexes(batch, candidate, trigger);
                if (indexes.Length == 0)
                    continue;
                var occurrences = trigger.MovementOccurrence == SkillProgramMovementOccurrence.PerBatch ? new[]
                {
                    trigger.ObservesOwnedDiscardEntries ||
                    RuntimeSkills.RuntimeRules_Core_JudgedRankSlashPolicies.IsOtherActualBasicDiscardTrigger(trigger) ||
                    trigger.Effects is [{ Op: SkillProgramEffectOp.ResolveOrdinaryGuYongBingyi }] || ClaimsDiscardBatch(trigger) ? indexes[0] : 0
                }

                : indexes;
                additions.AddRange(occurrences.Select(index => candidate with { OccurrenceIndex = index }));
            }
        }

        return additions;
    }

    internal int[] MatchingDiscardPileIndexes(CardMovementBatchContext batch, ProgramTriggerCandidate candidate, SkillProgramTrigger trigger)
    {
        var indexes = FindMatchingDiscardPileIndexes(batch, candidate, trigger);
        if (!ClaimsDiscardBatch(trigger)) return indexes;

        return indexes.Where(index => batch.Movements[index] is { } move && move.To == CardLocation.DiscardPile &&
            _zoneEntries.CurrentEntry(CardLocation.DiscardPile, move.CardId) == move.Sequence).ToArray();
    }

    private int[] FindMatchingDiscardPileIndexes(CardMovementBatchContext batch, ProgramTriggerCandidate candidate, SkillProgramTrigger trigger)
    {
        if (trigger.Effects.Any(e => e.Op == SkillProgramEffectOp.CollectMouXiahouDunQingjian))
            return _selection.MatchingMouXiahouDunDiscardIndexes(batch);
        var features = ProgramInstructionResolver.Default.Features(trigger);
        if (_pipeline.SelectDiscardBatchIndexes(batch, candidate, features)is { } pipelineIndexes)
            return pipelineIndexes;
        if (features.HasOperation(SkillProgramEffectOp.ReturnDiscardedSilvEntity) || features.HasOperation(SkillProgramEffectOp.ObtainJingzhongUsedEntities))
            return[];
        if (_pipeline.SelectLegacyDiscardIndexes(batch, candidate, trigger)is { } specialized)
            return specialized;
        if (features.HasOperation(SkillProgramEffectOp.RewardDiscardedActionColor))
        {
            var action = _history.Read<ActionCardsDiscardedEvent>().LastOrDefault(e => e.BatchId == batch.Id);
            return action?.ActorSeat == candidate.OwnerSeat ? batch.Movements.Select((movement, index) => (movement, index)).Where(item => item.movement.To == CardLocation.DiscardPile).Select(item => item.index).ToArray() : [];
        }

        if (trigger.IgnoreOwnSkillMovements && batch.OriginOwnerSeat == candidate.OwnerSeat && batch.OriginSkillId == candidate.SkillId && batch.OriginSkillInstanceId == candidate.SkillInstanceId)
            return[];
        if (trigger.ObservesOwnedDiscardEntries)
            return batch.Movements.Select((move, index) => (move, index))
                .Where(item => item.move.DiscardEntry is { } entry && entry.OwnerSeat == candidate.OwnerSeat &&
                    trigger.Suits.Contains(entry.EffectiveSuit) &&
                    (trigger.MovementReasons.Count == 0 || trigger.MovementReasons.Contains(item.move.Reason.Value)) &&
                    !trigger.ExcludedMovementReasons.Contains(item.move.Reason.Value))
                .Select(item => item.index).ToArray();
        var discardPile = _zones.CardsAt(CardLocation.DiscardPile).ToDictionary(card => card.Id);
        return batch.Movements.Select((movement, index) => (movement, index)).Where(item => item.movement.To == CardLocation.DiscardPile && DiscardPileSource(item.movement, trigger)is { } discardSource && discardSource.OwnerSeat is { } source && (trigger.DiscardOwnerScope == SkillProgramDiscardOwnerScope.Own ? source == candidate.OwnerSeat : source != candidate.OwnerSeat) && (trigger.SourceZones.Count == 0 || trigger.SourceZones.Contains(discardSource.Zone)) && item.movement.From != item.movement.To && (trigger.MovementReasons.Count == 0 || trigger.MovementReasons.Contains(item.movement.Reason.Value)) && !trigger.ExcludedMovementReasons.Contains(item.movement.Reason.Value) && (trigger.Suits.Count == 0 || discardPile.TryGetValue(item.movement.CardId, out var card) && trigger.Suits.Contains(card.Suit)) && (trigger.CardCategories.Count == 0 || discardPile.TryGetValue(item.movement.CardId, out var filteredCard) && trigger.CardCategories.Any(category => RuntimeSkills.RuntimeRules_Core_ProgramCardPayments.MatchesSkillProgramCardCategory(filteredCard.Kind, category))) && (trigger.CardKinds.Count == 0 || discardPile.TryGetValue(item.movement.CardId, out var kindCard) && ProgramCardKindMatch.Contains(trigger.CardKinds, kindCard.Kind))).Select(item => item.index).ToArray();
    }

    internal void ClaimProgramMovedCards(ProgramSkillFrame frame)
    {
        var active = _frames.ActiveProgram(frame.Id);
        if (active.WindowContext is not { Window: SkillProgramTriggerWindow.DiscardPileReceived, MovementBatch: { } batch, MovementIndex: { } index } || index < 0 || index >= batch.Movements.Count)
            throw new InvalidOperationException("The moved-card claim lost its discard window.");
        if (_frames.Find(batch.Id) is CardsMovedTriggerWindowFrame window &&
            (uint)window.CandidateIndex < (uint)window.Candidates.Count)
        {
            var candidate = window.Candidates[window.CandidateIndex];
            var trigger = _facts.GetProgramTrigger(candidate);
            if (ClaimsDiscardBatch(trigger))
            {
                ClaimDiscardBatch(active, batch, candidate, trigger);
                return;
            }
        }

        var movement = batch.Movements[index];
        if (movement.To != CardLocation.DiscardPile || movement.From.OwnerSeat is not { } source || source == active.OwnerSeat)
            throw new InvalidOperationException("A moved-card claim must answer another player's discard into the discard pile.");
        if (!_facts.IsAlive(active.OwnerSeat) || _zones.GetLocation(movement.CardId) != CardLocation.DiscardPile)
            return;
        var card = _zones.CardsAt(CardLocation.DiscardPile).Single(item => item.Id == movement.CardId);
        _operations.MoveCard(card, CardLocation.DiscardPile, CardLocation.Hand(active.OwnerSeat), DiscardClaimReason(active));
        RecordDiscardClaim(active, card, source);
    }

    private static bool ClaimsDiscardBatch(SkillProgramTrigger trigger) =>
        trigger is { MovementOccurrence: SkillProgramMovementOccurrence.PerBatch, MovementDiscardOnly: true } &&
        trigger.Effects.Any(effect => effect.Op == SkillProgramEffectOp.ClaimMovedCards);

    private CardLocation? DiscardPileSource(CardMovementRecord movement, SkillProgramTrigger trigger)
    {
        if (!trigger.MovementDiscardOnly) return movement.From;
        return ClaimsDiscardBatch(trigger)
            ? _discardOrigins.GetCompletedProgramDiscardSource(movement)
            : _discardOrigins.GetProgramDiscardSource(movement);
    }

    private void ClaimDiscardBatch(ProgramSkillFrame frame, CardMovementBatchContext batch, ProgramTriggerCandidate candidate,
        SkillProgramTrigger trigger)
    {
        if (!_facts.IsAlive(frame.OwnerSeat)) return;

        var cardsInDiscard = _zones.CardsAt(CardLocation.DiscardPile).ToDictionary(card => card.Id);
        var claims = MatchingDiscardPileIndexes(batch, candidate, trigger).Select(index => batch.Movements[index])
            .Select(move => (Card: cardsInDiscard[move.CardId], SourceSeat: _discardOrigins.GetCompletedProgramDiscardSource(move)?.OwnerSeat))
            .Where(claim => claim.SourceSeat is not null).ToArray();
        if (claims.Length == 0) return;

        var destination = CardLocation.Hand(frame.OwnerSeat);
        var delivered = new HashSet<int>();
        _discardMovement.MoveCards(claims.Select(claim => claim.Card).ToArray(), CardLocation.DiscardPile, destination,
            DiscardClaimReason(frame), movement =>
            {
                if (movement.To == destination) delivered.Add(movement.CardId);
            });
        foreach (var claim in claims.Where(claim => delivered.Contains(claim.Card.Id)))
            RecordDiscardClaim(frame, claim.Card, claim.SourceSeat!.Value);
    }

    private static CardMoveReason DiscardClaimReason(ProgramSkillFrame frame) =>
        new($"skill-program.{frame.SkillId}.{SkillProgramEffectOp.ClaimMovedCards}");

    private void RecordDiscardClaim(ProgramSkillFrame frame, Card card, int source)
    {
        _events.AdvanceFact(new ProgramMovedCardsClaimedEvent(frame.Id, frame.SkillId, frame.TriggerId!, frame.OwnerSeat, source, card.Id));
        _operations.AddLog("SkillTriggered", $"{_facts.PlayerName(frame.OwnerSeat)} 发动【{_facts.SkillName(frame.SkillId)}】，获得 {card.DisplayName}。", frame.OwnerSeat, source);
    }

    internal int[] MatchingMovementIndexes(CardMovementBatchContext batch, ProgramTriggerCandidate candidate, SkillProgramTrigger trigger, CardLocation location)
    {
        var features = ProgramInstructionResolver.Default.Features(trigger);
        if (trigger.OwnEquipmentOnly)
            return batch.Movements.Select((m, i) => (m, i)).Where(item =>
                (trigger.Window == SkillProgramTriggerWindow.CardsGained ? item.m.To : item.m.From) == location &&
                item.m.From != item.m.To && _equipment.Value.MatchesOwnCard(candidate, item.m)).Select(item => item.i).ToArray();
        if (UsesNativeDrawThreshold(trigger))
            return _selection.MatchingNativeDrawThresholdIndexes(batch, candidate);
        var ordinalIndexes = RuntimeSkills.RuntimeRules_Core_NativeDrawOrdinals.UsesNativeDrawOrdinal(trigger) ? _selection.MatchingNativeDrawOrdinalIndexes(batch, candidate) : null;
        if (ordinalIndexes is { Length: not 1 })
            return[];
        if (features.HasOperation(SkillProgramEffectOp.GainFaluTokensAfterActualDiscard))
            return location.OwnerSeat != candidate.OwnerSeat ? [] : batch.Movements.Select((movement, index) => (movement, index)).Where(item => _facts.ContainsMovement(item.movement) && _selection.FaluDiscardOwnedSource(item.movement) == location && item.movement.From != item.movement.To && (trigger.MovementReasons.Count == 0 || trigger.MovementReasons.Contains(item.movement.Reason.Value)) && !trigger.ExcludedMovementReasons.Contains(item.movement.Reason.Value)).Select(item => item.index).ToArray();
        if (features.HasOperation(SkillProgramEffectOp.PayMaxHpAndObtainActualUsedTrick))
            return location == CardLocation.Processing ? _selection.MatchingLiJueUseDiscardIndexes(batch, candidate) : [];
        if (features.HasOperation(SkillProgramEffectOp.RecoverAfterLastPublicRice))
        {
            var pile = _facts.RicePile(candidate);
            if (pile is null || pile.Location != location || !_facts.RiceProducer(pile) || !batch.SourceCounts.Any(n => n.Location == location && n.CountBefore > 0 && n.CountAfter == 0))
                return[];
        }

        if (_pipeline.SelectLegacyMovementIndexes(batch, candidate, trigger, location)is { } specialized)
            return specialized;
        if (trigger.IgnoreOwnSkillMovements && batch.OriginOwnerSeat == candidate.OwnerSeat && batch.OriginSkillId == candidate.SkillId && batch.OriginSkillInstanceId == candidate.SkillInstanceId)
            return[];
        var usesCompletedDiscardSource = features.HasOperation(SkillProgramEffectOp.PutDiscardedCardsOnDrawPileTop);
        CardLocation? MovementLocation(CardMovementRecord movement) => trigger.Window == SkillProgramTriggerWindow.CardsGained
            ? movement.To
            : !trigger.MovementDiscardOnly ? movement.From
            : usesCompletedDiscardSource ? _discardOrigins.GetCompletedProgramDiscardSource(movement)
            : _discardOrigins.GetProgramDiscardSource(movement);
        return batch.Movements.Select((movement, index) => (movement, index)).Where(item =>
            MovementLocation(item.movement) == location && item.movement.From != item.movement.To &&
            (trigger.MovementReasons.Count == 0 || trigger.MovementReasons.Contains(item.movement.Reason.Value)) &&
            !trigger.ExcludedMovementReasons.Contains(item.movement.Reason.Value)).Where(item =>
                trigger.MovementOccurrence != SkillProgramMovementOccurrence.PerSourceOwner ||
                item.movement.From.OwnerSeat == batch.Movements[candidate.OccurrenceIndex].From.OwnerSeat)
            .Where(item => ordinalIndexes is null || ordinalIndexes.Contains(item.index)).Select(item => item.index).ToArray();
    }

    internal int[] MatchingOwnerBatchMovementIndexes(CardMovementBatchContext batch, ProgramTriggerCandidate candidate, SkillProgramTrigger trigger) => _facts.ProgramMovementSourceCounts(batch, SkillProgramTriggerWindow.CardsMoved).Where(item => (!item.DiscardOriginOnly || trigger.MovementDiscardOnly) && item.Count.Location.OwnerSeat == candidate.OwnerSeat && trigger.SourceZones.Contains(item.Count.Location.Zone)).SelectMany(item => MatchingMovementIndexes(batch, candidate, trigger, item.Count.Location)).Distinct().Order().ToArray();
    internal SkillProgramTriggerFacts CaptureCardsMovedTriggerFacts(int ownerSeat, int movedCardCount, CardMovementSourceCount sourceCount, SkillProgramTriggerWindow window, CardMovementTiming? timing = null, CardMovementBatchContext? nativeDrawBatch = null)
    {
        var facts = _facts.CaptureProgramTriggerFacts(ownerSeat);
        return facts with
        {
            MovementTiming = timing,
            NativeDrawActualTurnOrdinal = nativeDrawBatch?.NativeDrawInvocation is { } draw && draw.OwnerSeat == ownerSeat ? draw.ActualTurnDrawOrdinal : null,
            MovedCardCount = movedCardCount,
            SourceZoneCountBefore = window == SkillProgramTriggerWindow.CardsMoved ? sourceCount.CountBefore : 0,
            SourceZoneCountAfter = window == SkillProgramTriggerWindow.CardsMoved ? sourceCount.CountAfter : 0,
            DestinationZoneCountBefore = window == SkillProgramTriggerWindow.CardsGained ? sourceCount.CountBefore : 0,
            DestinationZoneCountAfter = window == SkillProgramTriggerWindow.CardsGained ? sourceCount.CountAfter : 0
        };
    }

    internal ProgramSkillWindowContext CreateCardsMovedProgramContext(CardsMovedTriggerWindowFrame frame, ProgramTriggerCandidate candidate)
    {
        // All specialized dispatchers issue once when the window is created.
        // Re-entering one must keep the same frozen facts as its owning cursor.
        if (frame.Contexts is { } contexts)
            return contexts[frame.CandidateIndex];
        var trigger = _facts.GetProgramTrigger(candidate);
        if (trigger.MovementOccurrence == SkillProgramMovementOccurrence.PerOtherHandGainBatch)
        {
            var index = candidate.OccurrenceIndex;
            var hand = frame.Batch.Movements[index].To;
            if (hand.OwnerSeat is not { } recipient || OtherHandGain(frame.Batch, candidate, trigger, recipient) is not { } gain ||
                gain.Index != index)
                throw new InvalidOperationException("The hand gain no longer matches its original batch.");
            return new(trigger.Window, frame.Id, candidate.OwnerSeat, TargetSeat: hand.OwnerSeat, OccurrenceIndex: index,
                Facts: gain.Facts,
                MovementBatch: frame.Batch, MovementIndex: index);
        }
        if (trigger.MovementOccurrence == SkillProgramMovementOccurrence.PerOffTurnLastHandLoss)
        {
            var index = candidate.OccurrenceIndex;
            var hand = frame.Batch.Movements[index].From;
            var handCount = frame.Batch.SourceCounts.Single(item => item.Location == hand);
            return new(trigger.Window, frame.Id, candidate.OwnerSeat, SourceSeat: hand.OwnerSeat, OccurrenceIndex: index,
                Facts: CaptureCardsMovedTriggerFacts(candidate.OwnerSeat, handCount.CountBefore, handCount, trigger.Window, frame.Batch.MovementTiming),
                MovementBatch: frame.Batch, MovementIndex: index);
        }
        if (trigger.MovementOccurrence == SkillProgramMovementOccurrence.PerOtherOwnerLoss)
        {
            var group = frame.Batch.CardLossGroups!.Single(g => g.FirstIndex == candidate.OccurrenceIndex);
            return new(trigger.Window, frame.Id, candidate.OwnerSeat, SourceSeat: group.Seat,
                TargetSeat: candidate.OwnerSeat, OccurrenceIndex: group.FirstIndex,
                Facts: _facts.CaptureProgramTriggerFacts(candidate.OwnerSeat) with
                { MovedCardCount = group.Count, MovementTiming = frame.Batch.MovementTiming },
                MovementBatch: frame.Batch, MovementIndex: group.FirstIndex);
        }
        if (trigger.MovementOccurrence.IsOwnerAcquisition())
        {
            var recipient = frame.Batch.Movements[candidate.OccurrenceIndex].To.OwnerSeat!.Value;
            var group = MatchingOwnerCardAcquisitions(frame.Batch, candidate.OwnerSeat, trigger)
                .Where(index => frame.Batch.Movements[index].To.OwnerSeat == recipient).ToArray();
            if (group.Length == 0 || group[0] != candidate.OccurrenceIndex)
                throw new InvalidOperationException("An owned acquisition lost its original movement group.");

            return new(trigger.Window, frame.Id, candidate.OwnerSeat, SourceSeat: candidate.OwnerSeat,
                TargetSeat: recipient, OccurrenceIndex: candidate.OccurrenceIndex,
                Facts: CaptureOwnedAcquisitionTriggerFacts(frame.Batch, candidate.OwnerSeat, trigger,
                    candidate.OccurrenceIndex, group.Length),
                MovementBatch: frame.Batch, MovementIndex: candidate.OccurrenceIndex)
            {
                ReceivedCards = trigger.MovementOccurrence == SkillProgramMovementOccurrence.PerOwnerCardsReceived
                    ? Array.AsReadOnly(group.Select(index => frame.Batch.Movements[index]).ToArray()) : null
            };
        }
        if (trigger.MovementOccurrence == SkillProgramMovementOccurrence.PerNativeGive)
        {
            var gift = _givenCards.GiftsForBatch(frame.Batch, candidate.OwnerSeat)[candidate.OccurrenceIndex];
            return new(trigger.Window, frame.Id, candidate.OwnerSeat, SourceSeat: gift.Giver,
                TargetSeat: gift.Recipient, Amount: gift.Movements.Count, OccurrenceIndex: candidate.OccurrenceIndex,
                Facts: _facts.CaptureProgramTriggerFacts(candidate.OwnerSeat) with
                { MovedCardCount = gift.Movements.Count, MovementTiming = frame.Batch.MovementTiming },
                MovementBatch: frame.Batch, MovementIndex: Array.FindIndex(frame.Batch.Movements.ToArray(),
                    movement => movement.Sequence == gift.CompletionSequence)) { NativeGive = gift };
        }
        if (trigger.Invocation?.Source == SkillProgramInvocationSource.InitialHandGain)
        {
            var gain = frame.Batch.HandGains!.Single(gain => gain.RecipientSeat == candidate.OwnerSeat &&
                gain.InitialSources.Contains(candidate));
            return new(trigger.Window, frame.Id, candidate.OwnerSeat, SourceSeat: frame.Batch.OriginOwnerSeat,
                TargetSeat: candidate.OwnerSeat, OccurrenceIndex: candidate.OccurrenceIndex,
                Facts: _facts.CaptureProgramTriggerFacts(candidate.OwnerSeat) with
                { MovementTiming = gain.Timing, MovedCardCount = gain.Incoming.Count }, MovementBatch: frame.Batch);
        }
        if (_pipeline.CreateMovementContext(frame, candidate)is { } specialized)
            return specialized;
        var features = ProgramInstructionResolver.Default.Features(trigger);
        if (trigger.Window == SkillProgramTriggerWindow.DiscardPileReceived)
        {
            var movement = frame.Batch.Movements[candidate.OccurrenceIndex];
            var source = trigger.ObservesOwnedDiscardEntries ? movement.DiscardEntry?.OwnerSeat :
                features.HasOperation(SkillProgramEffectOp.ClaimDiscardedEntityWithProvenance)
                    ? _selection.DiscardedProvenanceOrigin(movement)?.SourceSeat : DiscardPileSource(movement, trigger)?.OwnerSeat;
            return new ProgramSkillWindowContext(trigger.Window, frame.Id, candidate.OwnerSeat, SourceSeat: source,
                OccurrenceIndex: candidate.OccurrenceIndex,
                Facts: CaptureCardsMovedTriggerFacts(candidate.OwnerSeat, 1, new CardMovementSourceCount(CardLocation.DiscardPile, 0, 0), trigger.Window),
                MovementBatch: frame.Batch, MovementIndex: candidate.OccurrenceIndex);
        }

        if (trigger.MovementOccurrence == SkillProgramMovementOccurrence.PerOwnerBatch)
        {
            var counts = _facts.ProgramMovementSourceCounts(frame.Batch, trigger.Window).Where(item => (!item.DiscardOriginOnly || trigger.MovementDiscardOnly) && item.Count.Location.OwnerSeat == candidate.OwnerSeat && trigger.SourceZones.Contains(item.Count.Location.Zone)).Select(item => item.Count).ToArray();
            var matching = MatchingOwnerBatchMovementIndexes(frame.Batch, candidate, trigger);
            return new ProgramSkillWindowContext(trigger.Window, frame.Id, candidate.OwnerSeat, SourceSeat: candidate.OwnerSeat, TargetSeat: candidate.OwnerSeat, Facts: RuntimeSkills.RuntimeRules_Core_OwnerBatchEquipmentLoss.CaptureOwnerBatchEquipmentLoss(CaptureCardsMovedTriggerFacts(candidate.OwnerSeat, matching.Length, new CardMovementSourceCount(counts[0].Location, counts.Sum(item => item.CountBefore), counts.Sum(item => item.CountAfter)), trigger.Window), frame.Batch, candidate, trigger, matching), MovementBatch: frame.Batch);
        }

        if (trigger.MovementOccurrence == SkillProgramMovementOccurrence.PerOtherLastHandLoss)
        {
            var movement = frame.Batch.Movements[candidate.OccurrenceIndex];
            var source = movement.From.OwnerSeat ?? throw new InvalidOperationException("A last-hand-loss candidate lost its hand source.");
            var sourceCount = _facts.ProgramMovementSourceCounts(frame.Batch, trigger.Window).FirstOrDefault(item => item.Count.Location == movement.From).Count;
            return new ProgramSkillWindowContext(trigger.Window, frame.Id, candidate.OwnerSeat, SourceSeat: source, OccurrenceIndex: candidate.OccurrenceIndex, Facts: CaptureCardsMovedTriggerFacts(candidate.OwnerSeat, 1, sourceCount is { } matched ? matched : new CardMovementSourceCount(movement.From, 0, 1), trigger.Window, frame.Batch.MovementTiming), MovementBatch: frame.Batch, MovementIndex: candidate.OccurrenceIndex);
        }

        if (trigger.MovementOccurrence is SkillProgramMovementOccurrence.PerThirdPartyHandGain or SkillProgramMovementOccurrence.PerOwnerSourceHandGain)
        {
            var movement = frame.Batch.Movements[candidate.OccurrenceIndex];
            var destinationCount = _facts.ProgramMovementSourceCounts(frame.Batch, trigger.Window).FirstOrDefault(item => item.Count.Location == movement.To).Count is { } matched ? matched : new CardMovementSourceCount(movement.To, 0, 1);
            return new ProgramSkillWindowContext(trigger.Window, frame.Id, candidate.OwnerSeat, SourceSeat: movement.From.OwnerSeat, TargetSeat: movement.To.OwnerSeat, OccurrenceIndex: candidate.OccurrenceIndex, Facts: CaptureCardsMovedTriggerFacts(candidate.OwnerSeat, 1, destinationCount, trigger.Window), MovementBatch: frame.Batch, MovementIndex: candidate.OccurrenceIndex);
        }

        var gained = trigger.Window == SkillProgramTriggerWindow.CardsGained;
        var kind = (gained ? trigger.DestinationZones : trigger.SourceZones).Single();
        var ricePile = trigger.Effects is [{ Op: SkillProgramEffectOp.RecoverAfterLastPublicRice }];
        var privatePile = kind == CardZoneKind.PrivatePersistentPile || ricePile;
        var location = privatePile ? gained ? frame.Batch.Movements[candidate.OccurrenceIndex].To : frame.Batch.Movements[candidate.OccurrenceIndex].From : new CardLocation(kind, candidate.OwnerSeat);
        if (privatePile && (location.Zone != kind || location.OwnerSeat != candidate.OwnerSeat || !ricePile && string.IsNullOrWhiteSpace(location.PublicPileId)))
            throw new InvalidOperationException("A named private-pile movement changed its exact pile identity.");
        var count = _facts.ProgramMovementSourceCounts(frame.Batch, trigger.Window).Single(item => item.Count.Location == location && (!item.DiscardOriginOnly || trigger.MovementDiscardOnly)).Count;
        var matchingIndexes = MatchingMovementIndexes(frame.Batch, candidate, trigger, location);
        if (privatePile && !matchingIndexes.Contains(candidate.OccurrenceIndex))
            throw new InvalidOperationException("Private pile occurrence no longer matches its trigger.");
        return new ProgramSkillWindowContext(trigger.Window, frame.Id, candidate.OwnerSeat, SourceSeat: trigger.MovementOccurrence == SkillProgramMovementOccurrence.PerSourceOwner ? frame.Batch.Movements[candidate.OccurrenceIndex].From.OwnerSeat : gained ? frame.Batch.OriginOwnerSeat : candidate.OwnerSeat, TargetSeat: candidate.OwnerSeat, OccurrenceIndex: candidate.OccurrenceIndex, Facts: CaptureCardsMovedTriggerFacts(candidate.OwnerSeat, _selection.FriendManjuanMovedCount(frame.Batch, candidate.OwnerSeat, trigger, matchingIndexes.Length), count, trigger.Window, frame.Batch.MovementTiming, RuntimeSkills.RuntimeRules_Core_NativeDrawOrdinals.UsesNativeDrawOrdinal(trigger) ? frame.Batch : null), MovementBatch: frame.Batch, MovementIndex: trigger.MovementOccurrence == SkillProgramMovementOccurrence.PerCard ? candidate.OccurrenceIndex : null);
    }

    internal void CompleteCardsMovedProgramWindow(CardsMovedTriggerWindowFrame frame)
    {
        if (frame.ResumeNativeMovementSettlement)
        {
            if (_frames.ParentOf(frame.Id) is not { OwnsNativeMovementSettlement: true } owner ||
                frame.Id != frame.Batch.Id || !IsNativeMovementSettlementBatch(frame.Batch, owner.Id))
                throw new InvalidOperationException("A native movement settlement lost its original owner and batch.");

            _frames.Pop(frame.Id, ResolutionFrameKind.CardsMovedTriggerWindow);
            _frames.Advance(owner.Id);
            return;
        }

        _frames.Pop(frame.Id, ResolutionFrameKind.CardsMovedTriggerWindow);
        if (frame.ResumeShanheNullifiedClaimWindowId is not null)
        {
            _returns.ReturnShanheNullifiedClaimMovement(frame);
            return;
        }

        if (frame.ResumeHuxinMirrorPlacementFrameId is not null)
        {
            _returns.ReturnHuxinMirrorPlacementMovement(frame);
            return;
        }

        if (frame.ResumeColdDamageReplacementFrameId is { } coldId)
        {
            if (_frames.Top is not ColdDamageReplacementFrame cold || cold.Id != coldId || frame.Batch.ParentFrameId != coldId || frame.Batch.AwaitingProgramFrameId is not null)
                throw new InvalidOperationException("Cold damage lost its original paid discard return.");
            _frames.Advance(coldId);
            return;
        }

        if (frame.ResumeKemingEchoFrameId is not null)
        {
            _returns.ReturnKemingEchoMovement(frame);
            return;
        }

        if (frame.ResumeSkillInvocationFrameId is { } invocationId)
        {
            if (_frames.Top is not SkillInvocationFrame invocation || invocation.Id != invocationId || !_native.IsSkillInvocationMovementBatch(invocation, frame.Batch))
                throw new InvalidOperationException("A skill invocation lost its exact paid movement return.");
            _frames.Advance(invocationId);
            return;
        }

        if (_returns.ReturnWenhePoisonFireAttackMovement(frame))
            return;
        if (_returns.ReturnQiaoZhouPreparationMovement(frame))
            return;
        if (_returns.ReturnCardResponseCompletionMovement(frame))
            return;
        if (_returns.ReturnCardSupplyCompletionMovement(frame))
            return;
        if (frame.ResumeGuanduCardEffectFrameId is { } guanduId)
        {
            if (_frames.Top is not CardUseFrame guandu || guandu.Id != guanduId || !_cardUse.IsGuanduCardEffectMovementReturn(guandu, frame))
                throw new InvalidOperationException("A Guandu card lost its exact movement return.");
            _cardUseContinuations.ContinueGuanduCardEffect(guanduId);
            return;
        }

        if (frame.ResumeWumiaoFloodFrameId is { } floodId)
        {
            if (_frames.Top is not CardUseFrame flood || flood.Id != floodId || !_cardUse.IsWumiaoFloodMovementReturn(flood, frame))
                throw new InvalidOperationException("Wumiao Flood movement lost its exact card return.");
            _cardUseContinuations.ContinueWumiaoFlood(floodId);
            return;
        }

        if (frame.ResumeDragonBoatCardEffectFrameId is { } dragonId)
        {
            if (_frames.Top is not CardUseFrame dragon || dragon.Id != dragonId || !_cardUse.IsDragonBoatCardEffectMovementReturn(dragon, frame))
                throw new InvalidOperationException("Dragon boat movement lost its exact card return.");
            _cardUseContinuations.ContinueDragonBoatCardEffect(dragonId);
            return;
        }

        if (frame.ResumeWenheCardEffectFrameId is { } wenheId)
        {
            if (_frames.Top is not CardUseFrame wenhe || wenhe.Id != wenheId || !_cardUse.IsWenheCardEffectMovementReturn(wenhe, frame))
                throw new InvalidOperationException("A Wenhe card lost its exact atomic movement return.");
            _cardUseContinuations.ContinueWenheCardEffect(wenheId);
            return;
        }

        if (frame.ResumeSoleIncomingRangeDrawFrameId is { } incomingDrawId)
        {
            if (_frames.Top is not CardUseFrame incomingDraw || incomingDraw.Id != incomingDrawId || !_cardUse.IsSoleIncomingRangeDrawMovementReturn(incomingDraw, frame))
                throw new InvalidOperationException("An incoming range draw lost its exact paid movement return.");
            _cardUseContinuations.ContinueSoleIncomingRangeDraw(incomingDrawId);
            return;
        }

        if (frame.ResumeNativeCardEffectDrawFrameId is { } nativeDrawId)
        {
            if (_frames.Top is not CardUseFrame nativeDraw || nativeDraw.Id != nativeDrawId || !_cardUse.IsNativeCardEffectDrawMovementReturn(nativeDraw, frame))
                throw new InvalidOperationException("A native card draw lost its exact movement return.");
            _cardUseContinuations.ContinueNativeDrawTwo(nativeDrawId);
            return;
        }

        if (frame.ResumeFriendDuelResponseFrameId is { } friendId)
        {
            if (_frames.Top is not FriendDuelResponseFrame friendParent || !_cardUse.IsFriendDuelResponseMovementReturn(friendParent, frame))
                throw new InvalidOperationException("Friend Duel response lost its actual movement return.");
            _cardUseContinuations.ContinueFriendDuelResponse(friendId);
            return;
        }

        if (frame.ResumePaidCardUseFrameId is { } paidUseId)
        {
            if (_frames.Top is not CardUseFrame paidParent || paidParent.Id != paidUseId || !_cardUse.IsPaidCardUseMovementReturn(paidParent, frame))
                throw new InvalidOperationException("A card-use payment lost its original typed movement return.");
            _cardUseContinuations.ContinueRecoveryPaidCardUse(paidUseId);
            return;
        }

        if (frame.DeferredTurnEndReturn is not null)
        {
            _returns.ReturnDeferredTurnEndPrelude(frame);
            return;
        }

        if (frame.SoleTargetQuarantineEndReturn is not null)
        {
            _returns.ReturnSoleTargetQuarantineMovement(frame);
            return;
        }

        if (_frames.Top is ProgramSkillFrame { SelectedCardPayment: { } payment, SelectedCardPaymentResult: null } parent)
        {
            if (payment.ActiveChildFrameId != frame.Id)
                throw new InvalidOperationException("A selected-card payment lost its movement child frame.");
            _frames.ReplaceTop(parent with { SelectedCardPayment = payment with { ActiveChildFrameId = null, LastCompletedChildFrameId = frame.Id } });
        }

        if (frame.ResumeDeclarationFrameId is { } declarationId)
        {
            if (_frames.Top is not CardDeclarationFrame declarationParent || declarationParent.Id != declarationId || declarationParent.ActiveChildFrameId != frame.Id)
                throw new InvalidOperationException("A declaration payment lost its exact movement child.");
            _frames.ReplaceTop(declarationParent with { ActiveChildFrameId = null });
            _frames.Advance(declarationId);
            return;
        }

        if (frame.ResumeDrawFundedDistinctBasicFrameId is not null)
        {
            _returns.ResumeDrawFundedDistinctBasicMovement(frame);
            return;
        }

        if (frame.ResumeRecoveryReplacementFrameId is { } recoveryId)
        {
            _frames.Advance(recoveryId);
            return;
        }

        if (frame.ResumeRoundEndingBoundaryId is not null)
        {
            _returns.ReturnRoundEndingMovement(frame);
            return;
        }

        if (frame.ResumeActualPhaseEndFrameId is { } phaseEndId)
        {
            if (_frames.Top is not ActualPhaseEndFrame phaseEnd || phaseEnd.Id != phaseEndId || phaseEnd.ItemsCaptured || !phaseEnd.InheritedMovementBatchIds.Contains(frame.Batch.Id) || frame.Batch.AwaitingProgramFrameId is not null)
                throw new InvalidOperationException("An actual phase end lost its exact inherited movement return.");
            _frames.Advance(phaseEndId);
            return;
        }

        if (frame.ResumeManualDiscardFrameId is { } discardId)
        {
            if (_frames.Top is not ManualDiscardFrame discardParent || discardParent.Id != discardId ||
                discardParent.OwnerSeat != _facts.CurrentSeat || discardParent.ActualTurnNumber != _facts.TurnNumber ||
                _facts.Phase != TurnPhase.Discard || !discardParent.OwnsMovementBatch(frame.Batch))
                throw new InvalidOperationException("Discard movement lost its owning hand-limit discard frame.");
            _operations.ContinueManualDiscard(discardId);
            return;
        }

        if (frame.ResumeDrawPhaseObligationFrameId is { } drawId)
        {
            if (_frames.Top is not DrawPhaseObligationFrame drawParent || drawParent.Id != drawId || frame.Batch.ParentFrameId != drawId && drawParent.InheritedMovementBatchIds?.Contains(frame.Batch.Id) != true)
                throw new InvalidOperationException("An actual draw lost its exact gain movement return.");
            _frames.Advance(drawId);
            return;
        }

        if (frame.ResumeDenglouUseFrameId is { } denglouId)
        {
            _cardUseContinuations.ContinueDenglouNativePayment(denglouId);
            return;
        }

        if (frame.ResumeGuoSiUseFrameId is { } guoSiId)
        {
            if (_frames.Top is not CardUseFrame { GuoSiNative: not null, GuoSiCostDrained: false } guoSiParent || guoSiParent.Id != guoSiId || frame.Batch.ParentFrameId != guoSiId || frame.Batch.AwaitingProgramFrameId is not null)
                throw new InvalidOperationException("Sidao lost its exact native hand-material payment return.");
            _cardUseContinuations.AssertGuoSiNativeUse(guoSiParent);
            _cardUseContinuations.ContinueGuoSiNativePayment(guoSiId);
            return;
        }

        if (frame.ResumeHistoricalEndingUseFrameId is { } historyId)
        {
            if (_frames.Top is not CardUseFrame { EndingHistoricalUseReturn: not null, EndingHistoricalCostDrained: false } historyParent || historyParent.Id != historyId || frame.Batch.ParentFrameId != historyId || frame.Batch.AwaitingProgramFrameId is not null)
                throw new InvalidOperationException("Historical Ending lost its exact one-Hand movement return.");
            _cardUseContinuations.ContinueHistoricalEndingPayment(historyId);
            return;
        }

        if (frame.ResumeRoundPileAlcoholUseFrameId is { } wineId)
        {
            if (_frames.Top is not CardUseFrame { RoundPileAlcoholReturn: not null, RoundPileAlcoholCostDrained: false } wineParent || wineParent.Id != wineId || frame.Batch.ParentFrameId != wineId || frame.Batch.AwaitingProgramFrameId is not null)
                throw new InvalidOperationException("Pile Alcohol lost its exact cost movement return.");
            _cardUseContinuations.ContinueRoundPileAlcoholUse(wineId);
            return;
        }

        if (frame.ResumeCounterspellPaymentFrameId is { } counterId)
        {
            if (_frames.Top is not NullificationWindowFrame { CounterspellPayment: not null } counterParent || counterParent.Id != counterId || frame.Batch.ParentFrameId != counterId || frame.Batch.AwaitingProgramFrameId is not null)
                throw new InvalidOperationException("Counterspell lost its exact payment movement return.");
            _cardUseContinuations.ContinuePolicyCounterspellPayment(counterId);
            return;
        }

        if (frame.ResumeMouZhitianFireFrameId is { } mouFireId)
        {
            _cardUseContinuations.ContinueMouZhitianFirePayment(mouFireId);
            return;
        }

        if (frame.ResumeColorFireAttackFrameId is { } fireId)
        {
            if (_frames.Top is not CardUseFrame { ColorFireAttack.PaidCardId: not null } fireParent || fireParent.Id != fireId || frame.Batch.ParentFrameId != fireId || frame.Batch.AwaitingProgramFrameId is not null)
                throw new InvalidOperationException("Color Fire Attack lost its exact movement return.");
            _cardUseContinuations.ContinueColorFireAttackPayment(fireId);
            return;
        }

        if (frame.ResumeEquipmentRecastFrameId is { } recastId)
        {
            if (_frames.Top is not EquipmentRecastFrame recastParent || recastParent.Id != recastId || frame.Batch.ParentFrameId != recastId)
                throw new InvalidOperationException("Equipment recast lost its exact movement return.");
            _frames.Advance(recastId);
            return;
        }

        if (frame.ResumeProgramFrameId is { } resume)
        {
            _frames.AdvanceProgram(resume);
            return;
        }

        if (frame.ResumeFactionRequestCostFrameId is { } requestCostId)
        {
            if (_frames.Top is not { PaidFactionRequestCostRecovery: not null } requestProducer || requestProducer.Id != requestCostId || frame.Batch.ParentFrameId != requestCostId)
                throw new InvalidOperationException("Faction request cost lost its exact movement return.");
            _operations.ContinuePaidFactionRequestCost(requestCostId);
            return;
        }

        if (!TryBeginCardsMovedProgramWindow() && _frames.Top is ProgramSkillFrame { } awaited && RuntimeSkills.RuntimeRules_Core_SkillPrograms.IsAwaitingProgramMovement(awaited))
            _returns.ReturnRuntimeProgramMovement(awaited.Id);
        return;
    }

    internal void AdvanceCardsMovedProgramCandidate(CardsMovedTriggerWindowFrame frame, ProgramTriggerCandidate candidate, bool activated, bool completed)
    {
        _events.AdvanceFact(new ProgramBindingResolvedEvent(frame.Id, candidate.SkillId, candidate.BindingId, candidate.SkillInstanceId, candidate.OwnerSeat, CreateCardsMovedProgramContext(frame, candidate).Window, activated, completed));
        AdvanceCardsMovedProgramCursor(frame);
    }

    private void AdvanceCardsMovedProgramCursor(CardsMovedTriggerWindowFrame frame) => _cursors.AdvanceCardsMovedProgramCursor(frame);
}
