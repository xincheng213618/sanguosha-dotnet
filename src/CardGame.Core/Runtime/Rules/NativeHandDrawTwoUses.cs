using System.Text.Json.Serialization;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

public sealed record NativeHandDrawTwoMaterial(int ActorSeat, int CardId, long HandEntrySequence,
    CardConversionSource Source)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? TargetSeat { get; init; }
}

public sealed record NativeHandDrawTwoResult(long UseId, NativeHandDrawTwoMaterial Material);

public sealed record NativeHandDrawTwoChild(long UseId, long? SuspendedAttackOwnerId,
    NativeHandDrawTwoMaterial Material, NativeHandDrawTwoResult? Result = null, bool AwaitingAttackCleanup = false);

public sealed record NativeHandDrawTwoUse(long OwnerFrameId, NativeHandDrawTwoMaterial Material);

public abstract partial record ResolutionFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public NativeHandDrawTwoChild? NativeHandDrawTwoChild { get; init; }
}

public sealed partial record CardUseFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public NativeHandDrawTwoUse? NativeHandDrawTwoUse { get; init; }
}

internal interface INativeHandDrawTwoUses : IProgramRuntimeOperations
{
    NativeHandDrawTwoMaterial? Prepare(int actorSeat, int cardId, CardConversionSource source, int? targetSeat = null);
    void Begin(ResolutionFrame owner, NativeHandDrawTwoMaterial material);
    NativeHandDrawTwoResult? TakeResult(ResolutionFrame owner);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class NativeHandDrawTwoUses(IProgramRuntimeFrames frames, IProgramRuntimeEvents events,
    IMatchParticipantStateAccess participants, ICardZoneQueries cards, ICurrentHandEntryQueries handEntries,
    INativeCursorSuspensions cursors, CoreGameEngineProgramAttackAttemptEntries attacks,
    CoreGameEngineCardUseModulesEntries cardUseRules, CoreGameEngineActionQueriesEntries actions,
    DeferredRuntime<EngineOwners.CoreProgramTargetRulesRuntime> targetRules, IAppliedCardActionRestrictions restrictions,
    CoreNativeCardAppearanceEntries appearance, CoreGameEngineProgramOrdinaryTrickUsesEntries ordinaryTricks,
    CoreNativeCardUseEntries uses, CoreNativeNullificationEntries nullification,
    CorePhysicalMovementFacadesEntries movement, ICardMovementHistoryQueries movements) : INativeHandDrawTwoUses
{
    public NativeHandDrawTwoMaterial? Prepare(int actorSeat, int cardId, CardConversionSource source, int? targetSeat = null)
    {
        if ((uint)actorSeat >= (uint)participants.Players.Count || cardId <= 0 ||
            !participants.At(actorSeat).IsAlive)
            return null;
        var actor = participants.At(actorSeat);
        var hand = CardLocation.Hand(actorSeat);
        if (cards.CardsAt(hand).SingleOrDefault(card => card.Id == cardId) is not { } material ||
            handEntries.CurrentHandEntry(actorSeat, cardId) is not { } entry ||
            cardUseRules.IsTurnHandCardRestricted(actor, material) ||
            !targetRules.Value.TargetRules.AllowsNativeUseMaterial(new(actorSeat, CardKind.DrawTwo, [cardId], source)))
            return null;

        var identities = actions.GetProgramCardIdentityMatches(actor, material);
        if (identities.Count != 0 && !identities.Any(match => match.Identity.OutputKind == CardKind.DrawTwo))
            return null;
        var suit = appearance.EffectiveSuit(actor, material, hand);
        if (restrictions.IsMaterialUseForbidden(actorSeat, [cardId], suit))
            return null;
        var color = EngineOwners.CoreGameEnginePublicPileColorsRuntime.SuitColor(suit);
        var options = ordinaryTricks.BuildProgramOrdinaryTrickUseOptions(actor, CardKind.DrawTwo, suit,
            enforceUsePermission: true, beneficiaryShieldSuit: suit, actualEffectiveColor: color,
            hasActualColor: true, physicalCardIds: [cardId], conversionSource: source, drawTwoTargetSeat: targetSeat);
        return options.Any(option => option.ActionKind == LegalActionKind.DrawTwo &&
            (targetSeat is null ? option.TargetSeats.Count == 0 : option.TargetSeats is [var seat] && seat == targetSeat))
            ? new(actorSeat, cardId, entry, source) { TargetSeat = targetSeat } : null;
    }

    public void Begin(ResolutionFrame owner, NativeHandDrawTwoMaterial material)
    {
        if (!ReferenceEquals(frames.Top, owner) || owner.NativeHandDrawTwoChild is not null ||
            Prepare(material.ActorSeat, material.CardId, material.Source, material.TargetSeat) != material)
            throw new InvalidOperationException("An offered DrawTwo requires its live producer and issued hand residency.");

        var attackOwnerId = attacks.CurrentDamageAttempt?.ResolutionId;
        // A program damage attempt can be nested over an active card attack.
        // Hiding one cursor exposes its ancestor until this child owns the interval.
        while (attacks.CurrentDamageAttempt?.ResolutionId is { } suspended)
            cursors.Suspend(suspended, owner.Id, NativeCursorScope.AttackAndContinuations);

        var hand = CardLocation.Hand(material.ActorSeat);
        var card = cards.CardsAt(hand).Single(card => card.Id == material.CardId);
        var target = material.TargetSeat ?? material.ActorSeat;
        var id = uses.BeginCardUse(card, material.ActorSeat, [target], CardKind.DrawTwo,
            physicalCardIds: [material.CardId], conversionSource: material.Source);
        if (frames.Top is not CardUseFrame use || use.Id != id || use.SourceSeat != material.ActorSeat ||
            use.Action?.ActorSeat != material.ActorSeat || use.Action.EffectiveDesignatedTargetSeats is not [var seat] ||
            seat != target || !MatchesAction(use, material) ||
            frames.ParentOf(id) is not { NativeHandDrawTwoChild: null } producer || producer.Id != owner.Id)
            throw new InvalidOperationException("The offered DrawTwo lost its original actor, hand material or producer.");

        frames.Replace(producer.Id, producer with { NativeHandDrawTwoChild = new(id, attackOwnerId, material) });
        frames.ReplaceTop(use with { NativeHandDrawTwoUse = new(owner.Id, material) });
        movement.MoveCard(card, hand, CardLocation.Processing, CardMoveReasons.Use, disclosure: CardMovementDisclosure.FaceUp);
        use = (CardUseFrame)frames.Find(id)!;
        events.AdvanceFact(new ProgramViewAsConvertedEvent(id, material.Source.SkillId, material.Source.BindingId,
            material.ActorSeat, [material.CardId], CardKind.DrawTwo, true, use.TargetSeats));
        nullification.BeginJizhiOrNullificationWindow(id, card, material.ActorSeat, use.TargetSeats,
            LegalActionKind.DrawTwo, playedCardKind: CardKind.DrawTwo);
    }

    // Payment observers (including loss of the last hand card) finish before
    // the first committed-use window. The resume path reuses the same payment.
    [ProgramCardUsePayment(ProgramCardUsePaymentStage.CaptureMovement, 82100)]
    internal void CapturePayment(CardMovementBatchContext batch)
    {
        if (frames.Top is not CardUseFrame { NativeHandDrawTwoUse: not null } use || !MatchesPayment(use, batch))
            return;
        if (use.PaymentMovementReceipt is not null)
            throw new InvalidOperationException("An offered DrawTwo cannot pay its hand card twice.");
        var sequence = batch.Movements[0].Sequence;
        frames.ReplaceTop(use with
        {
            PaymentMovementReceipt = new(use.Id, use.Action!.ActionId, sequence - 1, sequence) { Batch = batch }
        });
    }

    private bool MatchesPayment(CardUseFrame use, CardMovementBatchContext batch)
    {
        if (use.NativeHandDrawTwoUse is not { Material: var material } origin ||
            batch.ParentFrameId != use.Id || batch.ParentBatchId is not null ||
            batch.Movements is not [var move] || move.From != CardLocation.Hand(material.ActorSeat) ||
            move.To != CardLocation.Processing || move.CardId != material.CardId || move.Reason != CardMoveReasons.Use ||
            move.Disclosure is not (CardMovementDisclosure.Unspecified or CardMovementDisclosure.FaceUp) ||
            move.TurnNumber != batch.TurnNumber || move.Sequence <= material.HandEntrySequence ||
            !MatchesAction(use, material) || use.Action!.PhysicalCards[0].CardKind != move.CardKind ||
            frames.ParentOf(use.Id) is not { NativeHandDrawTwoChild: { Result: null } child } owner ||
            owner.Id != origin.OwnerFrameId || child.UseId != use.Id || child.Material != material)
            return false;
        var journal = movements.Read();
        return move.Sequence > 0 && move.Sequence <= journal.Count && journal[move.Sequence - 1] == move;
    }

    [ProgramCardUsePayment(ProgramCardUsePaymentStage.MatchBatch, 82100)]
    internal bool OwnsPayment(CardUseFrame use, CardMovementBatchContext batch) =>
        use.NativeHandDrawTwoUse is not null &&
        RuntimeSkills.RuntimeRules_Core_CardUsePayments.CardUsePaymentBatchMatchesReceipt(use, batch) &&
        MatchesPayment(use, batch);

    [ProgramCardUsePayment(ProgramCardUsePaymentStage.LeadingTail, 82100)]
    [ProgramCardUsePayment(ProgramCardUsePaymentStage.HpObserverTail, 82100)]
    internal bool HasPaymentTail(CardUseFrame use, RecoveryPaidCardUseContinuation continuation) =>
        use.NativeHandDrawTwoUse is not null && use.PaymentMovementReceipt is { } receipt &&
        continuation is { Kind: RecoveryPaidCardUseKind.Trick, ActionKind: LegalActionKind.DrawTwo,
            PlayedCardKind: CardKind.DrawTwo, TargetSeats: { } targets } &&
        continuation.SourceSeat == use.SourceSeat && continuation.CardId == use.CardId &&
        targets.SequenceEqual(use.TargetSeats) && OwnsPayment(use, receipt.Batch);

    [NativeUseValidation(82100)]
    internal void ValidateReturn(CardUseFrame use)
    {
        if (use.NativeHandDrawTwoUse is not { } origin)
            return;
        if (use.Step != ResolutionFrameStep.Completed || !MatchesAction(use, origin.Material) ||
            frames.ParentOf(use.Id) is not { NativeHandDrawTwoChild: { Result: null } child } owner ||
            owner.Id != origin.OwnerFrameId || child.UseId != use.Id || child.Material != origin.Material ||
            child.SuspendedAttackOwnerId is { } suspended &&
            !cursors.OwnsSuspension(suspended, owner.Id, NativeCursorScope.AttackAndContinuations))
            throw new InvalidOperationException("The offered DrawTwo must finish on its original native use and return to its producer.");
    }

    private static bool MatchesAction(CardUseFrame use, NativeHandDrawTwoMaterial material) =>
        use.CardId == material.CardId && use.CardKind == CardKind.DrawTwo &&
        use.PhysicalCardIds is [var cardId] && cardId == material.CardId &&
        use.Action is { Type: CardActionType.Use, PhysicalCards: [var payment] } action &&
        payment.CardId == material.CardId && payment.From == CardLocation.Hand(material.ActorSeat) &&
        action.ConversionChain.Contains(material.Source);

    [NativeUseReturn(82100)]
    internal bool ReturnUse(CardUseFrame use)
    {
        if (use.NativeHandDrawTwoUse is not { } origin)
            return false;
        if (frames.Top is not { NativeHandDrawTwoChild: { Result: null } child } owner ||
            owner.Id != origin.OwnerFrameId || child.UseId != use.Id)
            throw new InvalidOperationException("The offered DrawTwo lost its waiting producer.");

        var awaitingAttack = use.CardAttack is { Active: true };
        frames.ReplaceTop(owner with
        {
            NativeHandDrawTwoChild = child with { Result = new(use.Id, origin.Material), AwaitingAttackCleanup = awaitingAttack }
        });
        if (!awaitingAttack)
            Resume(owner.Id, child);
        return true;
    }

    [NativeAttackReturn(NativeAttackReturnPhase.AfterCleanup, 82100)]
    internal bool ReturnAttack(GameEngine.AttackCompletionReceipt completion)
    {
        if (frames.Top is not { NativeHandDrawTwoChild: { AwaitingAttackCleanup: true, Result: not null } child } owner ||
            child.UseId != completion.ResolutionId)
            return false;

        frames.ReplaceTop(owner with { NativeHandDrawTwoChild = child with { AwaitingAttackCleanup = false } });
        Resume(owner.Id, child);
        return true;
    }

    private void Resume(long ownerId, NativeHandDrawTwoChild child)
    {
        if (child.SuspendedAttackOwnerId is not null)
            cursors.Release(ownerId, NativeCursorScope.AttackAndContinuations);
        frames.Advance(ownerId);
    }

    public NativeHandDrawTwoResult? TakeResult(ResolutionFrame owner)
    {
        if (owner.NativeHandDrawTwoChild is not { AwaitingAttackCleanup: false, Result: { } result } child)
            return null;
        if (!ReferenceEquals(frames.Top, owner) || result.UseId != child.UseId || result.Material != child.Material ||
            frames.Find(child.UseId) is not null || child.SuspendedAttackOwnerId is { } suspended &&
            cursors.OwnsSuspension(suspended, owner.Id, NativeCursorScope.AttackAndContinuations))
            throw new InvalidOperationException("An offered DrawTwo result can only be consumed by its resumed producer.");

        frames.ReplaceTop(owner with { NativeHandDrawTwoChild = null });
        return result;
    }
}
