using CardGame.Core.EngineOwners;

namespace CardGame.Core;

[ProgramRuntimeModule]
internal sealed class SimaFuChenjie(IProgramSkillGrantQueries skills, IKernelSkillRuntimeStateAccess state)
{
    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, 920202, SkillProgramEffectOp.DiscardOwnedZoneCards)]
    internal bool WasPanxiangTarget(ProgramTriggerLegalityContext gate)
    {
        if (gate.SkillId != "card:chenjie") return true;
        if (gate.Context is not { Window: SkillProgramTriggerWindow.CharacterDied, TargetSeat: { } victim } ||
            gate.OwnerSeat == victim)
            return false;

        // Temporary suppression leaves ownership intact. A new grant cannot borrow
        // an unrelated instance's remembered damage choices.
        return skills.OwnedGrants(gate.OwnerSeat).Any(grant => grant.SkillId == "card:panxiang" &&
            state._skillRuntimeState.LastParticipantChoice(new(gate.OwnerSeat, grant.SkillId, grant.SkillInstanceId,
                "adjust-incoming-damage", "direction", victim)) is not null);
    }
}
