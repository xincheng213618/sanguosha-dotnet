namespace CardGame.Core;

internal sealed class GrantTurnOwnerSlashFromDiscardDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.GrantTurnOwnerSlashFromDiscard;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GrantTurnRuleModifier,
        static (effect, context) => context.GrantTurnRuleModifier(effect));

    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target", "sourceBind", "condition");
        var effect = new SkillProgramEffect(Op, FilterBoundCardsProgramOperationDescriptor.Owner(reader), 0,
            reader.Condition(), sourceBind: reader.RequiredIdentifier("sourceBind"),
            ruleQuery: SkillRuleQuery.SlashLimit, ruleOperation: SkillRuleOperation.Add);
        RequireAlways(effect, reader.Path);
        return effect;
    }

    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new ReadCardSet(effect.SourceBind!)];

    [ProgramCatalogValidation(925010)]
    internal static void Validate(string id, SkillProgram program)
    {
        foreach (var effects in program.Triggers.Select(t => t.Effects).Concat(program.Activations.Select(a => a.Effects)))
        for (var index = 0; index < effects.Count; index++)
        {
            if (effects[index].Op != SkillProgramEffectOp.GrantTurnOwnerSlashFromDiscard) continue;
            if (index == 0 || effects[index - 1] is not
                { Op: SkillProgramEffectOp.MoveBoundCards, Destination: SkillProgramCardDestination.DiscardPile,
                  Condition.Kind: SkillProgramConditionKind.Always, AwaitMovementTriggers: true } ||
                effects[index - 1].ResultBind != effects[index].SourceBind)
                throw new InvalidOperationException($"{id}: the turn owner's Slash allowance requires the preceding discard result.");
        }
    }

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host)
    {
        var turn = host.GetCapability<IProgramTurnQueries>();
        var result = ProgramBoundCardRuntime.GetProgramCardSet(frame, effect.SourceBind!);
        if (frame.OwnerSeat != targetSeat || turn.TurnNumber <= 0 || turn.TurnOwnerTurn != turn.TurnNumber ||
            !result.IsReadOnlySnapshot || result.SourceLocations.Count != result.CardIds.Count ||
            result.SourceLocations.Any(location => location.Zone is not (CardZoneKind.DiscardPile or CardZoneKind.OutsideGame)))
            throw new InvalidOperationException("A Slash allowance requires the completed discard in the active turn.");

        // Movement children may already have reclaimed cards from the pile. Count the original paid entities.
        if (result.CardIds.Count != 0)
            host.GetCapability<IProgramTurnModifiers>().Grant(frame, SkillRuleQuery.SlashLimit, SkillRuleOperation.Add,
                result.CardIds.Count, affectedSeat: turn.TurnOwnerSeat);
        return SkillProgramStepOutcome.Continue;
    }
}
