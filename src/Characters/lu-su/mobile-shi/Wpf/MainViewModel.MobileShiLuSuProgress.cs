using CardGame.Core;
namespace CardGame.Wpf.ViewModels;
public sealed partial class MainViewModel
{
    private HumanSkillViewModel ApplyMobileShiLuSuProgress(HumanSkillViewModel skill)
    {
        if (_snapshot is null) return skill;
        var gap = skill.ContentId switch
        {
            "card:test-shi-dimeng" => "你已损失的体力值",
            "card:elite-i-shi-dimeng" => "2",
            "mobile:shi-dimeng" => "3",
            _ => null
        };
        if (gap is not null)
            return skill with { StateText = $"选择两名手牌数之差不超过{gap}的角色，可以包含自己。交换后，按你已损失的体力值决定较少者的摸牌数或你的弃牌数。牌不足时全弃。" };
        var toMaxHp = skill.ContentId is "card:test-shi-haoshi" or "card:elite-i-shi-haoshi";
        if (!toMaxHp && skill.ContentId is not ("mobile:shi-haoshi" or "card:elite-ii-shi-haoshi" or "card:elite-iii-shi-haoshi"))
            return skill;
        var owner = _snapshot.Players.SingleOrDefault(p => p.IsHuman);
        var states = owner?.SkillRuntimeStates?.SingleOrDefault(s => s.SkillId == skill.ContentId)?.PublicRuleStates ?? [];
        var target = states.FirstOrDefault(s => s.StateId == "haoshi-beneficiary");
        var refill = states.FirstOrDefault(s => s.StateId == "haoshi-refill");
        var used = refill?.Used ?? states.FirstOrDefault(s => s.StateId == "haoshi-refill-count")?.Value ?? 0;
        var unlimited = skill.ContentId == "card:test-shi-haoshi";
        var count = unlimited ? $"{used}次" : $"{used}/{refill?.Value ?? 2}";
        var refillTarget = states.FirstOrDefault(s => s.StateId == "haoshi-refill-target")?.Value ??
            (toMaxHp ? owner?.MaxHp ?? 3 : skill.ContentId == "mobile:shi-haoshi" ? 3 : 4);
        var condition = toMaxHp || skill.ContentId == "card:elite-ii-shi-haoshi" ? "体力值不高于你的" : "";
        var benefit = $"{(unlimited ? "每次" : "前两次")}因此失去最后的手牌时，补至{(toMaxHp ? $"体力上限（当前{refillTarget}张）" : $"{refillTarget}张")}。";
        var name = target is null ? null : _snapshot.Players.SingleOrDefault(p => p.Seat == target.Value)?.Name;
        return skill with { ProgressText = name is null ? "待授权" : $"补牌 {count}", StateText = name is null
            ? $"结束阶段选择一名{condition}其他角色，直到你的下个回合开始，其可使用或打出你的手牌。{benefit}"
            : $"{name}可使用或打出你的手牌，直到你的下个回合开始。{benefit}已补牌{count}。" };
    }
}
