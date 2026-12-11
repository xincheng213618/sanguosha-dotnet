#nullable enable

namespace CardGame.Core.EngineOwners;

[Core.ProgramCapability(typeof(CorePlayerViewProjectionRuntime))]
internal sealed class CharacterZhangHeMouMobileCorePlayerViewProjectionAdapter(Func<CorePlayerViewProjectionRuntime> targetFactory) : ICharacterZhangHeMouMobileCorePlayerViewProjectionOperations
{
    private readonly Func<CorePlayerViewProjectionRuntime> _targetFactory = targetFactory;
    public GameSnapshot CreateSnapshot(int viewerSeat, bool revealAll = false) => this._targetFactory().CreateSnapshot(viewerSeat, revealAll);
}

[Core.ProgramCapability(typeof(MouQiaobianRuntime))]
internal sealed class CharacterZhangHeMouMobileMouQiaobianAdapter(Func<MouQiaobianRuntime> targetFactory) : ICharacterZhangHeMouMobileMouQiaobianOperations
{
    private readonly Func<MouQiaobianRuntime> _targetFactory = targetFactory;
    public MouQiaobianRuntime Get() => this._targetFactory();
}
