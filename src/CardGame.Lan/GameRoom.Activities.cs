using CardGame.Core;

namespace CardGame.Lan;

public sealed partial class GameRoom
{
    private string? HumanTeamId => Setup?.HumanTeamId ??
        (Mode.HumanSeatSlots is not null ? Mode.TeamChoices?.FirstOrDefault()?.Id : null);

    private bool FixedAi(int seat) => Mode.HumanSeatSlots is { } seats && !seats.Contains(seat);

    private string AiSeatName(int seat) => !FixedAi(seat) ? $"AI {seat + 1}" : Mode.GroupId switch
    {
        "jiange" => seat is 2 or 3 ? $"英灵 {seat + 1}" : $"器械 {seat + 1}",
        "ghost" => "鬼怪首领",
        "hulao" => "神吕布",
        "nian" => "年兽",
        "hell" => seat == 4 ? "孟婆" : "十殿阎罗",
        "shenwu" => seat == 4 ? "凶兽首领" : $"随从 {seat + 1}",
        "dragon-boat" => $"对手 {seat + 1}",
        _ => $"AI {seat + 1}"
    };

    private int _stageIndex;
    private int _shuffleCount;
    private int _usedRevives;
    private bool _enraged;
    private int? _appearedSeat;

    // Only public stage transitions affect this presentation. Rules and eligibility
    // continue to come from the owning mode, including hidden future stages.
    private void ObserveActivity(IGameEvent fact)
    {
        switch (fact)
        {
            case BossActivityStageStartedEvent started: _stageIndex = started.StageIndex; break;
            case HulaoDeckShuffledEvent shuffled: _shuffleCount = shuffled.ShuffleNumber; break;
            case NianRevivalPaidEvent revived: _usedRevives = revived.UsedRevives; break;
            case ShenwuLeaderEnragedEvent: _enraged = true; break;
            case HellNpcAppearedEvent appeared: _appearedSeat = appeared.Seat; break;
        }
    }

    private LanNianStatus? NianStatus(GameSnapshot? game)
    {
        if (game is null || Mode.GroupId != "nian" || _game?.NianRemainingMilliseconds is not { } remaining) return null;
        var total = _game.ContentRegistry.Modes[Mode.ContentModeId].NianActivity!.SharedRevives;
        return new(remaining, total, Math.Max(0, total - _usedRevives));
    }

    private string? ActivityStage(GameSnapshot? game)
    {
        if (game is null || Mode.Category != "activity" || Mode.GroupId == "nian") return null;
        var mode = _game!.ContentRegistry.Modes[Mode.ContentModeId];
        if (mode.ShenwuActivity is { } shenwu)
        {
            var leader = game.Players.FirstOrDefault(p => shenwu.LeaderPoolIds.Contains(p.GeneralId));
            return leader is null ? null : $"首领 {leader.GeneralName} · {(_enraged ? "隐藏技能已解锁" : "半血解锁隐藏技能")}";
        }
        if (mode.BossActivity is not { } boss || _stageIndex < 0 || _stageIndex >= boss.Stages.Count) return null;
        var count = $"{_stageIndex + 1}/{boss.Stages.Count}";
        var name = game.Players.FirstOrDefault(p => p.TeamId == boss.EnemyTeamId && p.IsGeneralPublic &&
            p.GeneralId.Length > 0 && p.GeneralId != mode.HellActivity?.AuxiliaryGeneralId)?.GeneralName ?? boss.Stages[_stageIndex].Name;
        if (mode.HulaoActivity is { } hulao) return $"第 {count} 阶段 · {name} · 洗牌 {_shuffleCount}/{hulao.ShuffleLimit}";
        if (mode.HellActivity is { } hell)
        {
            var auxiliary = game.Players.FirstOrDefault(p => p.GeneralId == hell.AuxiliaryGeneralId && p.Seat == _appearedSeat);
            var status = auxiliary is null ? "孟婆未登场" : auxiliary.IsAlive ? "孟婆在场" : "孟婆已阵亡";
            return $"第 {count} 殿 · {name} · 敌方 {hell.BossTier} 阶 · {status}";
        }
        return $"第 {count} 关 · {name}";
    }
}
