using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class RequestOrderedGiftsDescriptor : ProgramOwnerChoiceDescriptor<RequestOrderedGiftsDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.RequestOrderedGifts;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.ChooseOption,
        static (_, context) => context.PublicControlValue(4));
    public override ProgramFactRequirements FactRequirements => new(Activated:
        ProgramTrackedFact.ActualPlayPhase | ProgramTrackedFact.NativeGive);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new SelectTargetSet(1, 16), new CreateNumberBinding("gifts")];
    internal static IReadOnlyList<SkillStateBoundarySpec> Expiry =>
        [new(SkillStateBoundaryEvent.PhaseEnded, SkillStateSubject.Owner, Phase: ActualDiscardRecoveryPhaseKind.Play),
         new(SkillStateBoundaryEvent.TurnCleanup, SkillStateSubject.TurnOwner, SkillStateBoundaryTiming.Before)];
    public override IReadOnlyList<SkillStateBoundarySpec> LifetimeBoundaries(SkillProgramEffect effect) => Expiry;
}

internal enum XuezhaoStep { Select, Ask, Give, Draw }
internal sealed record XuezhaoRound(ActualDiscardRecoveryPhaseKey Phase, int Limit, XuezhaoStep Step,
    int Index = 0, int Gifts = 0, bool Delivered = false);

public sealed partial record ProgramSkillFrame
{
    internal XuezhaoRound? Xuezhao { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Xuezhao(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts, IProgramContentQueries content,
    IMatchParticipantStateAccess players, IProgramBoundCardFacts cards, IProgramBoundCardMovementOperations moves,
    INativeGivenCardOperations given, IProgramOperationDraws draws, IProgramChildWindows children,
    IAppliedResponseRules responses, IActualDiscardRecoveryPhaseQueries phases, IKernelSkillRuntimeStateAccess state,
    ICoreMatchOutcomeWinnerAccess outcome)
    : IProgramFrameOperation<RequestOrderedGiftsDescriptor>
{
    private const string Skill = "card:xuezhao", Action = "xuezhao", Bonus = "slash-bonus";
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.RequestOrderedGifts;
    private const int Order = 928700;
    private static CardMoveReason Reward => new("skill-program.card:xuezhao.draw");

    [ProgramCatalogValidation(Order)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Activations.Any(a => a.Effects.Any(e => e.Op == Op)) &&
            !program.Triggers.Any(t => t.Effects.Any(e => e.Op == Op))) return;
        if (program.Id != Skill || program.Triggers.Count != 0 || program.Activations is not [
            { Id: "edict", SourceZones: [CardZoneKind.Hand], MinCards: 1, MaxCards: 1, MinTargets: 0, MaxTargets: 0,
              UsesPerPhase: 1, UsesPerTurn: null, UsesPerGame: null, Condition.Kind: SkillProgramConditionKind.Always,
              Effects: [
                { Op: SkillProgramEffectOp.DiscardSelected, Target: SkillProgramEffectTarget.Owner, Amount: 1,
                  Condition.Kind: SkillProgramConditionKind.Always },
                { Op: Op },
                { Op: SkillProgramEffectOp.Draw, Target: SkillProgramEffectTarget.Owner, AwaitMovementTriggers: true,
                  TargetReference: null, ReplacementSuits.Count: 0, FromBottom: false,
                  Condition: { Kind: SkillProgramConditionKind.Expression, Expression: { Op: "==", Args:
                    [{ Op: "number", Name: "gifts" }, { Op: "int", Literal: 0 }] } },
                  AmountExpression: { Op: "max", Args: [{ Op: "int", Literal: 0 },
                    { Op: "-", Args: [{ Op: "maxHp", Args: [{ Op: "owner" }] },
                                      { Op: "handCount", Args: [{ Op: "owner" }] }] }] } }
              ] }])
            throw new InvalidOperationException($"{path}: Xuezhao requires one hand discard, an ordered request and a refill only if all declined.");
    }

    [ProgramActivationLegality(ProgramActivationLegalityPhase.BeforeCardCount, Order, Op)]
    internal bool CanAsk(CharacterState owner) => owner.IsAlive && cards.HasHpValue(owner.Seat) && cards.MaxHp(owner.Seat) > 0 &&
        players.Players.Any(p => p.Seat != owner.Seat && p.IsAlive);

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (!Current(frame) || frame.Xuezhao is not null || frame.SelectedTargetSeats.Count != 0 ||
            phases.Current() is not { Kind: ActualDiscardRecoveryPhaseKind.Play } phase || phase.ActorSeat != frame.OwnerSeat)
            throw new InvalidOperationException("Xuezhao lost the paid Play activation.");
        if (!CanAsk(players.At(frame.OwnerSeat)))
        {
            frames.ReplaceTop(ProgramExpressionCapturedNumbers.Bind(frame, "gifts", 0));
            return SkillProgramStepOutcome.Continue;
        }
        Offer(frame, new(phase, cards.MaxHp(frame.OwnerSeat), XuezhaoStep.Select));
        return SkillProgramStepOutcome.AwaitChoice;
    }

