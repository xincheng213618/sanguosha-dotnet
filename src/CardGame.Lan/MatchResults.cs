using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using CardGame.Core;
using CardGame.Presentation;

namespace CardGame.Lan;

public enum MatchOutcome { Win, Loss, Draw }

public sealed record MatchHistoryEntry(int FormatVersion, string Id, DateTimeOffset RecordedAtUtc,
    string Mode, MatchOutcome Outcome, MatchSummary Summary);

public sealed partial record RoomView
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MatchHistoryEntry? Summary { get; init; }
}

public sealed partial class GameRoom
{
    private MatchHistoryEntry? FinalSummary(int seat) =>
        _phase == RoomPhase.Completed && _game is not null ? MatchResults.Create(_game, seat, Mode.Name) : null;
}

/// <summary>Per-viewer public aggregates. The id can be shared on reconnect without exposing private game data.</summary>
public static class MatchResults
{
    private static readonly ConditionalWeakTable<GameEngine, Dictionary<int, MatchHistoryEntry>> Results = new();

    public static MatchHistoryEntry? Create(GameEngine game, int seat, string modeName)
    {
        var cache = Results.GetValue(game, _ => new());
        lock (cache)
        {
            if (cache.TryGetValue(seat, out var existing)) return existing;
            var view = game.CreateSnapshot(seat);
            var summary = MatchSummary.Create(view with { HumanSeat = seat }, game.Events, useProjectedSeatNumbers: true);
            if (summary is null) return null;
            return cache[seat] = new(1, Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant(),
                DateTimeOffset.UtcNow, modeName, Outcome(view, seat), summary);
        }
    }

    public static MatchOutcome Outcome(GameSnapshot view, int seat)
    {
        if (view.Winner is Winner.Draw or Winner.None) return MatchOutcome.Draw;
        var player = view.Players.Single(p => p.Seat == seat);
        var won = view.Winner switch
        {
            Winner.SoleSurvivor => view.WinnerSeat == seat,
            Winner.RankedTeams => view.WinnerTeamId is { } team && player.TeamId == team,
            _ when view.WinnerTeamId is { } team => team == player.TeamId,
            _ when view.ModeKind == ContentModeKind.NationalWarLite =>
                view.WinnerFactionId is { } faction && player.FactionId == faction,
            Winner.LordAndLoyalists => player.Role is Role.Lord or Role.Loyalist,
            Winner.Rebels => player.Role == Role.Rebel,
            Winner.Renegade => player.Role == Role.Renegade,
            Winner.TeamA => player.Role == Role.TeamA,
            Winner.TeamB => player.Role == Role.TeamB,
            _ => false
        };
        return won ? MatchOutcome.Win : MatchOutcome.Loss;
    }
}
