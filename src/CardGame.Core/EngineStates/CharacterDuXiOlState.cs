#nullable enable
namespace CardGame.Core.EngineStates;
internal sealed class CharacterDuXiOlState : Contracts.ICharacterDuXiOlDuXiSuitProjectionDuXiSuitProjectionEventCountDuXiSuitProjectionLastFactAccess
{
    private IReadOnlyDictionary<int, int> _duXiSuitProjection = new Dictionary<int, int>();

    // Only a derived lookup cache. Its complete source is the immutable committed/pending rule facts.
    private int _duXiSuitProjectionEventCount = -1;

    private IGameEvent? _duXiSuitProjectionLastFact = default !;

    ref int Contracts.ICharacterDuXiOlDuXiSuitProjectionDuXiSuitProjectionEventCountDuXiSuitProjectionLastFactAccess._duXiSuitProjectionEventCount => ref _duXiSuitProjectionEventCount;

    ref IGameEvent? Contracts.ICharacterDuXiOlDuXiSuitProjectionDuXiSuitProjectionEventCountDuXiSuitProjectionLastFactAccess._duXiSuitProjectionLastFact => ref _duXiSuitProjectionLastFact;

    ref IReadOnlyDictionary<int, int> Contracts.ICharacterDuXiOlDuXiSuitProjectionDuXiSuitProjectionEventCountDuXiSuitProjectionLastFactAccess._duXiSuitProjection => ref _duXiSuitProjection;
}
