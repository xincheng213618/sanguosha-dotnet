using System.Text.Json.Serialization;
using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;
using static CardGame.Core.JieFumanActivationRuntime;

namespace CardGame.Core;

// An issued gift follows one uninterrupted hand entry belonging to its recipient.
public sealed partial class CharacterState
{
    internal Dictionary<int, JieFumanGift> JieFumanGifts { get; } = [];
}

public sealed partial record CardMovementBatchContext
{
    [JsonIgnore]
    internal IReadOnlyList<JieFumanLoss>? JieFumanLosses { get; init; }
}

public sealed partial record CardsMovedTriggerWindowFrame
{
    [JsonIgnore]
    internal int NextJieFumanLoss { get; init; }
}

public sealed partial record DeclaredCardPayment
{
    [JsonIgnore]
    internal JieFumanLoss? JieFumanMaterialLoss { get; init; }
}

internal sealed record JieFumanGift(CardConversionSource Source, CardMovementRecord Delivery);
internal sealed record JieFumanLoss(JieFumanGift Gift, CardMovementRecord Departure, bool UsedOrPlayed,
    CardMovementRecord? DeclarationSettlement = null)
{
    internal bool AwardRecipient => DeclarationSettlement is null;
}

internal interface ICardJieFumanGifts : IProgramRuntimeOperations
{
    void Grant(ProgramSkillFrame issued, CardMovementRecord received);
}

