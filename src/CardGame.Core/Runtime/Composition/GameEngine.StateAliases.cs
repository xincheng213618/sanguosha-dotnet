#nullable enable

namespace CardGame.Core;
public sealed partial class GameEngine
{
    private ref readonly List<HpChangeContext> _pendingHpChanges => ref _hpChangePrograms.ReferenceToPendingHpChanges;
    private ref ProgramPhaseSchedule? _programPhaseSchedule => ref phaseScheduleStorage.Current;
    private ref RuleProgressionRuntime? _ruleProgression => ref _ruleProgression2.ReferenceToRuleProgression;
    private ref int? _winnerSeat => ref _matchOutcome.ReferenceToWinnerSeat;
}
