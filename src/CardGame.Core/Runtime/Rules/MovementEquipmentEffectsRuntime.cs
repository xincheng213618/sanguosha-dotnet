namespace CardGame.Core;

internal interface IMovementEquipmentFacts : IProgramSelectionQuery
{
    bool UsesStorageEquipment { get; }
    bool UsesRecoveryArmor { get; }
    int MovementSequence { get; }
    CardMovementRecord? LastMovement(int cardId, CardLocation from, CardLocation to);
    bool WasBoneAt(int cardId, CardLocation location, int sequence);
    int Count(CardLocation location);
}

// A transient port preserves the original participant across native recovery
// callbacks. It never enters a frame or replaces the player's state owner.
internal interface IMovementArmorOwner : IProgramRuntimeOperations
{
    bool Alive { get; }
    bool HasHpValue { get; }
    bool Wounded { get; }
    bool ArmorIneffective { get; }
    bool EquipmentDisabled { get; }
    int Hp { get; }
    string Name { get; }
    void RecoverOne();
}

internal interface IMovementEquipmentOperations : IProgramRuntimeOperations
{
    IMovementArmorOwner ArmorOwner(int seat);
    bool QueueArmorRecovery(long parentFrameId, int seat, CardMoveReason reason);
    long BeginArmorRecovery(long parentFrameId, int seat);
    void MoveAll(CardLocation from, CardLocation to, CardMoveReason reason);
    void RemoveJudgmentIdentity(int cardId);
    void Log(string kind, string message, int actor);
}

/// <summary>Resolves equipment departure and judgment identity after physical movement.</summary>
[ProgramRuntimeModule]
internal sealed class MovementEquipmentEffectsRuntime(IMovementEquipmentFacts facts,
    IMovementEquipmentOperations operations, IProgramRuntimeFrames frames, IProgramRuntimeEvents events)
{
    internal (CardLocation From, CardLocation To)? PlanStorageMove(
        Card card, CardLocation from, CardLocation to, bool beforeDeparture)
    {
        if (!facts.UsesStorageEquipment || card.Kind != CardKind.WoodenOx ||
            from is not { Zone: CardZoneKind.Equipment, OwnerSeat: { } ownerSeat })
            return null;
        var sourceSequence = beforeDeparture ? facts.MovementSequence : facts.LastMovement(card.Id, from, to)?.Sequence - 1;
        if (sourceSequence is { } sequence && facts.WasBoneAt(card.Id, from, sequence))
            return null;
        var grainTo = to is { Zone: CardZoneKind.Equipment, OwnerSeat: { } targetSeat }
            ? CardLocation.WoodenOxGrain(targetSeat) : CardLocation.DiscardPile;
        return (CardLocation.WoodenOxGrain(ownerSeat), grainTo);
    }

    internal void ResolveStorageMove(Card card, CardLocation from, CardLocation to)
    {
        if (PlanStorageMove(card, from, to, beforeDeparture: false) is not { } grain || facts.Count(grain.From) == 0)
            return;
        operations.MoveAll(grain.From, grain.To, grain.To.Zone == CardZoneKind.WoodenOxGrain
            ? CardMoveReasons.WoodenOxTransfer : CardMoveReasons.WoodenOxGrainDiscard);
    }

    internal void ResolveArmorRemoval(CardMovementRecord movement)
    {
        if (!facts.UsesRecoveryArmor || movement.CardKind != CardKind.SilverLion ||
            movement.From is not { Zone: CardZoneKind.Equipment, OwnerSeat: { } ownerSeat } ||
            facts.WasBoneAt(movement.CardId, movement.From, movement.Sequence - 1))
            return;
        var owner = operations.ArmorOwner(ownerSeat);
        if (!owner.Alive || !owner.HasHpValue || !owner.Wounded || owner.ArmorIneffective || owner.EquipmentDisabled)
            return;
        var reason = movement.Reason;
        var parentFrameId = frames.Top?.Id ?? 0;
        if (operations.QueueArmorRecovery(parentFrameId, ownerSeat, reason)) return;
        var recoveryFrameId = operations.BeginArmorRecovery(parentFrameId, ownerSeat);
        try
        {
            owner.RecoverOne();
            events.AdvanceFact(new RecoveryAppliedEvent(ownerSeat, ownerSeat, 1, owner.Hp));
            events.AdvanceFact(new SilverLionRemovedRecoveryEvent(recoveryFrameId, ownerSeat, reason, 1, owner.Hp));
            operations.Log("EquipmentEffect", $"{owner.Name} 失去【白银狮子】，回复 1 点体力。", ownerSeat);
        }
        finally
        {
            frames.Pop(recoveryFrameId, ResolutionFrameKind.Recovery);
        }
    }

    internal void ClearJudgmentIdentity(Card card, CardLocation from, CardLocation to)
    {
        if (from.Zone == CardZoneKind.Judgment && to.Zone != CardZoneKind.Judgment)
            operations.RemoveJudgmentIdentity(card.Id);
    }
}
