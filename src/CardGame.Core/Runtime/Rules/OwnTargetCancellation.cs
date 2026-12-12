using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed record OwnTargetCancellation(long ActionId, CardConversionSource Source, bool AnsweredByOther = false);

public sealed partial record CardUseFrame
{
    internal IReadOnlyList<OwnTargetCancellation> OwnTargetCancellations { get; init; } = [];

    internal bool LostLastTarget => TargetSeats.Count == 0 && Action is { Type: CardActionType.Use } action &&
        OwnTargetCancellations.Any(entry => entry.ActionId == action.ActionId);
}

internal sealed class CancelOwnTargetDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.CancelOwnTarget;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramContextCapability RequiredCapabilities => ProgramContextCapability.CardAction;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.NullifyCurrentCardEffect,
        static (_, ai) => ai.EstimateWithdrawal());

    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target", "maximumTargets", "condition");
        var limit = reader.RequiredInt("maximumTargets");
        if (limit is < 1 or > 20)
            throw new InvalidOperationException($"{reader.Path}: expected a positive target limit up to 20.");
        var effect = new SkillProgramEffect(Op, FilterBoundCardsProgramOperationDescriptor.Owner(reader), 0,
            reader.Condition(), maximumTargets: limit);
        RequireAlways(effect, reader.Path);
        return effect;
    }

    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardUseTargetsFinalized)];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host)
    {
        host.GetCapability<IOwnTargetCancellation>().Cancel(frame, effect.MaximumTargets);
        return SkillProgramStepOutcome.Continue;
    }
}

internal sealed partial class ProgramAiEstimateContext
{
    internal void EstimateWithdrawal()
    {
        // With no remaining target a response is unlikely. Do not trade the last HP
        // for a cancellation, or give up ordinary defense to avoid a single hit.
        if (_player.Hp <= 1 || _publicContext.EligibleTargetCount is not > 1) return;
        NullifyCurrentCardEffect();
    }
}

