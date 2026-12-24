using CardGame.Core;

namespace CardGame.Presentation;

public sealed record SkillProgress(string ContentId, string Description, string ProgressText = "", string StateText = "");

/// <summary>
/// Build the viewer's skill rail from a single seat-scoped snapshot. Character-specific
/// explanations live with the matching edition and have no access to the live engine.
/// </summary>
public sealed partial class SkillProgressProjector
{
    private readonly GameSnapshot _snapshot;
    private readonly PlayerSnapshot _viewer;
    private readonly ContentRegistry? _content;

    private SkillProgressProjector(GameSnapshot snapshot, PlayerSnapshot viewer, ContentRegistry? content)
    {
        _snapshot = snapshot;
        _viewer = viewer;
        _content = content;
    }

    public static IReadOnlyList<SkillProgress>? ForViewer(GameSnapshot? snapshot, int viewerSeat, ContentRegistry? content = null)
    {
        if (snapshot is null || snapshot.HumanSeat != viewerSeat ||
            snapshot.Players.SingleOrDefault(player => player.Seat == viewerSeat) is not { IsHuman: true } viewer) return null;
        var projector = new SkillProgressProjector(snapshot, viewer, content);
        var progress = (viewer.Skills ?? []).Concat(viewer.SecondarySkills ?? [])
            .Where(skill => skill.ContentId is not null).DistinctBy(skill => skill.ContentId)
            .Select(projector.Describe)
            .Where(skill => skill.ProgressText.Length > 0 || skill.StateText.Length > 0)
            .ToArray();
        return progress.Length == 0 ? null : progress;
    }

    private SkillProgress Describe(GeneralSkillDefinition definition)
    {
        var id = definition.ContentId!;
        var states = _viewer.SkillRuntimeStates?.FirstOrDefault(state => state.SkillId == id)?.PublicRuleStates ?? [];
        var quota = states.FirstOrDefault(s => s.Kind == ProgramPublicRuleStateKind.GameActivationProgress) ??
            states.FirstOrDefault(s => s.Kind == ProgramPublicRuleStateKind.ActivationLimit);
        var limit = states.Where(s => s.Kind == ProgramPublicRuleStateKind.PersistentHandLimit).Sum(s => s.Value);
        var progress = quota is not null ? $"{quota.Used ?? 0}/{quota.Value}" : limit == 0 ? "" : $"{limit:+0;-0}";
        var skill = new SkillProgress(id, definition.Description, progress);
        skill = ApplyBoundaryCaoZhenSidiProgress(skill);
        skill = ApplyBoundaryQuanCongProgress(skill);
        skill = ApplyBoundarySunXiuProgress(skill);
        skill = ApplyBoundaryYanYanProgress(skill);
        skill = ApplyBoundaryZhuZhiProgress(skill);
        skill = ApplyMobileShiCaoZhenProgress(skill);
        skill = ApplyMobileShiChenDaoProgress(skill);
        skill = ApplyMobileShiChenQunProgress(skill);
        skill = ApplyMobileShiChenZhiProgress(skill);
        skill = ApplyMobileShiDengAiProgress(skill);
        skill = ApplyMobileShiDongZhaoProgress(skill);
        skill = ApplyMobileShiGuoYuanProgress(skill);
        skill = ApplyMobileShiHeQiProgress(skill);
        skill = ApplyMobileShiHuangZuProgress(skill);
        skill = ApplyMobileShiHuanJieProgress(skill);
        skill = ApplyMobileShiLuSuProgress(skill);
        skill = ApplyMobileShiLuYuShengProgress(skill);
        skill = ApplyMobileShiSunChenProgress(skill);
        skill = ApplyMobileShiSunJunProgress(skill);
        skill = ApplyMobileShiTianFengProgress(skill);
        skill = ApplyMobileShiWangChangProgress(skill);
        skill = ApplyMobileShiWeiYanProgress(skill);
        skill = ApplyMobileShiXiaoQiaoProgress(skill);
        skill = ApplyMobileShiZhangYanProgress(skill);
        skill = ApplyMobileShiZhaoYunProgress(skill);
        skill = ApplyQiumuRewrite(skill, _viewer);
        skill = ApplyShiXinXianYingProgress(skill);
        return skill;
    }
}