    private bool Current(ProgramSkillFrame frame) =>
        frame is { SkillId: Skill, ActivationId: "edict", InstructionIndex: 2, SelectedCardIds.Count: 1 } &&
        frame.Id == frames.Top?.Id && frame.GameplayHash == content.Skill(Skill).Program!.GameplayHash &&
        (frame.Xuezhao is not { } round || round.Phase == phases.Current() && round.Phase.ActorSeat == frame.OwnerSeat &&
            round.Limit > 0 && frame.SelectedTargetSeats.Count <= round.Limit &&
            frame.SelectedTargetSeats.Distinct().Count() == frame.SelectedTargetSeats.Count &&
            frame.SelectedTargetSeats.All(seat => cards.IsValidSeat(seat) && seat != frame.OwnerSeat) &&
            round.Gifts >= 0 && round.Gifts <= round.Index &&
            (round.Step == XuezhaoStep.Select ? round.Index == 0 : (uint)round.Index < frame.SelectedTargetSeats.Count));

    private static int Chooser(ProgramSkillFrame frame, XuezhaoRound round) =>
        round.Step == XuezhaoStep.Select ? frame.OwnerSeat : frame.SelectedTargetSeats[round.Index];

    private IEnumerable<int> Remaining(ProgramSkillFrame frame) => players.Players
        .Where(p => p.IsAlive && p.Seat != frame.OwnerSeat && !frame.SelectedTargetSeats.Contains(p.Seat)).Select(p => p.Seat);

    private IEnumerable<Card> Materials(int giver) => cards.Hand(giver).Concat(cards.Equipment(giver));

    private PromptChoice[] Options(ProgramSkillFrame frame, XuezhaoRound round)
    {
        var chooser = Chooser(frame, round);
        PromptChoice Choice(string label, int? seat = null, int? card = null) =>
            new(new(FormattableString.Invariant($"{Action}.{frame.Id}.{round.Step}.{frame.SelectedTargetSeats.Count}.{chooser}.{seat}.{card}")),
                label, card.HasValue ? [card.Value] : [], seat.HasValue ? [seat.Value] : [],
                new Dictionary<string, string> { ["program-action"] = Action });
        if (round.Step == XuezhaoStep.Select)
        {
            var options = Remaining(frame).Select(s => Choice($"选择{cards.Name(s)}", seat: s)).ToList();
            if (frame.SelectedTargetSeats.Count > 0) options.Add(Choice("按已选顺序发出血诏"));
            return options.ToArray();
        }
        return Materials(chooser).Select(c => Choice($"交给{cards.Name(frame.OwnerSeat)}"
            + $"【{CoreGameEnginePublicPersistentPilesRuntime.PublicPileCardLabel(c)}】", card: c.Id))
            .Append(Choice("不交牌，本阶段不能响应其使用的牌")).ToArray();
    }

    private void Offer(ProgramSkillFrame frame, XuezhaoRound round)
    {
        frames.ReplaceTop(frame = frame with { Xuezhao = round });
        var chooser = Chooser(frame, round);
        var choices = Options(frame, round);
        var skill = content.Skill(Skill);
        var message = round.Step == XuezhaoStep.Select
            ? $"依次选择至多{round.Limit}名其他角色。已选{frame.SelectedTargetSeats.Count}名。"
            : $"是否交给{cards.Name(frame.OwnerSeat)}一张牌并摸一张牌？";
        prompts.Set(new(DecisionKind.ProgramTrigger, chooser, message, choices.SelectMany(c => c.Cards).ToArray(),
            choices.SelectMany(c => c.Targets).ToArray(), frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(Skill, skill.Name, skill.Name, message)
        }, cards.IsHuman(chooser));
    }

