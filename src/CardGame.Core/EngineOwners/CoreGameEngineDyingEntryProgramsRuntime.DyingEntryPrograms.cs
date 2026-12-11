#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreGameEngineDyingEntryProgramsRuntime
{
    internal bool TryBeginDyingEntryProgramWindow(DyingFrame dying)
    {
        const string once = "window:dying-entering";
        var victim = _coreMatchParticipantsPlayersAccess._players[dying.VictimSeat];
        if (dying.AttemptedSelfDyingBindings.Contains(once) || (victim.Hp > 0 && dying.IsFirstEntry != true))
            return false;
        var participants = _coreMatchParticipantsPlayersAccess._players.Where(player => player.IsAlive).ToArray();
        var facts = participants.ToDictionary(player => player.Seat,
            player => _coreProgramLifecycleOperations.CaptureProgramTriggerFacts(player) with
            {
                EventTargetHp = victim.Hp,
                EventTargetRuleWounded = _coreTreatedWoundedOperations.UsesTreatedWounded ? _coreTreatedWoundedOperations.IsRuleWounded(victim) : null,
                EventTargetMaxHp = victim.MaxHp,
                EventTargetHandCount = _corePhysicalOwnedCardQueriesOperations.GetHand(victim).Count,
                FirstOtherDyingEntry = DyingEntryFactsRuntime.IsFirstOtherEntry(dying, player.Seat)
            });
        var candidates = participants.SelectMany(player => _coreProgramLifecycleOperations
                .CollectEligibleProgramTriggerCandidates(player, SkillProgramTriggerWindow.DyingEntering, facts[player.Seat]))
            .Where(candidate =>
            {
                var trigger = _coreProgramLifecycleOperations.GetProgramTrigger2(candidate);
                return (trigger.Subject != SkillProgramTriggerSubject.Owner || candidate.OwnerSeat == dying.VictimSeat) &&
                    (victim.Hp <= 0 || (DyingEntryFactsRuntime.IsFirstOtherEntry(dying, candidate.OwnerSeat) &&
                        DyingEntryFactsRuntime.RequiresFirstOtherEntry(trigger)));
            })
            .OrderBy(candidate => _coreTableOrderOperations.RelativeTableOrder(_coreActualTurnProgressCurrentSeatAccess._currentSeat, candidate.OwnerSeat))
            .ThenByDescending(candidate => candidate.Priority).ThenBy(candidate => candidate.SkillId, StringComparer.Ordinal)
            .ThenBy(candidate => candidate.BindingId, StringComparer.Ordinal).ToArray();
        if (candidates.Length == 0)
            return false;
        _coreNativeDyingFramesOperations.UpdateDyingFrame(dying.Id, current => current with { AttemptedSelfDyingBindings = [..current.AttemptedSelfDyingBindings, once] });
        _coreRuntimeOperations.PushRuntimeFrame(new ProgramLifecycleTriggerWindowFrame(++_coreResolutionIdentityBoundaryOperations._resolutionSequence, dying.VictimSeat, SkillProgramTriggerWindow.DyingEntering, candidates, ProgramLifecycleContinuation.ResumeDyingEntry, facts[dying.VictimSeat]) { ParticipantFacts = facts, ResumeDyingFrameId = dying.FrameId });
        _coreRuntimeOperations.AdvanceRuntimeTop<ProgramLifecycleTriggerWindowFrame>();
        return true;
    }

    internal void CompleteDyingEntryProgramWindow(ProgramLifecycleTriggerWindowFrame frame)
    {
        var dying = _coreDyingCursorRuntimeOperations.Value.ActiveDying ?? throw new InvalidOperationException("Dying entry lost its resolution.");
        if (dying.FrameId != frame.ResumeDyingFrameId || _resolutionStackOperations._resolutionStack.LastOrDefault()?.Id != dying.FrameId)
            throw new InvalidOperationException("Dying entry lost its parent continuation.");
        if (_coreMatchParticipantsPlayersAccess._players[dying.VictimSeat].Hp > 0)
            _coreNativeDyingOperations.CompleteDying(dying, survived: true);
        else
        {
            _coreNativeDyingFramesOperations.SetDyingFrameStep(dying.FrameId, ResolutionFrameStep.AwaitingResponse);
            _coreMatchOutcomeStatusAccess._status = EngineStatus.Running;
            _coreNativeDyingOperations.ExposeHumanDyingPrompt();
        }
    }
}
