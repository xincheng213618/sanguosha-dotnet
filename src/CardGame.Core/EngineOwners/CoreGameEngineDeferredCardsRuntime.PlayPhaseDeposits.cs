#nullable enable

namespace CardGame.Core.EngineOwners;

internal sealed partial class CoreGameEngineDeferredCardsRuntime
{
    private const int PlayDepositOrder = 924250;
    private const string SpendAnswer = "spend-deferred-card-by-use-suit";
    private const SkillProgramEffectOp Spend = SkillProgramEffectOp.SpendDeferredCardByUseSuit;
    private List<DeferredPublicPileDeposit> Deposits => _coreGameEngineDeferredCardsDeferredPublicPileDepositsAccess._deferredPublicPileDeposits;

    [ProgramCatalogValidation(PlayDepositOrder)]
    internal static void ValidatePlayDeposits(string path, SkillProgram program)
    {
        var storage = program.Triggers.Where(trigger => trigger.Effects.Any(effect =>
            effect.Op == SkillProgramEffectOp.DepositBoundCardsUntilPlayEnd)).ToArray();
        var payments = program.Triggers.Where(trigger => trigger.Effects.Any(effect => effect.Op == Spend)).ToArray();
        if (storage.Length == 0 && payments.Length == 0) return;
        if (storage is not [{ Window: SkillProgramTriggerWindow.PlayPhaseStarting, Subject: SkillProgramTriggerSubject.Owner }] ||
            payments is not [{ Window: SkillProgramTriggerWindow.CardUseCommitted, OwnerRelation: SkillProgramCardActionOwnerRelation.Actor,
                Effects: [{ Op: Spend }, { Op: SkillProgramEffectOp.Draw, Target: SkillProgramEffectTarget.SelectedTargets,
                    AwaitMovementTriggers: true, Condition.Kind: SkillProgramConditionKind.Always }] }])
            throw new InvalidOperationException($"{path}: a Play deposit needs its owner's Play entry and a single committed-use payment followed by an awaited draw.");
    }

    internal bool DiscardPlayDeposits(ActualDiscardRecoveryPhaseKey phase)
    {
        var expiring = Deposits.Where(deposit => deposit.PlayPhase == phase).ToArray();
        foreach (var deposit in expiring)
            DiscardDeferredDeposit(deposit, "skill-program.deferred-pile.play-end");
        return expiring.Length != 0;
    }

    private DeferredPublicPileDeposit? PlayDeposit(int owner, string? skill = null, string? instance = null)
    {
        if (Deposits.Count == 0 || _depositPhases.Current() is not { Kind: ActualDiscardRecoveryPhaseKind.Play } phase ||
            phase.ActorSeat != owner) return null;
        var pile = new CardLocation(CardZoneKind.PublicDeferredPile, owner);
        var player = _coreMatchParticipantsPlayersAccess._players[owner];
        return Deposits.FirstOrDefault(deposit => deposit.PlayPhase == phase && deposit.OwnerSeat == owner &&
            (skill is null || deposit.SkillId == skill && deposit.SkillInstanceId == instance) &&
            _depositSkills.HasRuntimeSkillInstance(player, deposit.SkillId, deposit.SkillInstanceId) &&
            deposit.CardIds.Any(id => _cardZonesOperations._cardZones.GetLocation(id) == pile));
    }

