namespace CardGame.Core;

internal sealed class DrawUntilHandSuitCountDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.DrawUntilHandSuitCount;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(1));

    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target", "sourceBind");
        return new(Op, FilterBoundCardsProgramOperationDescriptor.Owner(reader), 0, reader.Condition(),
            sourceBind: reader.RequiredIdentifier("sourceBind"));
    }

    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new ReadCardSet(effect.SourceBind!)];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame,
        int targetSeat, ISkillProgramEffectHost host) =>
        host.GetCapability<IProgramHandSuitDraw>().Begin(frame, effect.SourceBind!);
}

internal interface IProgramHandSuitDraw
{
    SkillProgramStepOutcome Begin(ProgramSkillFrame frame, string paidBind);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class ProgramHandSuitDrawRuntime(IProgramRuntimeFrames frames, ICardZoneQueries zones,
    INativeDrawProducerQueries facts, INativeDrawProducerOperations children,
    IProgramOperationDraws draws) : IProgramHandSuitDraw
{
    private const SkillProgramEffectOp Operation = SkillProgramEffectOp.DrawUntilHandSuitCount;
    private const int Order = 87420;

    [ProgramCatalogValidation(Order)]
    internal static void ValidatePlan(string path, SkillProgram program)
    {
        if (program.Triggers.Any(trigger => trigger.Effects.Any(effect => effect.Op == Operation)))
            throw new InvalidOperationException($"Invalid skill program at {path}: hand-suit drawing requires an activation.");

        foreach (var activation in program.Activations)
        {
            if (!activation.Effects.Any(effect => effect.Op == Operation))
                continue;
            if (activation.MaxCards is < 1 or > 4 || activation.Effects is not
                [
                    { Op: SkillProgramEffectOp.CaptureSelectedCards, ResultBind: { } selected },
                    { Op: SkillProgramEffectOp.MoveBoundCards, Destination: SkillProgramCardDestination.DiscardPile,
                        SourceBind: { } cost, ExceptBind: null, AwaitMovementTriggers: true, ResultBind: { } paid },
                    { Op: Operation, SourceBind: { } threshold }
                ] || selected != cost || paid != threshold)
                throw new InvalidOperationException($"Invalid skill program at {path}: hand-suit drawing requires one awaited discard of up to four selected cards.");
        }
    }

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame, string paidBind)
    {
        var current = frames.ActiveProgram(frame.Id);
        if (PausedEffect(current)?.SourceBind != paidBind || current.NativeDraw is not null ||
            current.PendingMovementContinuation is not null || CompletedDraw(current) is not null)
            throw new InvalidOperationException("A hand-suit draw must start on its original paid instruction.");
        return NeedsDraw(current, paidBind)
            ? draws.BeginOperationProgramDraw(current, current.OwnerSeat, 1, Reason(current))
            : SkillProgramStepOutcome.Continue;
    }