[ProgramRuntimeModule, ProgramCapability]
[ProgramPassiveFactRequirements(Skill, ProgramTrackedFact.ActualTurnReturn)]
internal sealed class JieFumanGiftRuntime(IProgramRuntimeFrames frames, IMatchParticipantStateAccess participants,
    ICoreMatchOutcomeWinnerAccess match, IProgramTurnQueries turn, ICardZoneQueries zones,
    INativeDrawAttemptRuntime attempts, IPhysicalCardDrawOperations draw, IProgramMovementWindows movement)
    : ICardJieFumanGifts
{
    private const int Order = 922105;
    private const string DeclarationPaymentReason = "conversion.declaration.pay";
    private static CardMoveReason DrawReason => new("skill-program." + Skill + ".draw");

    public void Grant(ProgramSkillFrame issued, CardMovementRecord received)
    {
        var active = frames.ActiveProgram(issued.Id);
        if (!active.JieFumanGainStarted || active.SkillId != Skill || active.ActivationId != Activation || active.TriggerId is not null ||
            active.OwnerSeat != issued.OwnerSeat || active.SkillInstanceId != issued.SkillInstanceId ||
            active.SelectedTargetSeats is not [var recipientSeat] || received.To != CardLocation.Hand(recipientSeat) ||
            received.From != CardLocation.DiscardPile || received.TurnNumber != turn.TurnNumber ||
            received.BatchId <= 0 || received.Sequence <= 0 || received.Reason.Value != GainReason ||
            !CoreNativeCardClassificationsRuntime.IsSlashCard(received.CardKind) ||
            zones.GetLocation(received.CardId) != received.To)
            throw new InvalidOperationException("Fuman requires the original activation's actual discard-pile Slash delivery.");

        var recipient = participants.At(recipientSeat);
        var source = new CardConversionSource(Skill, Activation, active.OwnerSeat, active.SkillInstanceId);
        if (!recipient.JieFumanGifts.TryAdd(received.CardId, new(source, received)))
            throw new InvalidOperationException("One hand entry cannot receive Fuman more than once.");
    }

    [ProgramPipelineHook(ProgramPipelinePhase.CompleteMovementBatch, Order)]
    internal CardMovementBatchContext CaptureLosses(CardMovementBatchBuilder _, CardMovementBatchContext batch)
    {
        var losses = batch.JieFumanLosses?.ToList();
        foreach (var moved in batch.Movements)
        {
            if (CaptureAcceptedDeclarationSettlement(batch, moved) is { } declarationReward)
                (losses ??= []).Add(declarationReward);

            if (moved.From is not { Zone: CardZoneKind.Hand, OwnerSeat: { } seat } || moved.From == moved.To)
                continue;
            var recipient = participants.At(seat);
            if (!recipient.JieFumanGifts.TryGetValue(moved.CardId, out var gift) ||
                gift.Delivery.Sequence >= moved.Sequence || gift.Delivery.To != moved.From)
                continue;

            recipient.JieFumanGifts.Remove(moved.CardId);
            if (!recipient.IsAlive) continue;

            var loss = new JieFumanLoss(gift, moved, IsUseOrResponsePayment(moved));
            (losses ??= []).Add(loss);
            if (moved.Reason.Value == DeclarationPaymentReason)
                CaptureDeclarationPayment(batch, loss, seat);
        }
        return losses is null ? batch : batch with { JieFumanLosses = losses.AsReadOnly() };
    }

    private static bool IsUseOrResponsePayment(CardMovementRecord movement) =>
        movement.Reason == CardMoveReasons.Use || movement.Reason == CardMoveReasons.Respond ||
        movement.Reason == CardMoveReasons.Nullification || movement.Reason == CardMoveReasons.IronChainUse ||
        movement.Reason == CardMoveReasons.EquipmentUse;

    private void CaptureDeclarationPayment(CardMovementBatchContext batch, JieFumanLoss loss, int provider)
    {
        var moved = loss.Departure;
        if (batch.ParentFrameId is not { } parentId || frames.Top is not CardDeclarationFrame declaration ||
            declaration.Id != parentId || declaration.OwnerSeat != provider || declaration.Stage != CardDeclarationStage.Paying ||
            declaration.Payment is not { Claimed: false, JieFumanMaterialLoss: null } payment ||
            payment.DeclarationId != declaration.Id || payment.ProviderSeat != provider ||
            payment.Cost.CardId != moved.CardId || payment.Cost.CardKind != moved.CardKind ||
            payment.Cost.From != moved.From ||
            moved.To != CardLocation.Processing || moved.BatchId != batch.Id)
            throw new InvalidOperationException("Fuman requires the first departure on the exact original declaration payment.");

        frames.ReplaceTop(declaration with { Payment = payment with { JieFumanMaterialLoss = loss } });
    }

    private JieFumanLoss? CaptureAcceptedDeclarationSettlement(CardMovementBatchContext batch, CardMovementRecord moved)
    {
        if (moved.From != CardLocation.Processing || moved.To == moved.From || batch.ParentFrameId is not { } parentId)
            return null;

        // A declaration's initial payment settles only the loss. The accepted
        // action retains the receipt and can pay the giver when its material departs.
        for (var owner = frames.Find(parentId); owner is not null; owner = frames.ParentOf(owner.Id))
        {
            if (owner.AcceptedDeclarationPayment is not { Claimed: true, JieFumanMaterialLoss: { } loss } payment ||
                payment.Cost.CardId != moved.CardId)
                continue;
            if (payment.OwnerFrameId != owner.Id || payment.Cost.CardKind != loss.Departure.CardKind ||
                payment.Cost.From != CardLocation.Hand(payment.ProviderSeat) || payment.Cost.From != loss.Departure.From ||
                payment.Cost.CardId != loss.Departure.CardId ||
                moved.Sequence <= loss.Departure.Sequence || moved.BatchId != batch.Id)
                throw new InvalidOperationException("Fuman's declaration reward requires the original claimed payment and settlement movement.");

            frames.Replace(owner.Id, owner with { AcceptedDeclarationPayment = payment with { JieFumanMaterialLoss = null } });
            return loss with { UsedOrPlayed = true, DeclarationSettlement = moved };
        }
        return null;
    }

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, Order)]
    internal void ExpireAtRecipientTurnReturn(ActualTurnCursorReturnedEvent returned)
    {
        var gifts = participants.At(returned.OwnerSeat).JieFumanGifts;
        foreach (var gift in gifts.Values.Where(item => item.Delivery.TurnNumber < returned.ActualTurn).ToArray())
            gifts.Remove(gift.Delivery.CardId);
    }

    [ProgramRuleObserver(ProgramRulePhase.AfterEvent, Order)]
    internal void RetireForDeadRecipient(PlayerDiedEvent died) => participants.At(died.VictimSeat).JieFumanGifts.Clear();

    [ProgramPipelineHook(ProgramPipelinePhase.HasMovementFollowUp, Order)]
    internal bool HasReward(CardMovementBatchContext batch) => batch.JieFumanLosses is { Count: > 0 };

    [ProgramPipelineHook(ProgramPipelinePhase.AdvanceMovementFollowUp, Order)]
    internal bool OpenReward(CardsMovedTriggerWindowFrame parent)
    {
        if (parent.Batch.JieFumanLosses is not { } losses || parent.NextJieFumanLoss == losses.Count ||
            match._winner != Winner.None)
            return false;
        if (frames.Top?.Id != parent.Id || parent.NextJieFumanLoss < 0 || parent.NextJieFumanLoss > losses.Count)
            throw new InvalidOperationException("Fuman requires the current original movement window and loss cursor.");

        var index = parent.NextJieFumanLoss;
        var reward = new JieFumanRewardFrame(frames.NextId(), parent.Id, index);
        frames.ReplaceTop(parent with { NextJieFumanLoss = index + 1 });
        frames.Push(reward);
        ContinueReward(reward);
        return true;
    }

    [NativeFrameRoute(typeof(JieFumanRewardFrame), 0)]
    internal void ContinueReward(JieFumanRewardFrame supplied)
    {
        while (frames.Top is JieFumanRewardFrame frame && frame.Id == supplied.Id)
        {
            var loss = RequireOriginalLoss(frame);
            var recipient = loss.Departure.From.OwnerSeat!.Value;
            var giver = loss.Gift.Source.OwnerSeat;
            var rewardCount = loss.AwardRecipient && loss.UsedOrPlayed && giver != recipient ? 2 : 1;
            if (frame.DrawingChildren)
            {
                if (movement.Begin(frame.Id)) return;
                frames.ReplaceTop(frame with { DrawingChildren = false, DrawIndex = frame.DrawIndex + 1 });
                continue;
            }
            if (frame.NativeDraw is { } paid)
            {
                if (paid.ActiveAttemptId is not null && !paid.AttemptReturned)
                    throw new InvalidOperationException("Fuman cannot resume before its own draw attempt returns.");
                if (!paid.AttemptReturned && attempts.TryBegin(frame)) return;
                frames.ReplaceTop(frame with { NativeDraw = null, DrawingChildren = true });
                var player = participants.At(paid.Recipients.Single());
                if (paid.Replacement is null && player.IsAlive && match._winner == Winner.None)
                    draw.DrawCards(player, paid.RequestedCount, log: true, DrawReason, loss.Gift.Source);
                continue;
            }
            if (frame.DrawIndex == rewardCount || match._winner != Winner.None)
            {
                frames.Pop(frame.Id, frame.Kind);
                frames.Advance(frame.ParentFrameId);
                return;
            }

            var seat = loss.AwardRecipient && frame.DrawIndex == 0 ? recipient : giver;
            var count = loss.AwardRecipient && loss.UsedOrPlayed && giver == recipient ? 2 : 1;
            frames.ReplaceTop(participants.At(seat).IsAlive
                ? frame with { NativeDraw = new(frame.DrawIndex, count, null, SkillProgramCardSetVisibility.Private, DrawReason)
                    { Recipients = [seat], ReturnKind = NativeDrawAttemptReturnKind.NativeRule } }
                : frame with { DrawIndex = frame.DrawIndex + 1 });
        }
    }

    private JieFumanLoss RequireOriginalLoss(JieFumanRewardFrame frame)
    {
        if (frames.ParentOf(frame.Id) is not CardsMovedTriggerWindowFrame parent || parent.Id != frame.ParentFrameId ||
            parent.Batch.JieFumanLosses is not { } losses || frame.LossIndex < 0 || frame.LossIndex >= losses.Count ||
            parent.NextJieFumanLoss != frame.LossIndex + 1)
            throw new InvalidOperationException("Fuman's draw lost its original movement-window cursor.");

        var loss = losses[frame.LossIndex];
        var settlement = loss.DeclarationSettlement ?? loss.Departure;
        if (!parent.Batch.Movements.Contains(settlement) || settlement.BatchId != parent.Batch.Id ||
            loss.Gift.Delivery.To != loss.Departure.From || loss.Gift.Delivery.CardId != loss.Departure.CardId ||
            loss.Gift.Delivery.Sequence >= loss.Departure.Sequence ||
            loss.DeclarationSettlement is not null && (!loss.UsedOrPlayed ||
                loss.Departure.Reason.Value != DeclarationPaymentReason || loss.Departure.To != CardLocation.Processing ||
                settlement.From != CardLocation.Processing || settlement.CardId != loss.Departure.CardId ||
                settlement.Sequence <= loss.Departure.Sequence))
            throw new InvalidOperationException("Fuman's draw lost its original hand-entry departure.");
        return loss;
    }
}
