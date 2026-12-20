#nullable enable
namespace CardGame.Core.EngineStates;
internal sealed class CharacterZhangLingOlState : Contracts.ICharacterZhangLingOlSynchronizingCategoryTalismansAccess
{
    private bool _synchronizingCategoryTalismans = default !;

    ref bool Contracts.ICharacterZhangLingOlSynchronizingCategoryTalismansAccess._synchronizingCategoryTalismans => ref _synchronizingCategoryTalismans;
}
