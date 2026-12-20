using System.Text.Json.Serialization;
using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

public enum KuangjiStage { SelectCard, Payment, SelectTarget, Slash, Recovery, RewardDraw, DrawChildren, HpLoss }

[JsonDerivedType(typeof(KuangjiFrame), "card-shi-kuangji")]
public abstract partial record ResolutionFrame;

public sealed record KuangjiFrame(long Id, CardConversionSource Source, int HolderSeat, int PlayPhaseInstanceId,
    KuangjiStage Stage = KuangjiStage.SelectCard, ResolutionFrameStep Step = ResolutionFrameStep.AwaitingResponse)
    : ResolutionFrame(Id, ResolutionFrameKind.CardShiKuangji, Step), INativeMovementSettlementFrame,
      INativeRuleRecoveryFrame, INativeRuleHpLossFrame
{
    [JsonIgnore] public long ParentFrameId => 0;
    public bool PaymentCommitted { get; init; }
    public long? SlashUseId { get; init; }
    public bool? SlashCausedDamage { get; init; }
}

public sealed partial record CardUseFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? KuangjiProducerFrameId { get; init; }
}

public sealed record KuangjiPaidEvent(int OwnerSeat, int HolderSeat, int PlayPhaseInstanceId) : IGameEvent;

[ProgramRuntimeModule]
[ProgramPassiveFactRequirements(Skill, ProgramTrackedFact.NativeLogicalDiscard)]
internal sealed class KuangjiRuntime(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramTurnQueries turn, IProgramPhaseQueries phase, ICoreGameEngineCardUseDebitsCardUseDebitPhaseInstanceIdAccess phaseId,
    ICoreMatchOutcomeWinnerAccess outcome, IMatchParticipantStateAccess participants, CoreGameEngineNationalSkillsEntries skills,
    ICardZoneQueries zones, IProgramCardSnapshotQueries snapshots, IOwnedCardMoveQueries moveRules,
    INativeLogicalDiscardOperations discard,
    IProgramMovementWindows movement, IMatchRandomSource random, IProgramRuntimeEvents events,
    IProgramEventHistoryQueries history, IKernelAcceptAndRejectOperations commands, CoreNativePromptBoundaryEntries promptBoundary,
    IKernelRuleProgressionOperations progression, IKernelAdvanceToHumanBoundaryOperations boundary,
    ICoreMatchDefinitionOptionsAccess options, CoreNativeTargetLegalityEntries targetRules, CoreNativeCardUseEntries uses,
    CoreGameEngineDirectedCardPolicyQueriesEntries targetPolicies,
    IKernelCardAttackAndFactionRequestHandlesFactory attackFactory, CoreActiveNativeAttackQueriesEntries activeAttack,
    DeferredRuntime<CoreGameEngineAlcoholSlashSuppressionsRuntime> alcohol, CoreNativeOwnedCardQueriesEntries nativeOwned,
    CoreNativeAiDecisionsEntries ai, CoreGameEngineCardUseLifecycleEntries lifecycle,
    CoreGameEngineCardUseDebitsEntries debits, DeferredRuntime<CoreProgramCardUsePaymentsRuntime> usePayments,
    CoreGameEngineCardConversionsEntries conversions,
    CoreGameEngineCardActionsEntries cardActions, CoreNativeSlashUseEntries slash,
    INativeRuleRecovery recovery, INativeRuleHpLoss hpLoss, IPhysicalCardDrawOperations draw,
    INativeDrawAttemptRuntime drawAttempts)
{
    private const string Skill = "card:shi-kuangji";
    private const string Binding = "discard-and-slash";
    private const string AnswerKey = "card-shi-kuangji";
    private const int Order = 82200;

    [ProgramActionSource(ProgramActionSourcePhase.Cardless, Order)]
    internal IEnumerable<LegalAction> Actions(CharacterState actor)
    {
        if (Source(actor) is not { } source || SlashTargets(source).Count == 0)
            yield break;
        var holders = participants.Players.Where(player => CanPay(source, player.Seat)).Select(player => player.Seat).ToArray();
        if (holders.Length == 0)
            yield break;
        yield return new(LegalActionKind.UseProgramSkill, null, null, "狂戟：弃置一名角色的一张牌，然后使用无距离限制的【杀】",
            MinTargetCount: 1, MaxTargetCount: 1)
        {
            ProgramSkillId = Skill, ProgramActivationId = Binding, SelectableTargetSeats = Array.AsReadOnly(holders)
        };
    }

    [ProgramActionHandler(ProgramActionHandlerKind.Submit, Order)]
    internal bool Submit(UseProgramSkillCommand command, out CommandResult result)
    {
        result = default!;
        if (command.SkillId != Skill || command.ActivationId != Binding)
            return false;
        if (promptBoundary.ValidateHumanPrompt(command.ActorSeat, DecisionKind.PlayCard, command.PromptId,
                CommandErrorCode.IllegalAction) is { } error)
        {
            result = commands.Reject(error.Code, error.Message);
            return true;
        }

        var actor = participants.At(command.ActorSeat);
        var action = Actions(actor).SingleOrDefault();
        if (action is null || command.SkillOwnerSeat is not null || !MatchesSelection(action, command.CardIds, command.TargetSeats))
        {
            result = commands.Reject(CommandErrorCode.IllegalAction, "狂戟需要选择一名本出牌阶段仍有合法弃牌的角色。");
            return true;
        }

        result = commands.Accept(() =>
        {
            prompts.Clear();
            Execute(actor, action, command.CardIds, command.TargetSeats);
            progression.AdvanceRulesAndPublishState();
            if (options._options.AdvanceAfterHumanCommands)
                boundary.AdvanceToHumanBoundary();
        });
        return true;
    }

    [ProgramActionHandler(ProgramActionHandlerKind.Execute, Order)]
    internal bool Execute(CharacterState actor, LegalAction action, IReadOnlyList<int> cards, IReadOnlyList<int> targets)
    {
        if (action.ProgramSkillId != Skill || action.ProgramActivationId != Binding)
            return false;
        if (Source(actor) is not { } source || !MatchesSelection(action, cards, targets) ||
            !CanPay(source, targets[0]) || SlashTargets(source).Count == 0)
            throw new InvalidOperationException("狂戟需要本阶段可弃牌的角色和合法的杀目标。");

        var frame = new KuangjiFrame(frames.NextId(), source, targets[0], phaseId._cardUseDebitPhaseInstanceId);
        frames.Push(frame);
        Offer(frame);
        return true;
    }

    private static bool MatchesSelection(LegalAction action, IReadOnlyList<int> cards, IReadOnlyList<int> targets) =>
        cards.Count == 0 && targets is [var holder] && action.SelectableTargetSeats.Contains(holder);

    private CardConversionSource? Source(CharacterState actor) =>
        actor.IsAlive && outcome._winner == Winner.None && phase.Phase == TurnPhase.Play && turn.CurrentSeat == actor.Seat &&
        skills.HasRuntimeSkill(actor, Skill)
            ? new(Skill, Binding, actor.Seat, skills.GetRuntimeSkillInstanceId(actor, Skill)) : null;

    private bool CanPay(CardConversionSource source, int holder) =>
        participants.At(holder).IsAlive && !history.Read<KuangjiPaidEvent>().Any(paid => paid.OwnerSeat == source.OwnerSeat &&
            paid.HolderSeat == holder && paid.PlayPhaseInstanceId == phaseId._cardUseDebitPhaseInstanceId) &&
        PaymentCards(source.OwnerSeat, holder).Any();

    private IEnumerable<(CardLocation From, Card Card)> PaymentCards(int actor, int holder)
    {
        CardLocation[] locations = [CardLocation.Hand(holder), CardLocation.Equipment(holder), CardLocation.Judgment(holder)];
        foreach (var location in locations)
            foreach (var card in zones.CardsAt(location))
                if (!moveRules.IsForeignEquipmentDiscardPrevented(actor, card, location, OwnedCardMoveIntent.Discard))
                    yield return (location, card);
    }

    private IReadOnlyList<int> SlashTargets(CardConversionSource source) =>
        targetRules.GetVirtualSlashTargetSeats(participants.At(source.OwnerSeat), participants.Players, CardKind.Slash,
            physicalSuit: Suit.None, effectiveRank: 0, physicalCardIds: [], ignoreDistance: true,
            conversionSource: source, countsTowardLimit: true);

    private PromptChoice Choice(KuangjiFrame frame, string key, string label, IReadOnlyList<int> cards, int seat) =>
        new(new ChoiceId($"{AnswerKey}.{frame.Id}.{key}"), label, cards, [seat],
            new Dictionary<string, string> { ["program-action"] = AnswerKey });

    private IReadOnlyList<PromptChoice> Choices(KuangjiFrame frame)
    {
        if (frame.Stage == KuangjiStage.SelectTarget)
            return SlashTargets(frame.Source).Select(seat => Choice(frame, $"slash-{seat}",
                $"对{participants.At(seat).Name}使用【杀】", [], seat)).ToArray();
        var choices = new List<PromptChoice>();
        var hiddenHand = false;
        foreach (var (from, card) in PaymentCards(frame.Source.OwnerSeat, frame.HolderSeat))
        {
            if (from.Zone == CardZoneKind.Hand && frame.HolderSeat != frame.Source.OwnerSeat)
            {
                if (!hiddenHand)
                    choices.Add(Choice(frame, "hidden-hand", "弃置一张手牌", [], frame.HolderSeat));
                hiddenHand = true;
            }
            else
            {
                var name = from.Zone switch
                {
                    CardZoneKind.Equipment => snapshots.EquipmentSnapshot(card, frame.Source.OwnerSeat, revealAll: false).DisplayName,
                    CardZoneKind.Judgment => snapshots.JudgmentSnapshot(card).DisplayName,
                    _ => card.DisplayName
                };
                choices.Add(Choice(frame, $"discard-{card.Id}", $"弃置【{name}】", [card.Id], frame.HolderSeat));
            }
        }
        return choices;
    }

    private void Offer(KuangjiFrame frame)
    {
        var choices = Choices(frame);
        if (choices.Count == 0)
        {
            frames.Pop(frame.Id, frame.Kind);
            return;
        }
        var actor = participants.At(frame.Source.OwnerSeat);
        if (!actor.IsHuman)
        {
            Resolve(frame, choices[0]);
            return;
        }
        var title = frame.Stage == KuangjiStage.SelectTarget ? "选择【杀】的目标。" : "选择要弃置的牌。";
        prompts.Set(new(DecisionKind.ProgramTrigger, actor.Seat, title,
            choices.SelectMany(choice => choice.Cards).ToArray(), choices.SelectMany(choice => choice.Targets).Distinct().ToArray(), actor.Seat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(Skill, "狂戟", "狂戟", title)
        }, isHuman: true);
    }

    [ProgramAnswer(AnswerKey)]
    internal void Answer(PromptChoice choice)
    {
        if (frames.Top is not KuangjiFrame { Stage: KuangjiStage.SelectCard or KuangjiStage.SelectTarget } frame ||
            prompts.Current?.PlayerSeat != frame.Source.OwnerSeat ||
            Choices(frame).SingleOrDefault(candidate => candidate.Id == choice.Id) is not { } accepted ||
            !accepted.Cards.SequenceEqual(choice.Cards) || !accepted.Targets.SequenceEqual(choice.Targets))
            throw new InvalidOperationException("狂戟需要当前提示中的合法弃牌或杀目标。");
        prompts.Clear();
        Resolve(frame, accepted);
    }

    private void Resolve(KuangjiFrame frame, PromptChoice choice)
    {
        if (frame.Stage == KuangjiStage.SelectTarget)
        {
            IssueSlash(frame, choice.Targets.Single());
            return;
        }
        if (Source(participants.At(frame.Source.OwnerSeat)) != frame.Source ||
            frame.PlayPhaseInstanceId != phaseId._cardUseDebitPhaseInstanceId || !CanPay(frame.Source, frame.HolderSeat))
            throw new InvalidOperationException("狂戟失去了本阶段的原弃牌对象。");
        var candidates = PaymentCards(frame.Source.OwnerSeat, frame.HolderSeat).ToArray();
        var (from, card) = choice.Cards is [var selected] ? candidates.Single(item => item.Card.Id == selected) :
            ChooseHiddenHand(candidates);
        frames.ReplaceTop(frame = frame with { Stage = KuangjiStage.Payment, Step = ResolutionFrameStep.ResolvingEffect });
        var ownerSeat = frame.Source.OwnerSeat;
        discard.Move(ownerSeat, ownerSeat, card, from, new("skill-program.card:shi-kuangji.cost"),
            beforeFact: paid => RecordPayment(frame.Id, card.Id, from, paid),
            parentFrameId: frame.Id);
        if (frames.Top is KuangjiFrame current && current.Id == frame.Id)
            Continue(current);
    }

    private (CardLocation From, Card Card) ChooseHiddenHand(IEnumerable<(CardLocation From, Card Card)> candidates)
    {
        var hand = candidates.Where(item => item.From.Zone == CardZoneKind.Hand).ToArray();
        return hand[random.Next(hand.Length)];
    }

    private void RecordPayment(long frameId, int cardId, CardLocation from, CardMovementRecord paid)
    {
        if (frames.Find(frameId) is not KuangjiFrame { Stage: KuangjiStage.Payment, PaymentCommitted: false } frame ||
            paid.CardId != cardId || paid.From != from || paid.From == paid.To)
            throw new InvalidOperationException("狂戟需要原弃牌对象实际失去所选实体牌。");
        frames.Replace(frame.Id, frame with { PaymentCommitted = true });
        events.AdvanceFact(new KuangjiPaidEvent(frame.Source.OwnerSeat, frame.HolderSeat, frame.PlayPhaseInstanceId));
    }

    private void IssueSlash(KuangjiFrame frame, int targetSeat)
    {
        var actor = participants.At(frame.Source.OwnerSeat);
        var target = participants.At(targetSeat);
        frames.ReplaceTop(frame = frame with { Stage = KuangjiStage.Slash, Step = ResolutionFrameStep.ResolvingEffect });
        var ignoresArmor = targetPolicies.HasCardArmorBypass(actor, target, CardKind.Slash);
        var card = new Card(0, CardKind.Slash, Suit.None, 0);
        var id = uses.BeginCardUse(card, actor.Seat, [targetSeat], CardKind.Slash, ignoresArmor,
            physicalCardIds: [], conversionSource: frame.Source, standardZeroEntityAttackCompletion: true);
        if (frames.Top is not CardUseFrame { Action: { } action } use || use.Id != id || frames.ParentOf(id)?.Id != frame.Id)
            throw new InvalidOperationException("狂戟的杀失去了原生用牌帧。");
        frames.Replace(frame.Id, frame with { SlashUseId = id });
        frames.ReplaceTop(use with { KuangjiProducerFrameId = frame.Id });
        target = participants.At(use.TargetSeats[0]);
        ignoresArmor = targetPolicies.HasCardArmorBypass(actor, target, CardKind.Slash);
        if (!use.UnlimitedUse && !usePayments.Value.CardUsePayments.ExemptsSlashDebit(ProgramCardUsePaymentStage.SlashCountExemption,
                id, actor.Seat) && !conversions.IgnoresProgramSlashLimit(actor, frame.Source))
            debits.RecordSlashUseDebit(id, actor.Seat);
        var attack = attackFactory.CreateCardAttackHandle(id, actor.Seat, target.Seat, card: null,
            damageAmount: 1 + actor.AlcoholDamageBonus, playedCardKind: CardKind.Slash, ignoresArmor: ignoresArmor,
            conversionSource: frame.Source);
        alcohol.Value.CaptureProgramAlcoholConsumption(id, actor);
        actor.HasAlcoholEffect = false;
        activeAttack.ActiveCardAttack = attack;
        nativeOwned.MarkSlashUsedOrPlayedDuringCurrentPlayPhase(actor.Seat, CardKind.Slash);
        events.AdvanceFact(new CardUsedEvent(0, CardKind.Slash, actor.Seat, target.Seat, IgnoresArmor: ignoresArmor));
        ai.NotifyAiOfSlash(actor, target);
        lifecycle.TryMarkProgramUseCommitted(id);
        if (!cardActions.TryBeginProgramCardWindow(attack, action, SkillProgramTriggerWindow.CardUseCommitted,
                use.TargetSeats, ProgramCardContinuation.CommittedSlash))
            slash.BeginSlashTargetResolution(attack);
    }

    [NativeUseReturn(Order)]
    internal bool ReturnSlash(CardUseFrame use)
    {
        if (use.KuangjiProducerFrameId is not { } producerId)
            return false;
        if (frames.Top is not KuangjiFrame { Stage: KuangjiStage.Slash, SlashCausedDamage: null } frame ||
            frame.Id != producerId || frame.SlashUseId != use.Id || use.Step != ResolutionFrameStep.Completed ||
            use.CardId != 0 || use.PhysicalCardIds is not { Count: 0 } || use.Action?.ConversionChain.Contains(frame.Source) != true)
            throw new InvalidOperationException("狂戟只能从其原生杀取得一次结算结果。");
        frames.ReplaceTop(frame = frame with { SlashCausedDamage = use.CausedDamage });
        if (use.CardAttack is not { Active: true })
            Continue(frame);
        return true;
    }

    [NativeAttackReturn(NativeAttackReturnPhase.AfterCleanup, Order)]
    internal bool ReturnSlashAttack(GameEngine.AttackCompletionReceipt completion)
    {
        if (frames.Top is not KuangjiFrame { Stage: KuangjiStage.Slash, SlashCausedDamage: not null } frame ||
            frame.SlashUseId != completion.ResolutionId)
            return false;
        Continue(frame);
        return true;
    }

    [NativeFrameRoute(typeof(KuangjiFrame), 0)]
    internal void Continue(KuangjiFrame frame)
    {
        var seat = frame.Source.OwnerSeat;
        var canContinue = outcome._winner == Winner.None && participants.At(seat).IsAlive;
        if (!canContinue && frame.Stage != KuangjiStage.RewardDraw)
        {
            frames.Pop(frame.Id, frame.Kind);
            return;
        }
        switch (frame.Stage)
        {
            case KuangjiStage.Payment:
                if (recovery.Drain(frame) || movement.Begin(frame.Id, seat))
                    return;
                if (!frame.PaymentCommitted)
                {
                    frames.Pop(frame.Id, frame.Kind);
                    return;
                }
                frames.ReplaceTop(frame = frame with { Stage = KuangjiStage.SelectTarget, Step = ResolutionFrameStep.AwaitingResponse });
                Offer(frame);
                return;
            case KuangjiStage.Slash when frame.SlashCausedDamage is { } damage:
                if (frame.HolderSeat == seat && damage)
                {
                    frames.ReplaceTop(frame = frame with { Stage = KuangjiStage.Recovery });
                    if (!recovery.Begin(frame, seat, seat, 1))
                        Continue(frame);
                    return;
                }
                frames.ReplaceTop(frame = frame with { Stage = KuangjiStage.HpLoss });
                if (!hpLoss.Begin(frame, seat, 1, Skill))
                    frames.Pop(frame.Id, frame.Kind);
                return;
            case KuangjiStage.Recovery:
                frames.ReplaceTop(frame = frame with
                {
                    Stage = KuangjiStage.RewardDraw,
                    NativeDraw = new(0, 1, null, SkillProgramCardSetVisibility.Private,
                        new("skill-program.card:shi-kuangji.reward"))
                    { Recipients = [seat], ReturnKind = NativeDrawAttemptReturnKind.NativeRule }
                });
                Continue(frame);
                return;
            case KuangjiStage.RewardDraw when frame.NativeDraw is { } paid:
                if (paid.ActiveAttemptId is not null && !paid.AttemptReturned)
                    throw new InvalidOperationException("狂戟需要原生摸牌尝试返回后继续结算。");
                if (canContinue && !paid.AttemptReturned && drawAttempts.TryBegin(frame))
                    return;
                frames.ReplaceTop(frame = frame with { Stage = KuangjiStage.DrawChildren, NativeDraw = null });
                if (canContinue && paid.Replacement is null)
                    draw.DrawCards(participants.At(seat), 1, log: true, paid.Reason, frame.Source);
                if (frames.Top?.Id == frame.Id)
                    Continue(frame);
                return;
            case KuangjiStage.DrawChildren:
                if (movement.Begin(frame.Id, seat))
                    return;
                frames.Pop(frame.Id, frame.Kind);
                return;
            case KuangjiStage.HpLoss:
                frames.Pop(frame.Id, frame.Kind);
                return;
            default:
                throw new InvalidOperationException("狂戟缺少当前提示或原生杀结果。");
        }
    }
}
