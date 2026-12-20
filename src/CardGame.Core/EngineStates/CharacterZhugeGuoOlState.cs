#nullable enable
namespace CardGame.Core.EngineStates;
internal sealed class CharacterZhugeGuoOlState : Contracts.ICharacterZhugeGuoOlHasIssuedZhugeGuoStateAccess
{
    private bool _hasIssuedZhugeGuoState = default !;

    ref bool Contracts.ICharacterZhugeGuoOlHasIssuedZhugeGuoStateAccess._hasIssuedZhugeGuoState => ref _hasIssuedZhugeGuoState;
}
