using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CardGame.Core;

namespace CardGame.Lan;

public sealed record ExceptionReportResult(string? Directory, string? Error)
{
    public bool Saved => Directory is not null;
    public string? ReportId => Path.GetFileName(Directory);
}

public interface IGameExceptionReportStore
{
    ExceptionReportResult Write(Exception exception, string operation, GameEngine? game = null,
        GameCommand? failedCommand = null);
}

/// <summary>
/// Local trusted-host diagnostics, separate from save slots and player views.
/// Reports are append-only incidents; starting or saving another match never replaces them.
/// </summary>
public sealed class FileGameExceptionReportStore(string? directory = null) : IGameExceptionReportStore
{
    private readonly string _directory = Path.GetFullPath(directory ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CardGame", "Logs", "Exceptions"));
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public ExceptionReportResult Write(Exception exception, string operation, GameEngine? game = null,
        GameCommand? failedCommand = null)
    {
        string reportDirectory;
        var createdAt = DateTimeOffset.UtcNow;
        try
        {
            reportDirectory = Path.Combine(_directory, $"{createdAt:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}");
            if (OperatingSystem.IsWindows()) System.IO.Directory.CreateDirectory(reportDirectory);
            else System.IO.Directory.CreateDirectory(reportDirectory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            // Persist the original stack before querying potentially damaged game state.
            WriteNew(reportDirectory, "exception.txt", $"UTC: {createdAt:O}\nOperation: {operation}\n\n{exception}");
        }
        catch (Exception error)
        {
            return new(null, error.Message);
        }

        var errors = new List<string>();
        GameCheckpoint? checkpoint = null;
        Capture("manifest.json", () => JsonSerializer.Serialize(new
        {
            FormatVersion = 1,
            CreatedAtUtc = createdAt,
            Operation = operation,
            ProcessId = Environment.ProcessId,
            Runtime = RuntimeInformation.FrameworkDescription,
            OperatingSystem = RuntimeInformation.OSDescription,
            Assemblies = AppDomain.CurrentDomain.GetAssemblies()
                .Where(assembly => assembly.GetName().Name?.StartsWith("CardGame.", StringComparison.Ordinal) == true)
                .Select(assembly => new
                {
                    Name = assembly.GetName().Name,
                    Version = assembly.GetName().Version?.ToString(),
                    InformationalVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
                    ModuleId = assembly.ManifestModule.ModuleVersionId
                }).ToArray(),
            IsFaulted = game?.IsFaulted,
            Revision = game?.Revision,
            FailedCommandIncluded = failedCommand is not null
        }, JsonOptions));
        if (failedCommand is not null)
            Capture("failed-command.json", () => CommandJson.Serialize([failedCommand]));
        if (game is not null)
        {
            Capture("checkpoint.json", () =>
            {
                checkpoint = game.IsFaulted ? game.LastTrustedCheckpoint : game.CreateCheckpoint();
                return checkpoint is not null ? GameCheckpointJson.Serialize(checkpoint)
                    : throw new InvalidOperationException("No trusted command prefix is available for this session.");
            });
            Capture("battle-log.json", () => JsonSerializer.Serialize(game.Log.TakeLast(400).ToArray(), JsonOptions));
            Capture("resolution-stack.json", () => JsonSerializer.Serialize(game.ResolutionStack, JsonOptions));
            Capture("card-zones.json", () => JsonSerializer.Serialize(game.CreateCardZoneDiagnostics(), JsonOptions));
            Capture("player-snapshot.json", () => SnapshotJson.Serialize(game.State));
        }
        Capture("README.txt", () =>
            "This report is private to the game host. It may contain hidden cards and private commands.\n" +
            "Keep this directory outside the public site. Do not send it to other players.\n\n" +
            "exception.txt: original exception, inner exceptions and stack trace.\n" +
            "manifest.json: runtime, exact assembly module IDs and failure context.\n" +
            "checkpoint.json: last committed, trusted command prefix, including seed, options, packages and content hash.\n" +
            "failed-command.json: the uncommitted Submit command that raised the exception, when available.\n" +
            "battle-log.json, resolution-stack.json, card-zones.json, player-snapshot.json: diagnostic context only.\n\n" +
            "Reproduce with the matching rules/content build: restore checkpoint.json via GameReplay.Restore,\n" +
            "then deserialize failed-command.json via CommandJson.Deserialize and Submit its single command.\n" +
            "Replay only the trusted checkpoint and accepted inputs.\n" +
            (checkpoint is null ? "No checkpoint was captured; see capture-errors.txt.\n" : "") +
            (failedCommand is null ? "No failing Submit command was captured; inspect the exception operation and stack.\n" : ""));
        if (errors.Count > 0)
        {
            try { WriteNew(reportDirectory, "capture-errors.txt", string.Join("\n\n", errors)); }
            catch (Exception error) { errors.Add($"capture-errors.txt: {error.Message}"); }
        }
        return new(reportDirectory, errors.Count == 0 ? null : string.Join("; ", errors));

        void Capture(string name, Func<string> content)
        {
            try { WriteNew(reportDirectory, name, content()); }
            catch (Exception error) { errors.Add($"{name}: {error}"); }
        }
    }

    private static void WriteNew(string directory, string name, string content)
    {
        using var stream = new FileStream(Path.Combine(directory, name), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        var bytes = Encoding.UTF8.GetBytes(content);
        stream.Write(bytes);
        stream.Flush(flushToDisk: true);
    }
}

/// <summary>Only a report identifier may cross the room boundary. The failed command is a typed
/// engine command, never an HTTP input, WebSocket greeting, cookie or room credential.</summary>
public sealed class GameFaultException(string? reportId, Exception original) : Exception(
    reportId is null ? "对局发生异常，请检查服务端日志。" : $"对局发生异常，请联系主机查看报告 {reportId}。", original)
{
    public string? ReportId { get; } = reportId;
}

public static class GameDiagnostics
{
    internal static bool TryAnswerParticipants(GameEngine game, IGameExceptionReportStore? reports)
    {
        try { return ParticipantPromptHost.TryResolvePendingNpcs(game, command => Submit(game, command, reports)); }
        catch (Exception error) when (reports is not null)
        {
            throw Capture(error, "participant", reports, game);
        }
    }

    public static CommandResult Submit(GameEngine game, GameCommand command, IGameExceptionReportStore? reports)
    {
        try { return game.Submit(command); }
        catch (Exception error) when (reports is not null)
        {
            throw Capture(error, command.GetType().Name, reports, game, command);
        }
    }

    public static GameFaultException Capture(Exception error, string operation, IGameExceptionReportStore reports,
        GameEngine? game = null, GameCommand? command = null)
    {
        if (error is GameFaultException recorded) return recorded;
        string? id = null;
        try { id = reports.Write(error, operation, game, command).ReportId; }
        catch (Exception captureError)
        {
            // Storage failure must never mask the original problem.
            System.Diagnostics.Trace.TraceError("Could not write game diagnostics: {0}", captureError);
        }
        return new GameFaultException(id, error);
    }
}
