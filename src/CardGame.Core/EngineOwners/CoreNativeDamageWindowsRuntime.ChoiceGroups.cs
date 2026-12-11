#nullable enable

namespace CardGame.Core.EngineOwners;

internal sealed partial class CoreNativeDamageWindowsRuntime
{
    private ProgramTriggerCandidate? AfterDamageChoiceGroupKey(ProgramTriggerCandidate candidate) =>
        _coreProgramLifecycleOperations.GetProgramTrigger2(candidate).ChoiceGroup is { } group
            ? candidate with { BindingId = group }
            : null;

    private DamageTriggerCandidate[] PackAfterDamageChoiceGroups(IReadOnlyList<DamageTriggerCandidate> candidates)
    {
        var ordered = candidates.Select(candidate => (Candidate: candidate,
            Group: candidate.IsOptional ? AfterDamageChoiceGroupKey(candidate.ToProgramCandidate()) : null)).ToArray();
        if (ordered.All(item => item.Group is null)) return candidates.ToArray();

        var groups = ordered.ToLookup(item => item.Group, item => item.Candidate);
        var seen = new HashSet<ProgramTriggerCandidate>();
        var packed = new List<DamageTriggerCandidate>(candidates.Count);
        foreach (var (candidate, group) in ordered)
        {
            if (group is null) packed.Add(candidate);
            else if (seen.Add(group)) packed.AddRange(groups[group]);
        }
        return packed.ToArray();
    }

    private ProgramTriggerCandidate[] ReadAfterDamageChoiceGroup(DamageTriggerWindowFrame window,
        ProgramTriggerCandidate group) => window.Candidates.Skip(window.CandidateIndex)
            .TakeWhile(candidate => candidate.IsOptional)
            .Select(candidate => candidate.ToProgramCandidate())
            .TakeWhile(candidate => AfterDamageChoiceGroupKey(candidate) == group)
            .ToArray();

    private void ExposeAfterDamageChoiceGroup(DamageTriggerWindowFrame window, ProgramTriggerCandidate first,
        ProgramSkillWindowContext context, ProgramTriggerCandidate group)
    {
        var members = ReadAfterDamageChoiceGroup(window, group);
        var eligible = members.Where(member => _coreProgramLifecycleOperations.CanRunProgramTrigger(member,
            member == first ? context : _coreProgramLifecycleOperations.CreateAfterDamageProgramContext(window, member))).ToArray();
        if (eligible.Length > 0)
            _coreProgramLifecycleOperations.ExposeProgramTriggerGroupDecision(eligible, first, context, group.BindingId);
        else
            AdvanceDamageTriggerCandidate(window);
    }

    internal bool TryResolveAfterDamageChoiceGroup(ProgramTriggerCandidate first, ProgramSkillWindowContext context,
        PromptChoice selected, string? action)
    {
        if (context.Window != SkillProgramTriggerWindow.AfterDamageApplied || AfterDamageChoiceGroupKey(first) is not { } group)
            return false;
        if (_coreDamageCursorRuntimeOperations.Value.ActiveDamageTrigger is not { } window ||
            window.Id != context.ParentFrameId || window.TriggerWindow != context.Window ||
            !window.Candidates[window.CandidateIndex].IsOptional ||
            window.Candidates[window.CandidateIndex].ToProgramCandidate() != first ||
            _corePendingDecisionPolicyPipelineOperations._pendingDecision?.PlayerSeat != first.OwnerSeat ||
            selected.Parameters.GetValueOrDefault("choice-group") != group.BindingId ||
            selected.Parameters.GetValueOrDefault("skill-id") != first.SkillId ||
            selected.Parameters.GetValueOrDefault("skill-instance-id") != first.SkillInstanceId ||
            selected.Cards.Count != 0 || selected.Targets.Count != 0)
            throw new InvalidOperationException("The after-damage choice group identity changed.");

        var members = ReadAfterDamageChoiceGroup(window, group);
        var selectedBinding = selected.Parameters.GetValueOrDefault("binding-id");
        var selectedIndex = action switch
        {
            "skip" when selectedBinding == first.BindingId => -1,
            "activate" => Array.FindIndex(members, member => member.BindingId == selectedBinding),
            _ => throw new InvalidOperationException("Unsupported after-damage choice-group action.")
        };
        if (action == "activate" && selectedIndex < 0)
            throw new InvalidOperationException("The selected branch is outside the after-damage choice group.");

        _coreNativePromptBoundaryOperations.ClearPendingDecision();
        var accepted = selectedIndex < 0 ? null : members[selectedIndex];
        var acceptedContext = accepted is null ? null : _coreProgramLifecycleOperations.CreateAfterDamageProgramContext(window, accepted);
        if (accepted is not null && !_coreProgramLifecycleOperations.CanRunProgramTrigger(accepted, acceptedContext!))
            accepted = null;
        foreach (var member in members.Where(member => member != accepted))
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new ProgramBindingResolvedEvent(
                window.Id, member.SkillId, member.BindingId, member.SkillInstanceId, member.OwnerSeat, context.Window,
                Activated: false, Completed: false));
        if (accepted is null)
        {
            AdvanceDamageTriggerCandidate(window);
            return true;
        }

        // The native window must name the branch that owns the active child. Its return skips the rest of this group.
        if (selectedIndex != 0)
            _coreRuntimeOperations.ReplaceRuntimeFrame(window.Id,
                window with { CandidateIndex = window.CandidateIndex + selectedIndex });
        _coreProgramLifecycleOperations.BeginProgramBinding(accepted, acceptedContext!);
        return true;
    }
}