    [ProgramAiChoice(Op)]
    internal PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame)
    {
        if (frame.Xuezhao?.Step == XuezhaoStep.Select)
            return prompt.Choices.Where(c => c.Targets.Count == 1).OrderBy(c => cards.Hand(c.Targets[0]).Count).First();
        var hand = cards.Hand(prompt.PlayerSeat);
        var cheapest = hand.MinBy(c => CoreNativeAiDecisionsRuntime.GetKeepValue(c, players.At(prompt.PlayerSeat)));
        return cheapest is not null && hand.Count > 1 && cheapest.Kind is not (CardKind.Peach or CardKind.Dodge)
            ? prompt.Choices.Single(c => c.Cards.Contains(cheapest.Id)) : prompt.Choices.Single(c => c.Cards.Count == 0);
    }

    [ProgramAnswer(Action)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { Xuezhao: { Step: XuezhaoStep.Select or XuezhaoStep.Ask } round,
                PendingMovementContinuation: null, NativeDraw: null } frame || !Current(frame) ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Skill } prompt ||
            prompt.PlayerSeat != Chooser(frame, round) || !players.At(prompt.PlayerSeat).IsAlive ||
            Options(frame, round).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            !CoreGameEngineAssistedPhysicalCardsRuntime.AssistedChoicesEqual([choice], [supplied]))
            throw new InvalidOperationException("Xuezhao requires the current chooser's legal card or target.");
        prompts.Clear();
        if (round.Step == XuezhaoStep.Select)
        {
            if (choice.Targets is [var seat])
            {
                frame = frame with { SelectedTargetSeats = Array.AsReadOnly(frame.SelectedTargetSeats.Append(seat).ToArray()) };
                frames.ReplaceTop(frame);
                if (frame.SelectedTargetSeats.Count < round.Limit && Remaining(frame).Any())
                {
                    Offer(frame, round);
                    return;
                }
            }
            AskNext(frame, round with { Step = XuezhaoStep.Ask });
        }
        else if (choice.Cards is [var id]) Give(frame, round, id);
        else
        {
            Refuse(frame, round);
            AskNext(frame, round with { Index = round.Index + 1 });
        }
    }

    private void AskNext(ProgramSkillFrame frame, XuezhaoRound round)
    {
        while (round.Index < frame.SelectedTargetSeats.Count && players.At(frame.OwnerSeat).IsAlive && outcome._winner == Winner.None)
        {
            var seat = Chooser(frame, round);
            if (players.At(seat).IsAlive)
            {
                if (Materials(seat).Any())
                {
                    Offer(frame, round);
                    return;
                }
                Refuse(frame, round);
            }
            round = round with { Index = round.Index + 1 };
        }
        frames.ReplaceTop(ProgramExpressionCapturedNumbers.Bind(frame with { Xuezhao = null }, "gifts", round.Gifts));
        frames.AdvanceProgram(frame.Id);
    }

    private void Refuse(ProgramSkillFrame frame, XuezhaoRound round)
    {
        var seat = Chooser(frame, round);
        responses.Grant(frame, Skill, frame.OwnerSeat, seat,
            new(new(forbid: true, targetSeat: seat, actorSeat: frame.OwnerSeat, audience: ResponseRuleAudience.All),
                new(ResponseRelationMatchKind.Any), AppliedResponseCaptureKind.NativeUse |
                AppliedResponseCaptureKind.ActionlessNativeUse | AppliedResponseCaptureKind.Counterspell,
                until: RequestOrderedGiftsDescriptor.Expiry), round.Index);
    }

    private void Give(ProgramSkillFrame frame, XuezhaoRound round, int id)
    {
        var giver = Chooser(frame, round);
        var hand = CardLocation.Hand(frame.OwnerSeat);
        frames.ReplaceTop(frame with { Xuezhao = round with { Step = XuezhaoStep.Give },
            PendingMovementContinuation = new(giver, 0, null) });
        var complete = given.CompletionRecords(frame.Id, giver, frame.OwnerSeat, [id], moves.Sequence, (_, actual) =>
        {
            var active = frames.ActiveProgram(frame.Id);
            frames.ReplaceTop(active with { Xuezhao = active.Xuezhao! with
                { Delivered = actual.Any(m => m.CardId == id && m.To == hand) } });
        });
        moves.MoveMultipleSources([id], hand, new("skill-program.card:xuezhao.give"), CardMovementDisclosure.FaceDown, complete);
        Resume(frame.Id);
    }

    [ProgramNativeDrawReturn(Op)]
    internal void Drawn(ProgramSkillFrame supplied, NativeDrawOutcome result)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (!Current(frame) || frame.Xuezhao is not { Step: XuezhaoStep.Draw, Delivered: true } round ||
            result.RecipientSeat != Chooser(frame, round) || result.RequestedCount != 1 || frame.NativeDraw is not null ||
            NativeDrawProducerRuntime.CompletedOperationDraw(frame, frame.InstructionIndex, Op, Reward) != result)
            throw new InvalidOperationException("Xuezhao lost the accepted giver's draw.");
        frames.ReplaceTop(frame with { PendingMovementContinuation = new(result.RecipientSeat, 0, null) });
        Resume(frame.Id);
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long id)
    {
        if (frames.Top is not ProgramSkillFrame { Xuezhao: { } round, PendingMovementContinuation: { } pending } frame ||
            frame.Id != id) return false;
        if (!Current(frame) || round.Step is not (XuezhaoStep.Give or XuezhaoStep.Draw) ||
            pending.SubjectSeat != Chooser(frame, round))
            throw new InvalidOperationException("Xuezhao lost the current giver's movement return.");
        if (children.Begin(id, PostEventContinuation.AwaitedProgramMovement)) return true;
        frames.ReplaceTop(frame = frames.ActiveProgram(id) with { PendingMovementContinuation = null });
        if (round.Delivered)
        {
            if (round.Step == XuezhaoStep.Give && outcome._winner == Winner.None &&
                players.At(pending.SubjectSeat).IsAlive && players.At(frame.OwnerSeat).IsAlive)
            {
                frames.ReplaceTop(frame = frame with { Xuezhao = round with { Step = XuezhaoStep.Draw } });
                draws.BeginOperationProgramDraw(frame, pending.SubjectSeat, 1, Reward);
                return true;
            }
            // One phase receipt per delivery. Replacement of the draw does not undo the gift.
            if (!state._skillRuntimeState.TryConsumeUsage(frame.OwnerSeat, Skill, Bonus, SkillUsageScope.Phase, round.Limit))
                throw new InvalidOperationException("Xuezhao cannot award more uses than the committed limit.");
        }
        else Refuse(frame, round);
        AskNext(frame, round with { Step = XuezhaoStep.Ask, Index = round.Index + 1,
            Gifts = round.Gifts + (round.Delivered ? 1 : 0), Delivered = false });
        return true;
    }

    [ProgramPipelineHook(ProgramPipelinePhase.AppendNumericRuleContributions, Order)]
    internal void SlashBonus(int seat, SkillRuleQuery query, List<RuleQueryContribution> contributions)
    {
        if (query != SkillRuleQuery.SlashLimit || phases.Current() is not { Kind: ActualDiscardRecoveryPhaseKind.Play } phase ||
            phase.ActorSeat != seat) return;
        var count = state._skillRuntimeState.GetUsage(seat, Skill, Bonus, SkillUsageScope.Phase);
        if (count > 0) CoreGameEngineRuleQueriesRuntime.AddFiniteContribution(contributions, $"issued:{seat}:{Skill}:{Bonus}", count);
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, Order)]
    internal bool Returned(ProgramSkillFrame frame) => frame.Xuezhao is not null && Resume(frame.Id);

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    internal bool KeepIssued(ProgramSkillFrame frame) => frame.SkillId == Skill && frame.ActivationId == "edict" &&
        frame.InstructionIndex >= 1 && frame.GameplayHash == content.Skill(Skill).Program!.GameplayHash;

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    internal bool Drain(ProgramSkillFrame frame) => frame.Xuezhao is not null && frame.PendingMovementContinuation is not null;
}
