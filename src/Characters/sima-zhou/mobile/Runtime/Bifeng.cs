using System.Text.Json.Serialization;
using CardGame.Core.EngineStates.Contracts;

namespace CardGame.Core;

[JsonDerivedType(typeof(TargetCancellationSettlementFrame), "target-cancellation-settlement")]
public abstract partial record ResolutionFrame;

public sealed record TargetCancellationSettlementFrame(long Id, long ParentFrameId, long UseId, long ActionId,
    int NextIndex = 0, int? DrawRecipient = null)
    : ResolutionFrame(Id, ResolutionFrameKind.TargetCancellationSettlement, ResolutionFrameStep.ResolvingEffect),
        INativeMovementSettlementFrame, INativeRuleHpLossFrame;

[ProgramRuntimeModule]
internal sealed class Bifeng(IProgramRuntimeFrames frames, IMatchParticipantStateAccess players,
    INativeRuleHpLoss hpLoss, IPhysicalCardDrawOperations draws, IProgramMovementWindows movement,
    ICoreMatchOutcomeWinnerAccess outcome)
{
    private const string Skill = "mobile:bifeng";
    private const int Order = 924420;

    [ProgramCatalogValidation(Order)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill) return;
        if (program.Activations.Count != 0 || program.ViewAs.Count != 0 || program.Modifiers.Count != 0 ||
            program.Triggers is not [
                { Id: "avoid", Window: SkillProgramTriggerWindow.CardUseTargetsFinalized,
                  OwnerRelation: SkillProgramCardActionOwnerRelation.Target, Optional: true, IsSkillInvocation: true,
                  UsageScope: null, UsageLimit: null, DynamicUsageLimit: null, MarkerCost: null,
                  RequireNoCardConversion: null, CardKinds.Count: 0, EvaluateConditionAtResolution: false,
                  CardCategories: [SkillProgramCardCategory.Basic, SkillProgramCardCategory.InstantTrick],
                  Condition.Kind: SkillProgramTriggerConditionKind.Always,
                  Effects: [{ Op: SkillProgramEffectOp.CancelOwnTarget, Target: SkillProgramEffectTarget.Owner,
                      MaximumTargets: 4, Condition.Kind: SkillProgramConditionKind.Always }] }])
            throw new InvalidOperationException($"{path}: Bifeng cancels only its own designation on a basic card or ordinary trick with up to four targets.");
    }

    [ProgramPipelineHook(ProgramPipelinePhase.CanOpenNativeCardUseCompletedTrigger, Order)]
    internal bool HasSettlement(CardActionContext action)
    {
        var parent = frames.Top is ProgramCardTriggerWindowFrame window ? frames.Find(window.ParentFrameId) : frames.Top;
        return parent is CardUseFrame { OwnTargetCancellations.Count: > 0 } use &&
            use.Action?.ActionId == action.ActionId && use.OwnTargetCancellations.Any(c =>
                c.ActionId == action.ActionId && c.Source.SkillId == Skill && players.At(c.Source.OwnerSeat).IsAlive);
    }

    [ProgramPipelineHook(ProgramPipelinePhase.OpenNativeCardUseCompletedTrigger, Order)]
    internal void Open(ProgramCardTriggerWindowFrame parent)
    {
        if (frames.Top != parent || !HasSettlement(parent.Action))
            throw new InvalidOperationException("Bifeng lost its completed card use.");
        var child = new TargetCancellationSettlementFrame(frames.NextId(), parent.Id, parent.ParentFrameId, parent.Action.ActionId);
        frames.Push(child);
        Continue(child);
    }

    [NativeFrameRoute(typeof(TargetCancellationSettlementFrame), 0)]
    internal void Continue(TargetCancellationSettlementFrame frame)
    {
        if (frames.Top != frame || frames.ParentOf(frame.Id) is not ProgramCardTriggerWindowFrame parent ||
            parent.Id != frame.ParentFrameId || parent.ParentFrameId != frame.UseId ||
            parent.Action.ActionId != frame.ActionId || frames.ParentOf(parent.Id) is not CardUseFrame use ||
            use.Action?.ActionId != frame.ActionId || (uint)frame.NextIndex > (uint)use.OwnTargetCancellations.Count ||
            parent.NativeCardUseCompletedTriggerIndex <= 0 ||
            parent.NativeCardUseCompletedTriggerOrders?[parent.NativeCardUseCompletedTriggerIndex - 1] != Order)
            throw new InvalidOperationException("Bifeng requires the original completed use and settlement cursor.");

        while (outcome._winner == Winner.None)
        {
            if (frame.DrawRecipient is { } seat)
            {
                if (movement.Begin(frame.Id, seat)) return;
                frames.ReplaceTop(frame = frame with { DrawRecipient = null });
            }
            if (frame.NextIndex == use.OwnTargetCancellations.Count) break;
            var cancellation = use.OwnTargetCancellations[frame.NextIndex];
            frames.ReplaceTop(frame = frame with { NextIndex = frame.NextIndex + 1 });
            var source = cancellation.Source;
            if (source.SkillId != Skill || !players.At(source.OwnerSeat).IsAlive) continue;
            if (cancellation.ActionId != frame.ActionId || source.BindingId != "avoid")
                throw new InvalidOperationException("Bifeng cannot settle another card's cancellation.");
            if (cancellation.AnsweredByOther)
            {
                frames.ReplaceTop(frame = frame with { DrawRecipient = source.OwnerSeat });
                draws.DrawCards(players.At(source.OwnerSeat), 2, true, new("skill-program.mobile:bifeng.draw"), source);
            }
            else if (hpLoss.Begin(frame, source.OwnerSeat, 1, Skill)) return;
        }
        frames.Pop(frame.Id, frame.Kind);
        frames.Advance(frame.ParentFrameId);
    }
}
