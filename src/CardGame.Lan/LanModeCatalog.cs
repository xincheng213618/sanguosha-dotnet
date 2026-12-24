using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Modes.Standard;

namespace CardGame.Lan;

internal static class LanModeCatalog
{
    private const string Military = "classic:standard-deck";
    private const string Basic = "standard:basic-demo";
    private static readonly LanOption[] Decks = [new(Military, "军争 160 张"), new("classic:standard-108", "标准 108 张")];
    private static readonly LanOption[] Teams = [new("team:blue", "青队"), new("team:red", "赤队")];
    private static readonly LanOption[] Jiange = [new("team:shu", "蜀军"), new("team:wei", "魏军")];
    private static readonly LanOption[] DragonBoat =
        [new("team:wei", "魏船"), new("team:shu", "蜀船"), new("team:wu", "吴船"), new("team:qun", "群船")];
    private static readonly LanOption[] Guandu = [new("team:cao", "曹操军"), new("team:yuan", "袁绍军")];

    internal static IEnumerable<LanMode> Expanded()
    {
        yield return Identity("identity:classic-5", "五人身份", 5);
        yield return Identity("identity:classic-8", "八人身份", 8);
        yield return Identity("identity:classic-dual-8", "八人双将身份", 8) with
            { Description = "每人选择主将和副将，共同完成身份目标。" };
        yield return Identity("identity:classic-boundary-5", "五人界限突破", 5) with
            { GroupId = "boundary", GroupName = "界限突破", Description = "使用界限突破武将池，按身份目标对战。" };
        yield return Identity("identity:classic-boundary-8", "八人界限突破", 8) with
            { GroupId = "boundary", GroupName = "界限突破", Description = "使用界限突破武将池，按身份目标对战。" };
        yield return new("team:standard-2v2", "双人协作 2v2", 4, Basic)
        {
            Category = "team", GroupId = "team", GroupName = "公开阵营",
            Description = "阵营公开，与一位队友合作击败对方两人。", TeamChoices = Teams, TeamNames = Names(Teams)
        };
        yield return National("national:lite-4", "四人国战", 4, "双将暗置，明置后与同势力角色并肩作战。");
        yield return National("national:zhang-jiao-4", "四人国战·张角", 4, "加入张角与华佗，双将暗置后择机明置。");
        yield return National("national:ambitious-6", "六人国战·野心家", 6, "魏蜀之外另有野心家，谨慎判断敌友。");

        foreach (var (suffix, label, difficulty) in new[] { ("normal", "普通", 1), ("advanced", "进阶", 2), ("difficult", "困难", 3) })
            yield return Activity($"activity:jiange-{suffix}", "jiange", "剑阁决战", 8,
                "与同阵营的英灵和器械协作，击败敌方两名英灵。") with
                { Name = $"剑阁决战·{label}", Difficulty = difficulty, TeamChoices = Jiange, TeamNames = Names(Jiange),
                    HumanSeatSlots = StandardActivitySeats.Jiange };
        yield return Boss("activity:ghost-2018", "ghost", "驱鬼逐邪", 4, "team:boss", "鬼将", "联合军连续挑战四关鬼将。");
        yield return Boss("activity:hulao-2022", "hulao", "虎牢关", 4, "team:boss", "吕布", "三人联合挑战虎牢关的吕布。");
        yield return Boss("activity:nian-2016", "nian", "挑战年兽", 4, "team:nian", "年兽", "三人共享复活次数，在三十分钟内击败不断变换形态的年兽。");
        foreach (var tier in Enumerable.Range(1, 5))
            yield return Boss($"activity:hell-2020-tier-{tier}", "hell", "十殿阎罗", 5, "team:hell", "阎罗",
                "联合军迎战两名敌人，逐关挑战阎罗。") with { Name = $"十殿阎罗·敌方 {tier} 阶", Difficulty = tier };
        yield return Boss("activity:shenwu-2017", "shenwu", "神武再世", 6, "team:beasts", "凶兽",
            "三人协力讨伐凶兽首领与随从。") with { Name = "神武再世·2017" };
        foreach (var tier in Enumerable.Range(1, 5))
            yield return Boss($"activity:shenwu-2020-tier-{tier}", "shenwu", "神武再世", 6, "team:beasts", "凶兽",
                "三人协力讨伐凶兽首领与随从。") with { Name = $"神武再世·2020·敌方 {tier} 阶", Difficulty = tier };
        yield return Activity("activity:wenhe-2019", "wenhe", "文和乱武", 8, "八人各自为战，选择志向，在乱局中生存到最后。")
            with { AspirationRanks = [6, 4, 2, 1] };
        yield return Activity("activity:dragon-boat-2018", "dragon-boat", "龙舟争渡", 8, "四船竞逐，与同船队友配合争夺名次。")
            with { TeamChoices = DragonBoat, TeamNames = Names(DragonBoat), HumanSeatSlots = StandardActivitySeats.DragonBoat };
        yield return Activity(StandardGuanduActivityPackage.ModeId, "guandu", "官渡之战", 8, "选择阵营与主帅或部将，击败敌方主帅。")
            with { Name = "官渡之战·2023", TeamChoices = Guandu, TeamNames = Names(Guandu),
                GuanduRoleChoices = [new("General", "部将"), new("Commander", "主帅")] };
        yield return Activity(StandardGuandu2026ActivityPackage.ModeId, "guandu", "官渡之战", 8, "阵营和职责随机分配，保护己方主帅。")
            with { Name = "官渡之战·2026", TeamNames = Names(Guandu) };
        yield return new(WushuangMode.ModeId, "单骑无双", 2, "wushuang:duel-deck")
        {
            Category = "wushuang", GroupId = "wushuang", GroupName = "单骑无双", TeamNames = Names(Teams),
            Description = "限时十五分钟的单挑。开局选战法，回合结束后用虎符购买技能和战法。"
        };
    }

    private static LanMode Identity(string id, string name, int count) => new(id, name, count, Military)
    {
        GroupId = "classic", GroupName = "正式身份", Description = "完整武将池，可切换标准或军争牌堆。", DeckChoices = Decks
    };
    private static LanMode National(string id, string name, int count, string description) => new(id, name, count, Basic)
        { Category = "national", GroupId = "national", GroupName = "国战", Description = description };
    private static LanMode Activity(string id, string group, string name, int count, string description) => new(id, name, count, Military)
        { Category = "activity", GroupId = group, GroupName = name, Description = description };
    private static LanMode Boss(string id, string group, string name, int count, string enemy, string enemyName, string description) =>
        Activity(id, group, name, count, description) with
        {
            HumanSeatSlots = StandardActivitySeats.Allies,
            TeamChoices = [new("team:allies", "联合军")],
            TeamNames = new Dictionary<string, string> { ["team:allies"] = "联合军", [enemy] = enemyName }
        };
    private static IReadOnlyDictionary<string, string> Names(IEnumerable<LanOption> options) =>
        options.ToDictionary(option => option.Id, option => option.Name, StringComparer.Ordinal);
}
