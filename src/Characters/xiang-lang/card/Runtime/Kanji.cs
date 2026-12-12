using CardGame.Core.EngineStates.Contracts;

namespace CardGame.Core;

internal sealed class RevealHandForDistinctSuitsDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.RevealHandForDistinctSuits;
    public override ISkillProgramEffectHandler Handler => this;
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Reveal,
        static (_, context) => context.PublicControlValue(2));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireActivationEntry()];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IProgramFrameOperation<RevealHandForDistinctSuitsDescriptor>>().Begin(frame);
}

public sealed partial record ProgramSkillFrame
{
    internal IReadOnlyList<CardSnapshot>? KanjiRevealed { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Kanji(IProgramRuntimeFrames frames, IProgramRuntimeEvents events, IProgramBoundCardFacts cards,
    IProgramCardSnapshotQueries snapshots, IPublicHandRevealWindows reveals, IProgramOperationDraws draws,
    IProgramChildWindows children, IMatchParticipantStateAccess players, IProgramTurnQueries turn,
    ICoreDelayedTurnEffectsPendingTurnDelayedEffectsAccess effects, ICoreMatchOutcomeWinnerAccess outcome)
    : IProgramFrameOperation<RevealHandForDistinctSuitsDescriptor>
{
    private const int Order = 928100;
    private const string Skill = "card:kanji", Shown = "kanji-hand";
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.RevealHandForDistinctSuits;
    private static CardMoveReason Reward => new("skill-program.card:kanji.draw");

    [ProgramCatalogValidation(Order)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op == Op)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == Op))) return;
        if (program.Id != Skill || program.Triggers.Count != 0 || program.Activations is not
            [{ Id: "show", MinCards: 0, MaxCards: 0, MinTargets: 0, MaxTargets: 0,
               UsesPerTurn: null, UsesPerPhase: 2, UsesPerGame: null,
               Condition: { Kind: SkillProgramConditionKind.HandCountAtLeast, Value: 1 },
               Effects: [{ Op: Op, Target: SkillProgramEffectTarget.Owner }] }])
            throw new InvalidOperationException($"{path}: Kanji requires a nonempty hand and two activations per Play phase.");
    }

    [ProgramViewContributor(ProgramViewContribution.ProgramPublicCards, Order)]
    internal IEnumerable<CardSnapshot> Visible() =>
        frames.OfType<ProgramSkillFrame>().SelectMany(frame => frame.KanjiRevealed ?? []);

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frame is not { SkillId: Skill, ActivationId: "show", InstructionIndex: 1, KanjiRevealed: null } ||
            frames.Top?.Id != frame.Id)
            throw new InvalidOperationException("Kanji requires the original hand reveal.");
        int owner = frame.OwnerSeat;
        var shown = cards.Hand(owner).Select(card =>
            snapshots.Snapshot(card) with { Suit = cards.EffectiveSuit(owner, card) }).ToArray();
        if (shown.Length == 0) return SkillProgramStepOutcome.Continue;
        frames.ReplaceTop(frame with { KanjiRevealed = Array.AsReadOnly(shown) });
        events.AdvanceFact(new ProgramCardsRevealedEvent(frame.Id, Skill, "show", owner, Shown, shown));
        if (!reveals.Begin(frame.Id, Shown)) AfterShow(frames.ActiveProgram(frame.Id));
        return SkillProgramStepOutcome.AwaitChild;
    }

    [PublicHandRevealReturn(Shown)]
    internal void AfterShow(ProgramSkillFrame frame)
    {
        if (frame is not { SkillId: Skill, ActivationId: "show", InstructionIndex: 1, KanjiRevealed: { Count: > 0 } shown } ||
            frames.Top?.Id != frame.Id)
            throw new InvalidOperationException("Kanji lost the shown hand.");
        frames.ReplaceTop(frame = frame with { KanjiRevealed = null });
        // Only the original reveal decides the draw. Observers may already have changed the hand.
        if (outcome._winner == Winner.None && players.At(frame.OwnerSeat).IsAlive &&
            shown.All(card => card.Suit != Suit.None) && shown.Select(card => card.Suit).Distinct().Count() == shown.Count)
            draws.BeginOperationProgramDraw(frame, frame.OwnerSeat, 2, Reward);
        else
            frames.AdvanceProgram(frame.Id);
    }

    [ProgramNativeDrawReturn(Op)]
    internal void Drawn(ProgramSkillFrame frame, NativeDrawOutcome draw)
    {
        frame = frames.ActiveProgram(frame.Id);
        if (frame is not { SkillId: Skill, NativeDraw: null, InstructionIndex: 1 } ||
            draw.RecipientSeat != frame.OwnerSeat || draw.RequestedCount != 2 ||
            NativeDrawProducerRuntime.CompletedOperationDraw(frame, frame.InstructionIndex, Op, Reward) != draw)
            throw new InvalidOperationException("Kanji lost its draw.");
        frames.ReplaceTop(frame with { PendingMovementContinuation = new(frame.OwnerSeat, 0, null) });
        Resume(frame.Id);
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long id)
    {
        if (frames.Top is not ProgramSkillFrame { SkillId: Skill, InstructionIndex: 1,
                PendingMovementContinuation: { } pending } frame || frame.Id != id) return false;
        if (pending.SubjectSeat != frame.OwnerSeat ||
            NativeDrawProducerRuntime.CompletedOperationDraw(frame, frame.InstructionIndex, Op, Reward) is null)
            throw new InvalidOperationException("Kanji requires the original draw return.");
        if (children.Begin(id, PostEventContinuation.AwaitedProgramMovement)) return true;
        frames.ReplaceTop(frames.ActiveProgram(id) with { PendingMovementContinuation = null });
        int owner = frame.OwnerSeat;
        // A borrowed Play phase cannot waive the actual turn owner's discard.
        if (turn.TurnOwnerSeat == owner && outcome._winner == Winner.None && players.At(owner).IsAlive &&
            cards.Hand(owner).Select(card => cards.EffectiveSuit(owner, card)).Where(s => s != Suit.None).Distinct().Count() == 4)
            effects._pendingTurnDelayedEffects |= GameEngine.DelayedTurnEffects.SkipDiscardPhase;
        frames.AdvanceProgram(id);
        return true;
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, Order)]
    internal bool Returned(ProgramSkillFrame frame) => frame.SkillId == Skill && Resume(frame.Id);

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    internal static bool ContinueIssued(ProgramSkillFrame frame) =>
        frame is { SkillId: Skill, InstructionIndex: 1 } &&
        (frame.KanjiRevealed is not null || frame.NativeDraw is not null || frame.PendingMovementContinuation is not null);
}
