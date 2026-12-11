using System.Text.Json.Serialization;
using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;
using CardGame.Core.RuntimeSkills;

namespace CardGame.Core;

public sealed record HuiruiDesignation(int RecipientSeat, int Count);

[JsonDerivedType(typeof(HuiruiFrame), "card-shi-huirui")]
public abstract partial record ResolutionFrame;

public sealed record HuiruiFrame(long Id, long ParentFrameId, long NativeUseId, long ActionId,
    CardConversionSource Source, int ActualTurn, int PhaseInstanceId, IReadOnlyList<HuiruiDesignation> Designations,
    int Index = 0, bool DrawingChildren = false)
    : ResolutionFrame(Id, ResolutionFrameKind.CardShiHuirui, ResolutionFrameStep.ResolvingEffect), INativeMovementSettlementFrame
{
    private readonly IReadOnlyList<HuiruiDesignation> _designations = Array.AsReadOnly(Designations.ToArray());
    public IReadOnlyList<HuiruiDesignation> Designations
    { get => _designations; init => _designations = Array.AsReadOnly(value.ToArray()); }
}

public sealed record HuiruiHandLimitPenalty(CardConversionSource Source, long ActionId, int RecipientSeat, int IssuedActualTurn);
public sealed record HuiruiHandLimitChangedEvent(HuiruiHandLimitPenalty Penalty, int Amount) : IGameEvent;

