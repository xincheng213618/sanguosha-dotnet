namespace CardGame.Core;

internal sealed record ProgramDamageCardMaterial(bool Applied, IReadOnlyList<int> CardIds);

internal interface IProgramDamageCardClaims : IProgramRuntimeOperations
{
    void Claim(long frameId, int ownerSeat, CardMoveReason reason, bool retainInvocationOnDelivery = false);
    bool ClaimIncoming(ProgramSkillFrame frame, GameEngine.IDamageAttempt attack, CardMoveReason reason);
    void ClaimDying(ProgramSkillFrame frame, CardMoveReason reason);
}

/// <summary>Claims actual damage material through the existing atomic movement and original frame receipts.</summary>
[ProgramRuntimeModule, ProgramCapability]
internal sealed class ProgramDamageCardClaimRuntime(IProgramRuntimeFrames frames, ICardZoneQueries zones,
    IProgramBoundCardMovementOperations movement, IProgramRuntimeEvents events,
    IProgramDamageCardClaimNativeRules nativeRules, ICardUseMaterialClaims claims) : IProgramDamageCardClaims
{
    internal ProgramDamageCardMaterial? Read(long attackFrameId)
    {
        var owner = frames.Find(attackFrameId);
        if (owner is ProgramSkillFrame { AttackAttempt: { } program })
            return new(program.DamageWasApplied, Array.Empty<int>());
        var attack = owner switch
        {
            ProgramSkillFrame { CardAttack.Active: true } frame => frame.CardAttack,
            CardUseFrame { CardAttack.Active: true } frame => frame.CardAttack,
            JudgmentFrame { CardAttack.Active: true } frame => frame.CardAttack,
            _ => null
        };
        return attack is null ? null : new(attack.DamageWasApplied,
            attack.DamageWasApplied ? Array.AsReadOnly(attack.PhysicalCardIds.Select(id => PhysicalCard(id).Id).ToArray()) : Array.Empty<int>());
    }

    private Card PhysicalCard(int id) => zones.CardsAt(zones.GetLocation(id)).Single(card => card.Id == id);

    // The generic claim reads physical costs independently of the applied flag.
    // Applied is only a qualification of the public paid-material proof above.
    private Card[] RawPhysicalMaterial(ProgramDamageCardOwner owner) => !owner.IsNativeCard ? [] : frames.Find(owner.FrameId) switch
    {
        ProgramSkillFrame { CardAttack: { } attack } => attack.PhysicalCardIds.Select(PhysicalCard).ToArray(),
        CardUseFrame { CardAttack: { } attack } => attack.PhysicalCardIds.Select(PhysicalCard).ToArray(),
        JudgmentFrame { CardAttack: { } attack } => attack.PhysicalCardIds.Select(PhysicalCard).ToArray(),
        _ => throw new InvalidOperationException("The damage-card claim lost its original attack material.")
    };

    internal Card[] GetClaimable(ProgramSkillFrame frame)
    {
        if (frame.WindowContext is not { Window: SkillProgramTriggerWindow.AfterDamageApplied,
                ParentFrameId: var windowId, DamageFrameId: var damageId } ||
            nativeRules.CurrentDamageWindow is not { } window || window.Id != windowId || window.ParentFrameId != damageId)
            throw new InvalidOperationException("The program damage-card claim lost its damage window.");
        return RawPhysicalMaterial(nativeRules.SelectAttackOwner(window))
            .Where(card => zones.GetLocation(card.Id) == CardLocation.Processing).ToArray();
    }

    public void Claim(long frameId, int ownerSeat, CardMoveReason reason, bool retainInvocationOnDelivery = false)
    {
        var frame = frames.ActiveProgram(frameId);
        var cards = GetClaimable(frame);
        if (cards.Length == 0) return;
        var damage = nativeRules.CurrentDamageWindow!;
        var attackOwner = nativeRules.SelectAttackOwner(damage);
        Deliver(attackOwner, ownerSeat, cards, reason);
        if (retainInvocationOnDelivery && frames.Find(damage.ParentFrameId) is DamageFrame source &&
            Read(source.ParentFrameId) is { Applied: true } material &&
            cards.All(card => material.CardIds.Contains(card.Id) && zones.GetLocation(card.Id) == CardLocation.Hand(ownerSeat)))
            ProgramInvocations.RetainDamageClaim(frames, frames.ActiveProgram(frameId), damage.Id);
        RecordClaim(frame, ownerSeat, cards);
    }

    public bool ClaimIncoming(ProgramSkillFrame frame, GameEngine.IDamageAttempt attack, CardMoveReason reason)
    {
        if (frames.Top?.Id != frame.Id || frame.WindowContext is not
            { Window: SkillProgramTriggerWindow.BeforeDamageApplied, TargetSeat: { } recipient } ||
            attack.TargetSeat != recipient)
            throw new InvalidOperationException("An incoming claim requires the active recipient.");
        var attackOwner = new ProgramDamageCardOwner(attack.ResolutionId, attack is NativeOwners.CardAttackHandle);
        var cards = RawPhysicalMaterial(attackOwner).Where(card =>
            zones.GetLocation(card.Id) == CardLocation.Processing && !claims.WasClaimed(attackOwner.FrameId, card.Id)).ToArray();
        if (cards.Length == 0) return false;
        Deliver(attackOwner, recipient, cards, reason);
        RecordClaim(frame, recipient, cards);
        return true;
    }

    // A dying entry may have been caused by HP loss inside an unrelated card use.
    // Only the direct damage continuation identifies the attack that supplied its cards.
    private (ProgramDamageCardOwner Owner, Card[] Cards)? DyingMaterial(ProgramSkillWindowContext? context)
    {
        if (context is not { Window: SkillProgramTriggerWindow.DyingEntering, TargetSeat: { } victim } ||
            frames.Find(context.ParentFrameId) is not ProgramLifecycleTriggerWindowFrame
                { Window: SkillProgramTriggerWindow.DyingEntering, Continuation: ProgramLifecycleContinuation.ResumeDyingEntry,
                  ResumeDyingFrameId: { } dyingId } window || window.OwnerSeat != victim ||
            frames.ParentOf(window.Id) is not DyingFrame { DamageFrameId: { } damageId } dying ||
            dying.Id != dyingId || dying.VictimSeat != victim ||
            frames.ParentOf(dying.Id) is not DamageFrame { IsVirtual: false, Amount: > 0 } damage ||
            damage.Id != damageId || damage.TargetSeat != victim ||
            Read(damage.ParentFrameId) is not { Applied: true, CardIds.Count: > 0 } material)
            return null;
        var cards = material.CardIds.Where(id => zones.GetLocation(id) == CardLocation.Processing &&
            !claims.WasClaimed(damage.ParentFrameId, id)).Select(PhysicalCard).ToArray();
        return cards.Length == 0 ? null : (new ProgramDamageCardOwner(damage.ParentFrameId, true), cards);
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, 925710, SkillProgramEffectOp.ClaimDyingDamageCards)]
    internal bool CanClaimDying(ProgramTriggerLegalityContext gate) => DyingMaterial(gate.WindowContext) is not null;

    public void ClaimDying(ProgramSkillFrame frame, CardMoveReason reason)
    {
        if (frames.Top?.Id != frame.Id || frame.WindowContext is not { } context ||
            frame.OwnerSeat != context.OwnerSeat || frames.ParentOf(frame.Id)?.Id != context.ParentFrameId ||
            DyingMaterial(context) is not { } material)
            throw new InvalidOperationException("A dying-entry claim requires its original applied damage and unclaimed cards.");
        Deliver(material.Owner, frame.OwnerSeat, material.Cards, reason);
        RecordClaim(frame, frame.OwnerSeat, material.Cards);
    }

    private void Deliver(ProgramDamageCardOwner attackOwner, int ownerSeat, Card[] cards, CardMoveReason reason)
    {
        var before = movement.Sequence;
        movement.MoveCards(cards, CardLocation.Processing, CardLocation.Hand(ownerSeat), reason);
        if (nativeRules.ActiveGroupOwnerId is { } groupOwnerId) RecordGroupClaims(groupOwnerId, attackOwner.FrameId, cards);
        if (attackOwner.IsNativeCard) claims.Capture(attackOwner.FrameId, ownerSeat, cards, before, reason);
    }

    private void RecordClaim(ProgramSkillFrame frame, int ownerSeat, Card[] cards) =>
        events.AdvanceFact(new ProgramDamageCardsClaimedEvent(frame.Id, frame.SkillId, frame.TriggerId!, ownerSeat,
            Array.AsReadOnly(cards.Select(card => card.Id).ToArray())));

    private CardResolutionContinuations Continuations(long ownerId) => frames.Find(ownerId) switch
    {
        CardUseFrame use => use.Continuations,
        ProgramSkillFrame program => program.Continuations,
        JudgmentFrame judgment => judgment.Continuations,
        _ => throw new InvalidOperationException("The damage-card claim lost its native group owner.")
    };

    private GroupCardState Group(long ownerId) => Continuations(ownerId).GroupCard ??
        throw new InvalidOperationException("The damage-card claim lost its group continuation.");

    private void RecordGroupClaims(long groupOwnerId, long attackOwnerId, IReadOnlyList<Card> cards)
    {
        // Preserve the live group's validation and final write even for another
        // attack. The shared rule decides whether its ledger accepts each card.
        var claimed = Group(groupOwnerId).DamageClaimedPhysicalCardIds.ToHashSet();
        foreach (var card in cards)
            RuntimeSkills.RuntimeRules_Core_CommonRules.RecordClaimedGroupPhysicalCard(claimed,
                groupOwnerId, Group(groupOwnerId).PhysicalCardIds.Select(PhysicalCard).ToArray(),
                attackOwnerId, card.Id);
        var owner = frames.Find(groupOwnerId) ?? throw new InvalidOperationException("The damage-card claim lost its native group owner.");
        var continuations = Continuations(groupOwnerId);
        var group = Group(groupOwnerId);
        var next = continuations with { GroupCard = group with { DamageClaimedPhysicalCardIds = Array.AsReadOnly(claimed.ToArray()) } };
        frames.Replace(groupOwnerId, owner switch
        {
            CardUseFrame use => use with { Continuations = next },
            ProgramSkillFrame program => program with { Continuations = next },
            JudgmentFrame judgment => judgment with { Continuations = next },
            _ => throw new InvalidOperationException("The damage-card claim cannot replace its group owner.")
        });
    }
}
