namespace CardGame.Core;

internal sealed partial class JieYingshi
{
    // The native execution, including a supplied or converted Slash, points to
    // the exact issuing frame. A nested attack cannot qualify the outer offer.
    private ProgramSkillFrame? Issuer(long id, out CardUseFrame? use)
    {
        use = frames.Find(id) as CardUseFrame;
        return use?.ProgramSlashRequestExecution is { } execution && execution.UseFrameId == id &&
            frames.Find(execution.ProgramFrameId) is ProgramSkillFrame
            {
                SkillId: Skill, TriggerId: "yingshi", InstructionIndex: 1,
                SlashRequest: { ExecutionFrameId: { } issued, Acceptance: { } accepted },
                Yingshi: { Actor: { } actor, Target: { } target, FinishedUse: null }
            } frame && issued == id && accepted == execution.Acceptance && actor == accepted.Identity.ActorSeat &&
            target == accepted.TargetSeat ? frame : null;
    }

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, Order)]
    internal void Damage(DamageAppliedEvent damage)
    {
        if (damage is not { Amount: > 0, SourceCardUseResolutionId: { } id } ||
            Issuer(id, out _) is not { Yingshi: { Damaged: false } offer } frame) return;
        frames.Replace(frame.Id, frame with { Yingshi = offer with { Damaged = true } });
    }

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, Order + 1)]
    internal void Completed(CardUseFinishedEvent completed)
    {
        if (Issuer(completed.ResolutionId, out var use) is not { Yingshi: { } offer } frame) return;
        // The owner may use the shown card itself. Recover only the discard
        // entry made by this very use, never a subsequent discard of that id.
        var discard = offer.Actor == frame.OwnerSeat
            ? use!.NativeUseDiscardEntries?.Where(e => e.CardId == offer.Shown.Face.Id).Select(e => (long?)e.Sequence).SingleOrDefault() : null;
        frames.Replace(frame.Id, frame with
        {
            Yingshi = offer with { FinishedUse = completed.ResolutionId, ShownDiscard = discard }
        });
    }

    SkillProgramStepOutcome IProgramFrameOperation<SettleRequestedSlashRewardDescriptor>.Begin(ProgramSkillFrame frame)
    {
        if (!Current(frame, 2))
            throw new InvalidOperationException("Yingshi must return to its own reward instruction.");
        var offer = frame.Yingshi;
        frames.ReplaceTop(frame with { Yingshi = null });
        if (offer is not { FinishedUse: not null, Actor: { } actor, Matches: { } matches } || !players.At(actor).IsAlive)
            return SkillProgramStepOutcome.Continue;

        var destination = CardLocation.Hand(actor);
        var source = offer.ShownDiscard is null ? CardLocation.Hand(frame.OwnerSeat) : CardLocation.DiscardPile;
        var shown = offer.Shown.Face.Id;
        if (source != destination && entries.CurrentEntry(source, shown) == (offer.ShownDiscard ?? offer.Shown.Entry))
            moves.Move(zones.CardsAt(source).Single(c => c.Id == shown), source, destination,
                new("skill-program.yingshi.shown"), disclosure: CardMovementDisclosure.FaceUp);
        if (offer.Damaged && matches.Count > 0)
        {
            var remaining = matches.Where(m => entries.CurrentEntry(CardLocation.DrawPile, m.Face.Id) == m.Entry)
                .Select(m => zones.CardsAt(CardLocation.DrawPile).Single(c => c.Id == m.Face.Id)).ToArray();
            if (remaining.Length > 0)
                moves.MoveCards(remaining, CardLocation.DrawPile, destination,
                    new("skill-program.yingshi.matches"), disclosure: CardMovementDisclosure.FaceUp);
        }
        return movements.AwaitBoundCardMovements(frame.Id, frame.OwnerSeat);
    }
}
