namespace CardGame.Core;

internal sealed partial class ShiTaiShiCiRuntime
{
    private readonly record struct ShiTzSkillKey(int OwnerSeat, string SkillId, string InstanceId);

    private sealed class ZhanlieTurnRange(int turn, int range, long movementSequence)
    {
        internal int Turn { get; } = turn;
        internal int Range { get; } = range;
        internal long MovementSequence { get; } = movementSequence;
        internal HashSet<int> FirstDiscardedSlashes { get; } = [];
    }

    private readonly Dictionary<ShiTzSkillKey, ZhanlieTurnRange> _zhanlieRanges = [];
    private readonly Dictionary<ShiTzSkillKey, int> _lieMarks = [];
    private readonly Dictionary<ShiTzSkillKey, int> _fixedX = [];

    private static ShiTzSkillKey ShiTzKey(ProgramSkillFrame frame) => new(frame.OwnerSeat, frame.SkillId, frame.SkillInstanceId);
    private int ShiTzLieCount(int owner, string skill, string instance) => _lieMarks.GetValueOrDefault(new(owner, skill, instance));
    private int ShiTzLieCount(ProgramSkillFrame frame) => _lieMarks.GetValueOrDefault(ShiTzKey(frame));
    private int? ShiTzFixedX(ProgramSkillFrame frame) => ShiTzFixedX(ShiTzKey(frame));
    private int? ShiTzFixedX(ShiTzSkillKey key) => _fixedX.TryGetValue(key, out var value) ? value : null;

    private void SetShiTzFixedX(int owner, IndexedSkillProgramInstance instance, int value) =>
        _fixedX[new(owner, instance.SkillId, instance.SkillInstanceId)] = value;

    private void RecordZhanlieTurnRange(ProgramSkillFrame frame) =>
        RecordZhanlieTurnRange(ShiTzKey(frame), facts.TurnNumber, facts.CurrentSeat, facts.MovementSequence);

    private void RecordZhanlieTurnRange(ShiTzSkillKey key, int turn, int turnOwner, long movementSequence)
    {
        var fixedX = ShiTzFixedX(key);
        var range = fixedX ?? facts.AttackRange(key.OwnerSeat);
        _zhanlieRanges[key] = new(turn, range, movementSequence);
        events.AdvanceFact(new ShiTzRangeRecordedEvent(turn, turnOwner, range, fixedX));
    }

    [ProgramRuleObserver(ProgramRulePhase.AfterEvent, 67600)]
    private void RecordOverseasZhanlieTurnRanges(TurnStartedEvent started)
    {
        if (!facts.HasOverseasZhanlie || facts.Winner != Winner.None)
            return;

        var movementSequence = facts.MovementSequence;
        for (var seat = 0; seat < facts.SeatCount; seat++)
        {
            if (!facts.Player(seat).IsAlive)
                continue;
            foreach (var instance in facts.ProgramInstances(seat))
            {
                if (instance.SkillId == ShiTaiShiCiComposition.OverseasZhanlieSkill)
                    RecordZhanlieTurnRange(new(seat, instance.SkillId, instance.SkillInstanceId), started.TurnNumber,
                        started.ActorSeat, movementSequence);
            }
        }
    }

    [ProgramPipelineHook(ProgramPipelinePhase.ObserveCommittedMovement, 67600)]
    private void ObserveShiTzDiscardedSlash(CardMovementBatchBuilder batch, CardMovementRecord movement)
    {
        if (_zhanlieRanges.Count == 0 || facts.Winner != Winner.None || movement.To != CardLocation.DiscardPile ||
            movement.From == CardLocation.DiscardPile || !ShiTaiShiCiComposition.IsSlashKind(movement.CardKind))
            return;

        foreach (var (key, range) in _zhanlieRanges)
        {
            if (range.Turn != batch.TurnNumber || range.MovementSequence >= movement.Sequence ||
                range.FirstDiscardedSlashes.Count >= range.Range || !facts.Player(key.OwnerSeat).IsAlive ||
                !facts.ProgramInstances(key.OwnerSeat).Any(instance => instance.SkillId == key.SkillId && instance.SkillInstanceId == key.InstanceId) ||
                !range.FirstDiscardedSlashes.Add(movement.CardId))
                continue;

            var marks = _lieMarks.GetValueOrDefault(key);
            if (marks >= ShiTaiShiCiComposition.MaxLieCount || zones.GetLocation(movement.CardId) != CardLocation.DiscardPile)
                continue;
            _lieMarks[key] = ++marks;
            events.AdvanceFact(new ShiTzLieGainedEvent(batch.TurnNumber, facts.CurrentSeat, movement.CardId,
                range.FirstDiscardedSlashes.Count, marks));
        }
    }

    internal IReadOnlyList<ProgramPublicRuleStateSnapshot> PublicStates(int owner, string skillId)
    {
        if (!ShiTaiShiCiComposition.IsZhanlie(skillId)) return [];
        return Array.AsReadOnly(facts.ProgramInstances(owner).Where(instance => instance.SkillId == skillId).SelectMany(instance =>
        {
            var marks = ShiTzLieCount(owner, skillId, instance.SkillInstanceId);
            return new[]
            {
                new ProgramPublicRuleStateSnapshot(instance.SkillInstanceId, "zhanlie-lies", ProgramPublicRuleStateKind.GameActivationProgress,
                    ShiTaiShiCiComposition.MaxLieCount, marks, SkillUsageScope.Game),
                new ProgramPublicRuleStateSnapshot(instance.SkillInstanceId, "zhanlie-y", ProgramPublicRuleStateKind.GameActivationProgress,
                    ShiTaiShiCiComposition.ZhanlieOptionLimit(skillId, ShiTaiShiCiComposition.MaxLieCount),
                    ShiTaiShiCiComposition.ZhanlieOptionLimit(skillId, marks), SkillUsageScope.Game),
            };
        }).ToArray());
    }
}
