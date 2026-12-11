using System.Text.Json.Serialization;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

public sealed record DanshouRelayPayment(long BatchId, int InstructionIndex, int? DelegateSeat = null);

public sealed partial record ProgramSkillFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DanshouRelayPayment? DanshouRelay { get; init; }
}

[ProgramRuntimeModule]
internal sealed class DanshouRelayRuntime(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IMatchParticipantStateAccess participants, ICoreMatchOutcomeWinnerAccess outcome, IProgramContentQueries content,
    CoreGameEngineProgramCardPaymentsEntries cardPayments, IProgramBorrowedActivation borrowed)
{
    private const string Skill = "card:ol-jie-danshou";
    private const string OfferAction = "ol-jie-danshou-relay";
    private const string TargetAction = "ol-jie-danshou-relay-target";
    private const string Payment = "danshou-tail-payment";
    private const int Order = 921030;
    private const string PaymentReason = "skill-program." + Skill + "." + nameof(SkillProgramEffectOp.MoveBoundCards);

    [ProgramPipelineHook(ProgramPipelinePhase.CompleteMovementBatch, Order)]
    internal CardMovementBatchContext TrackLastHandPayment(CardMovementBatchBuilder _, CardMovementBatchContext batch)
    {
        if (batch.ParentFrameId is not { } parentId || frames.Find(parentId) is not ProgramSkillFrame frame ||
            frame.Id != frames.Top?.Id || frame.DanshouRelay is not null || FinalPayment(frame) is not { } activation ||
            batch.OriginOwnerSeat != frame.OwnerSeat || batch.OriginSkillInstanceId != frame.SkillInstanceId ||
            batch.OriginSkillId != frame.SkillId)
            return batch;

        var hand = CardLocation.Hand(frame.OwnerSeat);
        if (batch.SourceCounts.SingleOrDefault(item => item.Location == hand) is not { CountBefore: > 0, CountAfter: 0 } paid ||
            frame.CardSetBindings.SingleOrDefault(binding => binding.Name == Payment) is not { } selected ||
            batch.Movements.Count(move => move.From == hand && move.To != hand && move.Reason.Value == PaymentReason &&
                selected.CardIds.Contains(move.CardId)) != paid.CountBefore)
            return batch;

        frames.Replace(frame.Id, frame with { DanshouRelay = new(batch.Id, activation.Effects.Count) });
        return batch;
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.ActivationCompletion, Order)]
    internal bool OfferAfterPayment(ProgramSkillFrame frame)
    {
        if (frame.DanshouRelay is not { DelegateSeat: null } payment || FinalPayment(frame) is not { } activation ||
            payment.InstructionIndex != frame.InstructionIndex || frames.Top?.Id != frame.Id ||
            outcome._winner != Winner.None || !participants.At(frame.OwnerSeat).IsAlive)
            return false;

        var choices = OfferChoices(frame, activation);
        if (choices.Length == 1)
        {
            frames.ReplaceTop(frame with { DanshouRelay = null });
            return false;
        }
        if (participants.At(frame.OwnerSeat).IsHuman)
            Publish(frame, frame.OwnerSeat, "是否令一名角色执行刚才的【胆守】选项？", choices);
        else
        {
            var ownChoice = choices.FirstOrDefault(choice => choice.Targets.SequenceEqual([frame.OwnerSeat]));
            if (ownChoice is null)
            {
                frames.ReplaceTop(frame with { DanshouRelay = null });
                return false;
            }
            ChooseActor(frame, activation, frame.OwnerSeat);
        }
        return true;
    }

    [ProgramAnswer(OfferAction, TargetAction)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { DanshouRelay: { } payment } frame || FinalPayment(frame) is not { } activation ||
            payment.InstructionIndex != frame.InstructionIndex || prompts.Current?.PlayerSeat != (payment.DelegateSeat ?? frame.OwnerSeat))
            throw new InvalidOperationException("胆守需要已结算的原弃牌和当前代行提示。");

        var choices = payment.DelegateSeat is { } actorSeat ? TargetChoices(frame, activation, actorSeat) : OfferChoices(frame, activation);
        var accepted = choices.SingleOrDefault(choice => choice.Id == supplied.Id);
        if (accepted is null || !accepted.Targets.SequenceEqual(supplied.Targets))
            throw new InvalidOperationException("胆守需要从当前提示中选择合法角色。");

        prompts.Clear();
        if (payment.DelegateSeat is { } actor)
            Issue(frame, activation, actor, accepted.Targets.Single());
        else if (accepted.Targets is [var delegated])
            ChooseActor(frame, activation, delegated);
        else
            Finish(frame);
    }

    private void ChooseActor(ProgramSkillFrame frame, SkillProgramActivation activation, int actor)
    {
        var payment = frame.DanshouRelay! with { DelegateSeat = actor };
        var choices = TargetChoices(frame, activation, actor);
        if (choices.Length == 0)
            throw new InvalidOperationException("胆守代行者必须有原选项的合法目标。");
        frames.ReplaceTop(frame = frame with { DanshouRelay = payment });
        if (participants.At(actor).IsHuman)
            Publish(frame, actor, "选择一名其他角色，执行原【胆守】选项。", choices);
        else
        {
            var preferred = choices.FirstOrDefault(choice => choice.Targets.SequenceEqual(frame.SelectedTargetSeats));
            Issue(frame, activation, actor, (preferred ?? choices[0]).Targets.Single());
        }
    }

    private void Issue(ProgramSkillFrame frame, SkillProgramActivation activation, int actor, int target)
    {
        frames.ReplaceTop(frame with { DanshouRelay = null });
        borrowed.Begin(frames.ActiveProgram(frame.Id), actor, target, activation.Effects.Count - 2);
    }

    private void Finish(ProgramSkillFrame frame)
    {
        frames.ReplaceTop(frame with { DanshouRelay = null });
        frames.AdvanceProgram(frame.Id);
    }

    private SkillProgramActivation? FinalPayment(ProgramSkillFrame frame)
    {
        if (frame.SkillId != Skill || frame.TriggerId is not null || frame.IsBorrowedActivation ||
            content.Skill(Skill).Program is not { } program || program.GameplayHash != frame.GameplayHash ||
            ProgramInstructionResolver.Default.Find(program, ProgramInstructionSourceKind.Activation, frame.ActivationId)?.Activation is not { } activation ||
            frame.InstructionIndex != activation.Effects.Count || activation.Effects.Count < 3 ||
            activation.Effects[^2] is not { Op: SkillProgramEffectOp.SelectOwnedCards, ResultBind: Payment } ||
            activation.Effects[^1] is not { Op: SkillProgramEffectOp.MoveBoundCards, SourceBind: Payment,
                Destination: SkillProgramCardDestination.DiscardPile, AwaitMovementTriggers: true })
            return null;
        return activation;
    }

    private IEnumerable<CharacterState> Targets(SkillProgramActivation activation, int actor) => participants.Players.Where(target =>
        target.IsAlive && target.Seat != actor &&
        (activation.Effects[0].Op != SkillProgramEffectOp.SelectAndMoveOwnedCard ||
         cardPayments.CanSelectMovableActivationTargetCard(actor, activation.Effects[0], target.Seat)));

    private PromptChoice[] OfferChoices(ProgramSkillFrame frame, SkillProgramActivation activation) => participants.Players
        .Where(player => player.IsAlive && Targets(activation, player.Seat).Any())
        .Select(player => Choice(frame, OfferAction, $"令 {player.Name} 执行原选项", player.Seat))
        .Append(Choice(frame, OfferAction, "不委托", null)).ToArray();

    private PromptChoice[] TargetChoices(ProgramSkillFrame frame, SkillProgramActivation activation, int actor) =>
        Targets(activation, actor).Select(player => Choice(frame, TargetAction, $"对 {player.Name} 执行原选项", player.Seat)).ToArray();

    private static PromptChoice Choice(ProgramSkillFrame frame, string action, string description, int? target) =>
        new(new ChoiceId($"{action}.{frame.Id}.{target?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "skip"}"),
            description, [], target is { } seat ? [seat] : [], new Dictionary<string, string> { ["program-action"] = action });

    private void Publish(ProgramSkillFrame frame, int seat, string title, PromptChoice[] choices) =>
        prompts.Set(new(DecisionKind.ProgramTrigger, seat, title, [], choices.SelectMany(choice => choice.Targets).ToArray(), frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(Skill, "胆守", "胆守 · 代行", title)
        }, isHuman: true);
}
