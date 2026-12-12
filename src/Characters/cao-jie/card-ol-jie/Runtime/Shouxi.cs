using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class ResolveOlJieShouxiDescriptor : ProgramOwnerChoiceDescriptor<ResolveOlJieShouxiDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveOlJieShouxi;
    public override ProgramContextCapability RequiredCapabilities => ProgramContextCapability.CardAction;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(2));
    public override ProgramFactRequirements FactRequirements => new(Triggered:
        ProgramTrackedFact.NativeLogicalDiscard | ProgramTrackedFact.NativeProgramDiscardSource);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) => [];
}

internal sealed record ShouxiRefill(int Seat, string Instance, string Hash);
internal sealed record ShouxiSelection(IReadOnlyList<int> Cards, bool Issued = false);

public sealed partial record CardUseFrame
{
    internal IReadOnlyList<ShouxiRefill> ShouxiRefills { get; init; } = [];
}

public sealed partial record ProgramSkillFrame
{
    internal ShouxiSelection? ShouxiSelection { get; init; }
    internal int? ShouxiDrawCount { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed partial class OlJieShouxi(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IMatchParticipantStateAccess players, ICardZoneQueries zones,
    IOwnedCardMoveQueries moves, IProgramCardSnapshotQueries snapshots, INativeLogicalDiscardOperations discards,
    IProgramChildWindows children, CoreGameEngineCardActionsEntries actions, IProgramTriggerQueries triggers,
    CoreNativeRuleQueriesEntries rules, IProgramOperationDraws draws)
    : IProgramFrameOperation<ResolveOlJieShouxiDescriptor>
{
    private const string Skill = "card:ol-jie-shouxi", Retaliate = "retaliate", Refill = "refill";
    private const int Order = 925200;
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.ResolveOlJieShouxi;
    private static CardMoveReason Reward => new("skill-program.card:ol-jie-shouxi.draw");

    [ProgramCatalogValidation(Order)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op == Op)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == Op))) return;
        if (program.Id != Skill || program.Activations.Count != 0 || program.ViewAs.Count != 0 ||
            program.Modifiers.Count != 0 || program.Triggers.Any(t =>
                t.OwnerRelation != SkillProgramCardActionOwnerRelation.Target || t.IncludeResponseUses ||
                t.CardKinds.Count != 0 || t.CardCategories.Count != 0 || t.RequireNoCardConversion is not null ||
                t.MarkerCost is not null || t.DynamicUsageLimit is not null ||
                t.Condition.Kind != SkillProgramTriggerConditionKind.Always) ||
            program.Triggers is not [
                { Id: Retaliate, Window: SkillProgramTriggerWindow.CardUseTargetsFinalized, Optional: true,
                  IsSkillInvocation: true, UsageScope: SkillUsageScope.Turn, UsageLimit: 1,
                  Effects: [{ Op: Op, Target: SkillProgramEffectTarget.Owner },
                      { Op: SkillProgramEffectOp.Damage, Target: SkillProgramEffectTarget.Owner, Amount: 1,
                        TargetReference.Kind: ProgramParticipantRef.Actor, ActorReference: null, DamageNature: null,
                        Condition.Kind: SkillProgramConditionKind.Always }] },
                { Id: Refill, Window: SkillProgramTriggerWindow.CardUseCompleted, Optional: false,
                  IsSkillInvocation: false, UsageScope: null, UsageLimit: null,
                  Effects: [{ Op: Op, Target: SkillProgramEffectTarget.Owner }] }])
            throw new InvalidOperationException($"{path}: Shouxi requires one paid retaliation and its original use's refill.");
    }

    private CardUseFrame? Original(ProgramSkillWindowContext context, int owner) =>
        context is { CardUse: { } card } && context.OwnerSeat == owner && context.TargetSeat == owner &&
        frames.Find(context.ParentFrameId) is ProgramCardTriggerWindowFrame window &&
        window.ParentFrameId == card.ParentCardUseFrameId && window.Action.ActionId == card.CardActionId &&
        CoreGameEngineCardActionsRuntime.GetCardActionWindow(window) == context.Window &&
        frames.Find(window.ParentFrameId) is CardUseFrame { Action: { Type: CardActionType.Use } action } use &&
        action.ActionId == card.CardActionId && action.ActorSeat == card.ActorSeat &&
        action.EffectiveKind == card.EffectiveKind && ChangeParticipantMarkerDescriptor.IsDamageCard(card.EffectiveKind)
            ? use : null;

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, Order, Op)]
    internal bool Eligible(ProgramTriggerLegalityContext gate)
    {
        if (gate.SkillId != Skill || !gate.Owner.IsAlive ||
            Original(gate.Context, gate.OwnerSeat) is not { Action: { } action } use) return false;
        return gate.Trigger.Id switch
        {
            Retaliate => ActualCardUseTargets.PrincipalTargets(action).Contains(gate.OwnerSeat) &&
                !use.ShouxiRefills.Any(r => r.Seat == gate.OwnerSeat) &&
                Available(gate.OwnerSeat).Any(card => ChangeParticipantMarkerDescriptor.IsDamageCard(card.Kind)),
            Refill => Retain(gate.Candidate, gate.Context),
            _ => false
        };
    }

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frame is not { SkillId: Skill, InstructionIndex: 1, ShouxiSelection: null, ShouxiDrawCount: null,
                WindowContext: { } context } || frames.ParentOf(frame.Id)?.Id != context.ParentFrameId ||
            Original(context, frame.OwnerSeat) is not { } use || frame.GameplayHash != content.Skill(Skill).Program!.GameplayHash)
            throw new InvalidOperationException("Shouxi lost the original card use.");
        if (frame.TriggerId == Retaliate)
        {
            Offer(frame, []);
            return SkillProgramStepOutcome.AwaitChoice;
        }

        var grant = new ShouxiRefill(frame.OwnerSeat, frame.SkillInstanceId, frame.GameplayHash);
        if (frame.TriggerId != Refill || !use.ShouxiRefills.Contains(grant))
            throw new InvalidOperationException("Shouxi has no remaining refill for this recipient.");
        frames.Replace(use.Id, use with { ShouxiRefills = use.ShouxiRefills.Where(r => r != grant).ToArray() });
        var count = rules.GetHandLimit(players.At(frame.OwnerSeat)) - zones.Count(CardLocation.Hand(frame.OwnerSeat));
        if (count <= 0) return SkillProgramStepOutcome.Continue;
        frames.ReplaceTop(frame = frame with { ShouxiDrawCount = count });
        return draws.BeginOperationProgramDraw(frame, frame.OwnerSeat, count, Reward);
    }

    // The native resolution ID distinguishes this card from its retaliation, other nested
    // damage and later uses. A hit only consumes the entitlement of the actual recipient.
    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, Order)]
    internal void Hit(DamageAppliedEvent damage)
    {
        if (damage is not { Amount: > 0, SourceCardUseResolutionId: { } id } ||
            frames.Find(id) is not CardUseFrame { ShouxiRefills.Count: > 0 } use ||
            !use.ShouxiRefills.Any(r => r.Seat == damage.TargetSeat)) return;
        frames.Replace(id, use with { ShouxiRefills = use.ShouxiRefills.Where(r => r.Seat != damage.TargetSeat).ToArray() });
    }

    [ProgramPipelineHook(ProgramPipelinePhase.CollectIssuedCardTrigger, Order)]
    internal void Collect(CardActionContext action, SkillProgramTriggerWindow window, List<ProgramCardTriggerCandidate> candidates)
    {
        if (window != SkillProgramTriggerWindow.CardUseCompleted) return;
        candidates.RemoveAll(c => c.SkillId == Skill && c.TriggerId == Refill);
        if (frames.Top is not CardUseFrame { ShouxiRefills.Count: > 0 } use || use.Action?.ActionId != action.ActionId) return;
        foreach (var grant in use.ShouxiRefills)
        {
            if (!players.At(grant.Seat).IsAlive) continue;
            var context = actions.CreateCardActionProgramContext(action, window, 0, grant.Seat, grant.Seat,
                triggers.CaptureProgramTriggerFacts(grant.Seat) with { CardUseCausedDamage = use.CausedDamage });
            candidates.Add(new(grant.Seat, grant.Seat, Skill, Refill, grant.Hash, grant.Instance, 0, context));
        }
    }

    [ProgramTriggerProof(ProgramTriggerProofPhase.InstanceException, Order)]
    internal bool Retain(ProgramTriggerCandidate candidate, ProgramSkillWindowContext context) =>
        candidate is { SkillId: Skill, BindingId: Refill } && context.Window == SkillProgramTriggerWindow.CardUseCompleted &&
        Original(context, candidate.OwnerSeat) is { } use &&
        use.ShouxiRefills.Contains(new(candidate.OwnerSeat, candidate.SkillInstanceId, candidate.GameplayHash));

    [ProgramNativeDrawReturn(Op)]
    internal void DrawReturned(ProgramSkillFrame frame, NativeDrawOutcome result)
    {
        frame = frames.ActiveProgram(frame.Id);
        if (frame is not { SkillId: Skill, TriggerId: Refill, ShouxiDrawCount: > 0, NativeDraw: null } ||
            result.RecipientSeat != frame.OwnerSeat || result.RequestedCount != frame.ShouxiDrawCount ||
            NativeDrawProducerRuntime.CompletedOperationDraw(frame, frame.InstructionIndex, Op, Reward) != result)
            throw new InvalidOperationException("Shouxi lost its original hand refill.");
        frames.ReplaceTop(frame with { ShouxiDrawCount = null });
        frames.AdvanceProgram(frame.Id);
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    internal static bool ContinueIssued(ProgramSkillFrame frame) =>
        frame is { SkillId: Skill, TriggerId: Refill } ||
        frame is { SkillId: Skill, TriggerId: Retaliate, ShouxiSelection.Issued: true };

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    internal static bool Drain(ProgramSkillFrame frame) => frame.ShouxiDrawCount is not null;
}
