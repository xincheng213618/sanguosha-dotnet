using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal interface IPeiXiuUseRewards : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Begin(ProgramSkillFrame frame, string skillId);
    PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame);
}

internal enum PeiXiuUseStep { Choose, LoseHp, VirtualSlash, Duel, Declare, Resolving, Cleanup }
internal sealed record PeiXiuUse(PeiXiuUseStep Step, IReadOnlyList<int> Materials, IReadOnlyList<int> Targets,
    long UseId = 0, long ActionId = 0);

public sealed partial record ProgramSkillFrame
{
    internal PeiXiuUse? MapUse { get; init; }
}

public sealed partial record CardUseFrame
{
    internal long? MapUseParent { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class PeiXiuUseRewards(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IMatchParticipantStateAccess players, IProgramContentQueries content, IProgramTargetFacts facts,
    ICardZoneQueries zones, CoreNativeCardAppearanceEntries appearance, CoreGameEngineActionQueriesEntries actions,
    CoreGameEngineCardUseModulesEntries restrictions, IAppliedCardActionRestrictions applied,
    DeferredRuntime<CoreProgramTargetRulesRuntime> rules, CoreNativeTargetLegalityEntries legality,
    CoreGameEngineProgramOrdinaryTrickUsesEntries tricks, CoreGameEngineProgramTurnPhaseEntries phase,
    INativeProgramDuelUses duels,
    CoreNativeCardUseEntries uses, CoreNativeNullificationEntries nullification, CoreNativeSlashUseEntries slashes,
    CoreGameEngineProgramAtomicCardMovesEntries atomic, CoreGameEngineAlternativeViewAsCostsEntries costs,
    IProgramRuntimeEvents events, IProgramChildWindows children, IKernelCreateProgramSkillHostOperations host,
    ICoreMatchOutcomeWinnerAccess outcome) : IPeiXiuUseRewards
{
    private const string Bingzhou = "ol:map-bingzhou", Liangzhou = "ol:map-liangzhou-xi",
        Guangling = "ol:map-guangling", Nanfu = "ol:map-nanfu";
    private const string Pick = "map-use-material", Select = "map-use-target", Pass = "map-use-pass";
    private const int Order = 925640;

    internal static bool Supports(string id) => id is Bingzhou or Liangzhou or Guangling or Nanfu;

    private bool Current(ProgramSkillFrame frame, string id) =>
        frame is { SkillId: Maozhu.Skill, TriggerId: "reward", InstructionIndex: 1,
            MapReward: { GrantId.Length: > 0 } grant,
            WindowContext: { Window: SkillProgramTriggerWindow.AfterTurnEnded, HistoryPoint: { } end } context } &&
        grant.SkillId == id && Supports(id) && grant.Turn == end.ActualTurn && end.TurnOwnerSeat == frame.OwnerSeat &&
        frames.ParentOf(frame.Id)?.Id == context.ParentFrameId;

    private static CardConversionSource Source(ProgramSkillFrame frame) =>
        new(frame.MapReward!.SkillId!, "reward", frame.OwnerSeat, frame.MapReward.GrantId!);

    private IEnumerable<Card> Owned(int seat) => zones.CardsAt(CardLocation.Hand(seat))
        .Concat(zones.CardsAt(CardLocation.Equipment(seat)));

    private bool Allowed(CharacterState owner, CardKind kind, IReadOnlyList<Card> cards, Suit suit,
        CardConversionSource source)
    {
        int[] ids = cards.Select(c => c.Id).ToArray();
        if (restrictions.IsTurnHandCardGroupRestricted(owner, cards) ||
            !rules.Value.TargetRules.AllowsNativeUseMaterial(new(owner.Seat, kind, ids, source)) ||
            applied.IsMaterialUseForbidden(owner.Seat, ids, suit)) return false;
        foreach (var card in cards)
        {
            var identities = actions.GetProgramCardIdentityMatches(owner, card);
            if (identities.Count != 0 && identities.All(i => i.Identity.OutputKind != kind)) return false;
        }
        return true;
    }

    private IReadOnlyList<int> SlashTargets(ProgramSkillFrame frame, Card card)
    {
        var owner = players.At(frame.OwnerSeat);
        var suit = appearance.EffectiveSuit(owner, card);
        var source = Source(frame);
        if (CoreGameEnginePublicPileColorsRuntime.SuitColor(suit) != false ||
            !Allowed(owner, CardKind.Slash, [card], suit, source)) return [];
        // Spending a weapon or mount cannot itself extend the converted Slash.
        int? excluded = zones.CardsAt(CardLocation.Equipment(owner.Seat)).Contains(card) ? card.Id : null;
        return players.Players.Where(target => legality.CanUseSlashTarget(owner, target, card, source,
            CardKind.Slash, physicalCardIds: [card.Id], excludedEquipmentId: excluded)).Select(p => p.Seat).ToArray();
    }

    private GameEngine.ProgramOrdinaryTrickUseOption? Grains(ProgramSkillFrame frame, Card first, Card second)
    {
        var owner = players.At(frame.OwnerSeat);
        var source = Source(frame);
        var a = appearance.EffectiveSuit(owner, first);
        var b = appearance.EffectiveSuit(owner, second);
        var suit = a == b ? a : Suit.None;
        var color = CoreGameEnginePublicPileColorsRuntime.SuitColor(a);
        if (first.Id == second.Id || !Allowed(owner, CardKind.FiveGrains, [first, second], suit, source)) return null;
        return tricks.BuildProgramOrdinaryTrickUseOptions(owner, CardKind.FiveGrains, suit,
            enforceUsePermission: true, beneficiaryShieldSuit: suit, hasActualColor: true,
            actualEffectiveColor: color == CoreGameEnginePublicPileColorsRuntime.SuitColor(b) ? color : null,
            physicalCardIds: [first.Id, second.Id], conversionSource: source).FirstOrDefault();
    }

    private IEnumerable<PromptChoice> Options(ProgramSkillFrame frame, string id, PeiXiuUse state)
    {
        var owner = players.At(frame.OwnerSeat);
        if (!owner.IsAlive || outcome._winner != Winner.None) yield break;
        var cards = Owned(owner.Seat).ToArray();
        var first = state.Materials is [var selected] ? cards.SingleOrDefault(c => c.Id == selected) : null;
        if (state.Materials.Count != 0 && first == null) yield break;
        if (id == Guangling || id == Liangzhou && first == null)
        {
            foreach (var card in cards)
            {
                if (id == Liangzhou ? SlashTargets(frame, card).Count == 0 :
                    first == null ? !cards.Any(other => Grains(frame, card, other) != null) :
                    Grains(frame, first, card) == null) continue;
                var face = zones.CardsAt(CardLocation.Hand(owner.Seat)).Contains(card) ? "手牌" : "装备";
                yield return new(new($"{Pick}.{frame.Id}.{state.Materials.Count}.{card.Id}"),
                    $"{face}【{card.DisplayName}】{CoreNativeCardClassificationsRuntime.GetSuitDisplayName(card.Suit)}{card.RankText}",
                    [card.Id], [], new Dictionary<string, string> { ["program-action"] = Pick });
            }
        }
        else
        {
            IEnumerable<int> targets = id switch
            {
                Bingzhou => players.Players.Where(p => p.IsAlive && p.Seat != owner.Seat &&
                    duels.CanIssue(owner.Seat, [p.Seat])).Select(p => p.Seat),
                Nanfu when owner.HasHpValue => phase.ProgramVirtualSlashTargets(Source(frame)),
                Liangzhou when first != null => SlashTargets(frame, first),
                _ => []
            };
            foreach (var seat in targets)
                yield return new(new($"{Select}.{frame.Id}.{seat}"), players.At(seat).Name, [], [seat],
                    new Dictionary<string, string> { ["program-action"] = Select });
        }
        yield return new(new($"{Pass}.{frame.Id}.{state.Materials.Count}"), "不发动", [], [],
            new Dictionary<string, string> { ["program-action"] = Pass });
    }

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame, string skillId)
    {
        if (!Current(frame, skillId) || frames.Top?.Id != frame.Id || frame.MapUse != null)
            throw new InvalidOperationException("Map use requires its original acquired skill.");
        return Offer(frame, skillId, new(PeiXiuUseStep.Choose, [], []));
    }

    private SkillProgramStepOutcome Offer(ProgramSkillFrame frame, string id, PeiXiuUse state)
    {
        var choices = Options(frame, id, state).ToArray();
        if (choices.Length <= 1) return SkillProgramStepOutcome.Continue;
        var skill = content.Skill(id);
        var text = state.Materials.Count == 0 ? skill.Description :
            id == Guangling ? "选择第二张牌，将两张牌当【五谷丰登】使用。" : "选择【杀】的目标。";
        frames.ReplaceTop(frame with { MapUse = state });
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, text, choices.SelectMany(c => c.Cards).ToArray(),
            choices.SelectMany(c => c.Targets).ToArray(), frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(id, skill.Name, skill.Name, skill.Description)
        }, players.At(frame.OwnerSeat).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    public PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame)
    {
        var owner = players.At(frame.OwnerSeat);
        var pass = prompt.Choices.Single(c => c.Parameters["program-action"] == Pass);
        if (frame.MapReward?.SkillId == Nanfu && owner.Hp <= 1) return pass;
        if (prompt.ValidCardIds.Count > 0)
        {
            var cards = Owned(frame.OwnerSeat).ToDictionary(c => c.Id);
            return prompt.Choices.Where(c => c.Cards.Count == 1)
                .OrderBy(c => CoreNativeAiDecisionsRuntime.GetKeepValue(cards[c.Cards[0]], owner)).First();
        }
        return prompt.Choices.Where(c => c.Targets is [var seat] && !facts.SamePublicTeam(owner, players.At(seat)))
            .OrderBy(c => players.At(c.Targets[0]).Hp).FirstOrDefault() ?? pass;
    }