    [ProgramPipelineHook(ProgramPipelinePhase.RequiresVirtualSlashAction, PlayDepositOrder)]
    internal bool HasLivePlayDeposit(int seat) => PlayDeposit(seat) is not null;

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeGainQualification, PlayDepositOrder, Spend)]
    internal bool CanSpendPlayDeposit(ProgramTriggerLegalityContext gate) =>
        gate.Context.CardUse?.ActorSeat == gate.OwnerSeat &&
        PlayDeposit(gate.OwnerSeat, gate.SkillId, gate.Candidate.SkillInstanceId) is not null;

    private (DeferredPublicPileDeposit Deposit, Card[] Candidates, bool Matched) SpendOptions(ProgramSkillFrame frame)
    {
        if (frame.WindowContext is not { Window: SkillProgramTriggerWindow.CardUseCommitted, CardUse: { } use } context ||
            _resolutionStackOperations._resolutionStack.OfType<ProgramCardTriggerWindowFrame>()
                .SingleOrDefault(parent => parent.Id == context.ParentFrameId) is not { Action: { } action } ||
            action.ActionId != use.CardActionId || action.ActorSeat != frame.OwnerSeat ||
            PlayDeposit(frame.OwnerSeat, frame.SkillId, frame.SkillInstanceId) is not { } deposit ||
            ProgramInstructionResolver.Default.Resolve(frame, _contentRegistryOperations._contentRegistry.GetSkill(frame.SkillId).Program!)
                .GetPausedInstruction(frame.InstructionIndex).Effect.Op != Spend)
            throw new InvalidOperationException("A suit payment requires its original committed use and live phase deposit.");

        var pile = new CardLocation(CardZoneKind.PublicDeferredPile, frame.OwnerSeat);
        var cards = _cardZonesOperations._cardZones.CardsAt(pile).Where(card => deposit.CardIds.Contains(card.Id)).ToArray();
        var matches = cards.Where(card => card.Suit != Suit.None && card.Suit == action.EffectiveSuit).ToArray();
        return matches.Length > 0 ? (deposit, matches, true) : (deposit, cards, false);
    }

    SkillProgramStepOutcome IDeferredCardProgramHost.SpendDeferredCardByUseSuit(ProgramSkillFrame frame)
    {
        var (deposit, candidates, matched) = SpendOptions(frame);
        if (matched && candidates.Length > 1)
        {
            var skill = _contentRegistryOperations._contentRegistry.GetSkill(frame.SkillId);
            _depositPrompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, $"请选择一张同花色的“{skill.ProgramPresentation?.AuthorityName}”牌移去。",
                candidates.Select(card => card.Id).ToArray(), [], frame.OwnerSeat)
            {
                PromptId = _depositPrompts.NextId(), IsPrivate = true,
                SkillPrompt = new(frame.SkillId, skill.Name, skill.Name, skill.Description),
                Choices = candidates.Select(card => RemovalChoice(frame, card)).ToArray()
            }, _coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat].IsHuman);
            return SkillProgramStepOutcome.AwaitChoice;
        }
        var index = candidates.Length > 1 ? _depositRandom.Next(candidates.Length) : 0;
        SpendPlayCard(frame, deposit, candidates[index], matched);
        return SkillProgramStepOutcome.AwaitChild;
    }

    private static PromptChoice RemovalChoice(ProgramSkillFrame frame, Card card) =>
        new(new(FormattableString.Invariant($"{SpendAnswer}.{frame.Id}.{card.Id}")),
            $"移去【{card.DisplayName}】{CoreNativeCardClassificationsRuntime.GetSuitDisplayName(card.Suit)}{card.RankText}",
            [card.Id], [], new Dictionary<string, string> { ["program-action"] = SpendAnswer });

    [ProgramAiChoice(Spend)]
    internal PromptChoice ChooseDepositPayment(PendingDecision decision, ProgramSkillFrame frame) => decision.Choices[0];

    [ProgramAnswer(SpendAnswer)]
    internal void AnswerDepositPayment(PromptChoice choice)
    {
        if (_resolutionStackOperations._resolutionStack.LastOrDefault() is not ProgramSkillFrame frame ||
            _depositPrompts.Current?.PlayerSeat != frame.OwnerSeat || choice.Cards is not [var id] || choice.Targets.Count != 0)
            throw new InvalidOperationException("A suit payment requires the original owner and one card.");
        var (deposit, candidates, matched) = SpendOptions(frame);
        if (!matched || candidates.Length < 2 || candidates.SingleOrDefault(card => card.Id == id) is not { } selected ||
            RemovalChoice(frame, selected).Id != choice.Id)
            throw new InvalidOperationException("Only a matching card from this phase's deposit may be chosen.");
        _depositPrompts.Clear();
        SpendPlayCard(frame, deposit, selected, true);
    }

    // The catalog pins the sole follow-up to an awaited Draw. A paid removal earns
    // that instruction even if a child removes the source before the Draw starts.
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, PlayDepositOrder)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, PlayDepositOrder)]
    internal bool KeepPaidDepositDraw(ProgramSkillFrame frame) =>
        frame.InstructionDelivery is { Operation: Spend, InstructionIndex: 1 } && frame.InstructionIndex == 1 &&
        frame.SelectedTargetSeats is [_, ..] && frame.SelectedTargetSeats[0] == frame.OwnerSeat;

    private void SpendPlayCard(ProgramSkillFrame frame, DeferredPublicPileDeposit deposit, Card card, bool matched)
    {
        // Retire the chosen identity before any movement observer can issue another use.
        var index = Deposits.IndexOf(deposit);
        var remaining = deposit.CardIds.Where(id => id != card.Id).ToArray();
        if (remaining.Length == 0) Deposits.RemoveAt(index);
        else Deposits[index] = deposit with { CardIds = Array.AsReadOnly(remaining) };

        int[] recipients = matched && _coreMatchParticipantsPlayersAccess._players[deposit.ProviderSeat].IsAlive
            ? [frame.OwnerSeat, deposit.ProviderSeat] : [frame.OwnerSeat];
        _coreRuntimeOperations.ReplaceRuntimeTop(frame with
        {
            SelectedTargetSeats = Array.AsReadOnly(recipients),
            PendingMovementContinuation = new(frame.OwnerSeat, 0, null)
        });
        _corePhysicalMovementFacadesOperations.MoveCard(card, new(CardZoneKind.PublicDeferredPile, frame.OwnerSeat),
            CardLocation.DiscardPile, new("skill-program.deferred-pile.use-suit"), movement =>
            {
                if (movement.CardId != card.Id || movement.To != CardLocation.DiscardPile)
                    throw new InvalidOperationException("The phase deposit did not reach the discard pile.");
                var paid = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
                _coreRuntimeOperations.ReplaceRuntimeFrame(paid.Id, paid with
                    { InstructionDelivery = new(paid.InstructionIndex, Spend) });
            }, disclosure: CardMovementDisclosure.FaceUp);
        if (!_coreCardMovementProgramsOperations.TryBeginCardsMovedProgramWindow())
            _coreRuntimeOperations.ReturnRuntimeProgramMovement(frame.Id);
    }
}
