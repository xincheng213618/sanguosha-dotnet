namespace CardGame.Core;

internal interface IPersistentCombatPolicyProgramHost
{
    void SetTurnHandLimitFromPlayDamage(ProgramSkillFrame frame, SkillProgramEffect effect);
    void GrantGameFactionAttackRangeTargets(ProgramSkillFrame frame, string factionId);
}

internal interface IPlayDamageHandLimitPhaseEnd : IProgramSelectionQuery
{
    bool HasOpenRecovery(ActualDiscardRecoveryPhaseKey phase);
    IReadOnlyList<ActualPhaseEndItem> CollectRecovery(ActualDiscardRecoveryPhaseKey phase);
}

public sealed partial class SkillProgramEffect
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? PhaseEndRecoveryTrigger { get; internal init; }
}

internal sealed class SetTurnHandLimitFromPlayDamageDescriptor : ProgramOperationDescriptorBase
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.SetTurnHandLimitFromPlayDamage;
    public override ISkillProgramEffectHandler Handler { get; } = new SetTurnHandLimitFromPlayDamageHandler();
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GrantTurnRuleModifier, static (_, _) => { });
    public override SkillProgramEffect Parse(ProgramOperationNodeReader r)
    {
        r.AllowOnly("op", "target", "condition", "drawResultBind", "phaseEndRecoveryTrigger");
        var draw = r.OptionalIdentifier("drawResultBind");
        var recovery = r.OptionalIdentifier("phaseEndRecoveryTrigger");
        if ((draw is null) != (recovery is null))
            throw new InvalidOperationException($"Invalid skill program at {r.Path}: damage-derived hand limit recovery requires a draw result and phase-end trigger together.");
        var effect = new SkillProgramEffect(Op, FilterBoundCardsProgramOperationDescriptor.Owner(r), 0, r.Condition(), sourceBind: draw)
        { PhaseEndRecoveryTrigger = recovery };
        RequireAlways(effect, r.Path);
        return effect;
    }
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        effect.SourceBind is { } result
            ? [new RequireTriggerWindow(SkillProgramTriggerWindow.PlayPhaseStarting), new ReadCardSet(result)]
            : [new RequireTriggerWindow(SkillProgramTriggerWindow.PlayPhaseStarting)];

    internal static void ValidateBindings(string path, IReadOnlyList<SkillProgramTrigger> triggers)
    {
        foreach (var start in triggers)
        {
            for (var index = 0; index < start.Effects.Count; index++)
            {
                if (start.Effects[index] is not { Op: SkillProgramEffectOp.SetTurnHandLimitFromPlayDamage,
                    SourceBind: { } draw, PhaseEndRecoveryTrigger: { } recovery }) continue;
                var ending = triggers.SingleOrDefault(trigger => trigger.Id == recovery);
                if (start.Window != SkillProgramTriggerWindow.PlayPhaseStarting || start.Subject != SkillProgramTriggerSubject.Owner ||
                    index != start.Effects.Count - 1 || index == 0 || !IsRecoveryPayment(start.Effects[index - 1], draw) ||
                    !IsRecoveryBinding(ending))
                    throw new InvalidOperationException($"Invalid skill program at {path}.triggers: damage-derived hand limit recovery requires the owner's completed draw and exact phase-end recovery binding.");
            }
        }
    }

    internal static bool IsRecoveryPayment(SkillProgramEffect effect, string result) =>
        effect is { Op: SkillProgramEffectOp.Draw, Target: SkillProgramEffectTarget.Owner, TargetReference: null,
            AwaitMovementTriggers: true, Condition.Kind: SkillProgramConditionKind.Always } && effect.ResultBind == result;

    internal static bool IsRecoveryBinding(SkillProgramTrigger? trigger) =>
        trigger is { Window: SkillProgramTriggerWindow.ActualPhaseEnded, Subject: SkillProgramTriggerSubject.Owner,
            Optional: false, IsSkillInvocation: false, Condition.Kind: SkillProgramTriggerConditionKind.Always,
            MarkerCost: null, UsageScope: null, Invocation: null,
            Effects: [{ Op: SkillProgramEffectOp.Recover, Target: SkillProgramEffectTarget.Owner, TargetReference: null,
                Amount: 1, AmountExpression: null, NumberExpression: null, Condition.Kind: SkillProgramConditionKind.Always }] };

    internal static bool HasCompletedRecoveryDraw(ProgramSkillFrame frame, SkillProgramTrigger trigger)
    {
        var cursor = frame.InstructionIndex;
        return cursor >= 1 && cursor < trigger.Effects.Count &&
            trigger.Effects[cursor] is { Op: SkillProgramEffectOp.SetTurnHandLimitFromPlayDamage,
                SourceBind: { } result, PhaseEndRecoveryTrigger: not null } &&
            IsRecoveryPayment(trigger.Effects[cursor - 1], result) &&
            frame.InstructionDelivery is { Operation: SkillProgramEffectOp.Draw } delivery && delivery.InstructionIndex == cursor &&
            frame.CardSetBindings.Any(binding => binding.Name == result);
    }
}

internal sealed class GrantGameFactionAttackRangeTargetsDescriptor : ProgramOperationDescriptorBase
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.GrantGameFactionAttackRangeTargets;
    public override ISkillProgramEffectHandler Handler { get; } = new GrantGameFactionAttackRangeTargetsHandler();
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GrantTurnCardTargetRestriction, static (_, _) => { });
    public override SkillProgramEffect Parse(ProgramOperationNodeReader r)
    {
        r.AllowOnly("op", "target", "providerFactionId", "condition");
        var effect = new SkillProgramEffect(Op, FilterBoundCardsProgramOperationDescriptor.Owner(r), 0, r.Condition(),
            providerFactionId: r.RequiredIdentifier("providerFactionId"));
        RequireAlways(effect, r.Path);
        return effect;
    }
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) => [new ReadTargetSet(1, 2)];
}

public sealed class SetTurnHandLimitFromPlayDamageHandler : ISkillProgramEffectHandler
{
    public SkillProgramEffectOp Op => SkillProgramEffectOp.SetTurnHandLimitFromPlayDamage;
    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat, ISkillProgramEffectHost host)
    {
        host.GetCapability<IPersistentCombatPolicyProgramHost>().SetTurnHandLimitFromPlayDamage(frame, effect);
        return SkillProgramStepOutcome.Continue;
    }
}
public sealed class GrantGameFactionAttackRangeTargetsHandler : ISkillProgramEffectHandler
{
    public SkillProgramEffectOp Op => SkillProgramEffectOp.GrantGameFactionAttackRangeTargets;
    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat, ISkillProgramEffectHost host)
    {
        host.GetCapability<IPersistentCombatPolicyProgramHost>().GrantGameFactionAttackRangeTargets(frame, effect.ProviderFactionId!);
        return SkillProgramStepOutcome.Continue;
    }
}
