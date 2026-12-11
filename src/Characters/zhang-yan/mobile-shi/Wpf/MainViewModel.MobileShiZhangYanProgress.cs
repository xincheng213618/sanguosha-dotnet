using CardGame.Core;
namespace CardGame.Wpf.ViewModels;
public sealed partial class MainViewModel
{
    private HumanSkillViewModel ApplyMobileShiZhangYanProgress(HumanSkillViewModel skill)
    {
        if (skill.ContentId is not ("mobile:shi-feijing" or "card:spring-autumn-shi-feijing" or
            "card:elite-i-shi-feijing" or "card:elite-ii-shi-feijing" or "mobile:shi-xiaoge")) return skill;
        var states = _snapshot?.Players.SingleOrDefault(p => p.IsHuman)?.SkillRuntimeStates?.SingleOrDefault(s => s.SkillId == skill.ContentId)?.PublicRuleStates ?? [];
        int Value(string id) => states.FirstOrDefault(s => s.StateId == id)?.Value ?? 0;
        if (skill.ContentId == "mobile:shi-xiaoge")
            return skill with { ProgressText = $"防伤{Value("xiaoge-prevented")} · 决斗{Value("xiaoge-duels")}", StateText = "飞径额外目标将受到此杀伤害时防止之，你回复1点体力并获得其原弃牌。此杀最终只有一个指定目标时，结算结束后再对其视为使用决斗。" };
        var sequential = skill.ContentId == "card:spring-autumn-shi-feijing";
        var order = sequential ? "沿路径依次各选一张并弃置。" : "各角色先私下选牌，全部完成后同时展示，再依次弃置。";
        var pathCount = Value("feijing-path-count");
        var processed = Value("feijing-committed");
        var pathProgress = pathCount == 0 ? string.Empty : sequential
            ? $"\n本路径 {pathCount} 人，已有 {processed} 人完成选牌或跳过。"
            : $"\n本路径 {pathCount} 人，已完成 {processed} 人的承诺。";
        if (CurrentPresentationRegistry.Skills.GetValueOrDefault(skill.ContentId)?.Program?.Triggers
            is not [{ Id: "sole-slash-path", UsageLimit: var limit }]) return skill;
        var progress = limit.HasValue ? $"本回合 {Value("feijing-used")}/{limit}" : "不限次数";
        return skill with { ProgressText = progress, StateText = "伤害类锦囊可当杀使用或打出。路径不含你和原目标。" + order + pathProgress };
    }
}
