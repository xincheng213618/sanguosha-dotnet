using CardGame.Core;
namespace CardGame.Wpf.ViewModels;
public sealed partial class MainViewModel
{
    private HumanSkillViewModel ApplyMobileShiGuoYuanProgress(HumanSkillViewModel skill)
    {
        if (_snapshot?.Players.SingleOrDefault(p => p.IsHuman)?.SkillRuntimeStates?
            .SingleOrDefault(s => s.SkillId == skill.ContentId) is not { } runtime) return skill;
        var states = runtime.PublicRuleStates ?? [];
        if (states.FirstOrDefault(s => s.StateId == "xiugeng-maximum") is { } maximum)
        {
            var recorded = states.Where(s => s.StateId.StartsWith("xiugeng-seat-", StringComparison.Ordinal)).ToArray();
            var lines = recorded.Select(s => int.TryParse(s.StateId[13..], out var seat) ? $"{_snapshot.Players.Single(p => p.Seat == seat).Name}：记录{s.Value}张" : "").Where(s => s.Length > 0);
            var bonus = states.FirstOrDefault(s => s.StateId == "xiugeng-hand-limit")?.Value ?? 0;
            return skill with { ProgressText = $"记录 {recorded.Length}/{maximum.Value}", StateText = string.Join("、", lines) +
                $"\n本人手牌上限累计 +{bonus}。新记录替换上次记录。" };
        }
        if (states.FirstOrDefault(s => s.StateId == "chenshe-ready") is { } rescue)
            return skill with
            {
                ProgressText = rescue.Used > 0 ? "已发动" : "待救援",
                StateText = rescue.Scope == SkillUsageScope.Game
                    ? "本局限一次。即使未能救回角色，也会消耗本次机会。"
                    : "缺少参与者或牌时，仍继续其余步骤。成功救援后失去此技能。"
            };
        if (skill.ContentId is not ("mobile:shi-qingdao" or "card:peak-doudizhu-shi-qingdao")) return skill;
        return skill with { ProgressText = "待结算", StateText = skill.ContentId == "card:peak-doudizhu-shi-qingdao"
                ? "取牌选项只查看弃牌堆。没有所需的【闪】或【杀】时，摸一张牌。"
                : "其他人对你使用的伤害类牌完整结算后：受过此牌伤害可获得闪或弃置一名角色1牌；未受伤害可获得杀或无距离使用1张手牌。" };
    }
}
