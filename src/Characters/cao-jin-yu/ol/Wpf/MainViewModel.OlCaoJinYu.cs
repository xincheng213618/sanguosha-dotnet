using CardGame.Core;

namespace CardGame.Wpf.ViewModels;

public sealed partial class MainViewModel
{
    private static HumanSkillViewModel ApplyQiumuRewrite(HumanSkillViewModel skill, PlayerSnapshot? player)
    {
        if (skill.ContentId is not ("ol:chunhui" or "ol:xiasheng" or "ol:qiumu") ||
            player?.SkillRuntimeStates?.SingleOrDefault(s => s.SkillId == skill.ContentId)?
                .BooleanStates?.Any(state => state is { StateId: "qiumu-black", Value: true }) != true)
            return skill;

        // The quoted word describing the edit in Qiumu stays unchanged.
        return skill with { Description = skill.Description.Replace("红色牌", "黑色牌", StringComparison.Ordinal), ProgressText = "黑" };
    }
}
