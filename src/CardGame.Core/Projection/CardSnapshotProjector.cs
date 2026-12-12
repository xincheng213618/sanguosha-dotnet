namespace CardGame.Core;

internal interface ICardSnapshotFacts : IProgramSelectionQuery
{
    EquipmentSlot? BoneSlot(Card card);
    FieldEquipmentRepresentation? FieldFace(Card card) =>
        BoneSlot(card) is { } slot ? new(card.Kind, slot) : null;
    int? BoneOwnerSeat(int cardId);
    bool IsCarrier(int cardId);
    string? VisibleSkillMark(int cardId);
    CardKind? JudgmentAttachmentSlot(int cardId);
    CardKind JudgmentEffectiveKind(Card card);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class CardSnapshotProjector(ICardSnapshotFacts facts, ICardSnapshotCache cache)
    : IProgramCardSnapshotQueries
{
    public CardSnapshot Snapshot(Card card) => Snapshot(card, facts.JudgmentAttachmentSlot(card.Id));

    private CardSnapshot Snapshot(Card card, CardKind? qinJudgmentSlot)
    {
        var face = facts.FieldFace(card);
        var isBone = face is { PublicLabel: null };
        var kind = isBone ? CardSnapshot.UndisclosedKind : card.Kind;
        var displayName = face?.DisplayName ?? card.DisplayName;
        var equipmentSlot = face?.OccupiedSlot;
        var rankText = facts.IsCarrier(card.Id) ? "—" : card.RankText;
        var skillMarkLabel = facts.VisibleSkillMark(card.Id);
        if (card.Id > 0 && cache.TryGet(card.Id, out var existing) &&
            existing.Id == card.Id && existing.Kind == kind && existing.Suit == card.Suit &&
            existing.Rank == card.Rank && existing.DisplayName == displayName && existing.RankText == rankText && existing.SkillMarkLabel == skillMarkLabel && existing.QinJudgmentSlot == qinJudgmentSlot && existing.OccupiedEquipmentSlot == equipmentSlot && existing.IsBone == isBone)
            return existing;

        var snapshot = new CardSnapshot(card.Id, kind, card.Suit, card.Rank, displayName, rankText)
        { SkillMarkLabel = skillMarkLabel, QinJudgmentSlot = qinJudgmentSlot, OccupiedEquipmentSlot = equipmentSlot, IsBone = isBone };
        if (card.Id > 0) cache.Store(card.Id, snapshot);
        return snapshot;
    }

    public CardSnapshot EquipmentSnapshot(Card card, int viewerSeat, bool revealAll)
    {
        var snapshot = Snapshot(card);
        return snapshot.IsBone && (revealAll || facts.BoneOwnerSeat(card.Id) == viewerSeat)
            ? snapshot with { Kind = card.Kind, DisplayName = card.DisplayName, SkillMarkLabel = "骨" }
            : snapshot;
    }

    public CardSnapshot JudgmentSnapshot(Card card)
    {
        var slot = facts.JudgmentAttachmentSlot(card.Id);
        if (slot is not null) return Snapshot(card, slot);
        var effectiveKind = facts.JudgmentEffectiveKind(card);
        return new CardSnapshot(
            card.Id,
            effectiveKind,
            card.Suit,
            card.Rank,
            CardCatalog.Get(effectiveKind).DisplayName,
            facts.IsCarrier(card.Id) ? "—" : card.RankText) { SkillMarkLabel = facts.VisibleSkillMark(card.Id) };
    }
}
