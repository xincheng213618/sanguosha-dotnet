#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterYuJiMobileShiRuntime
{
    internal const string MobileShiFujiEmpoweredState = "fuji-empowered";
    SkillProgramStepOutcome IMobileShiYuJiProgramHost.ResolveFujiGift(ProgramSkillFrame frame) => ResolveMobileShiFujiGiftProgram(frame);
    SkillProgramStepOutcome IMobileShiYuJiProgramHost.ResolveFujiUseEffects(ProgramSkillFrame frame) => ResolveMobileShiFujiUseEffectsProgram(frame);
    SkillProgramStepOutcome IMobileShiYuJiProgramHost.ResolveFujiDodgeDraw(ProgramSkillFrame frame) => ResolveMobileShiFujiDodgeDrawProgram(frame);
    internal SkillProgramStepOutcome ResolveMobileShiFujiGiftProgram(ProgramSkillFrame frame)
    {
        var f = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
        var owner = _coreMatchParticipantsPlayersAccess._players[f.OwnerSeat];
        if (f.ActivationId != MobileShiYuJiComposition.FujiGiftActivation || f.TriggerId is not null || f.WindowContext is not null)
            throw new InvalidOperationException("Fuji gift requires its original activation frame.");
        if (f.SelectedCardIds.Count == 0 || _coreMatchOutcomeWinnerAccess._winner != Winner.None || !owner.IsAlive || !_coreProgramLifecycleOperations.CanInvokeProgramSkill(f))
            return SkillProgramStepOutcome.Continue;
        var program = _contentRegistryOperations._contentRegistry.GetSkill(f.SkillId).Program!;
        var effect = ProgramInstructionResolver.Default.Resolve(f, program).GetPausedInstruction(f.InstructionIndex).Effect;
        if (effect.Op != SkillProgramEffectOp.ResolveMobileShiFujiGift)
            throw new InvalidOperationException("Fuji gift lost its original reward instruction.");
        var source = FujiSource(f);
        var deliveries = ReadFujiDeliveries(f, effect);
        var marked = 0;
        foreach (var (cardId, recipient) in deliveries)
        {
            var location = _cardZonesOperations._cardZones.GetLocation(cardId);
            var card = _cardZonesOperations._cardZones.CardsAt(location).SingleOrDefault(item => item.Id == cardId);
            if (card is null)
                continue;
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new MobileShiFujiCardMarkedEvent(f.Id, source, program.GameplayHash, f.OwnerSeat, recipient, cardId, card.Kind, card.Suit));
            marked++;
        }

        if (marked > 0)
            _coreMatchLogOperations.AddLog("SkillEffect", $"{(owner.Name)} 符济：{(marked)} 张牌成为“符济”牌。", f.OwnerSeat);
        var minimum = _coreMatchParticipantsPlayersAccess._players.Where(p => p.IsAlive).Min(p => _corePhysicalOwnedCardQueriesOperations.GetHand(p).Count);
        if (marked == 0 || _corePhysicalOwnedCardQueriesOperations.GetHand(owner).Count > minimum)
            return SkillProgramStepOutcome.Continue;
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new MobileShiFujiEmpowerIssuedEvent(f.Id, f.OwnerSeat) { Source = source });
        _coreProgramPersistentStateOperations.SetProgramBooleanState(f.OwnerSeat, f.SkillId, f.SkillInstanceId, MobileShiFujiEmpoweredState, true);
        var reward = effect.SourceBind is null ? 1 : effect.Amount;
        _coreMatchLogOperations.AddLog("SkillEffect", $"{owner.Name} 符济：手牌数为全场最少，摸{(reward == 1 ? "一" : "两")}张牌且首张【杀】和【闪】带有“符济”牌效果。", f.OwnerSeat);
        _corePhysicalDrawFacadesOperations.DrawCards(owner, reward, true, new($"skill-program.{f.SkillId}.bonus-draw"));
        if (!_coreCardMovementProgramsOperations.TryBeginCardsMovedProgramWindow())
            _coreRuntimeOperations.AdvanceRuntimeProgram(f.Id);
        return SkillProgramStepOutcome.AwaitChild;
    }

    private IReadOnlyList<(int CardId, int Recipient)> ReadFujiDeliveries(ProgramSkillFrame frame, SkillProgramEffect effect)
    {
        if (effect.SourceBind is null)
        {
            if (frame.SelectedTargetSeats is not [var recipient] || recipient == frame.OwnerSeat)
                throw new InvalidOperationException("This Fuji gift requires one exact other recipient.");
            var hand = CardLocation.Hand(recipient);
            return frame.SelectedCardIds.Where(id => _cardZonesOperations._cardZones.GetLocation(id) == hand)
                .Select(id => (id, recipient)).ToArray();
        }

        var delivered = _coreProgramLifecycleOperations.GetProgramCardSet(frame, effect.SourceBind);
        if (delivered.CardIds.Count != delivered.SourceLocations.Count ||
            delivered.CardIds.Distinct().Count() != delivered.CardIds.Count ||
            delivered.SourceLocations.Distinct().Count() != delivered.SourceLocations.Count ||
            delivered.CardIds.Any(id => !frame.SelectedCardIds.Contains(id)) ||
            delivered.SourceLocations.Any(location => location is not { Zone: CardZoneKind.Hand, OwnerSeat: { } seat } ||
                seat == frame.OwnerSeat || !frame.SelectedTargetSeats.Contains(seat)))
            throw new InvalidOperationException("Fuji gift received an invalid receipt for its original distribution.");
        return delivered.CardIds.Zip(delivered.SourceLocations, (id, location) => (id, location.OwnerSeat!.Value)).ToArray();
    }

    internal bool IsMobileShiFujiEmpoweredActive(ProgramSkillFrame f) => _coreProgramPersistentStateOperations.GetProgramBooleanState2(f.OwnerSeat, f.SkillId, f.SkillInstanceId, MobileShiFujiEmpoweredState);

    private static CardConversionSource FujiSource(ProgramSkillFrame frame) =>
        new(frame.SkillId, CoreGameEngineProgramLifecycleRuntime.GetProgramBindingId(frame), frame.OwnerSeat, frame.SkillInstanceId);

    private static bool IsFujiOwner(ProgramSkillFrame frame, CardConversionSource? source) =>
        source is { } issuer && issuer.SkillId == frame.SkillId && issuer.OwnerSeat == frame.OwnerSeat;

    private static bool IsFujiSource(ProgramSkillFrame frame, CardConversionSource? source) =>
        source?.SkillInstanceId == frame.SkillInstanceId && IsFujiOwner(frame, source);

    private static int LastMobileShiFujiEmpowerIndex(IGameEvent[] history, ProgramSkillFrame frame)
    {
        for (var i = history.Length - 1; i >= 0; i--)
            if (history[i] is MobileShiFujiEmpowerIssuedEvent { Source: { } source } && IsFujiOwner(frame, source))
                return i;
        return -1;
    }

    internal bool GainMobileShiFujiSuitCard(string skillId, int userSeat, int usedCardId, Suit suit, long actionId)
    {
        var card = _cardZonesOperations._cardZones.CardsAt(CardLocation.DrawPile).Reverse().FirstOrDefault(item => item.Suit == suit);
        if (card is null)
            return false;
        var sequence = _coreCardMovementJournalCardMovementsAccess._cardMovements.LastOrDefault()?.Sequence ?? 0;
        _corePhysicalMovementFacadesOperations.MoveCard(card, CardLocation.DrawPile, CardLocation.Hand(userSeat), new($"skill-program.{skillId}.suit-gain"));
        var after = _coreCardMovementJournalCardMovementsAccess._cardMovements.LastOrDefault()?.Sequence ?? sequence;
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new MobileShiFujiSuitGainIssuedEvent(actionId, userSeat, usedCardId, suit, card.Id, after));
        return true;
    }

    internal SkillProgramStepOutcome ResolveMobileShiFujiUseEffectsProgram(ProgramSkillFrame frame)
    {
        var f = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
        var owner = _coreMatchParticipantsPlayersAccess._players[f.OwnerSeat];
        if (f.TriggerId != MobileShiYuJiComposition.FujiUseEffectsTrigger || f.ActivationId != f.TriggerId || f.WindowContext is not { Window: SkillProgramTriggerWindow.CardUseCommitted, CardUse: { } })
            throw new InvalidOperationException("Fuji use effects require their exact committed card-use window.");
        if (_coreMatchOutcomeWinnerAccess._winner != Winner.None || !owner.IsAlive || !_coreProgramLifecycleOperations.CanInvokeProgramSkill(f))
            return SkillProgramStepOutcome.Continue;
        // The committed window freezes its exact action on the owning window frame;
        // the accepted fact only enters history after that window completes.
        var action = _resolutionStackOperations._resolutionStack.OfType<ProgramCardTriggerWindowFrame>().SingleOrDefault(item => item.Id == f.WindowContext.ParentFrameId)?.Action;
        if (action is null)
            return SkillProgramStepOutcome.Continue;
        var damageUse = _coreCardUseLifecycleOperations.LifecycleCardUse(f.WindowContext!.CardUse!.ParentCardUseFrameId);
        if (damageUse is not { Action: { } useAction } || useAction.ActionId != action.ActionId || !CoreNativeCardClassificationsRuntime.IsSlashCard(damageUse.CardKind))
            damageUse = null;
        var history = _coreAlternatingBenefitsOperations.CompleteProgramEventHistory().ToArray();
        var source = FujiSource(f);
        var slashEffectIssued = history.OfType<MobileShiFujiCardUsedEvent>().Any(item => item.ActionId == action.ActionId && CoreNativeCardClassificationsRuntime.IsSlashCard(item.Kind));
        var issued = false;
        var gained = 0;
        foreach (var cost in action.PhysicalCards)
        {
            if (!history.OfType<MobileShiFujiCardMarkedEvent>().Any(item => item.CardId == cost.CardId && IsFujiSource(f, item.Source)))
                continue;
            if (history.OfType<MobileShiFujiCardUsedEvent>().Any(item => item.CardId == cost.CardId && !item.Empowered))
                continue;
            var card = _cardZonesOperations._cardZones.CardsAt(_cardZonesOperations._cardZones.GetLocation(cost.CardId)).SingleOrDefault(item => item.Id == cost.CardId);
            if (card is null)
                continue;
            if (damageUse is not null && !slashEffectIssued && CoreNativeCardClassificationsRuntime.IsSlashCard(card.Kind))
            {
                _coreCardUseLifecycleOperations.IssueCardDamageAdjustment(damageUse.Id, 1, cardKinds: [CardKind.Slash, CardKind.FireSlash, CardKind.ThunderSlash, CardKind.ColdSlash]);
                slashEffectIssued = true;
            }
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new MobileShiFujiCardUsedEvent(action.ActionId, action.ActorSeat, cost.CardId, card.Kind, MobileShiYuJiComposition.Name(card.Kind), Empowered: false) { Source = source });
            if (GainMobileShiFujiSuitCard(f.SkillId, action.ActorSeat, cost.CardId, card.Suit, action.ActionId))
                gained++;
            issued = true;
        }

        var normalized = MobileShiYuJiComposition.Name(action.EffectiveKind);
        if (action.ActorSeat == owner.Seat && normalized is CardKind.Slash or CardKind.Dodge && IsMobileShiFujiEmpoweredActive(f) &&
            !history.Skip(LastMobileShiFujiEmpowerIndex(history, f) + 1).OfType<MobileShiFujiCardUsedEvent>().Any(item =>
                item.Empowered && item.UserSeat == owner.Seat && item.Name == normalized && IsFujiOwner(f, item.Source)))
        {
            var first = action.PhysicalCards.Count > 0 ? action.PhysicalCards[0] : null;
            var firstCard = first is { } leading ? _cardZonesOperations._cardZones.CardsAt(_cardZonesOperations._cardZones.GetLocation(leading.CardId)).SingleOrDefault(item => item.Id == leading.CardId) : null;
            if (damageUse is not null && !slashEffectIssued && CoreNativeCardClassificationsRuntime.IsSlashCard(action.EffectiveKind))
            {
                _coreCardUseLifecycleOperations.IssueCardDamageAdjustment(damageUse.Id, 1, cardKinds: [CardKind.Slash, CardKind.FireSlash, CardKind.ThunderSlash, CardKind.ColdSlash]);
                slashEffectIssued = true;
            }
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new MobileShiFujiCardUsedEvent(action.ActionId, owner.Seat, firstCard?.Id ?? 0, action.EffectiveKind, normalized, Empowered: true) { Source = source });
            if (firstCard is not null && GainMobileShiFujiSuitCard(f.SkillId, owner.Seat, firstCard.Id, firstCard.Suit, action.ActionId))
                gained++;
            issued = true;
        }

        if (!issued)
            return SkillProgramStepOutcome.Continue;
        _coreMatchLogOperations.AddLog("SkillEffect", $"{(_coreMatchParticipantsPlayersAccess._players[action.ActorSeat].Name)} 符济：使用了“符济”牌" + (gained > 0 ? $"，从牌堆获得 {(gained)} 张同花色牌。" : "。"), f.OwnerSeat);
        if (!_coreCardMovementProgramsOperations.TryBeginCardsMovedProgramWindow())
            _coreRuntimeOperations.AdvanceRuntimeProgram(f.Id);
        return SkillProgramStepOutcome.AwaitChild;
    }

    internal SkillProgramStepOutcome ResolveMobileShiFujiDodgeDrawProgram(ProgramSkillFrame frame)
    {
        var f = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
        var owner = _coreMatchParticipantsPlayersAccess._players[f.OwnerSeat];
        if (f.TriggerId != MobileShiYuJiComposition.FujiDodgeDrawTrigger || f.ActivationId != f.TriggerId || f.WindowContext is not { Window: SkillProgramTriggerWindow.CardResponseCompleted, CardUse: { } use })
            throw new InvalidOperationException("Fuji's Dodge draw requires its exact response-completion window.");
        // The window's own completed-response fact carries the accepted action identity;
        // a finished response answers exactly one accepted action.
        var completedFact = _coreAlternatingBenefitsOperations.CompleteProgramEventHistory().OfType<CardResponseCompletedEvent>().SingleOrDefault(item => item.ActionId == use.CardActionId);
        if (completedFact is null || _coreMatchOutcomeWinnerAccess._winner != Winner.None || !_coreProgramLifecycleOperations.CanInvokeProgramSkill(f))
            return SkillProgramStepOutcome.Continue;
        var user = _coreMatchParticipantsPlayersAccess._players[completedFact.ActorSeat];
        var history = _coreAlternatingBenefitsOperations.CompleteProgramEventHistory().ToArray();
        var used = history.OfType<MobileShiFujiCardUsedEvent>().Where(item => item.ActionId == completedFact.ActionId &&
            item.Name == CardKind.Dodge && IsFujiSource(f, item.Source)).ToArray();
        if (used.Length == 0 || !user.IsAlive || !owner.IsAlive || history.OfType<MobileShiFujiDodgeDrawIssuedEvent>().Any(item => item.ActionId == completedFact.ActionId))
            return SkillProgramStepOutcome.Continue;
        var reward = MobileShiYuJiComposition.FujiDodgeDrawCount(f.SkillId);
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new MobileShiFujiDodgeDrawIssuedEvent(completedFact.ActionId, user.Seat, used[0].CardId, used[0].Empowered));
        _coreMatchLogOperations.AddLog("SkillEffect", $"{user.Name} 符济：【闪】结算完毕后摸{(reward == 1 ? "一" : "两")}张牌。", f.OwnerSeat);
        _corePhysicalDrawFacadesOperations.DrawCards(user, reward, true, new($"skill-program.{f.SkillId}.dodge-draw"));
        if (!_coreCardMovementProgramsOperations.TryBeginCardsMovedProgramWindow())
            _coreRuntimeOperations.AdvanceRuntimeProgram(f.Id);
        return SkillProgramStepOutcome.AwaitChild;
    }

}
