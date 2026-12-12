using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

// The per-target response rule also needs an action for a program's virtual Slash.
[ProgramRuntimeModule]
internal sealed class Niaoxiang(IMatchParticipantStateAccess players, CoreGameEngineNationalSkillsEntries skills)
{
    [ProgramPipelineHook(ProgramPipelinePhase.RequiresVirtualSlashAction, 926501)]
    internal bool CaptureSlash(int actorSeat) => skills.HasRuntimeSkill(players.At(actorSeat), "card:niaoxiang");
}
