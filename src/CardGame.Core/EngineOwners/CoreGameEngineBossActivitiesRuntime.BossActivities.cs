#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreGameEngineBossActivitiesRuntime
{
    internal int BossActivitySeat => (_coreMatchDefinitionOptionsPlayerCountAccess._options.ActivityOriginSeat + 3) % _coreMatchDefinitionOptionsPlayerCountAccess._playerCount;
    internal int BossActivityStageIndex => _coreAlternatingBenefitsOperations.CompleteProgramEventHistory().OfType<BossActivityStageStartedEvent>().Select(e => e.StageIndex).DefaultIfEmpty(0).Last();
}
