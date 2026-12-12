namespace CardGame.Core;

[ProgramSelectionModule(ProgramSelectionStage.OrdinaryTarget, 925210, SkillProgramEffectOp.GrantHuiminHandLimit)]
internal sealed class HuiminRecipients : IProgramSelectionTargetFilter
{
    public bool Allows(ProgramSelectionContext context, int targetSeat, IProgramSelectionQueries queries)
    {
        var participants = queries.Get<ISelectionParticipantQueries>();
        return targetSeat != context.OwnerSeat && participants.IsValidSeat(targetSeat) &&
            participants.IsAlive(targetSeat) && queries.Get<IProgramBoundCardFacts>().HasHpValue(targetSeat) &&
            participants.HandCount(targetSeat) <= participants.Hp(targetSeat);
    }
}

internal sealed class GrantHuiminHandLimitDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    private const string Skill = "card:ol-jie-huimin";
    private const SkillProgramEffectOp Grant = SkillProgramEffectOp.GrantHuiminHandLimit;
    public override SkillProgramEffectOp Op => Grant;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GrantTurnRuleModifier,
        static (effect, context) => context.GrantTurnRuleModifier(effect));
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) => [new ReadTargetSet(1, 16)];

    [ProgramCatalogValidation(925210)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Activations.Any(a => a.Effects.Any(e => e.Op == Grant)) &&
            !program.Triggers.Any(t => t.Effects.Any(e => e.Op == Grant))) return;

        static bool Draw(SkillProgramEffect effect, SkillProgramEffectTarget target) => effect.Target == target &&
            effect is { Op: SkillProgramEffectOp.Draw, Amount: 1, AwaitMovementTriggers: true, FromBottom: false,
                Condition.Kind: SkillProgramConditionKind.Always, TargetReference: null, TargetKind: null,
                AmountExpression: null, NumberExpression: null, ResultBind: null, ReplacementSuits.Count: 0 };

        if (program.Id != Skill || program.Triggers.Count != 0 || program.Modifiers.Count != 0 ||
            program.ViewAs.Count != 0 || program.Activations.Count != 2 ||
            !program.Activations.All(a => a is { UsageGroup: "share", UsesPerPhase: 1, UsesPerTurn: null,
                UsesPerGame: null, Condition.Kind: SkillProgramConditionKind.Always, MinCards: 0, MaxCards: 0,
                TargetKind: SkillProgramTargetKind.OtherLiving, MarkerCost: null, CardCountExpression: null }) ||
            !program.Activations.Any(a => a is { Id: "solo", MinTargets: 0, MaxTargets: 0, Effects: [var self] } &&
                Draw(self, SkillProgramEffectTarget.Owner)) ||
            !program.Activations.Any(a => a is { Id: "share", MinTargets: 1, MaxTargets: 16,
                Effects: [var owner, var others, { Op: Grant, Target: SkillProgramEffectTarget.Owner }] } &&
                Draw(owner, SkillProgramEffectTarget.Owner) && Draw(others, SkillProgramEffectTarget.SelectedTargets)))
            throw new InvalidOperationException($"{path}: Huimin requires a shared once-per-Play quota, an owner draw and a limit grant only after the other recipients draw.");
    }

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host)
    {
        var frames = host.GetCapability<IProgramRuntimeFrames>();
        var content = host.GetCapability<IProgramBoundInstructionFacts>();
        var seats = host.GetCapability<ISelectionParticipantQueries>();
        frame = frames.ActiveProgram(frame.Id);
        if (frames.Top?.Id != frame.Id || frame.OwnerSeat != targetSeat ||
            frame is not { SkillId: Skill, ActivationId: "share", TriggerId: null, InstructionIndex: 3,
                NativeDraw: null, PendingMovementContinuation: null, SelectedCardIds.Count: 0,
                SelectedTargetSeats.Count: >= 1 and <= 16 } ||
            frame.GameplayHash != content.Skill(Skill).Program!.GameplayHash ||
            frame.SelectedTargetSeats.Any(seat => seat == targetSeat || !seats.IsValidSeat(seat)) ||
            frame.SelectedTargetSeats.Distinct().Count() != frame.SelectedTargetSeats.Count)
            throw new InvalidOperationException("Huimin requires the committed recipient list after both draw instructions.");

        // Eligibility belongs to the accepted activation. A recipient can be over HP
        // after drawing or have their draw replaced without changing that list.
        host.GetCapability<IProgramTurnModifiers>().Grant(frame, SkillRuleQuery.HandLimit, SkillRuleOperation.Add,
            frame.SelectedTargetSeats.Count, expiration: SkillProgramDamageModifierExpiration.NextOwnerTurnStart);
        return SkillProgramStepOutcome.Continue;
    }
}
