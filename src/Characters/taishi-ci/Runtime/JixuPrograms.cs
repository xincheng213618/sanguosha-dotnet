namespace CardGame.Core;

// Both editions ask other players the same question. The original edition
// restricts the group by equal HP, the boundary edition caps its size instead.
[ProgramSelectionModule(ProgramSelectionStage.Projection, 926000, SkillProgramEffectOp.GuessSlashInHand)]
[ProgramSelectionValidator(ProgramSelectionValidationStage.BeforeDistinctSuits, 926000, SkillProgramEffectOp.GuessSlashInHand)]
internal sealed class JixuParticipants : IProgramSelectionCandidateFilter, IProgramSelectionValidator
{
    internal static bool Legal(string skill, int owner, IReadOnlyList<int> targets, ISelectionParticipantQueries players) =>
        targets.Count is > 0 and <= 16 && targets.Distinct().Count() == targets.Count &&
        targets.All(s => s != owner && players.IsValidSeat(s) && players.IsAlive(s)) &&
        (skill == Jixu.Boundary ? targets.Count <= players.Hp(owner) :
            skill == Jixu.Original && targets.All(s => players.Hp(s) == players.Hp(targets[0])));

    public CommandError? Validate(ProgramSelectionValidationRequest request, IProgramSelectionQueries queries) =>
        request.Cards.Count == 0 && Legal(request.Context.SkillId, request.Context.OwnerSeat, request.Targets,
            queries.Get<ISelectionParticipantQueries>()) ? null : new(CommandErrorCode.InvalidTarget,
                request.Context.SkillId == Jixu.Boundary ? "猜测人数不能超过你的体力值。" : "请选择体力值相同的其他角色。");

    public bool Apply(ProgramSelectionContext context, ProgramSelectionCandidates candidates, IProgramSelectionQueries queries)
    {
        var players = queries.Get<ISelectionParticipantQueries>();
        if (context.SkillId == Jixu.Boundary)
            candidates.MaxTargetCount = Math.Min(candidates.MaxTargetCount, players.Hp(context.OwnerSeat));
        else
        {
            var groups = candidates.Targets.GroupBy(players.Hp).ToArray();
            if (groups.Length == 0) return false;
            candidates.MaxTargetCount = Math.Min(candidates.MaxTargetCount, groups.Max(g => g.Count()));
            // All seats are interchangeable when every candidate has the same HP.
            // Mixed groups expose each legal set once in table order, not n! permutations.
            if (groups.Length > 1)
                candidates.TargetSequences = Array.AsReadOnly(groups.SelectMany(group =>
                    Subsets(group.ToArray(), 0, [], candidates.MaxTargetCount)).ToArray());
        }
        return candidates.MaxTargetCount > 0;
    }

    private static IEnumerable<IReadOnlyList<int>> Subsets(int[] seats, int start, int[] chosen, int limit)
    {
        for (int i = start; i < seats.Length; i++)
        {
            int[] next = [.. chosen, seats[i]];
            yield return Array.AsReadOnly(next);
            if (next.Length < limit)
                foreach (var subset in Subsets(seats, i + 1, next, limit)) yield return subset;
        }
    }
}

internal sealed class GuessSlashInHandDescriptor : ProgramOwnerChoiceDescriptor<GuessSlashInHandDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.GuessSlashInHand;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.ChooseOption,
        static (_, context) => context.PublicControlValue(2));
    public override ProgramFactRequirements FactRequirements => new(Activated:
        ProgramTrackedFact.ActualPhaseEnd | ProgramTrackedFact.NativeLogicalDiscard);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new ReadTargetSet(1, 16), new CreateNumberBinding("wrong")];
}

internal sealed class AppendMistakenSlashTargetsDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.AppendMistakenSlashTargets;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.ChooseOption,
        static (_, context) => context.PublicControlValue(2));
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardUseTargetsFinalized), new RequireCardActionActor()];
    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IProgramFrameOperation<AppendMistakenSlashTargetsDescriptor>>().Begin(frame);
}

internal sealed partial class Jixu
{
    internal const string Original = "card:sp-jixu", Boundary = "card:jie-sp-jixu";
    private const int Order = 926000;
    private const SkillProgramEffectOp Guess = SkillProgramEffectOp.GuessSlashInHand;
    private const SkillProgramEffectOp Append = SkillProgramEffectOp.AppendMistakenSlashTargets;

    [ProgramCatalogValidation(Order)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id is not (Original or Boundary) && !program.Activations.Any(a => a.Effects.Any(e => e.Op is Guess or Append)) &&
            !program.Triggers.Any(t => t.Effects.Any(e => e.Op is Guess or Append))) return;
        if (program.Id is not (Original or Boundary) || program.Modifiers.Count != 0 || program.ViewAs.Count != 0 ||
            program.CardPolicies.Count != 0 || program.SkillGrants.Count != 0 || program.BooleanStates.Count != 0 ||
            program.Activations is not [{ Id: "guess", UsageGroup: "guess", MinTargets: 1, MaxTargets: 16,
                MinCards: 0, MaxCards: 0, TargetKind: SkillProgramTargetKind.OtherLiving, UsesPerPhase: 1,
                UsesPerGame: null, UsesPerTurn: null, MarkerCost: null, CardCountExpression: null,
                ContinueAfterOwnerDeath: false, Condition.Kind: SkillProgramConditionKind.Always,
                Effects: [{ Op: Guess, Target: SkillProgramEffectTarget.Owner },
                    { Op: SkillProgramEffectOp.Draw, Target: SkillProgramEffectTarget.Owner, AwaitMovementTriggers: true,
                      AmountExpression: { Op: "number", Name: "wrong" }, FromBottom: false, ResultBind: null,
                      NumberExpression: null, TargetReference: null, ReplacementSuits.Count: 0,
                      Condition: { Kind: SkillProgramConditionKind.Expression, Expression: { Op: ">", Args:
                          [{ Op: "number", Name: "wrong" }, { Op: "int", Literal: 0 }] } } }, ..] } activation] ||
            (program.Id == Boundary ? activation.Effects.Count != 2 : activation.Effects is not [_, _,
                { Op: SkillProgramEffectOp.EndCurrentPlay, Target: SkillProgramEffectTarget.Owner,
                  Condition: { Kind: SkillProgramConditionKind.Expression, Expression: { Op: "==", Args:
                      [{ Op: "number", Name: "wrong" }, { Op: "int", Literal: 0 }] } } }]) ||
            program.Triggers is not [{ Id: "append", OwnerRelation: SkillProgramCardActionOwnerRelation.Actor,
                Window: SkillProgramTriggerWindow.CardUseTargetsFinalized, UsageLimit: null,
                Condition.Kind: SkillProgramTriggerConditionKind.Always,
                Effects: [{ Op: Append, Target: SkillProgramEffectTarget.Owner }] } trigger] ||
            trigger.Optional != (program.Id == Boundary) ||
            !trigger.CardKinds.SequenceEqual(new[] { CardKind.Slash, CardKind.FireSlash, CardKind.ThunderSlash, CardKind.ColdSlash }))
            throw new InvalidOperationException($"{path}: Jixu must pair its own guess, result draw and phase Slash targets.");
    }
}
