using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

[ProgramRuntimeModule]
internal sealed class Xianwei(IProgramRuntimeFrames frames, IMatchParticipantStateAccess participants,
    CoreGameEngineNationalSkillsEntries skills, CoreGameEngineProgramLifecycleEntries lifecycle,
    CoreDirectedTurnCardPoliciesEntries policies)
{
    private const string Skill = "card:xianwei";

    [ProgramRuleObserver(ProgramRulePhase.AfterEvent, 924275)]
    internal void AfterSlotChange(EquipmentSlotCapacityChangedEvent change)
    {
        if (change.LastEquipmentSlotAbolished) Apply(change.Seat);
    }

    [ProgramRuleObserver(ProgramRulePhase.AfterEvent, 924276)]
    internal void AfterAreaChange(PlayerAreasAbolishedEvent change)
    {
        if (change.LastEquipmentSlotAbolished) Apply(change.Seat);
    }

    private void Apply(int seat)
    {
        var owner = participants.At(seat);
        if (!owner.IsAlive || !skills.HasRuntimeSkill(owner, Skill)) return;
        if (frames.Top is not ProgramSkillFrame frame)
            throw new InvalidOperationException("Abolishing the last equipment slot requires its original program frame.");

        var source = new CardUseEffectSource(Skill, "last-equipment-slot", seat, skills.GetRuntimeSkillInstanceId(owner, Skill));
        lifecycle.ChangeProgramParticipantMaximumHp(frame, seat, 2, Skill);
        // One instruction may close several players' last slots. Keep each direction and issuer distinct.
        foreach (var other in participants.Players)
        {
            if (other.Seat == seat) continue;
            var slot = (seat * participants.Players.Count + other.Seat) * 2;
            policies.GrantPermanentAttackRange(frame, source, seat, other.Seat, slot);
            policies.GrantPermanentAttackRange(frame, source, other.Seat, seat, slot + 1);
        }
    }
}
