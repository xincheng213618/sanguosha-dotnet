namespace CardGame.Core;

[Flags]
public enum SkillTag
{
    None = 0,
    Lord = 1 << 0,
    Locked = 1 << 1,
    Limited = 1 << 2,
    Awakening = 1 << 3,
    Conversion = 1 << 4
}

[Flags]
public enum SkillExecutionForm
{
    None = 0,
    State = 1 << 0,
    Trigger = 1 << 1
}

[Flags]
public enum SkillActionForm
{
    None = 0,
    Active = 1 << 0
}

public enum SkillUsageScope
{
    Game,
    Round,
    Turn,
    Phase,
    Event
}

public enum SkillPolarity
{
    Yang,
    Yin
}

internal sealed record RecordedParticipantHand(long FrameId, int Target, int HandCount);
internal readonly record struct ProgramChoiceMemoryKey(
    int OwnerSeat, string SkillId, string SkillInstanceId, string TriggerId, string ChoiceBind, int SubjectSeat);

/// <summary>
/// Trusted runtime records for named skills. Tags describe the skill; this
/// store records actual use and conversion state. Neither is inferred from
/// localized presentation text.
/// </summary>
public sealed class SkillRuntimeStateStore
{
    private static readonly IReadOnlyList<SkillUsageStateSnapshot> EmptyUsages =
        Array.AsReadOnly(Array.Empty<SkillUsageStateSnapshot>());
    private readonly Dictionary<SkillUsageKey, int> _usage = [];
    private readonly Dictionary<SkillStateKey, SkillPolarity> _initialPolarities = [];
    private readonly Dictionary<SkillStateKey, SkillPolarity> _polarities = [];
    private readonly Dictionary<ProgramChoiceMemoryKey, string> _lastParticipantChoices = [];

    // Round choices stay out of the public usage projection, even after the
    // owning prompt closes. Replay reconstructs them from the accepted answers.
    private readonly HashSet<(int OwnerSeat, string SkillId, string Instance, int Number)> _secretRoundChoices = [];
    internal bool CanChooseRoundNumber(int owner, string skill, string instance, int number) =>
        !_secretRoundChoices.Contains((owner, skill, instance, number));

    internal void CommitRoundNumber(ProgramSkillFrame frame, int number)
    {
        if (!_secretRoundChoices.Add((frame.OwnerSeat, frame.SkillId, frame.SkillInstanceId, number)))
            throw new InvalidOperationException("A private number was already used in this round.");
    }

    private readonly Dictionary<(int OwnerSeat, string SkillId, string InstanceId), int> _lastContestResults = [];

    // Both directions of the same skill compare the holder's own win, tie or loss.
    internal bool RecordContestResult(ProgramSkillFrame frame, ProgramPindianResultBinding result)
    {
        if (result.SourceSeat != frame.OwnerSeat || result.OpponentSeat == frame.OwnerSeat)
            throw new InvalidOperationException("A contest result requires its original initiating skill owner.");
        var key = (frame.OwnerSeat, frame.SkillId, frame.SkillInstanceId);
        var outcome = result.SourceRank.CompareTo(result.OpponentRank);
        var repeated = _lastContestResults.TryGetValue(key, out var previous) && previous == outcome;
        _lastContestResults[key] = outcome;
        return repeated;
    }

    private readonly Dictionary<(int OwnerSeat, string SkillId, string InstanceId), IReadOnlyList<RecordedParticipantHand>> _recordedHands = [];
    private readonly Dictionary<(int RecipientSeat, string EffectId), int> _issuedHandLimits = [];

    internal IReadOnlyList<RecordedParticipantHand> RecordedHands(int ownerSeat, string skillId, string instanceId) =>
        _recordedHands.GetValueOrDefault((ownerSeat, skillId, instanceId)) ?? [];

    internal void ReplaceRecordedHands(ProgramSkillFrame frame, IReadOnlyList<int> seats, Func<int, int> handCount)
    {
        var values = seats.Select(seat => new RecordedParticipantHand(frame.Id, seat, handCount(seat))).ToArray();
        _recordedHands[(frame.OwnerSeat, frame.SkillId, frame.SkillInstanceId)] = Array.AsReadOnly(values);
    }

    // A granted increase belongs to its recipient even after the issuing skill disappears.
    internal int IssuedHandLimitBonus(int recipientSeat, string effectId) =>
        _issuedHandLimits.GetValueOrDefault((recipientSeat, effectId));

    internal void RaiseHandLimit(int recipientSeat, string effectId) =>
        _issuedHandLimits[(recipientSeat, effectId)] = checked(IssuedHandLimitBonus(recipientSeat, effectId) + 1);

    internal string? LastParticipantChoice(ProgramChoiceMemoryKey key) => _lastParticipantChoices.GetValueOrDefault(key);

    internal void RememberParticipantChoice(ProgramChoiceMemoryKey key, string optionId) =>
        _lastParticipantChoices[key] = optionId;

