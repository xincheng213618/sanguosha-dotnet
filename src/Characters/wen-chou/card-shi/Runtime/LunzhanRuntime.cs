using System.Text.Json.Serialization;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;
using CardGame.Core.RuntimeSkills;

namespace CardGame.Core;

public enum LunzhanStage { Choosing, Payment, Duel, Recovery }

[JsonDerivedType(typeof(LunzhanFrame), "card-shi-lunzhan")]
public abstract partial record ResolutionFrame;

public sealed record LunzhanFrame(long Id, long ParentFrameId, CardConversionSource Source,
    IReadOnlyList<int> Targets, LunzhanStage Stage = LunzhanStage.Choosing,
    ResolutionFrameStep Step = ResolutionFrameStep.AwaitingResponse)
    : ResolutionFrame(Id, ResolutionFrameKind.CardShiLunzhan, Step), INativeMovementSettlementFrame, INativeRuleRecoveryFrame
{
    private readonly IReadOnlyList<int> _targets = Array.AsReadOnly(Targets.ToArray());
    public IReadOnlyList<int> Targets { get => _targets; init => _targets = Array.AsReadOnly(value.ToArray()); }
}

[ProgramRuntimeModule]
[ProgramPassiveFactRequirements(Skill, ProgramTrackedFact.ActualCardUseHistory | ProgramTrackedFact.NativeLogicalDiscard)]
internal sealed class LunzhanRuntime(IActualCardUseHistoryQueries history, IProgramTurnQueries turn,
    IProgramPhaseQueries phase, IMatchParticipantStateAccess participants,
    CoreGameEngineNationalSkillsEntries skills, CorePhysicalOwnedCardQueriesEntries owned,
    IOwnedCardMoveQueries moves, INativeLogicalDiscardOperations discard, IProgramMovementWindows movement,
    IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts, INativeProgramDuelUses duels,
    IPhysicalCardDrawOperations draw, CoreNativeRuleQueriesEntries rules,
    INativeRuleRecovery recovery, IProgramRuntimeEvents events, IProgramEventHistoryQueries journal,
    ICoreMatchOutcomeWinnerAccess outcome)
{
    private const string Skill = "card:shi-lunzhan";
    private const string Binding = "common-target-duel";
    private const string HandLimitState = "issued-duel-targets";
    private const string PromptAction = "card-shi-lunzhan";
    private const int TriggerOrder = 10;
    private static CardMoveReason DiscardReason => new("skill-program.card:shi-lunzhan.cost");
    private static CardMoveReason DrawReason => new("skill-program.card:shi-lunzhan.refill");

    [ProgramPipelineHook(ProgramPipelinePhase.CanOpenNativeCardUseCompletedTrigger, TriggerOrder)]
    internal bool CanOffer(CardActionContext action) => FindTargets(action).Length > 0 && EligibleGroups(action.ActorSeat).Any();

    [ProgramPipelineHook(ProgramPipelinePhase.OpenNativeCardUseCompletedTrigger, TriggerOrder)]
    internal void Open(ProgramCardTriggerWindowFrame parent)
    {
        var owner = participants.At(parent.Action.ActorSeat);
        var source = new CardConversionSource(Skill, Binding, owner.Seat, skills.GetRuntimeSkillInstanceId(owner, Skill));
        var frame = new LunzhanFrame(frames.NextId(), parent.Id, source, FindTargets(parent.Action));
        var choices = Choices(frame);
        frames.Push(frame);
        if (!owner.IsHuman)
        {
            var selected = choices.Where(choice => choice.Cards.Count > 0).MinBy(choice => choice.Cards.Count);
            ResolveChoice(frame, selected is { Cards.Count: <= 2 } ? selected : choices[^1]);
            return;
        }
        const string instruction = "选择要弃置的一种基本牌。你将弃置全部同名手牌，并对共同目标使用一张【决斗】。";
        prompts.Set(new(DecisionKind.ProgramTrigger, owner.Seat, instruction,
            choices.SelectMany(choice => choice.Cards).ToArray(), frame.Targets, owner.Seat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(Skill, "轮战", "轮战", instruction)
        }, isHuman: true);
    }

    [ProgramAnswer(PromptAction)]
    internal void Answer(PromptChoice choice)
    {
        if (frames.Top is not LunzhanFrame { Stage: LunzhanStage.Choosing } frame ||
            prompts.Current?.PlayerSeat != frame.Source.OwnerSeat ||
            Choices(frame).SingleOrDefault(available => available.Id == choice.Id) is not { } accepted ||
            !accepted.Cards.SequenceEqual(choice.Cards) || !accepted.Targets.SequenceEqual(choice.Targets))
            throw new InvalidOperationException("轮战需要当前提示中的完整同名手牌费用。");
        prompts.Clear();
        ResolveChoice(frame, accepted);
    }

    [NativeFrameRoute(typeof(LunzhanFrame), 0)]
    internal void Continue(LunzhanFrame frame)
    {
        var parent = Parent(frame);
        var seat = frame.Source.OwnerSeat;
        switch (frame.Stage)
        {
            case LunzhanStage.Payment:
                if (movement.Begin(frame.Id, seat))
                    return;
                if (outcome._winner != Winner.None || !duels.CanIssue(seat, frame.Targets))
                {
                    Finish(frame);
                    return;
                }
                frames.ReplaceTop(frame = frame with { Stage = LunzhanStage.Duel });
                ChangeHandLimit(frame, frame.Targets.Count);
                duels.Begin(frame, parent.ParentFrameId, seat, frame.Targets);
                break;
            case LunzhanStage.Duel:
                var result = duels.TakeResult(frame);
                if (result is null)
                    throw new InvalidOperationException("轮战失去了原生决斗的结算结果。");
                if (result.LostLastHand || outcome._winner != Winner.None || !participants.At(seat).IsAlive)
                {
                    Finish(frame);
                    return;
                }
                frame = (LunzhanFrame)frames.Find(frame.Id)!;
                frames.ReplaceTop(frame = frame with { Stage = LunzhanStage.Recovery });
                if (recovery.Begin(frame, seat, seat, 1))
                    return;
                ResetHandLimit(frame);
                Finish(frame);
                break;
            case LunzhanStage.Recovery:
                ResetHandLimit(frame);
                Finish(frame);
                break;
            default:
                throw new InvalidOperationException("轮战正在等待费用选择。");
        }
    }

    [ProgramPipelineHook(ProgramPipelinePhase.CompleteMovementBatch, 82010)]
    internal CardMovementBatchContext RefillAfterLastHandLoss(CardMovementBatchBuilder _, CardMovementBatchContext batch)
    {
        if (duels.FindLastHandLoss(batch)?.NativeProgramDuel is not { } origin ||
            frames.Find(origin.OwnerFrameId) is not LunzhanFrame { Stage: LunzhanStage.Duel } frame)
            return batch;
        var holder = participants.At(frame.Source.OwnerSeat);
        var count = rules.GetHandLimit(holder) - owned.GetHand(holder).Count;
        if (holder.IsAlive && count > 0)
            draw.DrawCards(holder, count, log: true, DrawReason, frame.Source);
        return batch;
    }

    private void ResolveChoice(LunzhanFrame frame, PromptChoice accepted)
    {
        var seat = frame.Source.OwnerSeat;
        _ = Parent(frame);
        if (accepted.Cards.Count == 0 || !duels.CanIssue(seat, frame.Targets) ||
            !skills.HasRuntimeSkillInstance(participants.At(seat), Skill, frame.Source.SkillInstanceId))
        {
            Finish(frame);
            return;
        }
        var payment = EligibleGroups(seat).Single(group => group.Select(card => card.Id).SequenceEqual(accepted.Cards));
        frames.ReplaceTop(frame = frame with { Stage = LunzhanStage.Payment, Step = ResolutionFrameStep.ResolvingEffect });
        discard.MoveCards(seat, seat, payment, CardLocation.Hand(seat), DiscardReason);
        if (frames.Top?.Id == frame.Id)
            Continue(frame);
    }

    private int[] FindTargets(CardActionContext action)
    {
        var owner = action.ActorSeat;
        if (phase.Phase != TurnPhase.Play || turn.CurrentSeat != owner || turn.TurnOwnerSeat != owner ||
            !participants.At(owner).IsAlive || !skills.HasRuntimeSkill(participants.At(owner), Skill) ||
            history.FindAction(action.ActionId) is not { AcceptedActorSeat: var declarer, Phase: TurnPhase.Play, HistoryPoint: { } point }
                || declarer != owner || point.ActualTurn != turn.TurnNumber ||
            frames.Top is not { } active ||
            (active as CardUseFrame ?? frames.ParentOf(active.Id) as CardUseFrame) is not { } currentUse ||
            currentUse.Action?.ActionId != action.ActionId ||
            currentUse.NativeProgramDuel is { } origin && frames.Find(origin.OwnerFrameId) is LunzhanFrame)
            return [];

        if (history.FindPreviousActualUseTargets(currentUse.Id, owner) is not { } earlier)
            return [];
        var common = ActualCardUseTargets.PrincipalTargets(action).Intersect(earlier).ToArray();
        return common.Length > 0 && duels.CanIssue(owner, common) ? common : [];
    }

    private IEnumerable<Card[]> EligibleGroups(int seat) => owned.GetHand(participants.At(seat))
        .Where(card => CardUseCategoryCatalog.Get(card.Kind) == CardUseCategories.Basic)
        .GroupBy(card => RuntimeRules_Core_AlternativeViewAsCosts.ProgramBasicCardName(card.Kind))
        .Where(group => group.All(card => !moves.IsSelfHandCategoryDiscardForbidden(seat, card,
            CardLocation.Hand(seat), OwnedCardMoveIntent.Discard)))
        .OrderBy(group => group.Key)
        .Select(group => group.ToArray());

    private IReadOnlyList<PromptChoice> Choices(LunzhanFrame frame)
    {
        PromptChoice Choice(string key, string label, IReadOnlyList<int> cards) => new(
            new ChoiceId($"{PromptAction}.{frame.Id}.{key}"), label, cards, cards.Count == 0 ? [] : frame.Targets,
            new Dictionary<string, string> { ["program-action"] = PromptAction });
        return [.. EligibleGroups(frame.Source.OwnerSeat).Select(group =>
        {
            var name = RuntimeRules_Core_AlternativeViewAsCosts.ProgramBasicCardName(group[0].Kind);
            return Choice(name.ToString(), $"弃置全部【{CardCatalog.Get(name).DisplayName}】（{group.Length}张）",
                group.Select(card => card.Id).ToArray());
        }), Choice("decline", "不发动轮战", [])];
    }

    private void ResetHandLimit(LunzhanFrame frame)
    {
        var total = journal.Read<ProgramPersistentHandLimitChangedEvent>()
            .Where(item => item.OwnerSeat == frame.Source.OwnerSeat && item.TargetSeat == frame.Source.OwnerSeat &&
                item.SkillId == Skill && item.SkillInstanceId == frame.Source.SkillInstanceId && item.StateId == HandLimitState)
            .Sum(item => item.Amount);
        if (total != 0)
            ChangeHandLimit(frame, -total);
    }

    private void ChangeHandLimit(LunzhanFrame frame, int amount) => events.AdvanceFact(new ProgramPersistentHandLimitChangedEvent(
        frame.Source.OwnerSeat, Skill, frame.Source.SkillInstanceId, HandLimitState, amount, frame.Source.OwnerSeat));

    private ProgramCardTriggerWindowFrame Parent(LunzhanFrame frame) =>
        frames.ParentOf(frame.Id) is ProgramCardTriggerWindowFrame parent && parent.Id == frame.ParentFrameId &&
        parent.Action.ActorSeat == frame.Source.OwnerSeat && parent.NativeCardUseCompletedTriggerIndex > 0 &&
        parent.NativeCardUseCompletedTriggerOrders?[parent.NativeCardUseCompletedTriggerIndex - 1] == TriggerOrder
            ? parent : throw new InvalidOperationException("轮战失去了原用牌完成窗口。");

    private void Finish(LunzhanFrame frame)
    {
        frames.Pop(frame.Id, frame.Kind);
        frames.Advance(frame.ParentFrameId);
    }
}
