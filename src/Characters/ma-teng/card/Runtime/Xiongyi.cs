using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

[ProgramRuntimeModule]
internal sealed class Xiongyi(IProgramRuntimeFrames frames, IProgramRuntimeEvents events,
    IMatchParticipantStateAccess participants, IKernelSkillRuntimeStateAccess state,
    CoreGameEngineNationalSkillsEntries skills, CoreGameEngineProgramPersistentStateEntries states)
{
    private const string Skill = "card:xiongyi", Share = "share", Revised = "recovery-removed";

    // The survival observer shares the activation's game ledger and public state.
    [ProgramCatalogValidation(927100)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill) return;
        if (program.Activations is not [{ Id: Share, UsageGroup: Share, UsesPerGame: 1,
                UsesPerTurn: null, UsesPerPhase: null, MinCards: 0, MaxCards: 0,
                MinTargets: 1, MaxTargets: 1, TargetKind: SkillProgramTargetKind.OtherLiving }] ||
            program.BooleanStates is not [{ Id: Revised, InitialValue: false, Visibility: SkillProgramStateVisibility.Public,
                ResetScope: SkillProgramStateResetScope.Game, ReacquirePolicy: SkillProgramStateReacquirePolicy.PreserveUntilGameEnd }])
            throw new InvalidOperationException($"{path}: Xiongyi needs its own limited activation and persistent recovery state.");
    }

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, 927100)]
    internal void RestoreOnSurvival(DyingResolvedEvent fact)
    {
        if (!fact.Survived || frames.Top is not DyingFrame dying ||
            dying.Id != fact.ResolutionId || dying.VictimSeat != fact.VictimSeat)
            return;

        var owner = participants.At(fact.VictimSeat);
        var ledger = state._skillRuntimeState;
        if (!owner.IsAlive || ledger.GetUsage(owner.Seat, Skill, Share, SkillUsageScope.Game) != 1 ||
            !skills.HasRuntimeSkill(owner, Skill))
            return;

        // The rescue must follow the completed benefit. A child of either draw is still inside that use.
        if (frames.OfType<ProgramSkillFrame>().Any(frame => frame.OwnerSeat == owner.Seat &&
            frame.SkillId == Skill && frame.ActivationId == Share)) return;

        var instance = skills.GetRuntimeSkillInstanceId(owner, Skill);
        if (!ledger.ClearUsage(owner.Seat, Skill, Share, SkillUsageScope.Game))
            throw new InvalidOperationException("The completed limited use of Xiongyi was lost.");
        states.SetProgramBooleanState(owner.Seat, Skill, instance, Revised, true);
        events.AdvanceFact(new SkillResetEvent(owner.Seat, Skill, 1));
    }
}