    public int GetUsage(int ownerSeat, string skillId, string usageId, SkillUsageScope scope)
    {
        var key = CreateUsageKey(ownerSeat, skillId, usageId, scope);
        return _usage.GetValueOrDefault(key);
    }

    public bool TryConsumeUsage(
        int ownerSeat,
        string skillId,
        string usageId,
        SkillUsageScope scope,
        int limit)
    {
        if (limit <= 0)
            throw new ArgumentOutOfRangeException(nameof(limit), limit, "A skill usage limit must be positive.");

        var key = CreateUsageKey(ownerSeat, skillId, usageId, scope);
        var current = _usage.GetValueOrDefault(key);
        if (current >= limit) return false;
        _usage[key] = current + 1;
        return true;
    }

    internal void RecordUsage(int ownerSeat, string skillId, string usageId, SkillUsageScope scope)
    {
        var key = CreateUsageKey(ownerSeat, skillId, usageId, scope);
        _usage[key] = checked(_usage.GetValueOrDefault(key) + 1);
    }

    /// <summary>
    /// Starts a new phase. Phase limits belong to the shared game phase, so
    /// records for every skill owner must expire together.
    /// </summary>
    public void ResetPhase() =>
        RemoveUsage(scope => scope is SkillUsageScope.Phase or SkillUsageScope.Event);

    /// <summary>
    /// Starts a new turn. Off-turn triggers also receive a fresh per-turn
    /// allowance, so this clears every owner's turn and phase records.
    /// </summary>
    public void ResetTurn() =>
        RemoveUsage(scope => scope is SkillUsageScope.Turn or SkillUsageScope.Phase or SkillUsageScope.Event);

    /// <summary>
    /// Starts a new round and expires all shorter-lived usage records.
    /// Game-scoped limited-skill records remain consumed.
    /// </summary>
    public void ResetRound()
    {
        _secretRoundChoices.Clear();
        RemoveUsage(scope => scope is SkillUsageScope.Round or SkillUsageScope.Turn or SkillUsageScope.Phase or SkillUsageScope.Event);
    }

    /// <summary>
    /// Closes one exact usage window. Event-scoped consumers call this when
    /// their owning resolution finishes so nested or unrelated events remain
    /// intact.
    /// </summary>
    public bool ClearUsage(
        int ownerSeat,
        string skillId,
        string usageId,
        SkillUsageScope scope)
    {
        var key = CreateUsageKey(ownerSeat, skillId, usageId, scope);
        return _usage.Remove(key);
    }

    // A new encounter character can reuse a dead boss's seat. Other owners'
    // limited skills and conversion states remain part of the same campaign.
    internal void ResetOwner(int ownerSeat)
    {
        foreach (var key in _usage.Keys.Where(key => key.OwnerSeat == ownerSeat).ToArray()) _usage.Remove(key);
        foreach (var key in _issuedHandLimits.Keys.Where(key => key.RecipientSeat == ownerSeat).ToArray())
            _issuedHandLimits.Remove(key);
        _secretRoundChoices.RemoveWhere(key => key.OwnerSeat == ownerSeat);
        foreach (var key in _lastContestResults.Keys.Where(key => key.OwnerSeat == ownerSeat).ToArray())
            _lastContestResults.Remove(key);
        foreach (var (key, hands) in _recordedHands.ToArray())
        {
            if (key.OwnerSeat == ownerSeat)
                _recordedHands.Remove(key);
            else if (hands.Any(hand => hand.Target == ownerSeat))
                _recordedHands[key] = Array.AsReadOnly(hands.Where(hand => hand.Target != ownerSeat).ToArray());
        }
        foreach (var key in _initialPolarities.Keys.Where(key => key.OwnerSeat == ownerSeat).ToArray()) _initialPolarities.Remove(key);
        foreach (var key in _polarities.Keys.Where(key => key.OwnerSeat == ownerSeat).ToArray()) _polarities.Remove(key);
        foreach (var key in _lastParticipantChoices.Keys.Where(key => key.OwnerSeat == ownerSeat || key.SubjectSeat == ownerSeat).ToArray())
            _lastParticipantChoices.Remove(key);
    }

    public void RegisterConversionSkill(
        int ownerSeat,
        string skillId,
        SkillPolarity initialState = SkillPolarity.Yang)
    {
        var key = CreateStateKey(ownerSeat, skillId);
        if (_initialPolarities.TryGetValue(key, out var existing) && existing != initialState)
            throw new InvalidOperationException(
                $"Conversion skill '{skillId}' for seat {ownerSeat} was already registered with {existing} as its initial state.");
        _initialPolarities[key] = initialState;
        _polarities.TryAdd(key, initialState);
    }

    public SkillPolarity GetConversionState(int ownerSeat, string skillId)
    {
        var key = CreateStateKey(ownerSeat, skillId);
        return _polarities.TryGetValue(key, out var state) ? state : SkillPolarity.Yang;
    }

