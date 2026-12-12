using System.Collections.ObjectModel;
using System.Text.Json.Serialization;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

public sealed record MitigatedDamageEnding(long AttackOwnerFrameId, int? SourceSeat, int TargetSeat,
    int AppliedAmount, bool WasReduced, bool WasPrevented);

public sealed partial record ProgramLifecycleTriggerWindowFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MitigatedDamageEnding? MitigatedDamageEnding { get; init; }
}

internal interface IDamageMitigatedEnding : IProgramRuntimeOperations
{
    bool TryBegin(GameEngine.IDamageAttempt attack);
}

/// <summary>Runs the post-mitigation window between the completed damage segment and its native return.</summary>
[ProgramRuntimeModule, ProgramCapability]
internal sealed class DamageMitigatedEndingRuntime(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IMatchParticipantStateAccess participants, IProgramWindowCandidateQueries candidatesQuery,
    IProgramContentQueries content, IProgramWindowCursors cursors,
    ICoreMatchOutcomeWinnerAccess outcome, CoreGameEngineTableOrderEntries table,
    CoreGameEngineProgramAttackAttemptEntries attacks, CoreNativeDamageCompletionEntries completion,
    IIncomingDamageEffects incoming)
    : IDamageMitigatedEnding
{
    private const SkillProgramTriggerWindow Window = SkillProgramTriggerWindow.DamageMitigatedEnding;
    private const ProgramLifecycleContinuation Return = ProgramLifecycleContinuation.ResumeMitigatedDamageEnding;

    public bool TryBegin(GameEngine.IDamageAttempt attack)
    {
        if (outcome._winner != Winner.None) return false;
        if (attack.DamageEndingDispatched || !attack.DamageWasReduced && !attack.DamageWasPrevented ||
            !content.HasTriggerWindow(Window))
            return TryDischargeLosses(attack);
        attack.MarkDamageEndingDispatched();

        var candidates = new List<ProgramTriggerCandidate>();
        var ownerFacts = new Dictionary<int, SkillProgramTriggerFacts>();
        foreach (var player in participants.Players)
        {
            if (!player.IsAlive || candidatesQuery.Shard(player).GetInstanceTriggers(Window).Count == 0)
                continue;
            var facts = candidatesQuery.Capture(player);
            var eligible = candidatesQuery.Eligible(player, Window, facts);
            if (eligible.Count == 0)
                continue;
            candidates.AddRange(eligible);
            ownerFacts.Add(player.Seat, facts);
        }
        if (candidates.Count == 0)
            return TryDischargeLosses(attack);

        if (frames.Top?.Id != attack.ResolutionId || prompts.Current is not null)
            throw new InvalidOperationException("A mitigated damage segment must end on its original attack owner.");
        var ordered = candidates.OrderByDescending(candidate => candidate.Priority)
            .ThenBy(candidate => table.RelativeTableOrder(attack.SourceSeat, candidate.OwnerSeat))
            .ThenBy(candidate => candidate.SkillId, StringComparer.Ordinal)
            .ThenBy(candidate => candidate.BindingId, StringComparer.Ordinal)
            .ThenBy(candidate => candidate.SkillInstanceId, StringComparer.Ordinal)
            .ThenBy(candidate => candidate.OccurrenceIndex).ToArray();
        var window = new ProgramLifecycleTriggerWindowFrame(frames.NextId(), attack.TargetSeat,
            Window, Array.AsReadOnly(ordered), Return, ownerFacts[ordered[0].OwnerSeat])
        {
            ParticipantFacts = new ReadOnlyDictionary<int, SkillProgramTriggerFacts>(ownerFacts),
            MitigatedDamageEnding = Capture(attack)
        };
        frames.Push(window);
        frames.AdvanceTop<ProgramLifecycleTriggerWindowFrame>();
        return true;
    }

    private bool TryDischargeLosses(GameEngine.IDamageAttempt attack) =>
        content.HasTriggerOperation(SkillProgramEffectOp.DeferDamageTargetMaxHpLoss) && incoming.TryDischarge(attack);

    [ProgramTriggerProof(ProgramTriggerProofPhase.NativeWindow, 190, Window)]
    internal bool IsOriginalCandidate(ProgramTriggerCandidate candidate, ProgramSkillWindowContext context)
    {
        if (context.Window != Window || context.DamageFrameId is not null ||
            frames.Top is not ProgramLifecycleTriggerWindowFrame window || window.Id != context.ParentFrameId ||
            !MatchesActiveAttack(window, frames.ParentOf(window.Id)) ||
            window.MitigatedDamageEnding is not { } ending || window.CandidateIndex < 0 ||
            window.CandidateIndex >= window.Candidates.Count || window.Candidates[window.CandidateIndex] != candidate ||
            candidate.OwnerSeat != context.OwnerSeat || context.SourceSeat != ending.SourceSeat ||
            context.TargetSeat != ending.TargetSeat || context.Amount != ending.AppliedAmount)
            return false;
        return outcome._winner == Winner.None && participants.At(candidate.OwnerSeat).IsAlive;
    }

    [ProgramWindowReturn(Window)]
    internal void ReturnProgram(ProgramSkillFrame frame, bool completed)
    {
        if (frame.WindowContext is not { } context || frames.Top is not ProgramLifecycleTriggerWindowFrame window ||
            !MatchesActiveAttack(window, frames.ParentOf(window.Id)) || context.ParentFrameId != window.Id ||
            window.CandidateIndex < 0 || window.CandidateIndex >= window.Candidates.Count ||
            !RuntimeSkills.RuntimeRules_Core_DamageTargetMountObserver.MountObserverCandidateMatches(frame,
                window.Candidates[window.CandidateIndex]))
            throw new InvalidOperationException("A mitigated-damage program lost its ending window.");
        cursors.AdvanceProgramLifecycleCursor(window);
        frames.AdvanceTop<ProgramLifecycleTriggerWindowFrame>();
    }

    [ProgramPipelineHook(ProgramPipelinePhase.LifecycleWindowCompleted, 87450)]
    internal bool ReturnWindow(ProgramLifecycleTriggerWindowFrame window)
    {
        if (window.Continuation != Return)
            return false;
        if (window.CandidateIndex != window.Candidates.Count || !MatchesActiveAttack(window, frames.Top) ||
            attacks.CurrentDamageAttempt is not { } attack)
            throw new InvalidOperationException("A mitigated damage ending lost its original attack return.");
        completion.CompleteDamageAttack(attack);
        return true;
    }

    private bool MatchesActiveAttack(ProgramLifecycleTriggerWindowFrame window, ResolutionFrame? owner) =>
        window.Window == Window && window.Continuation == Return && window.MitigatedDamageEnding is { } ending &&
        owner?.Id == ending.AttackOwnerFrameId && window.OwnerSeat == ending.TargetSeat &&
        attacks.CurrentDamageAttempt is { DamageEndingDispatched: true } attack && ending == Capture(attack);

    private static MitigatedDamageEnding Capture(GameEngine.IDamageAttempt attack) =>
        new(attack.ResolutionId, attack.IsSourceLess ? null : attack.SourceSeat, attack.TargetSeat,
            attack.DamageSegmentWasApplied ? attack.DamageAmount : 0, attack.DamageWasReduced, attack.DamageWasPrevented);
}