    [ProgramNativeDrawReturn(Operation)]
    internal void ReturnDraw(ProgramSkillFrame frame, NativeDrawOutcome outcome)
    {
        var current = frames.ActiveProgram(frame.Id);
        if (PausedEffect(current) is null || current.NativeDraw is not null ||
            current.PendingMovementContinuation is not null || CompletedDraw(current) != outcome ||
            !IsExactDraw(current, outcome))
            throw new InvalidOperationException("A hand-suit draw requires the exact original Draw1 return.");
        frames.ReplaceTop(current with { PendingMovementContinuation = new(current.OwnerSeat, 0, null) });
        ResumeDraw(current.Id);
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool ResumeDraw(long frameId)
    {
        if (frames.Top is not ProgramSkillFrame { NativeDraw: null, PendingMovementContinuation: { } pending } frame ||
            frame.Id != frameId || PausedEffect(frame)?.SourceBind is not { } paidBind)
            return false;
        if (pending.SubjectSeat != frame.OwnerSeat ||
            pending is not { BeforeCount: 0, CoverageResultBind: null, RandomDeckEquipmentReturn: null } ||
            CompletedDraw(frame) is not { } outcome || !IsExactDraw(frame, outcome))
            throw new InvalidOperationException("A hand-suit draw must resume with its original Draw1 return.");

        if (children.BeginRecoveryReplacement(frameId) || children.BeginCharacterStateWindow(frameId) ||
            children.BeginHpChangedWindow(frameId) || children.BeginCardsMovedWindow(frameId) ||
            children.BeginSkillsChangedWindow(frameId))
            return true;

        frame = frames.ActiveProgram(frameId) with { PendingMovementContinuation = null };
        frames.ReplaceTop(frame);
        if (MovedMaterialCount(outcome) > 0 && NeedsDraw(frame, paidBind))
            draws.BeginOperationProgramDraw(frame, frame.OwnerSeat, 1, Reason(frame));
        else
            frames.AdvanceProgram(frameId);
        return true;
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, Order)]
    internal bool ReturnMovement(ProgramSkillFrame frame)
    {
        if (ResumeDraw(frame.Id))
            return true;
        // The discard has arrived before this return. Its terminal draw is an
        // issued benefit even when a discard observer removes the skill.
        if (frame.PendingMovementContinuation?.SubjectSeat != frame.OwnerSeat ||
            facts.CanInvokeProgramSkill(frame) || !facts.IsAlive(frame.OwnerSeat) ||
            FollowingPaidEffect(frame)?.SourceBind is not { } paidBind || PaidCount(frame, paidBind) == 0)
            return false;
        frames.ReplaceTop(frame with { PendingMovementContinuation = null });
        frames.AdvanceProgram(frame.Id);
        return true;
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    internal bool RetainPaidDraw(ProgramSkillFrame frame) =>
        (PausedEffect(frame) ?? FollowingPaidEffect(frame))?.SourceBind is { } paidBind &&
        PaidCount(frame, paidBind) > 0;

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    internal bool DrainIssuedDraw(ProgramSkillFrame frame) =>
        frame.NativeDraw?.Operation == Operation ||
        frame.PendingMovementContinuation is not null && CompletedDraw(frame) is not null;

    private SkillProgramEffect? PausedEffect(ProgramSkillFrame frame)
    {
        if (frame.TriggerId is not null || frame.InstructionIndex != 3 || frame.CardSetBindings.Count < 2)
            return null;
        var plan = facts.ResolvePlan(frame);
        return plan.Instructions[frame.InstructionIndex - 1] is { Op: Operation } effect ? effect : null;
    }

    private SkillProgramEffect? FollowingPaidEffect(ProgramSkillFrame frame)
    {
        if (frame.TriggerId is not null || frame.InstructionIndex != 2 || frame.CardSetBindings.Count < 2)
            return null;
        var plan = facts.ResolvePlan(frame);
        return plan.Instructions.Count == 3 && plan.Instructions[frame.InstructionIndex] is { Op: Operation } effect
            ? effect : null;
    }

    private bool NeedsDraw(ProgramSkillFrame frame, string paidBind) =>
        facts.Winner == Winner.None && facts.IsAlive(frame.OwnerSeat) &&
        zones.CardsAt(CardLocation.Hand(frame.OwnerSeat)).Select(card => card.Suit)
            .Where(suit => suit != Suit.None).Distinct().Count() < PaidCount(frame, paidBind);

    private static int PaidCount(ProgramSkillFrame frame, string paidBind) =>
        frame.CardSetBindings.Single(binding => binding.Name == paidBind).SourceLocations.Count(location =>
            location.Zone is CardZoneKind.DiscardPile or CardZoneKind.OutsideGame);

    private static NativeDrawOutcome? CompletedDraw(ProgramSkillFrame frame) =>
        NativeDrawProducerRuntime.CompletedOperationDraw(frame, frame.InstructionIndex, Operation, Reason(frame));

    private bool IsExactDraw(ProgramSkillFrame frame, NativeDrawOutcome outcome) =>
        outcome.RecipientSeat == frame.OwnerSeat && outcome.RequestedCount == 1 &&
        outcome.SequenceBefore >= 0 && outcome.SequenceAfter >= outcome.SequenceBefore &&
        outcome.SequenceAfter <= facts.MovementSequence && MovedMaterialCount(outcome) is >= 0 and <= 1 &&
        (outcome.Replacement is null || outcome.ActualDrawIds.Count == 0 && outcome.DivertedPhysicalMaterialCount == 0);

    private static int MovedMaterialCount(NativeDrawOutcome outcome) =>
        outcome.ActualDrawIds.Count + outcome.DivertedPhysicalMaterialCount +
        outcome.ReplacementGainedIds.Count + (outcome.Replacement?.RedirectedMaterialCount ?? 0);

    private static CardMoveReason Reason(ProgramSkillFrame frame) => new($"skill-program.{frame.SkillId}.{Operation}");
}