    [ProgramAnswer(Pick, Select, Pass)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { MapReward.SkillId: { } id,
                MapUse: { Step: PeiXiuUseStep.Choose } state } frame || !Current(frame, id) ||
            prompts.Current is not { IsPrivate: true } prompt || prompt.SkillPrompt?.SkillId != id ||
            prompt.PlayerSeat != frame.OwnerSeat ||
            Options(frame, id, state).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            !choice.Cards.SequenceEqual(supplied.Cards) || !choice.Targets.SequenceEqual(supplied.Targets) ||
            !choice.Parameters.SequenceEqual(supplied.Parameters))
            throw new InvalidOperationException("An offered map card requires its original materials and legal target.");
        prompts.Clear();
        if (choice.Parameters["program-action"] == Pass)
        {
            Complete(frame);
            return;
        }
        state = state with { Materials = [.. state.Materials, .. choice.Cards], Targets = choice.Targets };
        if (state.Materials.Count == 1 && choice.Cards.Count > 0)
        {
            if (Offer(frame, id, state) != SkillProgramStepOutcome.AwaitChoice)
                throw new InvalidOperationException("The selected material lost its second choice.");
            return;
        }
        if (id == Bingzhou)
        {
            frames.ReplaceTop(frame = frame with { SelectedTargetSeats = state.Targets,
                MapUse = state with { Step = PeiXiuUseStep.Duel } });
            duels.Begin(frame, new(frame.SkillId, frame.TriggerId!, frame.OwnerSeat, frame.SkillInstanceId), state.Targets);
            return;
        }
        if (id == Nanfu)
        {
            frames.ReplaceTop(frame with { MapUse = state with { Step = PeiXiuUseStep.LoseHp } });
            if (host.CreateProgramSkillHost().LoseHp(frame.Id, frame.SkillId, frame.OwnerSeat, 1) ==
                SkillProgramStepOutcome.Continue) Resume(frame.Id);
            return;
        }
        var owned = Owned(frame.OwnerSeat).ToDictionary(c => c.Id);
        var cards = state.Materials.Select(i => owned[i]).ToArray();
        if (id == Guangling)
            state = state with { Targets = Grains(frame, cards[0], cards[1])!.TargetSeats };
        frames.ReplaceTop(frame with { MapUse = state with { Step = PeiXiuUseStep.Declare } });
        if (id == Liangzhou)
        {
            slashes.ResolveSlashCore(players.At(frame.OwnerSeat), players.At(state.Targets.Single()), cards.Single(),
                CardKind.Slash, frame.OwnerSeat, countsTowardSlashLimit: false, conversionSource: Source(frame));
            return;
        }
        var useId = uses.BeginCardUse(cards[0], frame.OwnerSeat, state.Targets, CardKind.FiveGrains,
            physicalCardIds: state.Materials, conversionSource: Source(frame));
        atomic.MoveProgramCardsFromMultipleSources(state.Materials, CardLocation.Processing, CardMoveReasons.Use,
            destinationForCard: (c, from) => costs.NormalizeProgramViewAsCostDestination(c, from,
                CardLocation.Processing, CardMoveReasons.Use), disclosure: CardMovementDisclosure.FaceUp);
        events.AdvanceFact(new ProgramViewAsConvertedEvent(useId, id, "reward", frame.OwnerSeat,
            state.Materials, CardKind.FiveGrains, true, state.Targets));
        nullification.BeginJizhiOrNullificationWindow(useId, cards[0], frame.OwnerSeat, state.Targets,
            LegalActionKind.FiveGrains, playedCardKind: CardKind.FiveGrains);
    }

    // The issuing instruction survives the HP payment and any dying/rescue children.
    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long frameId)
    {
        if (frames.Top is ProgramSkillFrame { MapUse.Step: PeiXiuUseStep.Duel } duel && duel.Id == frameId)
        {
            if (!Current(duel, Bingzhou) || duels.TakeResult(duel)?.SourceSeat != duel.OwnerSeat)
                throw new InvalidOperationException("Bingzhou lost the native Duel result.");
            Complete(frames.ActiveProgram(frameId));
            return true;
        }
        if (frames.Top is not ProgramSkillFrame { MapReward.SkillId: Nanfu, MapUse: { } state } frame ||
            frame.Id != frameId) return false;
        if (!Current(frame, Nanfu) || state.Targets is not [var target] ||
            state.Step is not (PeiXiuUseStep.LoseHp or PeiXiuUseStep.VirtualSlash))
            throw new InvalidOperationException("Nanfu lost its accepted cost or target.");
        if (frame.AttackAttempt != null || children.Begin(frameId, PostEventContinuation.Program)) return true;
        frame = frames.ActiveProgram(frameId);
        if (state.Step == PeiXiuUseStep.LoseHp && players.At(frame.OwnerSeat).IsAlive && outcome._winner == Winner.None &&
            phase.ProgramVirtualSlashTargets(Source(frame)).Contains(target))
        {
            frames.ReplaceTop(frame = frame with { SelectedTargetSeats = state.Targets,
                MapUse = state with { Step = PeiXiuUseStep.VirtualSlash } });
            if (phase.BeginProgramVirtualSlash(frame, state.Targets) != SkillProgramStepOutcome.Continue) return true;
        }
        Complete(frame);
        return true;
    }

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, Order)]
    internal void Bind(CardUseDeclaredEvent declaration)
    {
        if (frames.ParentOf(declaration.ResolutionId) is not ProgramSkillFrame { MapReward.SkillId: { } id,
                MapUse: { Step: PeiXiuUseStep.Declare } state } frame) return;
        if (frames.Top is not CardUseFrame { Action: { Type: CardActionType.Use } action } use ||
            use.Id != declaration.ResolutionId || !Current(frame, id) || action.ConversionChain is not [var source] ||
            source != Source(frame) || action.ActorSeat != frame.OwnerSeat || action.ProviderSeat != frame.OwnerSeat ||
            !action.PhysicalCards.Select(c => c.CardId).SequenceEqual(state.Materials) ||
            !action.EffectiveDesignatedTargetSeats.SequenceEqual(state.Targets))
            throw new InvalidOperationException("The map skill lost its accepted use, actor or materials.");
        frames.Replace(frame.Id, frame with { MapUse = state with { Step = PeiXiuUseStep.Resolving,
            UseId = use.Id, ActionId = action.ActionId } });
        frames.ReplaceTop(use with { MapUseParent = frame.Id });
    }

    // The two materials can come from different zones. Their single payment
    // completes its movement observers before the first counterspell window.
    [ProgramCardUsePayment(ProgramCardUsePaymentStage.CaptureMovement, Order)]
    internal void CapturePayment(CardMovementBatchContext batch)
    {
        if (frames.Top is not CardUseFrame { MapUseParent: not null, CardKind: CardKind.FiveGrains } use ||
            !MatchesPayment(use, batch)) return;
        if (use.PaymentMovementReceipt != null) throw new InvalidOperationException("Guangling was already paid.");
        frames.ReplaceTop(use with { PaymentMovementReceipt = new(use.Id, use.Action!.ActionId,
            batch.Movements[0].Sequence - 1, batch.Movements[^1].Sequence) { Batch = batch } });
    }

    private bool MatchesPayment(CardUseFrame use, CardMovementBatchContext batch) =>
        use.MapUseParent is { } parent && frames.Find(parent) is ProgramSkillFrame
            { MapReward.SkillId: Guangling, MapUse: { Step: PeiXiuUseStep.Resolving } state } &&
        state.UseId == use.Id && batch.ParentFrameId == use.Id && batch.ParentBatchId == null &&
        use.Action is { PhysicalCards.Count: 2 } action && action.ActionId == state.ActionId &&
        batch.Movements.Count == 2 && batch.Movements.Select(m => m.CardId).Distinct().Count() == 2 &&
        batch.Movements.All(m => m.Reason == CardMoveReasons.Use && action.PhysicalCards.Any(c =>
            c.CardId == m.CardId && c.CardKind == m.CardKind && c.From == m.From));

    [ProgramCardUsePayment(ProgramCardUsePaymentStage.MatchBatch, Order)]
    internal bool OwnsPayment(CardUseFrame use, CardMovementBatchContext batch) =>
        use.MapUseParent != null && RuntimeSkills.RuntimeRules_Core_CardUsePayments.CardUsePaymentBatchMatchesReceipt(use, batch) &&
        MatchesPayment(use, batch);

    [ProgramCardUsePayment(ProgramCardUsePaymentStage.LeadingTail, Order)]
    [ProgramCardUsePayment(ProgramCardUsePaymentStage.HpObserverTail, Order)]
    internal bool HasPaymentTail(CardUseFrame use, RecoveryPaidCardUseContinuation continuation) =>
        use.MapUseParent != null && use.PaymentMovementReceipt is { } receipt &&
        continuation is { Kind: RecoveryPaidCardUseKind.Trick, ActionKind: LegalActionKind.FiveGrains,
            PlayedCardKind: CardKind.FiveGrains, TargetSeats: { } targets } &&
        continuation.SourceSeat == use.SourceSeat && continuation.CardId == use.CardId &&
        targets.SequenceEqual(use.TargetSeats) && OwnsPayment(use, receipt.Batch);

    [NativeUseValidation(Order)]
    internal void Validate(CardUseFrame use)
    {
        if (use.MapUseParent is not { } parent) return;
        if (use.Step != ResolutionFrameStep.Completed || frames.ParentOf(use.Id) is not ProgramSkillFrame
                { MapUse: { Step: PeiXiuUseStep.Resolving } state } frame || frame.Id != parent ||
            use.Id != state.UseId || use.Action?.ActionId != state.ActionId)
            throw new InvalidOperationException("The completed map use lost its issuing instruction.");
    }

    [NativeUseReturn(Order)]
    internal bool ReturnUse(CardUseFrame use)
    {
        if (use.MapUseParent is not { } parent) return false;
        if (frames.Top is not ProgramSkillFrame { MapUse: { Step: PeiXiuUseStep.Resolving } state } frame ||
            frame.Id != parent || state.UseId != use.Id || state.ActionId != use.Action?.ActionId)
            throw new InvalidOperationException("A map use cannot return to another program.");
        if (use.CardAttack is { Active: true })
            frames.ReplaceTop(frame with { MapUse = state with { Step = PeiXiuUseStep.Cleanup } });
        else Complete(frame);
        return true;
    }

    [NativeAttackReturn(NativeAttackReturnPhase.AfterCleanup, Order)]
    internal bool ReturnAttack(GameEngine.AttackCompletionReceipt completion)
    {
        if (frames.Top is not ProgramSkillFrame { MapUse: { Step: PeiXiuUseStep.Cleanup } state } frame ||
            state.UseId != completion.ResolutionId) return false;
        Complete(frame);
        return true;
    }

    private void Complete(ProgramSkillFrame frame)
    {
        frames.ReplaceTop(frame with { MapUse = null });
        frames.AdvanceProgram(frame.Id);
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    internal bool Drain(ProgramSkillFrame frame) => frame.MapUse is { Step: not PeiXiuUseStep.Choose };
}
