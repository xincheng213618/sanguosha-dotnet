#nullable enable
namespace CardGame.Core.RuntimeEntries;
internal sealed partial class CoreGameEnginePindianPoliciesEntries
{
    internal bool CanOfferPindianTopChoice(CharacterState owner) => _resolve().CanOfferPindianTopChoice(owner);
    internal int[] CurrentPindianProcessingIds(PindianFrame frame) => _resolve().CurrentPindianProcessingIds(frame);
    internal int EffectivePindianRank(CharacterState owner, Card card) => _resolve().EffectivePindianRank(owner, card);
    internal bool HasCurrentPindianSourceCard(PindianFrame frame) => _resolve().HasCurrentPindianSourceCard(frame);
    internal bool HoldsPindianTop(PindianFrame frame, PindianProcessingEntry entry) => _resolve().HoldsPindianTop(frame, entry);
    internal PindianProcessingEntry ReservePrivatePindianTop(int cardId) => _resolve().ReservePrivatePindianTop(cardId);
    internal (int CardId, int? ReservationSequence) ReserveOrReadPindianTop(CharacterState owner, bool reserve) => _resolve().ReserveOrReadPindianTop(owner, reserve);
    internal PindianProcessingEntry RevealPindianMaterial(Card card, CardLocation from, long? reservationSequence) => _resolve().RevealPindianMaterial(card, from, reservationSequence);
}
