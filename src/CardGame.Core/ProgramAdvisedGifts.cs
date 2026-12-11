using System.Text.Json.Serialization;
using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;

namespace CardGame.Core;

public sealed partial record ProgramSkillFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AdvisedGiftPayment? AdvisedGiftPayment { get; init; }
}

public sealed record AdvisedGiftPayment(int InstructionIndex, int RecipientSeat, int CardId,
    long MovementSequence);

public sealed partial class CharacterState
{
    internal List<AdvisedGiftRelation> AdvisedGifts { get; } = [];
}

// A delivered relationship outlives its gift frame and is owned by its recipient.
internal sealed record AdvisedGiftRelation(long GiftFrameId, CardConversionSource Source, int CardId,
    int IssuedTurn, long? FirstActionId = null);

internal abstract class AdvisedGiftDescriptor : ProgramOperationDescriptorBase
{
    public override ISkillProgramEffectHandler Handler => new AdvisedGiftHandler(Op);

    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        if (Op == SkillProgramEffectOp.MarkAdvisedGift) reader.AllowOnly("op", "target", "sourceBind", "condition");
        else reader.AllowOnly("op", "target", "condition");
        return new(Op, FilterBoundCardsProgramOperationDescriptor.Owner(reader), 0, reader.Condition(),
            sourceBind: Op == SkillProgramEffectOp.MarkAdvisedGift ? reader.RequiredIdentifier("sourceBind") : null);
    }
}

internal sealed class DrawForAdvisedGiftDescriptor : AdvisedGiftDescriptor
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.DrawForAdvisedGift;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.Draw(new(SkillProgramEffectOp.Draw, SkillProgramEffectTarget.Owner, 1,
            new(SkillProgramConditionKind.Always, 0, []))));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) => [new ReadSelectedTarget()];
}

internal sealed class MarkAdvisedGiftDescriptor : AdvisedGiftDescriptor
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.MarkAdvisedGift;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Gift, static (_, _) => { });
    public override ProgramFactRequirements FactRequirements => new(ProgramTrackedFact.ActualCardUseHistory,
        ProgramTrackedFact.ActualCardUseHistory);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new ReadSelectedTarget(), new RequireOwnedCardSet(effect.SourceBind!, SkillProgramEffectTarget.Owner, 1,
            [CardZoneKind.Hand, CardZoneKind.Equipment]), new ReadSingleCardSet(effect.SourceBind!),
            new MoveCardSet(effect.SourceBind!, null, SkillProgramCardDestination.SelectedTargetHand)];
}

internal sealed class BindAdviceRenewalDescriptor : AdvisedGiftDescriptor
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.BindAdviceRenewal;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.SelectTarget, static (_, _) => { });
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardUseCompleted), new SelectSingleTarget()];
}

internal interface IAdvisedGiftPrograms
{
    SkillProgramStepOutcome Execute(ProgramSkillFrame frame, SkillProgramEffect effect);
}

