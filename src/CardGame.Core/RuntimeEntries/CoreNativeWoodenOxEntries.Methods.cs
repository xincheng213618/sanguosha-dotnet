#nullable enable
namespace CardGame.Core.RuntimeEntries;
internal sealed partial class CoreNativeWoodenOxEntries
{
    internal bool CanTransferWoodenOx(CharacterState actor, Card woodenOx, CharacterState recipient) => _resolve().CanTransferWoodenOx(actor, woodenOx, recipient);
    internal void ResolveWoodenOx(CharacterState actor, int storedCardId, int targetSeat) => _resolve().ResolveWoodenOx(actor, storedCardId, targetSeat);
}
