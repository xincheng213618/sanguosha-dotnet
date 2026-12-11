#nullable enable
namespace CardGame.Core.RuntimeEntries;
internal sealed partial class CoreGameEngineProgramCardPaymentsEntries
{
    internal bool CanSelectMovableActivationTargetCard(int actorSeat, SkillProgramEffect effect, int targetSeat) =>
        _resolve().CanSelectMovableActivationTargetCard(actorSeat, effect, targetSeat);

    internal IReadOnlyList<PromptChoice> BuildOwnedCardPaymentChoices(long frameId, int chooserSeat, int cardOwnerSeat, IReadOnlyList<CardZoneKind> zones, OwnedCardMoveIntent intent, IReadOnlyList<SkillProgramCardCategory>? cardCategories = default, IReadOnlyList<CardKind>? cardKinds = default, IReadOnlyList<Suit>? suits = default, Func<CardZoneKind, Card, bool>? canSelect = default, SkillProgramCardDestination destination = (SkillProgramCardDestination)1, int? destinationSeat = default, bool prohibitReplacingEquipment = false) => _resolve().BuildOwnedCardPaymentChoices(frameId, chooserSeat, cardOwnerSeat, zones, intent, cardCategories, cardKinds, suits, canSelect, destination, destinationSeat, prohibitReplacingEquipment);
    internal bool CanEnterEquipmentSlot(int recipientSeat, Card card) => _resolve().CanEnterEquipmentSlot(recipientSeat, card);
    internal bool CanMoveProgramCardToCorrespondingZone(Card card, CardZoneKind sourceZone, int destinationSeat) => _resolve().CanMoveProgramCardToCorrespondingZone(card, sourceZone, destinationSeat);
    internal int CountLivingInAttackRange(int subjectSeat) => _resolve().CountLivingInAttackRange(subjectSeat);
    internal bool HasOwnedProgramCardCategory(int ownerSeat, IReadOnlyList<CardZoneKind> zones, IReadOnlyList<SkillProgramCardCategory> categories, IReadOnlyList<CardKind> kinds) => _resolve().HasOwnedProgramCardCategory(ownerSeat, zones, categories, kinds);
    internal CardLocation ProgramCorrespondingZoneLocation(Card card, CardZoneKind sourceZone, int destinationSeat) => _resolve().ProgramCorrespondingZoneLocation(card, sourceZone, destinationSeat);
    internal int ResolveProgramParticipant(ProgramSkillFrame frame, ProgramParticipantReference reference) => _resolve().ResolveProgramParticipant(frame, reference);
    internal void ResolveSelectAndMoveOwnedCardChoice(ProgramSkillFrame frame, SkillProgramEffect effect, PromptChoice selected) => _resolve().ResolveSelectAndMoveOwnedCardChoice(frame, effect, selected);
    internal SkillProgramStepOutcome SelectAndMoveProgramOwnedCard(ProgramSkillFrame frame, ProgramParticipantReference chooser, ProgramParticipantReference cardOwner, IReadOnlyList<CardZoneKind> zones, SkillProgramCardDestination destination, ProgramParticipantReference? destinationRef, string? resultBind, CardMoveReason reason, IReadOnlyList<SkillProgramCardCategory>? cardCategories = default, bool skipIfNoCards = false, bool allowSameOwnerHandReturn = false, string? coverageResultBind = default, bool awaitMovementTriggers = false, bool revealBeforeMove = false, IReadOnlyList<CardKind>? cardKinds = default, bool prohibitReplacingEquipment = false, IReadOnlyList<Suit>? suits = default) => _resolve().SelectAndMoveProgramOwnedCard(frame, chooser, cardOwner, zones, destination, destinationRef, resultBind, reason, cardCategories, skipIfNoCards, allowSameOwnerHandReturn, coverageResultBind, awaitMovementTriggers, revealBeforeMove, cardKinds, prohibitReplacingEquipment, suits);
    internal void SetProgramAttackRangeCoverage(long frameId, string name, int subjectSeat, int beforeCount, int afterCount) => _resolve().SetProgramAttackRangeCoverage(frameId, name, subjectSeat, beforeCount, afterCount);
    internal bool WouldEquipmentRemovalReduceCoverage(int subjectSeat, int equipmentCardId) => _resolve().WouldEquipmentRemovalReduceCoverage(subjectSeat, equipmentCardId);
}