[ProgramRuntimeModule]
[ProgramPassiveFactRequirements(Skill, ProgramTrackedFact.ActualCardUseHistory | ProgramTrackedFact.ActualTurnReturn)]
internal sealed class HuiruiRuntime(IActualCardUseHistoryQueries history, IProgramTurnQueries turn,
    IMatchParticipantStateAccess participants, ICoreMatchOutcomeStatusWinnerAccess match,
    CoreGameEngineNationalSkillsEntries skills, CorePhysicalOwnedCardQueriesEntries owned,
    CoreGameEngineCardUseLifecycleEntries cardUse, IProgramRuntimeFrames frames, IProgramRuntimeEvents events,
    IProgramEventHistoryQueries journal,
    INativeDrawAttemptRuntime attempts, IPhysicalCardDrawOperations draw, IProgramMovementWindows movement)
{
    internal const string Skill = "card:shi-huirui";
    private const string Binding = "damage-card-designation";
    private const int TriggerOrder = 84210;
    private static CardMoveReason DrawReason => new("skill-program.card:shi-huirui.draw");

    [ProgramPipelineHook(ProgramPipelinePhase.CanOpenNativeCardTargetsFinalizedTrigger, TriggerOrder)]
    internal bool CanOffer(CardActionContext action) => match._winner == Winner.None && turn.TurnNumber > 0 &&
        action.Type == CardActionType.Use && IsDamageCard(action.EffectiveKind) &&
        ActualCardUseTargets.PrincipalTargets(action).Length > 0 && participants.At(action.ActorSeat) is { IsAlive: true } owner &&
        skills.HasRuntimeSkill(owner, Skill) && OriginalUse(action) is { } use &&
        history.FindFinalizedUse(use.Id)?.Action.ActionId == action.ActionId;

    [ProgramPipelineHook(ProgramPipelinePhase.OpenNativeCardTargetsFinalizedTrigger, TriggerOrder)]
    internal void Open(ProgramCardTriggerWindowFrame parent)
    {
        var action = parent.Action;
        if (OriginalUse(action) is not { } use || history.FindFinalizedUse(use.Id) is not { HistoryPoint: { } point } finalized ||
            finalized.Action.ActionId != action.ActionId || finalized.ActualTurn != turn.TurnNumber)
            throw new InvalidOperationException("Huirui requires the original actual damage-card designation.");

        var owner = participants.At(action.ActorSeat);
        var facts = history.ReadCardUseFacts(point, CardUseHistoryView.Finalizations);
        var counts = facts.Where(fact => fact.ActorSeat == owner.Seat && fact.Type == CardActionType.Use &&
                fact.EffectiveKind is { } kind && IsDamageCard(kind))
            .SelectMany(fact => fact.PrimaryTargets ?? []).GroupBy(seat => seat)
            .ToDictionary(group => group.Key, group => group.Count());
        var designations = ActualCardUseTargets.PrincipalTargets(action)
            .Select(seat => new HuiruiDesignation(seat, counts.GetValueOrDefault(seat))).ToArray();
        if (designations.Any(item => item.Count <= 0))
            throw new InvalidOperationException("Huirui's finalized history is missing the current target occurrence.");

        var source = new CardConversionSource(Skill, Binding, owner.Seat, skills.GetRuntimeSkillInstanceId(owner, Skill));
        var frame = new HuiruiFrame(frames.NextId(), parent.Id, use.Id, action.ActionId, source, finalized.ActualTurn,
            finalized.PlayPhaseInstanceId, designations);
        frames.Push(frame);
        Continue(frame);
    }

    [NativeFrameRoute(typeof(HuiruiFrame), 0)]
    internal void Continue(HuiruiFrame supplied)
    {
        while (frames.Top is HuiruiFrame frame && frame.Id == supplied.Id)
        {
            var use = RequireOriginalUse(frame);
            var owner = participants.At(frame.Source.OwnerSeat);
            if (frame.DrawingChildren)
            {
                if (movement.Begin(frame.Id))
                    return;
                frames.ReplaceTop(frame with { DrawingChildren = false, Index = frame.Index + 1 });
                continue;
            }
            if (frame.NativeDraw is { } paid)
            {
                if (paid.ActiveAttemptId is not null && !paid.AttemptReturned)
                    throw new InvalidOperationException("Huirui cannot resume its draw before the original attempt returns.");
                if (!paid.AttemptReturned && attempts.TryBegin(frame))
                    return;
                frames.ReplaceTop(frame with { NativeDraw = null, DrawingChildren = true });
                if (paid.Replacement is null && owner.IsAlive && match._winner == Winner.None)
                    draw.DrawCards(owner, 1, log: true, DrawReason, frame.Source);
                continue;
            }
            if (frame.Index == frame.Designations.Count || !owner.IsAlive || match._winner != Winner.None ||
                !skills.HasRuntimeSkillInstance(owner, Skill, frame.Source.SkillInstanceId))
            {
                frames.Pop(frame.Id, frame.Kind);
                frames.Advance(frame.ParentFrameId);
                return;
            }

            var designation = frame.Designations[frame.Index];
            var recipient = participants.At(designation.RecipientSeat);
            var reduce = recipient.IsAlive && recipient.HasHpValue && designation.Count >= recipient.Hp;
            var drawCard = recipient.IsAlive && designation.Count >= owned.GetHand(recipient).Count;
            if (reduce)
                GrantPenalty(new(frame.Source, frame.ActionId, recipient.Seat, frame.ActualTurn));
            if (reduce && drawCard && use.ResponseRules?.Any(rule => rule.IsWholeUseNoResponsePolicy && rule.Source == frame.Source) != true)
                cardUse.IssueNoResponsePolicy(new(frame.ActionId, use.Id, frame.Source, frame.ActualTurn, frame.PhaseInstanceId));

            frames.ReplaceTop(drawCard
                ? frame with { NativeDraw = new(frame.Index, 1, null, SkillProgramCardSetVisibility.Private, DrawReason)
                    { Recipients = [owner.Seat], ReturnKind = NativeDrawAttemptReturnKind.NativeRule } }
                : frame with { Index = frame.Index + 1 });
        }
    }

    [ProgramPipelineHook(ProgramPipelinePhase.AppendNumericRuleContributions, TriggerOrder)]
    internal void ContributeHandLimit(int seat, SkillRuleQuery query, List<RuleQueryContribution> contributions)
    {
        if (query != SkillRuleQuery.HandLimit)
            return;
        foreach (var penalty in ActivePenalties(seat))
            contributions.Add(new FiniteRuleQueryContribution($"skill:{Skill}:{penalty.ActionId}:{seat}", SkillRuleOperation.Add, -1));
    }

    [ProgramRuleObserver(ProgramRulePhase.AfterEvent, TriggerOrder)]
    internal void ExpireHandLimit(ActualTurnCursorReturnedEvent ended)
    {
        var due = ActivePenalties(ended.OwnerSeat).Where(item => item.IssuedActualTurn <= ended.ActualTurn).ToArray();
        foreach (var penalty in due)
            events.AdvanceFact(new HuiruiHandLimitChangedEvent(penalty, 1));
    }

    private IEnumerable<HuiruiHandLimitPenalty> ActivePenalties(int recipient) =>
        journal.Read<HuiruiHandLimitChangedEvent>().Where(item => item.Penalty.RecipientSeat == recipient)
            .GroupBy(item => item.Penalty).Where(history => history.Last().Amount < 0).Select(history => history.Key);

    private void GrantPenalty(HuiruiHandLimitPenalty penalty) =>
        events.AdvanceFact(new HuiruiHandLimitChangedEvent(penalty, -1));

    private CardUseFrame? OriginalUse(CardActionContext action)
    {
        var candidate = frames.Top is ProgramCardTriggerWindowFrame parent ? frames.ParentOf(parent.Id) : frames.Top;
        return candidate is CardUseFrame use && use.Action?.ActionId == action.ActionId ? use : null;
    }

    private CardUseFrame RequireOriginalUse(HuiruiFrame frame) =>
        frames.ParentOf(frame.Id) is ProgramCardTriggerWindowFrame parent && parent.Id == frame.ParentFrameId &&
        parent.ParentFrameId == frame.NativeUseId && parent.Action.ActionId == frame.ActionId &&
        parent.Action.ActorSeat == frame.Source.OwnerSeat &&
        parent.NativeCardTargetsFinalizedTriggerOrders is { } orders &&
        parent.NativeCardTargetsFinalizedTriggerIndex > 0 && parent.NativeCardTargetsFinalizedTriggerIndex <= orders.Count &&
        orders[parent.NativeCardTargetsFinalizedTriggerIndex - 1] == TriggerOrder &&
        frames.ParentOf(parent.Id) is CardUseFrame use && use.Id == frame.NativeUseId && use.Action?.ActionId == frame.ActionId
            ? use : throw new InvalidOperationException("Huirui lost its original finalized damage-card use.");

    private static bool IsDamageCard(CardKind kind) => CoreNativeCardClassificationsRuntime.IsSlashCard(kind) ||
        RuntimeRules_Core_CommonRules.IsOrdinaryDamageTrick(kind);
}
