using CardGame.Core;
namespace CardGame.Wpf.ViewModels;
public sealed partial class MainViewModel
{
    private HumanSkillViewModel ApplyShiXinXianYingProgress(HumanSkillViewModel skill)
    {
        if (skill.ContentId == "mobile:shi-qingshi")
            return skill with { StateText = "受伤后可发动。同阵营各摸1张，选择自己摸2张。不同阵营由你选择双方各1张牌弃置。" };
        if (skill.ContentId is not ("mobile:shi-jiejie" or "card:elite-i-shi-jiejie") ||
            _snapshot?.Players.SingleOrDefault(p => p.IsHuman)?.SkillRuntimeStates?.SingleOrDefault(s => s.SkillId == skill.ContentId) is not { } runtime) return skill;
        var used = runtime.PublicRuleStates?.FirstOrDefault(s => s.StateId == "qingshi-round")?.Value ?? 0;
        var count = skill.ContentId == "card:elite-i-shi-jiejie" ? $"{used}次" : $"{used}/2";
        var mask = runtime.PublicRuleStates?.FirstOrDefault(s => s.StateId == "jiejie-active-suits")?.Value ?? 0;
        var suits = new[] { (1, "黑桃"), (2, "红桃"), (4, "梅花"), (8, "方块") }.Where(s => (mask & s.Item1) != 0).Select(s => s.Item2).ToArray();
        return skill with { ProgressText = $"清识 {count}", StateText = $"本轮通过诫节发动清识 {count}。每名角色每个出牌阶段可让你私下观看一次手牌。\n" +
            (suits.Length == 0 ? "当前没有诫节花色次数豁免。" : "本回合使用" + string.Join("、", suits) + "牌无次数限制。") };
    }
}