    public SkillPolarity ToggleConversionState(int ownerSeat, string skillId)
    {
        var key = CreateStateKey(ownerSeat, skillId);
        if (!_initialPolarities.ContainsKey(key)) RegisterConversionSkill(ownerSeat, skillId);
        var next = GetConversionState(ownerSeat, skillId) == SkillPolarity.Yang
            ? SkillPolarity.Yin
            : SkillPolarity.Yang;
        _polarities[key] = next;
        return next;
    }

    public SkillRuntimeStateSnapshot CreateSnapshot(
        int ownerSeat,
        string skillId,
        bool isAcquired)
    {
        ValidateOwnerAndSkill(ownerSeat, skillId);
        List<SkillUsageStateSnapshot>? usages = null;
        foreach (var entry in _usage)
        {
            if (entry.Key.OwnerSeat != ownerSeat ||
                !string.Equals(entry.Key.SkillId, skillId, StringComparison.Ordinal))
                continue;
            (usages ??= []).Add(new SkillUsageStateSnapshot(
                entry.Key.UsageId,
                entry.Key.Scope,
                entry.Value));
        }
        usages?.Sort(static (left, right) =>
        {
            var scope = ((int)left.Scope).CompareTo((int)right.Scope);
            return scope != 0 ? scope : StringComparer.Ordinal.Compare(left.UsageId, right.UsageId);
        });
        var stateKey = new SkillStateKey(ownerSeat, skillId);
        var polarity = _polarities.TryGetValue(stateKey, out var current)
            ? current
            : (SkillPolarity?)null;
        return new SkillRuntimeStateSnapshot(
            skillId,
            isAcquired,
            usages is null ? EmptyUsages : Array.AsReadOnly(usages.ToArray()),
            polarity);
    }

    /// <summary>
    /// Restores one skill to its game-start state: all of its usage records are
    /// removed and a registered conversion skill returns to its initial side.
    /// </summary>
    public void ResetSkill(int ownerSeat, string skillId)
    {
        ValidateOwnerAndSkill(ownerSeat, skillId);
        foreach (var key in _usage.Keys
                     .Where(key => key.OwnerSeat == ownerSeat &&
                                   string.Equals(key.SkillId, skillId, StringComparison.Ordinal))
                     .ToArray())
            _usage.Remove(key);

        var stateKey = new SkillStateKey(ownerSeat, skillId);
        if (_initialPolarities.TryGetValue(stateKey, out var initialState))
            _polarities[stateKey] = initialState;
        else
            _polarities.Remove(stateKey);
        _secretRoundChoices.RemoveWhere(key => key.OwnerSeat == ownerSeat && key.SkillId == skillId);
        foreach (var key in _lastContestResults.Keys.Where(key => key.OwnerSeat == ownerSeat && key.SkillId == skillId).ToArray())
            _lastContestResults.Remove(key);
        foreach (var key in _recordedHands.Keys.Where(key => key.OwnerSeat == ownerSeat && key.SkillId == skillId).ToArray())
            _recordedHands.Remove(key);
        foreach (var key in _lastParticipantChoices.Keys
                     .Where(key => key.OwnerSeat == ownerSeat && string.Equals(key.SkillId, skillId, StringComparison.Ordinal)).ToArray())
            _lastParticipantChoices.Remove(key);
    }

    private void RemoveUsage(Func<SkillUsageScope, bool> scopePredicate)
    {
        foreach (var key in _usage.Keys
                     .Where(key => scopePredicate(key.Scope))
                     .ToArray())
            _usage.Remove(key);
    }

    private static SkillUsageKey CreateUsageKey(
        int ownerSeat,
        string skillId,
        string usageId,
        SkillUsageScope scope)
    {
        ValidateOwnerAndSkill(ownerSeat, skillId);
        if (string.IsNullOrWhiteSpace(usageId))
            throw new ArgumentException("A skill usage id must be non-empty.", nameof(usageId));
        if (!Enum.IsDefined(scope)) throw new ArgumentOutOfRangeException(nameof(scope));
        return new SkillUsageKey(ownerSeat, skillId, usageId, scope);
    }

    private static SkillStateKey CreateStateKey(int ownerSeat, string skillId)
    {
        ValidateOwnerAndSkill(ownerSeat, skillId);
        return new SkillStateKey(ownerSeat, skillId);
    }

    private static void ValidateOwnerAndSkill(int ownerSeat, string skillId)
    {
        if (ownerSeat < 0) throw new ArgumentOutOfRangeException(nameof(ownerSeat));
        if (string.IsNullOrWhiteSpace(skillId))
            throw new ArgumentException("A runtime skill id must be non-empty.", nameof(skillId));
    }

    private readonly record struct SkillUsageKey(
        int OwnerSeat,
        string SkillId,
        string UsageId,
        SkillUsageScope Scope);

    private readonly record struct SkillStateKey(int OwnerSeat, string SkillId);
}