internal interface IOwnTargetCancellation : IProgramRuntimeOperations
{
    void Cancel(ProgramSkillFrame frame, int maximumTargets);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class OwnTargetCancellationRuntime(IProgramRuntimeFrames frames, IProgramContentQueries content,
    CoreGameEngineDesignatedExtraTargetsEntries targets, CoreGameEngineProgramCardUseRolesEntries roles)
    : IOwnTargetCancellation
{
    private const int Order = 924420;

    [ProgramCatalogValidation(Order + 2)]
    internal static void Validate(string path, SkillProgram program)
    {
        foreach (var trigger in program.Triggers)
        {
            var count = trigger.Effects.Count(effect => effect.Op == SkillProgramEffectOp.CancelOwnTarget);
            if (count != 0 && (count != 1 || trigger.OwnerRelation != SkillProgramCardActionOwnerRelation.Target ||
                trigger.Window != SkillProgramTriggerWindow.CardUseTargetsFinalized ||
                trigger.CardCategories.Count == 0 || trigger.CardCategories.Any(category =>
                    category is not (SkillProgramCardCategory.Basic or SkillProgramCardCategory.InstantTrick))))
                throw new InvalidOperationException($"{path}: cancelOwnTarget requires one finalized basic or ordinary trick target.");
        }
    }

    [ProgramTargetWindow(ProgramTargetWindowStage.FinalizedInstantTrickRequirement, Order)]
    internal bool NeedsTricks(ProgramTargetCardWindowQuery query) =>
        content.HasTriggerOperation(SkillProgramEffectOp.CancelOwnTarget);

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, Order, SkillProgramEffectOp.CancelOwnTarget)]
    internal bool CanOffer(ProgramTriggerLegalityContext gate) =>
        TryUse(gate.Context, gate.OwnerSeat,
            gate.Trigger.Effects.Single(e => e.Op == SkillProgramEffectOp.CancelOwnTarget).MaximumTargets, out _);

    private bool TryUse(ProgramSkillWindowContext? context, int seat, int limit, out CardUseFrame use)
    {
        use = null!;
        if (context is not { Window: SkillProgramTriggerWindow.CardUseTargetsFinalized, CardUse: { } info } ||
            context.TargetSeat != seat || frames.Find(context.ParentFrameId) is not ProgramCardTriggerWindowFrame window ||
            window.ParentFrameId != info.ParentCardUseFrameId || window.Action.ActionId != info.CardActionId ||
            frames.Find(window.ParentFrameId) is not CardUseFrame
                { TargetIndex: 0, Action: { Type: CardActionType.Use } action } current ||
            action.ActionId != info.CardActionId || current.CardKind != info.EffectiveKind ||
            action.ActorSeat != current.SourceSeat || !action.TargetSeats.SequenceEqual(current.TargetSeats) ||
            (CoreGameEngineProgramCardPaymentsRuntime.GetProgramCardCategory(action.EffectiveKind) != SkillProgramCardCategory.Basic &&
                !CoreNativeCardClassificationsRuntime.IsOrdinaryTrick(action.EffectiveKind)) ||
            current.OwnTargetCancellations.Any(c => c.Source.OwnerSeat == seat)) return false;
        var primary = ActualCardUseTargets.PrincipalTargets(action);
        if (primary.Length > limit || !primary.Contains(seat)) return false;
        use = current;
        return true;
    }

    public void Cancel(ProgramSkillFrame frame, int maximumTargets)
    {
        frame = frames.ActiveProgram(frame.Id);
        if (!TryUse(frame.WindowContext, frame.OwnerSeat, maximumTargets, out var use))
            throw new InvalidOperationException("Target withdrawal lost its finalized native use.");
        var action = use.Action!;
        var seat = frame.OwnerSeat;
        var retained = Array.AsReadOnly(use.CardKind == CardKind.BorrowedSword
            ? use.TargetSeats.Chunk(2).Where(pair => pair[0] != seat).SelectMany(pair => pair).ToArray()
            : use.TargetSeats.Where(s => s != seat).ToArray());
        var updated = targets.CloneDesignatedExtraTargetAction(action, retained);
        var receipt = new OwnTargetCancellation(action.ActionId,
            new(frame.SkillId, frame.TriggerId!, seat, frame.SkillInstanceId));
        var prepared = use.PreparedTargetAttacks is { } old
            ? Array.AsReadOnly(old.Where(attack => attack.TargetSeat != seat).ToArray()) : null;
        var continuations = use.Continuations;
        if (continuations.FangtianHalberd is { Active: true } multi)
            continuations = continuations with { FangtianHalberd = multi with { TargetSeats = retained } };
        roles.UpdateProgramRoleCardUse(use with
        {
            OwnTargetCancellations = Array.AsReadOnly<OwnTargetCancellation>([.. use.OwnTargetCancellations, receipt]),
            TargetSeats = retained, Action = updated, TargetsAdjusted = true,
            SlashTargetsCancelled = retained.Count == 0 && CoreNativeCardClassificationsRuntime.IsSlashCard(use.CardKind),
            SequentialTrick = retained.Count == 0 ? null : use.SequentialTrick,
            PreparedTargetAttacks = prepared, CardAttack = prepared is { Count: > 0 } ? prepared[0] : use.CardAttack,
            Continuations = continuations
        }, updated);
    }

    // A counterspell replying to another counterspell shares its root's action id.
    // Only the direct reply to the card itself satisfies a withdrawn target.
    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, Order)]
    internal void OnResponse(CardActionAcceptedEvent fact)
    {
        if (fact.Action is not { Type: CardActionType.Response, ParentActionId: { } parent } response ||
            !content.HasTriggerOperation(SkillProgramEffectOp.CancelOwnTarget) ||
            frames.OfType<CardUseFrame>().LastOrDefault(u => u.Action?.ActionId == parent) is not
                { OwnTargetCancellations.Count: > 0 } use) return;
        if (response.EffectiveKind == CardKind.Nullification &&
            !frames.OfType<NullificationWindowFrame>().Any(w => w.ParentFrameId == use.Id && w.DelayedReturn is null &&
                w.ChainDepth == 1 && w.ResponseRuleNode?.Action.ActionId == response.ActionId)) return;
        RecordAnswer(use, response.ActorSeat);
    }

    // Includes group responses paid with multiple materials without an individual action window.
    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, Order + 1)]
    internal void OnGroupResponse(GroupResponseEvent fact)
    {
        if (fact.UsedResponse && frames.Find(fact.ResolutionId) is CardUseFrame
            { OwnTargetCancellations.Count: > 0 } use && use.CardKind == fact.IncomingCard)
            RecordAnswer(use, fact.ResponderSeat);
    }

    private void RecordAnswer(CardUseFrame use, int seat)
    {
        if (!use.OwnTargetCancellations.Any(c => !c.AnsweredByOther && c.Source.OwnerSeat != seat)) return;
        frames.Replace(use.Id, use with
        {
            OwnTargetCancellations = Array.AsReadOnly(use.OwnTargetCancellations.Select(c =>
                c.Source.OwnerSeat == seat ? c : c with { AnsweredByOther = true }).ToArray())
        });
    }
}
