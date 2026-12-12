using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

[ProgramSelectionModule(ProgramSelectionStage.OrdinaryTarget, 927900, SkillProgramEffectOp.CompareHandsAlongTable)]
internal sealed class FuhaiNeighbor : IProgramSelectionTargetFilter
{
    public bool Allows(ProgramSelectionContext context, int targetSeat, IProgramSelectionQueries queries)
    {
        var table = queries.Get<IProgramSelectionTargetState>();
        return (table.AdjacentLivingSeat(context.OwnerSeat, 1) == targetSeat ||
                table.AdjacentLivingSeat(context.OwnerSeat, -1) == targetSeat) &&
            queries.Get<IProgramSelectionPhaseLimitState>().PhaseUsage(context.OwnerSeat, context.SkillId,
                Fuhai.Visit(targetSeat)) == 0;
    }
}

internal sealed class CompareHandsAlongTableDescriptor : ProgramOwnerChoiceDescriptor<CompareHandsAlongTableDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.CompareHandsAlongTable;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Reveal,
        static (_, context) => context.PublicControlValue(2));
    public override ProgramFactRequirements FactRequirements => new(Activated:
        ProgramTrackedFact.ActualPhaseEnd | ProgramTrackedFact.NativeLogicalDiscard | ProgramTrackedFact.NativeProgramDiscardSource);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new ReadSelectedTarget(), new ConsumeSelectedCards(1), new CreateNumberBinding("outmatched")];
}

internal enum FuhaiStage { ChooseOwn, ShowOwn, ChoosePeer, ShowPeer, PayOwn, PayPeer, DrawOwn, DrawPeer }
internal sealed record FuhaiCard(CardSnapshot Face, long Entry);
internal sealed record FuhaiRound(ActualDiscardRecoveryPhaseKey Phase, int Step, int Peer, FuhaiStage Stage,
    FuhaiCard? Own = null, FuhaiCard? Other = null, int Reward = 0);
