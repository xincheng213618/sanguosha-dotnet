using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal interface IZhudianGrants : IProgramRuntimeOperations
{
    void Synchronize(int seat);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class ZhudianGrants(IMatchParticipantStateAccess participants, ICardZoneQueries zones,
    CoreGameEngineNationalSkillsEntries skills, IProgramSkillChangeOperations changes,
    ISkillGrantRevisionObservations observations, IProgramContentQueries content) : IZhudianGrants
{
    private const string Zhudian = "mobile:zhudian";
    private const string Luocai = "mobile:luocai";

    // The pile belongs to its holder. All placements at that seat share one skill instance.
    internal static string Instance(int seat) => $"state:{Zhudian}:{seat}:{Luocai}";

    public void Synchronize(int seat)
    {
        var holder = participants.At(seat);
        var instance = Instance(seat);
        var issued = holder.SkillGrants.Grants.Any(grant => grant.GrantId == instance);
        var required = holder.IsAlive && SuYueRules.Cards(zones, seat).Count > 0;
        if (issued == required)
            return;

        observations.Capture(participants.Players);
        if (required)
        {
            _ = content.Skill(Luocai);
            changes.Grant(seat, new SkillGrant(instance, Luocai, instance, $"state:{Zhudian}:{seat}"));
        }
        else
            changes.RemoveGrant(seat, instance);
        changes.InvalidateBindings(seat);
    }

    [ProgramRuleObserver(ProgramRulePhase.AfterEvent, 924294)]
    internal void RetireOnDeath(PlayerDiedEvent death) => Synchronize(death.VictimSeat);

    [ProgramPipelineHook(ProgramPipelinePhase.AppendNumericRuleContributions, 924294)]
    internal void AddBonus(int seat, SkillRuleQuery query, List<RuleQueryContribution> contributions)
    {
        if (query is not (SkillRuleQuery.DrawCount or SkillRuleQuery.HandLimit))
            return;
        var owner = participants.At(seat);
        if (!owner.IsAlive || !skills.HasRuntimeSkill(owner, Zhudian))
            return;

        var count = participants.Players.Count(player => player.IsAlive && skills.HasOwnedRuntimeSkill(player, Luocai));
        if (count > 0)
            contributions.Add(new FiniteRuleQueryContribution(
                $"skill:{Zhudian}:{skills.GetRuntimeSkillInstanceId(owner, Zhudian)}:{query}", SkillRuleOperation.Add, count));
    }
}