internal sealed class AdvisedGiftHandler(SkillProgramEffectOp op) : ISkillProgramEffectHandler
{
    public SkillProgramEffectOp Op => op;
    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int seat,
        ISkillProgramEffectHost host) => host.GetCapability<IAdvisedGiftPrograms>().Execute(frame, effect);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class AdvisedGiftRuntime(IProgramRuntimeFrames frames, IMatchParticipantStateAccess participants,
    ICoreActualTurnProgressCurrentSeatTurnNumberAccess turn, IKernelSkillRuntimeStateAccess skills,
    IProgramOperationDraws draws, IProgramBoundCardFacts cards, IProgramBoundCardMovementOperations movement,
    IProgramMovementWindows movementWindows, IProgramMovementReturns movementReturns,
    INativeGivenCardOperations given, ICardEntityMarkOperations marks, IProgramDrawOperations drawResults,
    IBoundCardMovementContinuationHost drawMovements) : IAdvisedGiftPrograms
{
    private const string GiftMark = "advised-gift";

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, 78211)]
    internal bool AllowsRenewal(ProgramTriggerCandidate candidate, SkillProgramTrigger trigger, ProgramSkillWindowContext context) =>
        !trigger.Effects.Any(effect => effect.Op == SkillProgramEffectOp.BindAdviceRenewal) ||
        CanRenew(context, candidate.OwnerSeat, candidate.SkillId, candidate.SkillInstanceId);

    private bool CanRenew(ProgramSkillWindowContext? context, int owner, string skill, string instance) =>
        context?.CardUse is { CardActionId: { } actionId, ActorSeat: var actor } && actor != owner &&
        participants.At(actor) is { IsAlive: true } recipient && recipient.AdvisedGifts.Any(gift =>
            gift.FirstActionId == actionId && gift.Source.OwnerSeat == owner && gift.Source.SkillId == skill &&
            gift.Source.SkillInstanceId == instance);

    public SkillProgramStepOutcome Execute(ProgramSkillFrame supplied, SkillProgramEffect effect)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        return effect.Op switch
        {
            SkillProgramEffectOp.DrawForAdvisedGift => Draw(frame),
            SkillProgramEffectOp.MarkAdvisedGift => Give(frame, effect.SourceBind!),
            SkillProgramEffectOp.BindAdviceRenewal => Bind(frame),
            _ => throw new ArgumentOutOfRangeException(nameof(effect))
        };
    }

    private SkillProgramStepOutcome Bind(ProgramSkillFrame frame)
    {
        if (!CanRenew(frame.WindowContext, frame.OwnerSeat, frame.SkillId, frame.SkillInstanceId))
            throw new InvalidOperationException("The renewal no longer owns its original accepted action.");
        frames.ReplaceTop(frame with { SelectedTargetSeats = Array.AsReadOnly([frame.WindowContext!.CardUse!.ActorSeat]) });
        return SkillProgramStepOutcome.Continue;
    }

    private SkillProgramStepOutcome Draw(ProgramSkillFrame frame)
    {
        var state = skills._skillRuntimeState;
        var count = Math.Max(0, 3 - state.GetUsage(frame.OwnerSeat, frame.SkillId, GiftMark, SkillUsageScope.Turn));
        state.RecordUsage(frame.OwnerSeat, frame.SkillId, GiftMark, SkillUsageScope.Turn);
        return count == 0 ? SkillProgramStepOutcome.Continue : draws.BeginOperationProgramDraw(frame, frame.OwnerSeat,
            count, new("skill-program.advised-gift-draw"));
    }

    [ProgramNativeDrawReturn(SkillProgramEffectOp.DrawForAdvisedGift)]
    internal void CompleteDraw(ProgramSkillFrame frame, NativeDrawOutcome outcome)
    {
        if (outcome.RecipientSeat != frame.OwnerSeat || outcome.RequestedCount is < 1 or > 3)
            throw new InvalidOperationException("The advised gift draw lost its original owner or quantity.");
        drawResults.PublishDrawCompleted(new(frame.Id, frame.InstructionIndex, outcome.RecipientSeat,
            outcome.RequestedCount, outcome.ActualDrawIds.Count));
        if (drawMovements.AwaitBoundCardMovements(frame.Id, frame.OwnerSeat) == SkillProgramStepOutcome.Continue)
            frames.AdvanceProgram(frame.Id);
    }

    private SkillProgramStepOutcome Give(ProgramSkillFrame frame, string bind)
    {
        var recipient = participants.At(frame.SelectedTargetSeats.Single());
        var payment = frame.CardSetBindings.Single(binding => binding.Name == bind);
        if (!recipient.IsAlive || payment.CardIds.Count == 0) return SkillProgramStepOutcome.Continue;
        var id = payment.CardIds.Single();
        var source = payment.SourceLocations.Single();
        if (source.OwnerSeat != frame.OwnerSeat || cards.Location(id) != source)
            return SkillProgramStepOutcome.Continue;

        var target = CardLocation.Hand(recipient.Seat);
        var issuance = new CardConversionSource(frame.SkillId, frame.TriggerId ?? frame.ActivationId, frame.OwnerSeat,
            frame.SkillInstanceId);
        var before = movement.Sequence;
        frames.ReplaceTop(frame with { PendingMovementContinuation = new(frame.OwnerSeat, 0, null) });
        movement.MoveMultipleSources([id], target, new("skill-program.advised-gift"), CardMovementDisclosure.FaceDown,
            given.CompletionRecords(frame.Id, frame.OwnerSeat, recipient.Seat, [id], before, (_, records) =>
            {
                var paid = records.SingleOrDefault(record => record.CardId == id && record.From == source && record.To == target);
                if (paid is null) return;
                var active = frames.ActiveProgram(frame.Id);
                frames.Replace(frame.Id, active with { AdvisedGiftPayment = new(frame.InstructionIndex, recipient.Seat, id, paid.Sequence) });
                recipient.AdvisedGifts.Add(new(frame.Id, issuance, id, turn._turnNumber));
                marks.Mark(frame.Id, GiftMark, [id]);
            }));
        if (!movementWindows.Begin(frame.Id, frame.OwnerSeat)) movementReturns.ReturnMovement(frame.Id);
        return SkillProgramStepOutcome.AwaitChild;
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, 78212)]
    internal bool ReturnGift(ProgramSkillFrame frame)
    {
        if (frame.AdvisedGiftPayment is not { } payment) return false;
        if (payment.InstructionIndex != frame.InstructionIndex || frame.PendingMovementContinuation?.SubjectSeat != frame.OwnerSeat ||
            frame.SelectedTargetSeats.Single() != payment.RecipientSeat || payment.CardId <= 0 || payment.MovementSequence <= 0)
            throw new InvalidOperationException("The gift lost its original paid movement continuation.");
        frames.ReplaceTop(frame with { AdvisedGiftPayment = null, PendingMovementContinuation = null });
        frames.AdvanceProgram(frame.Id);
        return true;
    }

    [ProgramRuleObserver(ProgramRulePhase.AfterEvent, 78212)]
    internal void ObserveActualUse(ActualCardActionRecordedEvent fact)
    {
        if (fact.Action.Type != CardActionType.Use && !fact.IsSelfNativeResponseUse) return;
        var recipient = participants.At(fact.Action.ActorSeat);
        foreach (var relation in recipient.AdvisedGifts.ToArray())
        {
            if (fact.Action.PhysicalCards.Any(material => material.CardId == relation.CardId))
                Expire(recipient, relation);
            else if (relation.FirstActionId is null)
                recipient.AdvisedGifts[recipient.AdvisedGifts.IndexOf(relation)] = relation with { FirstActionId = fact.Action.ActionId };
        }
    }

    [ProgramRuleObserver(ProgramRulePhase.AfterEvent, 78213)]
    internal void ObserveTurnEnd(TurnEndedEvent fact) => ExpireUntil(fact.ActorSeat, fact.TurnNumber);

    [ProgramRuleObserver(ProgramRulePhase.AfterEvent, 78214)]
    internal void ObserveDeath(PlayerDiedEvent fact) => ExpireUntil(fact.VictimSeat, int.MaxValue);

    private void ExpireUntil(int seat, int turnNumber)
    {
        var recipient = participants.At(seat);
        foreach (var relation in recipient.AdvisedGifts.Where(relation => relation.IssuedTurn < turnNumber).ToArray())
            Expire(recipient, relation);
    }

    private void Expire(CharacterState recipient, AdvisedGiftRelation relation)
    {
        recipient.AdvisedGifts.Remove(relation);
        if (!participants.Players.Any(player => player.AdvisedGifts.Any(gift => gift.CardId == relation.CardId)))
            marks.Set(relation.GiftFrameId, [new(relation.CardId, GiftMark, false)]);
    }
}