public sealed partial record ProgramSkillFrame
{
    internal FuhaiRound? Fuhai { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Fuhai(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts, IProgramContentQueries content,
    IProgramRuntimeEvents events, IMatchParticipantStateAccess players, IProgramBoundCardFacts cards,
    ICardZoneEntryQueries entries, IProgramCardSnapshotQueries snapshots, IPublicHandRevealWindows reveals,
    CoreGameEngineTableOrderEntries table, IActualDiscardRecoveryPhaseQueries phases, IKernelSkillRuntimeStateAccess state,
    INativeLogicalDiscardOperations discards, IProgramSelectionCardState restrictions, IProgramOperationDraws draws,
    IProgramChildWindows children, ICoreMatchOutcomeWinnerAccess outcome)
    : IProgramFrameOperation<CompareHandsAlongTableDescriptor>
{
    private const string Skill = "card:fuhai", Select = "fuhai-select", Shown = "fuhai-show", Paid = "own-discards";
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.CompareHandsAlongTable;
    internal static string Visit(int seat) => FormattableString.Invariant($"visit-{seat}");

    [ProgramCatalogValidation(927900)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Activations.Any(a => a.Effects.Any(e => e.Op == Op)) &&
            !program.Triggers.Any(t => t.Effects.Any(e => e.Op == Op))) return;
        if (program.Id != Skill || program.Triggers.Count != 0 || program.Activations is not [
            { Id: "show", SourceZones: [CardZoneKind.Hand], MinCards: 1, MaxCards: 1,
              MinTargets: 1, MaxTargets: 1, TargetKind: SkillProgramTargetKind.OtherLivingWithHand,
              UsesPerTurn: null, UsesPerPhase: null, UsesPerGame: null,
              Effects: [{ Op: Op }, { Op: SkillProgramEffectOp.SkillState, Target: SkillProgramEffectTarget.Owner,
                SkillState: { Action: SkillStateAction.Suppress, Match.SkillIds: [Skill],
                    Until: [{ Event: SkillStateBoundaryEvent.PhaseEnded, Phase: ActualDiscardRecoveryPhaseKind.Play,
                               Participant: SkillStateSubject.Owner },
                            { Event: SkillStateBoundaryEvent.TurnCleanup, Participant: SkillStateSubject.TurnOwner }] },
                Condition: { Kind: SkillProgramConditionKind.Expression, Expression: { Op: "==", Args:
                    [{ Op: "number", Name: "outmatched" }, { Op: "int", Literal: 1 }] } } }] }])
            throw new InvalidOperationException($"{path}: Fuhai requires a single hand reveal and a Play-phase restriction.");
    }

    private bool Current(ProgramSkillFrame frame) =>
        frame is { SkillId: Skill, ActivationId: "show", InstructionIndex: 1, SelectedCardIds.Count: 1,
            SelectedTargetSeats.Count: 1, Fuhai: { Step: 1 or -1 } round } &&
        frame.Id == frames.Top?.Id && round.Phase == phases.Current() && round.Phase.ActorSeat == frame.OwnerSeat &&
        frame.GameplayHash == content.Skill(Skill).Program!.GameplayHash &&
        state._skillRuntimeState.GetUsage(frame.OwnerSeat, Skill, Visit(round.Peer), SkillUsageScope.Phase) == 1;

    private bool CanVisit(int owner, int peer) => owner != peer && players.At(peer).IsAlive &&
        cards.Hand(peer).Count > 0 && state._skillRuntimeState.GetUsage(owner, Skill, Visit(peer), SkillUsageScope.Phase) == 0;

    private void Reserve(int owner, int peer)
    {
        if (!CanVisit(owner, peer) ||
            !state._skillRuntimeState.TryConsumeUsage(owner, Skill, Visit(peer), SkillUsageScope.Phase, 1))
            throw new InvalidOperationException("An adjacent Fuhai participant can only be visited once per Play phase.");
    }

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frame is not { SkillId: Skill, ActivationId: "show", InstructionIndex: 1, Fuhai: null,
                SelectedCardIds: [var id], SelectedTargetSeats: [var peer] } || frames.Top?.Id != frame.Id ||
            frame.GameplayHash != content.Skill(Skill).Program!.GameplayHash ||
            phases.Current() is not { Kind: ActualDiscardRecoveryPhaseKind.Play } phase ||
            phase.ActorSeat != frame.OwnerSeat || !players.At(frame.OwnerSeat).IsAlive)
            throw new InvalidOperationException("Fuhai requires an accepted Play activation.");
        var step = table.GetAdjacentLivingSeat(frame.OwnerSeat, 1) == peer ? 1 : -1;
        if (table.GetAdjacentLivingSeat(frame.OwnerSeat, step) != peer)
            throw new InvalidOperationException("Fuhai requires an adjacent living target.");
        Reserve(frame.OwnerSeat, peer);
        Show(frame, new(phase, step, peer, FuhaiStage.ChooseOwn), id);
        return prompts.Current is null ? SkillProgramStepOutcome.AwaitChild : SkillProgramStepOutcome.AwaitChoice;
    }

    private static int Chooser(ProgramSkillFrame frame, FuhaiRound round) => round.Stage switch
    {
        FuhaiStage.ChooseOwn => frame.OwnerSeat,
        FuhaiStage.ChoosePeer => round.Peer,
        _ => throw new InvalidOperationException("This Fuhai stage has no hand selection.")
    };

    private PromptChoice[] Choices(ProgramSkillFrame frame, FuhaiRound round)
    {
        int seat = Chooser(frame, round);
        return cards.Hand(seat).Select(card => new PromptChoice(
            new($"{Select}.{frame.Id}.{round.Peer}.{seat}.{card.Id}"), $"【{snapshots.Snapshot(card).DisplayName}】{card.Rank}",
            [card.Id], [], new Dictionary<string, string> { ["program-action"] = Select })).ToArray();
    }

    private void Offer(ProgramSkillFrame frame, FuhaiRound round)
    {
        var seat = Chooser(frame, round);
        var options = Choices(frame, round);
        if (options.Length == 0) { Finish(frame, false); return; }
        var skill = content.Skill(Skill);
        string message = round.Stage == FuhaiStage.ChooseOwn
            ? $"继续与{cards.Name(round.Peer)}比较，选择一张手牌展示。"
            : $"{cards.Name(frame.OwnerSeat)}展示的牌点数为{round.Own!.Face.Rank}，请展示一张手牌。";
        frames.ReplaceTop(frame with { Fuhai = round });
        prompts.Set(new(DecisionKind.ProgramTrigger, seat, message, options.SelectMany(c => c.Cards).ToArray(), [], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = options, TargetSeat = round.Peer,
            SkillPrompt = new(Skill, skill.Name, skill.Name, message)
        }, players.At(seat).IsHuman);
    }

    [ProgramAiChoice(Op)]
    internal PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame)
    {
        // The responder only sees their own hand and the publicly shown rank.
        var hand = cards.Hand(prompt.PlayerSeat);
        var byRank = prompt.Choices.OrderBy(c => hand.Single(x => x.Id == c.Cards[0]).Rank).ToArray();
        if (frame.Fuhai is { Stage: FuhaiStage.ChoosePeer, Own: { } shown })
            return byRank.FirstOrDefault(c => hand.Single(x => x.Id == c.Cards[0]).Rank > shown.Face.Rank) ?? byRank[0];
        return byRank[0];
    }

    [ProgramAnswer(Select)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { Fuhai: { } round } frame || !Current(frame) ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Skill } pending ||
            pending.PlayerSeat != Chooser(frame, round) || pending.TargetSeat != round.Peer ||
            !players.At(pending.PlayerSeat).IsAlive ||
            Choices(frame, round).SingleOrDefault(c => c.Id == supplied.Id) is not { } chosen ||
            !CoreGameEngineAssistedPhysicalCardsRuntime.AssistedChoicesEqual([chosen], [supplied]))
            throw new InvalidOperationException("Fuhai requires a current hand card of the actual chooser.");
        prompts.Clear();
        Show(frame, round, chosen.Cards[0]);
    }

    [ProgramViewContributor(ProgramViewContribution.ProgramPublicCards, 927900)]
    internal IEnumerable<CardSnapshot> Visible()
    {
        foreach (var frame in frames.OfType<ProgramSkillFrame>())
        {
            if (frame.Fuhai is not { } round) continue;
            if (round.Own is { } own) yield return own.Face;
            if (round.Other is { } other) yield return other.Face;
        }
    }

    private void Show(ProgramSkillFrame frame, FuhaiRound round, int id)
    {
        int seat = Chooser(frame, round);
        var card = cards.Hand(seat).Single(c => c.Id == id);
        var shown = new FuhaiCard(snapshots.Snapshot(card) with { Suit = cards.EffectiveSuit(seat, card) },
            entries.CurrentEntry(CardLocation.Hand(seat), id)!.Value);
        round = seat == frame.OwnerSeat ? round with { Own = shown, Stage = FuhaiStage.ShowOwn }
            : round with { Other = shown, Stage = FuhaiStage.ShowPeer };
        frames.ReplaceTop(frame with { Fuhai = round });
        events.AdvanceFact(new ProgramCardsRevealedEvent(frame.Id, Skill, "show", seat, Shown, [shown.Face]));
        if (!reveals.Begin(frame.Id, Shown)) AfterShow(frames.ActiveProgram(frame.Id));
    }

    [PublicHandRevealReturn(Shown)]
    internal void AfterShow(ProgramSkillFrame frame)
    {
        if (!Current(frame) || frame.Fuhai is not { Own: { } own } round)
            throw new InvalidOperationException("Fuhai lost its public reveal.");
        if (outcome._winner != Winner.None || !players.At(frame.OwnerSeat).IsAlive || !players.At(round.Peer).IsAlive)
        {
            Finish(frame, false);
            return;
        }
        if (round.Stage == FuhaiStage.ShowOwn)
        {
            Offer(frame, round with { Stage = FuhaiStage.ChoosePeer });
            return;
        }
        if (round is not { Stage: FuhaiStage.ShowPeer, Other: { } other })
            throw new InvalidOperationException("Both Fuhai cards must have been shown.");
        bool payOwn = own.Face.Rank >= other.Face.Rank;
        int payer = payOwn ? frame.OwnerSeat : round.Peer;
        var payment = payOwn ? own : other;
        var location = CardLocation.Hand(payer);
        int id = payment.Face.Id;
        var next = round with { Stage = payOwn ? FuhaiStage.PayOwn : FuhaiStage.PayPeer };
        // A revealed card that left the hand and returned has a different entry.
        if (entries.CurrentEntry(location, id) != payment.Entry ||
            restrictions.IsSelfDiscardForbidden(payer, cards.Hand(payer).Single(c => c.Id == id), location))
        {
            if (payOwn) ContinueRoute(frame, round);
            else DrawPair(frame, round);
            return;
        }
        ProgramStageRuntime.Issue(frames, frame with { Fuhai = next, PendingMovementContinuation = new(payer, 0, null) },
            active => discards.MoveProgram(active, payer, [id], new("skill-program.card:fuhai.discard"),
                (_, moved) =>
                {
                    if (payOwn && moved.Any(m => m.CardId == id && m.From == location))
                        state._skillRuntimeState.TryConsumeUsage(frame.OwnerSeat, Skill, Paid, SkillUsageScope.Phase, int.MaxValue);
                }));
        Resume(frame.Id);
    }

    private void ContinueRoute(ProgramSkillFrame frame, FuhaiRound round)
    {
        int peer = table.GetAdjacentLivingSeat(round.Peer, round.Step);
        if (!CanVisit(frame.OwnerSeat, peer) || cards.Hand(frame.OwnerSeat).Count == 0)
        {
            Finish(frame, false);
            return;
        }
        Reserve(frame.OwnerSeat, peer);
        Offer(frame, new(round.Phase, round.Step, peer, FuhaiStage.ChooseOwn));
    }

    private static CardMoveReason DrawReason(FuhaiStage stage) =>
        new(stage == FuhaiStage.DrawOwn ? "skill-program.card:fuhai.draw-owner" : "skill-program.card:fuhai.draw-peer");

    private void DrawPair(ProgramSkillFrame frame, FuhaiRound round)
    {
        int amount = state._skillRuntimeState.GetUsage(frame.OwnerSeat, Skill, Paid, SkillUsageScope.Phase) + 1;
        Draw(frame, round with { Stage = FuhaiStage.DrawOwn, Reward = amount }, frame.OwnerSeat);
    }

    private void Draw(ProgramSkillFrame frame, FuhaiRound round, int recipient)
    {
        frames.ReplaceTop(frame = frame with { Fuhai = round });
        draws.BeginOperationProgramDraw(frame, recipient, round.Reward, DrawReason(round.Stage));
    }

    [ProgramNativeDrawReturn(Op)]
    internal void Drawn(ProgramSkillFrame supplied, NativeDrawOutcome result)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (!Current(frame) || frame.Fuhai is not { Stage: FuhaiStage.DrawOwn or FuhaiStage.DrawPeer } round ||
            result.RecipientSeat != (round.Stage == FuhaiStage.DrawOwn ? frame.OwnerSeat : round.Peer) ||
            result.RequestedCount != round.Reward || frame.NativeDraw is not null ||
            NativeDrawProducerRuntime.CompletedOperationDraw(frame, frame.InstructionIndex, Op, DrawReason(round.Stage)) != result)
            throw new InvalidOperationException("Fuhai lost the pending recipient or draw count.");
        frames.ReplaceTop(frame with { PendingMovementContinuation = new(result.RecipientSeat, 0, null) });
        Resume(frame.Id);
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, 927900)]
    internal bool Resume(long id)
    {
        if (frames.Top is not ProgramSkillFrame { Fuhai: { } round, PendingMovementContinuation: { } pending } frame ||
            frame.Id != id) return false;
        if (!Current(frame) || pending.SubjectSeat != (round.Stage is FuhaiStage.PayOwn or FuhaiStage.DrawOwn
                ? frame.OwnerSeat : round.Peer))
            throw new InvalidOperationException("Fuhai lost its original participant.");
        if (children.Begin(id, PostEventContinuation.AwaitedProgramMovement)) return true;
        frames.ReplaceTop(frame = frames.ActiveProgram(id) with { PendingMovementContinuation = null });
        if (outcome._winner != Winner.None || !players.At(frame.OwnerSeat).IsAlive) Finish(frame, false);
        else switch (round.Stage)
        {
            case FuhaiStage.PayOwn: ContinueRoute(frame, round); break;
            case FuhaiStage.PayPeer: DrawPair(frame, round); break;
            case FuhaiStage.DrawOwn when players.At(round.Peer).IsAlive:
                Draw(frame, round with { Stage = FuhaiStage.DrawPeer }, round.Peer);
                break;
            case FuhaiStage.DrawOwn or FuhaiStage.DrawPeer: Finish(frame, true); break;
            default: throw new InvalidOperationException("Unexpected Fuhai movement return.");
        }
        return true;
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, 927900)]
    internal bool Returned(ProgramSkillFrame frame) => frame.Fuhai is not null && Resume(frame.Id);

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, 927900)]
    internal bool KeepIssued(ProgramSkillFrame frame) => frame.Fuhai is not null && Current(frame);

    private void Finish(ProgramSkillFrame frame, bool lost)
    {
        frames.ReplaceTop(ProgramExpressionCapturedNumbers.Bind(frame with { Fuhai = null }, "outmatched", lost ? 1 : 0));
        frames.AdvanceProgram(frame.Id);
    }
}
