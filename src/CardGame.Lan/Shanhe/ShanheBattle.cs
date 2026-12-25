using CardGame.Core;
using CardGame.Core.Campaigns;
using Catalog = CardGame.Content.Standard.StandardShanheCampaignCatalog;

namespace CardGame.Lan.Shanhe;

public sealed partial class ShanhePlayer
{
    private GameEngine? _battle;
    private ShanheBattleFeed _feed = new();
    private LanSeatBot? _bot;
    private string? _battleId;
    private string? _battleName;
    private string? _battleWarning;
    private static readonly IReadOnlyDictionary<string, string> Teams = new Dictionary<string, string>
    {
        [ShanheBattleSetup.PlayerTeamId] = "义军",
        [ShanheBattleSetup.EnemyTeamId] = "敌军"
    };

    private void ResetBattle()
    {
        _battle = null;
        _bot = null;
        _battleId = _battleName = _battleWarning = null;
        _feed = new();
    }

    private GameSnapshot BeginBattle()
    {
        if (_battle is not null || _journey is not { PendingBattleSetup: not null } journey)
            throw new RoomException("当前没有等待挑战的关卡。");
        // Persist the attempt before drawing any cards, as on desktop. A resumed
        // expedition cannot buy items in a pending battle or reuse its previous draw.
        Apply(new BeginShanheBattleAttemptCommand(journey.Revision));
        _version = Guid.NewGuid();
        var setup = journey.PendingBattleSetup!;
        var engine = Catalog.CreateBattle(setup, confirmOpeningHand: true);
        _battleId = Guid.NewGuid().ToString("N");
        _battleName = "山河图 · " + (journey.Snapshot.CurrentBattleNode?.Name ?? journey.Definition.Name);
        _bot = new LanSeatBot(0, setup.BattleSeed);
        _battle = engine;
        try { return Execute(new StartGameCommand()); }
        catch { ResetBattle(); throw; }
    }

    private GameSnapshot Play(ShanheInput request)
    {
        if (_battle is not { IsFaulted: false } game ||
            game.CreateSnapshot(0) is not { Status: not EngineStatus.Completed } current)
            throw new RoomException("这场战斗已结束，请返回地图。");
        var action = request.Operation switch
        {
            "input" when request.Input is { } input => LanActions.CreateCommand(game, 0, input),
            "buy" => new Core.BuyShanheMarketItemCommand(0, request.Id ?? "", request.Replace, game.Revision),
            "refresh" => new RefreshShanheMarketCommand(0, game.Revision),
            "bot" => AutomatedInput(game, current),
            _ => throw new RoomException("请按当前提示操作。")
        };
        try { return Execute(action, current); }
        catch (Exception error) when (game.IsFaulted || error is GameFaultException)
        {
            // Never leave a failed engine occupying the account's only live match.
            // The committed attempt remains recoverable at the start of this node.
            ResetBattle();
            _version = Guid.NewGuid();
            var report = error is GameFaultException { ReportId: { } id } ? $"请联系主机查看报告 {id}。" : "";
            throw new RoomException("战斗中断，已保留关卡进度。请重新挑战。" + report, 409);
        }
    }

    private GameCommand AutomatedInput(GameEngine game, GameSnapshot view)
    {
        if (view.PendingDecision is not { } prompt) return new AdvanceCommand(game.Revision);
        if (prompt.Kind == DecisionKind.OpeningHand)
            return new AnswerPromptCommand(0, prompt.PromptId,
                prompt.Choices.Single(c => c.Parameters.GetValueOrDefault("action") == "confirm").Id, view.Revision);
        return _bot!.Decide(view, game.GetLegalActions(0));
    }

    private GameSnapshot Execute(GameCommand action, GameSnapshot? previous = null)
    {
        var game = _battle!;
        var offset = game.Events.Count;
        var before = _journey?.PendingBattleSetup?.BossTransition is not null ? previous : null;
        var result = GameDiagnostics.Submit(game, action, _reports);
        if (!result.Accepted) throw new RoomException(result.Error?.Message ?? "该项操作未获接受。");
        _version = Guid.NewGuid();
        var view = game.CreateSnapshot(0);
        for (var step = 0; step < 8 && view is { Status: EngineStatus.Running, PendingDecision: null };)
        {
            if (GameDiagnostics.TryAnswerParticipants(game, _reports))
            {
                step = 0;
            }
            else
            {
                step++;
                result = GameDiagnostics.Submit(game, new AdvanceCommand(game.Revision), _reports);
                if (!result.Accepted) throw new RoomException("战斗推进失败，可退出后重试本关。");
            }
            view = game.CreateSnapshot(0);
        }
        _feed.Append(game.Events.Skip(offset).ToArray(), view, game.ContentRegistry, before, game.CardMovements);
        if (view.Status != EngineStatus.Completed) return view;
        try { FinishBattle(view); }
        catch (Exception error) when (InvalidFile(error) || error is RoomException)
        {
            // Display the completed game and allow "continue" to retry a failed durable commit.
            _battleWarning = "通关存档未写入，请检查可用空间后重试结算。";
        }
        return view;
    }

    private void FinishBattle(GameSnapshot? completed = null)
    {
        if (_journey is not { } session || session.Snapshot.Phase != ShanheCampaignPhase.Battle ||
            _battle is not { } game) return;
        completed ??= game.CreateSnapshot(0);
        if (completed.Status != EngineStatus.Completed) return;
        var hero = completed.Players.Single(p => p.Seat == 0);
        if (completed.WinnerTeamId != ShanheBattleSetup.PlayerTeamId || !hero.IsAlive || hero.Hp <= 0) return;
        // The server owns the accepted command journal. Never accept won/lost or
        // a live checkpoint from a client as settlement authority.
        var previous = session.CreateCheckpoint();
        CommitAccepted(previous, session.CompleteBattle(game, session.Revision));
    }

    private RoomView? BattleView(GameSnapshot? game)
    {
        if (_battle is not { IsFaulted: false } engine || game is null) return null;
        var finished = game.Status == EngineStatus.Completed;
        var seats = game.Players.Select(p => new RoomSeat(p.Seat, p.Seat == 0 ? RoomSeatKind.Human : RoomSeatKind.Ai,
            p.GeneralName, true, p.Seat == 0)).ToArray();
        var room = new RoomSummary(_battleId!, _battleName!, ShanheBattleSetup.BattleModeId, _battleName!,
            seats.Length, 1, seats.Length - 1, finished ? RoomPhase.Completed : RoomPhase.Playing) { TeamNames = Teams };
        return new(room, game.Revision, 0, true, seats, game, finished ? [] : LanActions.Describe(engine, game), [])
        {
            Cues = _feed.Snapshot,
            PublicHands = _feed.PublicHands,
            PrintedFactions = RoomView.Nameplates(game, engine.ContentRegistry),
            SkillProgress = CardGame.Presentation.SkillProgressProjector.ForViewer(game, 0, engine.ContentRegistry),
            Summary = finished ? MatchResults.Create(engine, 0, _battleName!) : null
        };
    }
}
