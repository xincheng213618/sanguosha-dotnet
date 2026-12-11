#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterJiangGanOlRuntime
{
    // 盗书 stays offerable only while some other living character still holds a
    // hand card; the activation target kind re-checks the same set.
    [ProgramActivationLegality(ProgramActivationLegalityPhase.BeforeCardCount, 100, SkillProgramEffectOp.DaoshuGuessAndTake)]
    internal bool CanStartDaoshuGuess(CharacterState owner) => _coreMatchParticipantsPlayersAccess._players.Any(player => player.IsAlive && player.Seat != owner.Seat && _corePhysicalOwnedCardQueriesOperations.GetHand(player).Count > 0);
    internal SkillProgramStepOutcome DaoshuProgramGuessAndTake(ProgramSkillFrame frame, SkillProgramEffect effect)
    {
        var active = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
        if (active.SelectedTargetSeats is not [var target] || target == active.OwnerSeat || !_coreMatchParticipantsPlayersAccess._players[target].IsAlive || _corePhysicalOwnedCardQueriesOperations.GetHand(_coreMatchParticipantsPlayersAccess._players[target]).Count == 0)
        {
            _coreProgramLifecycleOperations.CancelProgramBindingAndCleanup(active, "盗书的目标已失效或没有手牌，技能结算取消。");
            return SkillProgramStepOutcome.AwaitChild;
        }

        if (!_coreMatchParticipantsPlayersAccess._players[active.OwnerSeat].IsAlive || !_coreProgramLifecycleOperations.CanInvokeProgramSkill(active))
        {
            _coreProgramLifecycleOperations.CancelProgramBindingAndCleanup(active, "盗书的技能拥有者已失效，技能结算取消。");
            return SkillProgramStepOutcome.AwaitChild;
        }

        PresentDaoshuSuitPrompt(active);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    internal void PresentDaoshuSuitPrompt(ProgramSkillFrame frame)
    {
        var presentation = _contentRegistryOperations._contentRegistry!.GetSkill(frame.SkillId);
        var suits = new[]
        {
            Suit.Spade,
            Suit.Heart,
            Suit.Club,
            Suit.Diamond
        };
        var choices = suits.Select(suit => new PromptChoice(new ChoiceId($"daoshu-suit.frame-{(frame.Id)}.{(suit)}"), $"选择{(CoreNativeCardClassificationsRuntime.GetSuitDisplayName(suit))}。", [], [frame.SelectedTargetSeats is [var target] ? target : frame.OwnerSeat], new Dictionary<string, string> { ["program-action"] = "daoshu-suit", ["frame-id"] = frame.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), ["suit"] = suit.ToString() })).ToArray();
        _corePendingDecisionPolicyPipelineOperations._pendingDecision = new PendingDecision(DecisionKind.ProgramTrigger, frame.OwnerSeat, $"【{(presentation.Name)}】请选择一种花色。", [], [], frame.OwnerSeat)
        {
            PromptId = _coreNativePromptBoundaryOperations.CreatePromptId(),
            IsPrivate = false,
            TargetSeat = frame.OwnerSeat,
            SkillPrompt = new SkillPromptPresentation(frame.SkillId, presentation.Name, $"{(presentation.Name)} · 选择花色", "选择一种花色并获得该角色的一张手牌：花色相同，你对其造成1点伤害且此技能视为未发动过；花色不同，你交给其一张其他花色的手牌（若没有需展示所有手牌）。"),
            Choices = Array.AsReadOnly(choices)
        };
        _coreMatchOutcomeStatusAccess._status = _coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat].IsHuman ? EngineStatus.AwaitingHumanResponse : EngineStatus.Running;
    }

    [ProgramAnswer("daoshu-suit")]
    internal void ResolveDaoshuSuitChoice(PromptChoice selected)
    {
        var frame = _resolutionStackOperations._resolutionStack.LastOrDefault() as ProgramSkillFrame ?? throw new InvalidOperationException("The Daoshu suit choice lost its program frame.");
        var paused = ProgramInstructionResolver.Default.Resolve(frame, _contentRegistryOperations._contentRegistry!.GetSkill(frame.SkillId).Program!).GetPausedInstruction(frame.InstructionIndex);
        if (paused.Effect is not { Op: SkillProgramEffectOp.DaoshuGuessAndTake } || selected.Parameters.GetValueOrDefault("frame-id") != frame.Id.ToString(System.Globalization.CultureInfo.InvariantCulture))
            throw new InvalidOperationException("The Daoshu suit choice does not match its suspended instruction.");
        var active = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
        if (active.SelectedTargetSeats is not [var target] || !Enum.TryParse<Suit>(selected.Parameters.GetValueOrDefault("suit"), out var chosenSuit))
            throw new InvalidOperationException("The Daoshu suit choice lost its target or suit.");
        if (_corePendingDecisionPolicyPipelineOperations._pendingDecision is not { Kind: DecisionKind.ProgramTrigger } decision || decision.PlayerSeat != frame.OwnerSeat)
            throw new InvalidOperationException("The Daoshu guesser changed while suspended.");
        var owner = _coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat];
        if (!owner.IsAlive || !_coreProgramLifecycleOperations.CanInvokeProgramSkill(frame))
        {
            _coreNativePromptBoundaryOperations.ClearPendingDecision();
            _coreProgramLifecycleOperations.CancelProgramBindingAndCleanup(active, "盗书的技能拥有者已失效，剩余结算取消。");
            return;
        }

        var targetState = _coreMatchParticipantsPlayersAccess._players[target];
        if (!targetState.IsAlive || _corePhysicalOwnedCardQueriesOperations.GetHand(targetState).Count == 0)
        {
            _coreNativePromptBoundaryOperations.ClearPendingDecision();
            _coreProgramLifecycleOperations.CancelProgramBindingAndCleanup(active, "盗书的目标已失效或没有手牌，剩余结算取消。");
            return;
        }

        _coreNativePromptBoundaryOperations.ClearPendingDecision();
        // The take rides the established blind-hand privacy shape: the concealed
        // entity hops through the processing zone and only seats stay public.
        var hand = _corePhysicalOwnedCardQueriesOperations.GetHand(targetState);
        var taken = hand[_randomOperations._random.Next(hand.Count)];
        var source = CardLocation.Hand(target);
        var reason = new CardMoveReason($"skill-program.{frame.SkillId}.daoshu-take");
        _corePhysicalMovementFacadesOperations.MoveCard(taken, source, CardLocation.Processing, reason,
            movement => _characterBianFuRenOlOperations.RecordBianFuRenOwnedTransferProducer(movement, owner.Seat, frame.Id));
        _ownedCardAcquisitions.Deliver(frame.Id, taken, source, owner.Seat, reason,
            () => _corePhysicalMovementFacadesOperations.MoveCard(taken, CardLocation.Processing, CardLocation.Hand(owner.Seat), reason));
        var takenSuit = _coreProgramCardPoliciesOperations.GetProgramEffectiveSuit(owner, taken);
        _coreMatchLogOperations.AddLog("SkillEffect", $"{(owner.Name)} 发动【盗书】，选择{(CoreNativeCardClassificationsRuntime.GetSuitDisplayName(chosenSuit))}，获得 {(targetState.Name)} 的一张手牌。", owner.Seat, target);
        active = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
        _coreRuntimeOperations.ReplaceRuntimeTop(active with { DaoshuGuess = new(target, chosenSuit, taken.Id, takenSuit, GiveBackPending: false) });
        _coreRuntimeOperations.AdvanceRuntimeProgram(active.Id);
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, 71720)]
    internal bool ResumeDaoshuTake(ProgramSkillFrame active)
    {
        if (active.DaoshuGuess is not { GiveBackPending: false } guess)
            return false;
        if (active.AttackAttempt is not null || _kernelCreateProgramSkillHostOperations.CreateProgramSkillHost().TryStartPostInstructionWindow(active.Id))
            return true;

        active = _coreProgramLifecycleOperations.GetActiveProgramFrame(active.Id);
        var plan = ProgramInstructionResolver.Default.Resolve(active, _contentRegistryOperations._contentRegistry.GetSkill(active.SkillId).Program!);
        if (guess.SettlementPending)
        {
            _coreRuntimeOperations.ReplaceRuntimeTop(active = active with { DaoshuGuess = null });
            if (active.InstructionIndex != plan.Instructions.Count)
                return false;
            _coreSkillProgramsOperations.FinishProgramSkill(active, true);
            return true;
        }

        var owner = _coreMatchParticipantsPlayersAccess._players[active.OwnerSeat];
        var target = _coreMatchParticipantsPlayersAccess._players[guess.TargetSeat];
        if (_coreMatchOutcomeWinnerAccess._winner != Winner.None || !owner.IsAlive || !target.IsAlive)
        {
            _coreProgramLifecycleOperations.CancelProgramBindingAndCleanup(active, "盗书的参与者或后续选择已失效，剩余结算取消。");
            return true;
        }

        if (guess.TakenEffectiveSuit == guess.ChosenSuit)
        {
            // Correct guess: the activation is refunded so the skill may
            // fire again this phase, then the damage settles through the program
            // damage pipeline which resumes and completes this frame afterwards.
            var usageKey = (active.OwnerSeat, active.SkillId, plan.Activation?.UsageGroup ?? active.ActivationId);
            if (_coreGameEngineSkillProgramsProgramPhaseUsesProgramUsesAccess._programUses.TryGetValue(usageKey, out var used) && used > 0)
                _coreGameEngineSkillProgramsProgramPhaseUsesProgramUsesAccess._programUses[usageKey] = used - 1;
            if (_coreGameEngineSkillProgramsProgramPhaseUsesProgramUsesAccess._programPhaseUses.TryGetValue(usageKey, out var phaseUsed) && phaseUsed > 0)
                _coreGameEngineSkillProgramsProgramPhaseUsesProgramUsesAccess._programPhaseUses[usageKey] = phaseUsed - 1;
            _coreRuntimeOperations.ReplaceRuntimeTop(active = active with { DaoshuGuess = guess with { SettlementPending = true } });
            _coreMatchLogOperations.AddLog("SkillEffect", $"{owner.Name} 的【盗书】猜中花色，对 {target.Name} 造成1点伤害，此技能视为未发动过。", owner.Seat, target.Seat);
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new ProgramDaoshuEvent(active.Id, active.SkillId, CoreGameEngineProgramLifecycleRuntime.GetProgramBindingId(active), owner.Seat, target.Seat, guess.ChosenSuit, true, true, null, Array.Empty<int>()));
            _coreSkillProgramsOperations.BeginProgramSkillDamage(active, target.Seat, 1);
            return true;
        }

        // Wrong guess: one hand card of a suit other than the taken card's suit
        // goes back; without one the whole hand is shown instead.
        var eligible = _corePhysicalOwnedCardQueriesOperations.GetHand(owner).Where(card => card.Id != guess.TakenCardId && _coreProgramCardPoliciesOperations.GetProgramEffectiveSuit(owner, card) != guess.TakenEffectiveSuit).ToArray();
        if (eligible.Length == 0)
        {
            var handCards = _corePhysicalOwnedCardQueriesOperations.GetHand(owner).ToArray();
            var handLocation = CardLocation.Hand(owner.Seat);
            _coreProgramLifecycleOperations.SetProgramCardSet(active.Id, "daoshu-reveal", handCards.Select(card => card.Id).ToArray(), SkillProgramCardSetVisibility.Private,
                handCards.Select(_ => handLocation).ToArray());
            active = _coreProgramLifecycleOperations.GetActiveProgramFrame(active.Id) with { DaoshuGuess = guess with { SettlementPending = true } };
            _coreRuntimeOperations.ReplaceRuntimeTop(active);
            _coreProgramCategoryChallengesOperations.RevealProgramBoundCards(active, "daoshu-reveal");
            _coreMatchLogOperations.AddLog("SkillEffect", $"{owner.Name} 的【盗书】未猜中花色，没有其他花色的手牌，展示了所有手牌。", owner.Seat, target.Seat);
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new ProgramDaoshuEvent(active.Id, active.SkillId, CoreGameEngineProgramLifecycleRuntime.GetProgramBindingId(active), owner.Seat, target.Seat, guess.ChosenSuit, true, false, null, Array.AsReadOnly(handCards.Select(card => card.Id).ToArray())));
            _coreRuntimeOperations.AdvanceRuntimeProgram(active.Id);
            return true;
        }

        if (!_coreProgramLifecycleOperations.CanInvokeProgramSkill(active))
        {
            _coreProgramLifecycleOperations.CancelProgramBindingAndCleanup(active, "盗书的技能实例已失效，交还手牌取消。");
            return true;
        }

        _coreRuntimeOperations.ReplaceRuntimeTop(active = active with { DaoshuGuess = guess with { GiveBackPending = true } });
        PresentDaoshuGiveBackPrompt(active, eligible);
        return true;
    }

    internal void PresentDaoshuGiveBackPrompt(ProgramSkillFrame frame, Card[] eligible)
    {
        var state = frame.DaoshuGuess ?? throw new InvalidOperationException("The Daoshu give-back lost its guess state.");
        var presentation = _contentRegistryOperations._contentRegistry!.GetSkill(frame.SkillId);
        var owner = _coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat];
        var choices = eligible.Select(card => new PromptChoice(new ChoiceId($"daoshu-give.frame-{(frame.Id)}.card-{(card.Id)}"), $"交给 {(_coreMatchParticipantsPlayersAccess._players[state.TargetSeat].Name)} 【{(card.DisplayName)}】。", [card.Id], [state.TargetSeat], new Dictionary<string, string> { ["program-action"] = "daoshu-give-back", ["frame-id"] = frame.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), ["card-id"] = card.Id.ToString(System.Globalization.CultureInfo.InvariantCulture) })).ToArray();
        _corePendingDecisionPolicyPipelineOperations._pendingDecision = new PendingDecision(DecisionKind.ProgramTrigger, frame.OwnerSeat, $"【{(presentation.Name)}】请交给 {(_coreMatchParticipantsPlayersAccess._players[state.TargetSeat].Name)} 一张其他花色的手牌。", eligible.Select(card => card.Id).ToArray(), [state.TargetSeat], frame.OwnerSeat)
        {
            PromptId = _coreNativePromptBoundaryOperations.CreatePromptId(),
            IsPrivate = true,
            TargetSeat = frame.OwnerSeat,
            SkillPrompt = new SkillPromptPresentation(frame.SkillId, presentation.Name, $"{(presentation.Name)} · 交还手牌", "交给该角色一张与其所获牌花色不同的手牌，否则需展示所有手牌。"),
            Choices = Array.AsReadOnly(choices)
        };
        _coreMatchOutcomeStatusAccess._status = owner.IsHuman ? EngineStatus.AwaitingHumanResponse : EngineStatus.Running;
    }

    [ProgramAnswer("daoshu-give-back")]
    internal void ResolveDaoshuGiveBackChoice(PromptChoice selected)
    {
        var frame = _resolutionStackOperations._resolutionStack.LastOrDefault() as ProgramSkillFrame ?? throw new InvalidOperationException("The Daoshu give-back choice lost its program frame.");
        var paused = ProgramInstructionResolver.Default.Resolve(frame, _contentRegistryOperations._contentRegistry!.GetSkill(frame.SkillId).Program!).GetPausedInstruction(frame.InstructionIndex);
        if (paused.Effect is not { Op: SkillProgramEffectOp.DaoshuGuessAndTake } || selected.Parameters.GetValueOrDefault("frame-id") != frame.Id.ToString(System.Globalization.CultureInfo.InvariantCulture))
            throw new InvalidOperationException("The Daoshu give-back choice does not match its suspended instruction.");
        var active = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
        var state = active.DaoshuGuess is { GiveBackPending: true } guess ? guess : throw new InvalidOperationException("The Daoshu give-back choice lost its guess state.");
        if (!int.TryParse(selected.Parameters.GetValueOrDefault("card-id"), System.Globalization.CultureInfo.InvariantCulture, out var cardId))
            throw new InvalidOperationException("The Daoshu give-back choice carries no card.");
        if (_corePendingDecisionPolicyPipelineOperations._pendingDecision is not { Kind: DecisionKind.ProgramTrigger } decision || decision.PlayerSeat != frame.OwnerSeat)
            throw new InvalidOperationException("The Daoshu giver changed while suspended.");
        var owner = _coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat];
        var target = _coreMatchParticipantsPlayersAccess._players[state.TargetSeat];
        if (!owner.IsAlive || !target.IsAlive || !_coreProgramLifecycleOperations.CanInvokeProgramSkill(frame) || _cardZonesOperations._cardZones.GetLocation(cardId) != CardLocation.Hand(owner.Seat))
        {
            _coreNativePromptBoundaryOperations.ClearPendingDecision();
            _coreProgramLifecycleOperations.CancelProgramBindingAndCleanup(active, "盗书的参与者或所选手牌已失效，剩余结算取消。");
            return;
        }

        var card = _cardZonesOperations._cardZones.CardsAt(CardLocation.Hand(owner.Seat)).Single(item => item.Id == cardId);
        if (_coreProgramCardPoliciesOperations.GetProgramEffectiveSuit(owner, card) == state.TakenEffectiveSuit)
            throw new InvalidOperationException("The Daoshu give-back card must differ from the taken card's suit.");
        _coreNativePromptBoundaryOperations.ClearPendingDecision();
        _coreRuntimeOperations.ReplaceRuntimeTop(active with { DaoshuGuess = state with { GiveBackPending = false, SettlementPending = true } });
        _corePhysicalMovementFacadesOperations.MoveCard(card, CardLocation.Hand(owner.Seat), CardLocation.Hand(state.TargetSeat), new($"skill-program.{(frame.SkillId)}.daoshu-give"), _nativeGivenCards.Completion(frame.Id, owner.Seat, state.TargetSeat, [card.Id], _coreCardMovementJournalMovementSequenceAccess._movementSequence, null));
        _coreMatchLogOperations.AddLog("SkillEffect", $"{(owner.Name)} 的【盗书】未猜中花色，交给 {(target.Name)} 【{(card.DisplayName)}】。", owner.Seat, state.TargetSeat);
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new ProgramDaoshuEvent(active.Id, active.SkillId, CoreGameEngineProgramLifecycleRuntime.GetProgramBindingId(active), owner.Seat, state.TargetSeat, state.ChosenSuit, true, false, card.Id, Array.Empty<int>()));
        _coreRuntimeOperations.AdvanceRuntimeProgram(active.Id);
    }

    SkillProgramStepOutcome IJiangGanProgramHost.DaoshuGuessAndTake(ProgramSkillFrame frame, SkillProgramEffect effect) => DaoshuProgramGuessAndTake(frame, effect);
}
