namespace CardGame.Core;

internal sealed partial class KuangxinRuntime
{
    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long id)
    {
        if (frames.Top is not ProgramSkillFrame { Kuangxin: { } state } frame || frame.Id != id) return false;
        if (!IsCurrent(frame) || frame.TriggerId != "play" || state.Before <= 0 ||
            state.Stage != KuangxinStage.ChooseLoss && (state.Amount <= 0 || state.Amount > state.Before))
            throw new InvalidOperationException("Kuangxin lost its original Play phase or HP selection.");
        if (prompts.Current is not null) return true;
        var owner = participants.At(frame.OwnerSeat);
        if (state.Stage == KuangxinStage.ChooseLoss)
        {
            Publish(frame, state);
            return true;
        }

        if (state.Stage == KuangxinStage.Paying)
        {
            if (!owner.IsAlive || outcome._winner != Winner.None) return Finish(frame);
            // Identity appearance can suspend before payment. Record the paid stage before
            // the native HP loss enters dying so a rescue never pays the loss twice.
            var result = losses.ApplyProgramHpLoss(id, Skill, owner.Seat, state.Amount, (before, after, paid) =>
            {
                var current = frames.ActiveProgram(id);
                if (current.Kuangxin is not { Stage: KuangxinStage.Paying } receipt ||
                    paid != receipt.Amount || before != receipt.Before || after != before - paid)
                    throw new InvalidOperationException("Kuangxin received a different HP payment.");
                frames.ReplaceTop(current with { Kuangxin = receipt with { Stage = KuangxinStage.LossChildren } });
            });
            if (result == SkillProgramStepOutcome.AwaitChild) return true;
            frame = frames.ActiveProgram(id);
            state = frame.Kuangxin!;
        }

        if (state.Stage == KuangxinStage.LossChildren)
        {
            if (children.Begin(id, PostEventContinuation.Program)) return true;
            frame = frames.ActiveProgram(id);
            if (!owner.IsAlive || outcome._winner != Winner.None) return Finish(frame);
            frames.ReplaceTop(frame = frame with { Kuangxin = state with { Stage = KuangxinStage.Drawing } });
            draws.BeginOperationProgramDraw(frame, owner.Seat, state.Amount, DrawReason);
            return true;
        }

        if (state.Stage == KuangxinStage.DrawChildren)
        {
            if (frame.PendingMovementContinuation?.SubjectSeat != owner.Seat || !MatchesDraw(frame, state))
                throw new InvalidOperationException("Kuangxin requires the completed native draw.");
            if (children.Begin(id, PostEventContinuation.AwaitedProgramMovement)) return true;
            frame = frames.ActiveProgram(id) with { PendingMovementContinuation = null };
            if (!owner.IsAlive || outcome._winner != Winner.None) return Finish(frame);
            // The required show uses the live lost HP after rescue, draw and movement observers.
            var hand = Cards(owner.Seat);
            var count = Math.Min(hand.Count, Math.Max(0, owner.MaxHp - owner.Hp) + 1);
            state = state with
            {
                Stage = KuangxinStage.ChooseCards, Required = count,
                Selected = count == hand.Count ? Array.AsReadOnly(hand.Select(card => card.Id).ToArray()) : []
            };
            frames.ReplaceTop(frame = frame with { Kuangxin = state });
        }

        if (state.Stage == KuangxinStage.ChooseCards)
        {
            if (state.Selected is not { } selected || selected.Count > state.Required ||
                selected.Distinct().Count() != selected.Count ||
                selected.Any(card => zones.GetLocation(card) != CardLocation.Hand(owner.Seat)))
                throw new InvalidOperationException("Kuangxin requires distinct cards still in the owner's hand.");
            if (selected.Count < state.Required)
            {
                Publish(frame, state);
                return true;
            }
            owner.KuangxinRevealCount = selected.Count;
            if (selected.Count == 0) return Finish(frame);
            var hand = Cards(owner.Seat);
            var shown = selected.Select(card => snapshots.Snapshot(hand.Single(c => c.Id == card))).ToArray();
            frames.ReplaceTop(frame with { Kuangxin = state with { Stage = KuangxinStage.Revealed } });
            bindings.SetProgramCardSet(id, Hand, selected, SkillProgramCardSetVisibility.Public, isReadOnlySnapshot: true);
            events.AdvanceFact(new ProgramCardsRevealedEvent(id, Skill, "play", owner.Seat, Hand, Array.AsReadOnly(shown)));
        }
        else if (state.Stage != KuangxinStage.Revealed)
            throw new InvalidOperationException("Kuangxin returned before its native draw.");
        if (reveals.Begin(id, PublicHandRevealReturnKind.Program)) return true;
        return Finish(frames.ActiveProgram(id));
    }

    private static bool MatchesDraw(ProgramSkillFrame frame, KuangxinResolution state) =>
        NativeDrawProducerRuntime.CompletedOperationDraw(frame, frame.InstructionIndex, Operation, DrawReason)
            is { } draw && draw.RecipientSeat == frame.OwnerSeat && draw.RequestedCount == state.Amount;

    [ProgramNativeDrawReturn(Operation)]
    internal void OnDraw(ProgramSkillFrame frame, NativeDrawOutcome draw)
    {
        if (frame.Kuangxin is not { Stage: KuangxinStage.Drawing } state || frame.NativeDraw is not null ||
            frame.PendingMovementContinuation is not null || !MatchesDraw(frame, state) ||
            frame.NativeOperationDrawReturns is not [{ Outcome: var returned }] || returned != draw)
            throw new InvalidOperationException("Kuangxin must resume the single draw issued for the paid loss.");
        frames.ReplaceTop(frame with { Kuangxin = state with { Stage = KuangxinStage.DrawChildren },
            PendingMovementContinuation = new(frame.OwnerSeat, 0, null) });
        Resume(frame.Id);
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, Order)]
    internal bool MovementReturned(ProgramSkillFrame frame) =>
        frame.Kuangxin?.Stage == KuangxinStage.DrawChildren && Resume(frame.Id);

    private bool Finish(ProgramSkillFrame frame)
    {
        frames.ReplaceTop(frame with { Kuangxin = null });
        frames.AdvanceProgram(frame.Id);
        return true;
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    internal bool FinishPayment(ProgramSkillFrame frame) =>
        frame.Kuangxin is { Stage: not KuangxinStage.ChooseLoss } && IsCurrent(frame);

    private ProgramSkillFrame? ObserverRoot() => frames.OfType<ProgramSkillFrame>().LastOrDefault(frame =>
        frame.Kuangxin is { Stage: KuangxinStage.LossChildren } state && IsCurrent(frame) &&
        frames.ChildOf(frame.Id) switch
        {
            DyingFrame dying => dying.ParentFrameId == frame.Id && dying.VictimSeat == frame.OwnerSeat &&
                dying.KillerSeat is null && dying.Continuation == DyingContinuationKind.ProgramSkill &&
                health.LastPendingLoss(frame.Id, frame.OwnerSeat) is { SourceSeat: null, HpAfter: 0 } loss &&
                loss.Amount == state.Amount && loss.HpBefore == state.Before,
            HpChangedTriggerWindowFrame hp => ProgramChildWindowRuntime.MatchesHpChangedChild(frame.Id, hp, PostEventContinuation.Program) &&
                hp.Change.Kind == HpChangeKind.Loss && hp.Change.TargetSeat == frame.OwnerSeat &&
                hp.Change.Amount == state.Amount && hp.Change.HpBefore == state.Before && health.PaidObserverSuffix(frame.Id),
            _ => false
        });

    [ProgramDyingProof(ProgramDyingProofPhase.Runtime, Order)]
    internal bool OwnsDying()
    {
        if (health.ActiveDying is not { } dying || ObserverRoot() is not { } root) return false;
        for (ResolutionFrame? cursor = dying; cursor is not null; cursor = frames.ParentOf(cursor.Id))
            if (cursor.Id == root.Id) return true;
        return false;
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterResponseHealth, Order)]
    internal bool AdvanceHealthChildren() => prompts.Current is null && ObserverRoot() is not null && observers.AdvanceObserverSubtree();
}
