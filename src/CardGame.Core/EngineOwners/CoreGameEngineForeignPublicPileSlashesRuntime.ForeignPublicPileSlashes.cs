#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreGameEngineForeignPublicPileSlashesRuntime
{
    internal int GetPublicPileSlashBaseDamage(long resolutionId) => _coreCardUseLifecycleOperations.LifecycleCardUse(resolutionId)?.ForeignPublicPileSlashBaseDamage ?? throw new InvalidOperationException("The public-pile Slash lost its initial damage amount.");
    private static SkillProgramCardPolicyKind PolicyFor(int actor, int owner) => actor == owner
        ? SkillProgramCardPolicyKind.OwnPublicPileSlashAboveHp
        : SkillProgramCardPolicyKind.ForeignPublicPileSlash;

    internal bool IsPaidPublicPileSlashUse(long resolutionId)
    {
        // The activation costs belong to the action, never to the virtual Slash.
        // Read the issued source even after the owner dies or loses the skill.
        if (_coreCardUseLifecycleOperations.LifecycleCardUse(resolutionId) is not
            { CardId: 0, PhysicalCardIds.Count: 0, Action: { Type: CardActionType.Use } action } ||
            action.PhysicalCards is not [{ From: { Zone: CardZoneKind.Authority, OwnerSeat: { } owner } }, ..] ||
            !_coreTableSeatQueriesOperations.IsValidPlayerSeat(owner) ||
            action.PhysicalCards.Count != Cost(action.ProviderSeat, owner) ||
            action.PhysicalCards.Any(cost => cost.From != CardLocation.Authority(owner) || cost.CardId <= 0) ||
            action.PhysicalCards is [var first, var second] && first.CardId == second.CardId)
            return false;

        var kind = PolicyFor(action.ProviderSeat, owner);
        return action.ConversionChain.Count(source => source.OwnerSeat == owner &&
            !string.IsNullOrWhiteSpace(source.SkillInstanceId) &&
            _contentRegistryOperations._contentRegistry.Skills.GetValueOrDefault(source.SkillId)?.Program?.CardPolicies
                .Any(policy => policy.Kind == kind && policy.Id == source.BindingId) == true) == 1;
    }

    private IEnumerable<(IndexedSkillProgramInstance Source, SkillProgramCardPolicy Policy)> Bindings(int actor, int owner) =>
        _coreProgramCardPoliciesOperations.CardPolicies(_coreMatchParticipantsPlayersAccess._players[owner], PolicyFor(actor, owner));

    private static int Cost(int actor, int owner) => actor == owner ? 1 : 2;

    private IReadOnlyList<Card>? EligiblePile(CharacterState actor, CharacterState owner)
    {
        var pile = _cardZonesOperations._cardZones.CardsAt(CardLocation.Authority(owner.Seat));
        return actor.IsAlive && owner.IsAlive && pile.Count >= Cost(actor.Seat, owner.Seat) &&
               (actor.Seat != owner.Seat || pile.Count > actor.Hp) ? pile : null;
    }

    [ProgramActionSource(ProgramActionSourcePhase.Cardless, 10)]
    internal IEnumerable<LegalAction> BuildPublicPileSlashActions(CharacterState actor)
    {
        if (!actor.IsAlive || actor.Seat != _coreActualTurnProgressCurrentSeatPhaseAccess._currentSeat ||
            _coreActualTurnProgressCurrentSeatPhaseAccess._phase != TurnPhase.Play)
            yield break;
        var players = _coreMatchParticipantsPlayersAccess._players;
        foreach (var owner in players)
        {
            if (EligiblePile(actor, owner) is not { } pile)
                continue;
            var own = actor.Seat == owner.Seat;
            var cost = Cost(actor.Seat, owner.Seat);
            foreach (var binding in Bindings(actor.Seat, owner.Seat))
            {
                var source = new CardConversionSource(binding.Source.SkillId, binding.Policy.Id, owner.Seat, binding.Source.SkillInstanceId);
                var candidates = _coreNativeTargetLegalityOperations.GetVirtualSlashTargetSeats(actor,
                    own ? players : [owner], physicalSuit: Suit.None, physicalCardIds: [], conversionSource: source);
                if (candidates.Count == 0)
                    continue;

                // One activation publishes every legal primary target. A foreign pile
                // instead requires its owner to remain the first target.
                var pileName = _contentRegistryOperations._contentRegistry.GetSkill(source.SkillId).ProgramPresentation?.AuthorityName ?? "公开牌堆牌";
                var description = own
                    ? $"移去一张“{pileName}”，视为使用【杀】"
                    : $"移去{owner.Name}的两张“{pileName}”，视为对其使用【杀】";
                var action = new LegalAction(LegalActionKind.UseProgramSkill, null, own ? null : owner.Seat, description, CardKind.Slash,
                    MinCardCount: cost, MaxCardCount: cost, MinTargetCount: 1, MaxTargetCount: 1)
                {
                    ProgramSkillId = binding.Source.SkillId,
                    ProgramActivationId = binding.Policy.Id,
                    ProgramSkillOwnerSeat = owner.Seat,
                    SelectableCardIds = pile.Select(card => card.Id).ToArray(),
                    SelectableTargetSeats = candidates,
                    ProgramAiHint = new(0, 0, 1, 0, 0, 0, true, false)
                };
                yield return action;
                if (!_coreRedAdditionalTargetsOperations.HasNextCardTargetAdjustment(actor))
                    continue;
                foreach (var target in candidates)
                {
                    foreach (var extra in players.Where(player => player.IsAlive && player.Seat != actor.Seat &&
                             player.Seat != target && !_coreNativeDamagePoliciesOperations.IsSlashProhibited(player) &&
                             !_coreDirectedTurnCardPoliciesOperations.IsDirectedCardTargetProhibited(actor.Seat, player.Seat, CardKind.Slash) &&
                             !_coreNativeDamagePoliciesOperations.IsCardTargetProhibited(player, CardKind.Slash, Suit.None)))
                        yield return action with
                        {
                            Description = action.Description + $"（下一张牌增加目标：{extra.Name}）",
                            TargetSeat = target,
                            TargetSeats = [target, extra.Seat],
                            SelectableTargetSeats = [target, extra.Seat],
                            MinTargetCount = 2,
                            MaxTargetCount = 2
                        };
                }
            }
        }
    }

    private LegalAction? MatchingAction(CharacterState actor, int owner, string? skill, string? activation,
        IReadOnlyList<int> targets) =>
        BuildPublicPileSlashActions(actor).SingleOrDefault(item => item.ProgramSkillOwnerSeat == owner &&
            item.ProgramSkillId == skill && item.ProgramActivationId == activation &&
            (item.TargetSeats.Count == 0
                ? targets is [var target] && item.SelectableTargetSeats.Contains(target)
                : item.TargetSeats.SequenceEqual(targets)));

    [ProgramActionHandler(ProgramActionHandlerKind.Submit, 20)]
    internal bool TrySubmitPublicPileSlash(UseProgramSkillCommand command, out CommandResult result)
    {
        result = null!;
        if (command.SkillOwnerSeat is not { } ownerSeat || !_coreTableSeatQueriesOperations.IsValidPlayerSeat(ownerSeat) ||
            !Bindings(command.ActorSeat, ownerSeat).Any(binding => binding.Source.SkillId == command.SkillId && binding.Policy.Id == command.ActivationId))
            return false;
        var error = _coreNativePromptBoundaryOperations.ValidateHumanPrompt(command.ActorSeat, DecisionKind.PlayCard, command.PromptId, CommandErrorCode.IllegalAction);
        if (error is not null)
        {
            result = _kernelCoreMainOperations2.Reject(error.Code, error.Message);
            return true;
        }

        var actor = _coreMatchParticipantsPlayersAccess._players[command.ActorSeat];
        var action = MatchingAction(actor, ownerSeat, command.SkillId, command.ActivationId, command.TargetSeats);
        if (action is null)
        {
            result = _kernelCoreMainOperations2.Reject(CommandErrorCode.IllegalAction, "The public pile Slash is currently unavailable.");
            return true;
        }

        error = _coreSkillProgramsOperations.ValidateProgramSelection(action, command.CardIds, command.TargetSeats);
        if (error is not null)
        {
            result = _kernelCoreMainOperations2.Reject(error.Code, error.Message);
            return true;
        }

        result = _kernelCoreMainOperations2.Accept(() =>
        {
            _coreNativePromptBoundaryOperations.ClearPendingDecision();
            TryExecutePublicPileSlash(actor, action, command.CardIds, command.TargetSeats);
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceRulesAndPublishState();
            if (_coreMatchDefinitionOptionsAccess._options.AdvanceAfterHumanCommands)
                _kernelCoreGameEngineRuntimeOperations.AdvanceToHumanBoundary();
        });
        return true;
    }

    [ProgramActionHandler(ProgramActionHandlerKind.Execute, 20)]
    internal bool TryExecutePublicPileSlash(CharacterState actor, LegalAction selected, IReadOnlyList<int> cards, IReadOnlyList<int> targets)
    {
        if (selected.ProgramSkillOwnerSeat is not { } ownerSeat || !_coreTableSeatQueriesOperations.IsValidPlayerSeat(ownerSeat) ||
            !Bindings(actor.Seat, ownerSeat).Any(binding => binding.Source.SkillId == selected.ProgramSkillId && binding.Policy.Id == selected.ProgramActivationId))
            return false;
        var action = MatchingAction(actor, ownerSeat, selected.ProgramSkillId, selected.ProgramActivationId, targets)
            ?? throw new InvalidOperationException("The public pile Slash became unavailable.");
        if (_coreSkillProgramsOperations.ValidateProgramSelection(action, cards, targets) is { } error)
            throw new InvalidOperationException(error.Message);
        var binding = Bindings(actor.Seat, ownerSeat).Single(item => item.Source.SkillId == selected.ProgramSkillId && item.Policy.Id == selected.ProgramActivationId);
        var conversion = new CardConversionSource(binding.Source.SkillId, binding.Policy.Id, ownerSeat, binding.Source.SkillInstanceId);
        IssueVirtualSlash(actor, conversion, CardKind.Slash, cards, targets, countsTowardLimit: true);
        return true;
    }

    private void IssueVirtualSlash(CharacterState actor, CardConversionSource conversion, CardKind kind, IReadOnlyList<int> cards,
        IReadOnlyList<int> targets, bool countsTowardLimit, ProgramSlashRequestAcceptance? acceptance = null,
        NativeOwners.BorrowedSwordHandle? borrowed = null)
    {
        var from = CardLocation.Authority(conversion.OwnerSeat);
        var payments = cards.Select(id => _cardZonesOperations._cardZones.CardsAt(from).Single(card => card.Id == id)).ToArray();
        if (acceptance is not null)
            _slashRequestExecution.PrepareAcceptedUse((ProgramSkillFrame)_resolutionStackOperations._resolutionStack.Last(), acceptance);
        var parentActionId = _resolutionStackOperations._resolutionStack.OfType<CardUseFrame>().LastOrDefault()?.Action?.ActionId;
        var resolutionId = ++_coreResolutionIdentityBoundaryOperations._resolutionSequence;
        var costs = payments.Select(card => new CardActionCost(card.Id, card.Kind, from,
            _coreActionDiscardColorsOperations.CapturePhysicalCardColor(actor.Seat, card))).ToArray();
        var context = _coreProgramFactionActionRewardOperations.CaptureFactionAction(new CardActionContext(
            ++_coreGameEngineCardActionsCardActionSequenceAccess._cardActionSequence, parentActionId, CardActionType.Use,
            actor.Seat, actor.Seat, null, null, null, kind, targets, costs, [conversion], effectiveSuit: Suit.None, effectiveRank: 0));
        if (payments.Length != 0)
            _corePhysicalMovementFacadesOperations.MoveCards(payments, from, CardLocation.DiscardPile, new CardMoveReason("program.public-pile.slash-payment"));
        _coreRuntimeOperations.PushRuntimeFrame(new CardUseFrame(resolutionId, actor.Seat, 0, kind, targets, PhysicalCardIds: [])
        {
            NativeRepresentation = new(0, kind, Suit.None, 0), Action = context,
            RequestedSlashSource = payments.Length == 0 ? conversion : null,
            UsesStandardZeroEntityAttackCompletion = payments.Length == 0
        });
        if (acceptance is not null)
            _slashRequestExecution.BindExecution(_coreCardUseLifecycleOperations.LifecycleCardUse(resolutionId)!, acceptance);
        if (_corePlayCardHistoryOperations.TracksPlayCardHistory)
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new CardUseAppearanceCapturedEvent(context));
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new CardUseDeclaredEvent(resolutionId, 0, kind, actor.Seat));
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new TargetsConfirmedEvent(resolutionId, targets));
        if (countsTowardLimit && actor.Seat == _coreActualTurnProgressCurrentSeatPhaseAccess._currentSeat &&
            _coreActualTurnProgressCurrentSeatPhaseAccess._phase == TurnPhase.Play &&
            _coreCardUseLifecycleOperations.LifecycleCardUse(resolutionId)?.UnlimitedUse != true)
            _coreCardUseDebitsOperations.RecordSlashUseDebit(resolutionId, actor.Seat);
        _coreNativeOwnedCardQueriesOperations.MarkSlashUsedOrPlayedDuringCurrentPlayPhase(actor.Seat, kind);
        if (payments.Length != 0)
            _coreCardUseLifecycleOperations.UpdateLifecycleCardUse(resolutionId, frame => frame with { ForeignPublicPileSlashBaseDamage = 1 + actor.AlcoholDamageBonus });
        var primaryTarget = targets[0];
        var attack = _kernelCoreMainOperations.CreateCardAttackHandle(resolutionId, actor.Seat, primaryTarget, card: null,
            damageAmount: 1 + actor.AlcoholDamageBonus, playedCardKind: kind,
            ignoresArmor: _coreDirectedCardPolicyQueriesOperations.HasCardArmorBypass(actor,
                _coreMatchParticipantsPlayersAccess._players[primaryTarget], kind),
            programSkillCardUseFrameId: acceptance?.Identity.FrameId);
        if (borrowed is not null)
            borrowed.ActiveAttack = attack;
        _coreAlcoholSlashSuppressionsOperations.Value.CaptureProgramAlcoholConsumption(resolutionId, actor);
        actor.HasAlcoholEffect = false;
        _coreActiveNativeAttackQueriesOperations.ActiveCardAttack = attack;
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new CardUsedEvent(0, kind, actor.Seat, primaryTarget));
        _coreCardUseLifecycleOperations.TryMarkProgramUseCommitted(resolutionId);
        if (!_coreCardActionsOperations.TryBeginProgramCardWindow(attack, context, SkillProgramTriggerWindow.CardUseCommitted, context.TargetSeats, ProgramCardContinuation.CommittedSlash))
            _coreNativeSlashUseOperations.BeginSlashTargetResolution(attack);
    }
}
