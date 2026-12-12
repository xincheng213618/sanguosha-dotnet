using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class GrantCaishiHandLimitDescriptor : ProgramOwnerChoiceDescriptor<GrantCaishiHandLimitDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.GrantCaishiHandLimit;
    public override ProgramContextCapability RequiredCapabilities => ProgramContextCapability.CardAction;
    public override ProgramFactRequirements FactRequirements =>
        new(Triggered: ProgramTrackedFact.ActualCardUseHistory | ProgramTrackedFact.ActualRound);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GrantTurnRuleModifier,
        static (effect, context) => context.GrantTurnRuleModifier(effect));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardUseCompleted)];

    [ProgramCatalogValidation(925300)]
    internal static void Validate(string path, SkillProgram program)
    {
        const SkillProgramEffectOp grant = SkillProgramEffectOp.GrantCaishiHandLimit;
        if (program.Id != OlJieCaishi.Skill && !program.Activations.Any(a => a.Effects.Any(e => e.Op == grant)) &&
            !program.Triggers.Any(t => t.Effects.Any(e => e.Op == grant))) return;
        if (program.Id != OlJieCaishi.Skill || program.Activations.Count != 0 || program.Modifiers.Count != 0 ||
            program.ViewAs.Count != 0 || program.Triggers is not
            [{ Id: "first-category", Window: SkillProgramTriggerWindow.CardUseCompleted, Optional: false,
               OwnerRelation: SkillProgramCardActionOwnerRelation.Actor, IncludeResponseUses: true,
               SingleActionInstance: true, IsSkillInvocation: true, SourceSkillId: null, SourceViewAsId: null,
               CardKinds.Count: 0, CardCategories.Count: 0, RequireNoCardConversion: null, MarkerCost: null,
               UsageScope: null, UsageLimit: null, DynamicUsageLimit: null, Condition.Kind: SkillProgramTriggerConditionKind.Always,
               Effects: [
                   { Op: grant, Target: SkillProgramEffectTarget.Owner },
                   { Op: SkillProgramEffectOp.SelectTarget, Target: SkillProgramEffectTarget.Owner,
                     TargetKind: SkillProgramTargetKind.AnyLiving, DeclineEndsBinding: true,
                     ActorReference: null, Zones.Count: 0, Condition.Kind: SkillProgramConditionKind.Always,
                     TargetSetExpression: { Op: "filter", Args: [{ Op: "living" }, { Op: "ruleWounded", Args: [{ Op: "it" }] }] } },
                   { Op: SkillProgramEffectOp.Recover, Target: SkillProgramEffectTarget.SelectedTarget,
                     Amount: 1, AmountExpression: null, NumberExpression: null, TargetReference: null,
                     ReplacementSuits.Count: 0, ResultBind: null, Condition.Kind: SkillProgramConditionKind.Always },
                   { Op: SkillProgramEffectOp.SkillState, Target: SkillProgramEffectTarget.Owner,
                     TargetReference: null, ResultBind: null, Condition.Kind: SkillProgramConditionKind.Always,
                     SkillState: { Action: SkillStateAction.Suppress, ChooseOne: false, While: null,
                         Match: { SkillIds: [OlJieCaishi.Skill], Filter: null, GrantIds: null },
                         Until: [{ Event: SkillStateBoundaryEvent.TurnCleanup, Participant: SkillStateSubject.TurnOwner,
                             Timing: SkillStateBoundaryTiming.Before, SkipIssued: false, Phase: null }] } }
               ] }])
            throw new InvalidOperationException($"{path}: Caishi requires the first use of each category, an optional heal and suppression for this turn.");
    }
}

public sealed partial class CharacterState
{
    internal (int Round, int Amount) CaishiBonus { get; set; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class OlJieCaishi(IProgramRuntimeFrames frames, IProgramContentQueries content,
    IMatchParticipantStateAccess players, IActualCardUseHistoryQueries uses, ICoreActualRoundProgressRoundNumberAccess round,
    CoreNativeRuleQueriesEntries rules) : IProgramFrameOperation<GrantCaishiHandLimitDescriptor>
{
    internal const string Skill = "card:ol-jie-caishi";

    private bool IsFirst(int seat, ProgramSkillWindowContext? context) =>
        round._roundNumber > 0 && context is { Window: SkillProgramTriggerWindow.CardUseCompleted,
            CardUse: { } card } && context.OwnerSeat == seat && card.ActorSeat == seat &&
        frames.Find(context.ParentFrameId) is ProgramCardTriggerWindowFrame window &&
        window.Action.ActorSeat == seat && window.Action.ActionId == card.CardActionId &&
        window.Action.EffectiveKind == card.EffectiveKind &&
        uses.IsFirstCategoryUseThisRound(card.CardActionId, seat);

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeGainQualification, 925300, SkillProgramEffectOp.GrantCaishiHandLimit)]
    internal bool Eligible(ProgramTriggerLegalityContext gate) =>
        gate.SkillId == Skill && gate.Owner.IsAlive && gate.Owner.HasHpValue && IsFirst(gate.OwnerSeat, gate.WindowContext);

    // A granted bonus outlasts the skill's suppression or loss. The round also
    // covers extra turns and response uses made during another seat's turn.
    [ProgramPipelineHook(ProgramPipelinePhase.AppendNumericRuleContributions, 925300)]
    internal void Contribute(int seat, SkillRuleQuery query, List<RuleQueryContribution> contributions)
    {
        if (query != SkillRuleQuery.HandLimit) return;
        var holder = players.At(seat);
        var (issued, amount) = holder.CaishiBonus;
        if (holder.IsAlive && holder.HasHpValue && amount > 0 && issued == round._roundNumber)
            contributions.Add(new FiniteRuleQueryContribution($"skill:{Skill}:{seat}:{issued}", SkillRuleOperation.Add, amount));
    }

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        var program = content.Skill(Skill).Program!;
        if (frame is not { SkillId: Skill, TriggerId: "first-category", InstructionIndex: 1,
                WindowContext: { } context, SelectedTargetSeats.Count: 0, SelectedCardIds.Count: 0 } ||
            frame.GameplayHash != program.GameplayHash || frames.ParentOf(frame.Id)?.Id != context.ParentFrameId ||
            !IsFirst(frame.OwnerSeat, context) || players.At(frame.OwnerSeat) is not { IsAlive: true, HasHpValue: true })
            throw new InvalidOperationException("Caishi requires the original first completed category use.");

        var owner = players.At(frame.OwnerSeat);
        var (issued, amount) = owner.CaishiBonus;
        owner.CaishiBonus = (round._roundNumber, issued == round._roundNumber ? checked(amount + 1) : 1);
        var limit = rules.GetHandLimit(owner);
        if (players.Players.Any(p => p.IsAlive && p.HasHpValue && p.Seat != owner.Seat && rules.GetHandLimit(p) > limit))
            frames.ReplaceTop(frame with { InstructionIndex = program.Triggers.Single().Effects.Count });
        return SkillProgramStepOutcome.Continue;
    }
}
