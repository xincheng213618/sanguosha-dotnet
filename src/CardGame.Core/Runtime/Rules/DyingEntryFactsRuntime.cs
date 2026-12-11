namespace CardGame.Core;

[ProgramRuntimeModule]
internal sealed class DyingEntryFactsRuntime(IProgramRuntimeFrames frames, IMatchParticipantStateAccess participants)
{
    internal static bool IsFirstOtherEntry(DyingFrame dying, int ownerSeat) => dying.IsFirstEntry == true && dying.VictimSeat != ownerSeat;

    internal static bool RequiresFirstOtherEntry(SkillProgramTrigger trigger) =>
        ProgramInstructionResolver.Default.Features(trigger).UsesCondition(SkillProgramTriggerConditionKind.FirstOtherDyingEntry);

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, 66)]
    internal void CaptureEntry(PlayerDyingEvent entered)
    {
        if (frames.Top is not DyingFrame dying || dying.Id != entered.ResolutionId ||
            dying.VictimSeat != entered.VictimSeat || dying.KillerSeat != entered.KillerSeat || dying.IsFirstEntry is not null)
            throw new InvalidOperationException("A dying entry fact requires its original unresolved dying frame.");

        var victim = participants.At(dying.VictimSeat);
        frames.ReplaceTop(dying with { IsFirstEntry = !victim.HasEnteredDying });
        victim.HasEnteredDying = true;
    }
}
