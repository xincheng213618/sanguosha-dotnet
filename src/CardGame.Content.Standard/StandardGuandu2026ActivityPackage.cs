using CardGame.Core;

namespace CardGame.Content.Standard;

public sealed class StandardGuandu2026ActivityPackage : IGameContentPackage
{
    public const string ModeId = "activity:guandu-2026";

    private static readonly PackageManifest LegacyPackage = new StandardGuanduActivityPackage().Manifest;
    public PackageManifest Manifest { get; } = new("guandu-activity-2026", new Version(1, 0, 0),
        [new(LegacyPackage.Id, LegacyPackage.Version)]);

    public void Register(IContentRegistryBuilder builder)
    {
        CharacterContentCatalog.Default.Register(builder, Manifest.Id);
        var pools = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            ["team:cao"] =
            [
                "guandu:cao-cao", "boundary:xun-yu", "classic:xun-you", "boundary:guo-jia",
                "boundary:xu-huang", "boundary:yu-jin", "boundary:zhang-liao", "sp:guan-yu",
                "classic:han-hao-shi-huan", "classic:cao-ren", "ol:cao-hong", "mou:cheng-yu-ol",
                "guandu:liu-ye", "guandu:zang-ba", "classic:man-chong", "ol:li-tong", "guandu:zhang-xiu",
                "ol:sp-jia-xu", "boundary:xiahou-yuan", "ol:yue-jin", "ol:zhu-ling", "mou:dong-zhao-ol"
            ],
            ["team:yuan"] =
            [
                "guandu:yuan-shao", "guandu:xu-you", "ol:sp-zhang-he", "guandu:gao-lan", "guandu:chen-lin",
                "boundary:yan-liang-wen-chou", "boundary:ju-shou", "guandu:chun-yu-qiong", "ol:guo-tu",
                "ol:pang-ji", "guandu:shen-pei", "ol:sp-liu-bei-664", "mou:tian-feng-ol", "clan:xun-chen",
                "ol:yuan-tan-yuan-shang", "ol:lv-kuang-lv-xiang", "ol:xin-pi", "guandu:han-meng",
                "guandu:xin-ping", "ol:gao-gan", "sp:zhao-yun", "ol:liu-pi"
            ]
        };
        var commanders = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["team:cao"] = "guandu:cao-cao",
            ["team:yuan"] = "guandu:yuan-shao"
        };
        GuanduBattleEvent[] events =
        [
            GuanduBattleEvent.TenWinsTenLosses,
            GuanduBattleEvent.WuchaoFire,
            GuanduBattleEvent.GrainShortage,
            GuanduBattleEvent.SlayTheGenerals,
            GuanduBattleEvent.HoldTheLine,
            GuanduBattleEvent.Standoff,
            GuanduBattleEvent.SlowAdvance
        ];
        const int candidateCount = 6;
        builder.AddMode(new(ModeId, "官渡之战·OL2026", 8, 8, new Dictionary<string, int>(),
            "classic:standard-deck", candidateCount, pools.Values.SelectMany(ids => ids).ToArray(), ContentModeKind.Team,
            new Dictionary<string, int> { ["team:cao"] = 4, ["team:yuan"] = 4 })
        {
            GuanduActivity = new(pools, commanders, events, StandardGuanduActivityPackage.CreateSeatLayouts(),
                PlayerTier: 1, CandidateCount: candidateCount)
            { RuleSet = GuanduRuleSet.Activity2026 }
        });
    }
}
