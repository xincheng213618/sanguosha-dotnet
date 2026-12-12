using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class CollectEqualHandsDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.CollectEqualHands;
    public override ISkillProgramEffectHandler Handler => this;
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(2));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireActivationEntry(), new SelectTargetSet(1, 16), new CreateNumberBinding("repeated")];
    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IProgramFrameOperation<CollectEqualHandsDescriptor>>().Begin(frame);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Bizu(IProgramRuntimeFrames frames, IProgramContentQueries content, IMatchParticipantStateAccess players,
    IProgramBoundCardFacts cards, CoreGameEngineTableOrderEntries table, IKernelSkillRuntimeStateAccess state,
    IProgramRuntimeEvents events) : IProgramFrameOperation<CollectEqualHandsDescriptor>
{
    private const string Skill = "card:bizu";
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.CollectEqualHands;

    [ProgramCatalogValidation(928300)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Activations.Any(a => a.Effects.Any(e => e.Op == Op)) &&
            !program.Triggers.Any(t => t.Effects.Any(e => e.Op == Op))) return;
        static bool Repeated(SkillProgramCondition condition) => condition is
            { Kind: SkillProgramConditionKind.Expression, Expression: { Op: "==", Args:
                [{ Op: "number", Name: "repeated" }, { Op: "int", Literal: 1 }] } };
        if (program.Id != Skill || program.Triggers.Count != 0 || program.Activations is not
            [{ Id: "share", MinCards: 0, MaxCards: 0, MinTargets: 0, MaxTargets: 0,
               UsesPerTurn: null, UsesPerPhase: null, UsesPerGame: null, Condition.Kind: SkillProgramConditionKind.Always,
               Effects: [
                 { Op: Op },
                 { Op: SkillProgramEffectOp.Draw, Target: SkillProgramEffectTarget.SelectedTargets, Amount: 1,
                   AmountExpression: null, AwaitMovementTriggers: true, FromBottom: false, TargetKind: null,
                   ReplacementSuits.Count: 0, Condition.Kind: SkillProgramConditionKind.Always },
                 { Op: SkillProgramEffectOp.SkillState, Target: SkillProgramEffectTarget.Owner, Condition: var stop,
                   SkillState: { Action: SkillStateAction.Suppress, Match: { SkillIds: [Skill], Filter: null },
                     While: null, ChooseOne: false, Until: [{ Event: SkillStateBoundaryEvent.TurnCleanup,
                       Participant: SkillStateSubject.TurnOwner, Timing: SkillStateBoundaryTiming.Before }] } },
                 { Op: SkillProgramEffectOp.Recover, Target: SkillProgramEffectTarget.Owner, Amount: 1,
                   TargetReference: null, Condition: var heal }
               ] }] || !Repeated(stop) || !Repeated(heal))
            throw new InvalidOperationException($"{path}: Bizu requires all equal hands, one draw each and both repeat consequences.");
    }

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frames.Top?.Id != frame.Id || frame is not { SkillId: Skill, ActivationId: "share", TriggerId: null,
                InstructionIndex: 1, SelectedCardIds.Count: 0, SelectedTargetSeats.Count: 0 } ||
            frame.GameplayHash != content.Skill(Skill).Program!.GameplayHash || !players.At(frame.OwnerSeat).IsAlive)
            throw new InvalidOperationException("Bizu must collect the participants at the start of the activation.");

        var count = cards.Hand(frame.OwnerSeat).Count;
        var seats = players.Players.Where(p => p.IsAlive && cards.Hand(p.Seat).Count == count).Select(p => p.Seat)
            .OrderBy(seat => table.RelativeTableOrder(frame.OwnerSeat, seat)).ToArray();
        // One turn-scoped entry per distinct set. The hand size can change between two identical sets.
        var key = "group-" + string.Join("-", seats.Order());
        var first = state._skillRuntimeState.TryConsumeUsage(frame.OwnerSeat, Skill, key, SkillUsageScope.Turn, 1);
        frames.ReplaceTop(ProgramExpressionCapturedNumbers.Bind(frame with
            { SelectedTargetSeats = Array.AsReadOnly(seats) }, "repeated", first ? 0 : 1));
        if (first) events.AdvanceFact(new SkillUsageConsumedEvent(frame.OwnerSeat, Skill, key, SkillUsageScope.Turn, 1));
        return SkillProgramStepOutcome.Continue;
    }

    // Suppressing the next activation does not cancel the recovery just granted.
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, 928300)]
    internal bool KeepIssued(ProgramSkillFrame frame) => frame is { SkillId: Skill, ActivationId: "share",
        InstructionIndex: >= 1 and <= 4, SelectedTargetSeats.Count: > 0 } &&
        frame.GameplayHash == content.Skill(Skill).Program!.GameplayHash && frame.SelectedTargetSeats.Contains(frame.OwnerSeat);
}
