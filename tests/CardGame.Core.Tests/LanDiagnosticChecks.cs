using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using CardGame.Core;
using CardGame.Lan;
using CardGame.Server;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

internal static class LanDiagnosticChecks
{
    public static void TrustedHostOnly() => Check().GetAwaiter().GetResult();

    private static async Task Check()
    {
        var output = Directory.CreateTempSubdirectory("CardGame-private-reports-");
        try
        {
            var root = Path.Combine(output.FullName, "reports");
            try
            {
                await using var unsafeRoot = LanServer.Build(["--WebClientRoot", output.FullName, "--CardReportsRoot", root]);
                throw new InvalidOperationException("The report root was accepted inside the website.");
            }
            catch (InvalidOperationException error) when (error.Message.StartsWith("Private game reports", StringComparison.Ordinal)) { }
            foreach (var mount in new[] { "--WebClientRoot", "--CardArtRoot" })
            {
                try
                {
                    await using var unsafePlayerRoot = LanServer.Build([mount, output.FullName, "--CardPlayerRoot", root]);
                    throw new InvalidOperationException($"The player directory was accepted inside {mount}.");
                }
                catch (InvalidOperationException error) when (error.Message.StartsWith("Private player data", StringComparison.Ordinal)) { }
            }

            await using var app = LanServer.Build(["--urls", "http://127.0.0.1:0", "--CardReportsRoot", root,
                "--CardPlayerRoot", Path.Combine(output.FullName, "players"), "--Logging:LogLevel:Default", "Critical"]);
            var reports = app.Services.GetRequiredService<IGameExceptionReportStore>();
            var mode = LanContent.QuickModes[0];
            var content = LanContent.ForMode(mode);
            var game = GameEngine.CreateStandard(new GameOptions
            {
                Seed = 131, ModeId = mode.ContentModeId, PlayerCount = 5, HumanSeat = 0, UseInteractiveSetup = true
            }, content);
            var started = GameDiagnostics.Submit(game, new StartGameCommand(), reports);
            if (!started.Accepted || Directory.Exists(root)) throw new InvalidOperationException("An ordinary start generated a report.");
            var command = new AdvanceCommand(game.Revision);
            string Interrupt() => throw GameDiagnostics.Capture(new InvalidOperationException("host-only-detail"),
                "exercise", reports, game, command);
            app.MapGet("/exercise", Interrupt);
            app.MapGet("/", () => "game");
            await app.StartAsync();
            try
            {
                using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
                client.DefaultRequestHeaders.Authorization = new("Bearer", "credential-not-for-disk");
                using var response = await client.GetAsync("/exercise?private=never-save");
                var incident = await response.Content.ReadFromJsonAsync<LanError>();
                var report = Directory.GetDirectories(root).Single();
                if (response.StatusCode != HttpStatusCode.InternalServerError || incident is null ||
                    !incident.Error.Contains(Path.GetFileName(report)) || incident.Error.Contains(output.FullName) ||
                    incident.Error.Contains("host-only-detail"))
                    throw new InvalidOperationException("The HTTP failure did not isolate diagnostics.");
                foreach (var file in Directory.GetFiles(report))
                {
                    var text = File.ReadAllText(file);
                    if (text.Contains("credential-not-for-disk") || text.Contains("never-save"))
                        throw new InvalidOperationException("Report retained HTTP credentials.");
                }
                if (!File.ReadAllText(Path.Combine(report, "exception.txt")).Contains("host-only-detail") ||
                    !File.Exists(Path.Combine(report, "resolution-stack.json")) ||
                    !File.Exists(Path.Combine(report, "failed-command.json")))
                    throw new InvalidOperationException("The local report could not reproduce the failure.");
                var checkpoint = GameCheckpointJson.Deserialize(File.ReadAllText(Path.Combine(report, "checkpoint.json")));
                var restored = GameReplay.Restore(checkpoint, content);
                if (restored.Revision != game.Revision ||
                    SnapshotJson.Serialize(restored.CreateSnapshot(0)) != SnapshotJson.Serialize(game.CreateSnapshot(0)))
                    throw new InvalidOperationException("The report changed the trusted command prefix.");
                using var download = await client.GetAsync("/reports/" + Path.GetFileName(report) + "/checkpoint.json");
                if (download.StatusCode != HttpStatusCode.NotFound) throw new InvalidOperationException("Reports are web accessible.");
                await PlayerIdentity(client.BaseAddress);
            }
            finally { await app.StopAsync(); }
        }
        finally
        {
            // Only this private temporary directory and its own regular report files.
            var root = new DirectoryInfo(Path.Combine(output.FullName, "reports"));
            if (root.Exists && root.LinkTarget is null)
            {
                foreach (var incident in root.GetDirectories().Where(d => d.LinkTarget is null))
                {
                    foreach (var file in incident.GetFiles().Where(f => f.LinkTarget is null)) file.Delete();
                    incident.Delete();
                }
                root.Delete();
            }
            output.Delete();
        }
    }

    private static async Task PlayerIdentity(Uri address)
    {
        // Model both a Strict cookie withheld on navigation and a browser that rejects all cookies.
        using var http = new HttpClient(new HttpClientHandler { UseCookies = false, UseProxy = false }) { BaseAddress = address };
        static string FirstCookie(HttpResponseMessage response)
        {
            response.EnsureSuccessStatusCode();
            var value = response.Headers.GetValues("Set-Cookie").Single();
            if (!value.StartsWith("card.player=") || !value.Contains("SameSite=Strict", StringComparison.OrdinalIgnoreCase)
                || !value.Contains("HttpOnly", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Player identity lost its cookie protections.");
            return value.Split(';')[0];
        }
        static async Task<Guid> Version(HttpResponseMessage response) =>
            (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("version").GetGuid();

        using var first = await http.GetAsync("/api/shanhe");
        var cookie = FirstCookie(first);
        var savedVersion = await Version(first);
        foreach (var (path, header, source, status) in new[]
        {
            ("/?room=123456", "Sec-Fetch-Site", "cross-site", HttpStatusCode.OK),
            ("/api/modes", "Sec-Fetch-Site", "cross-site", HttpStatusCode.OK),
            ("/api/modes", "Accept", "text/html, */*", HttpStatusCode.OK),
            ("/api/custom", "Sec-Fetch-Site", "cross-site", HttpStatusCode.Forbidden),
            ("/api/custom", "Accept", "text/html, */*", HttpStatusCode.Forbidden),
            ("/api/shanhe", "Sec-Fetch-Site", "same-site", HttpStatusCode.Forbidden),
            ("/api/custom/gallery", "Origin", "https://other.invalid", HttpStatusCode.Forbidden),
            ("/api/shanhe", "Referer", "https://other.invalid/invite", HttpStatusCode.Forbidden)
        })
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Add(header, source);
            using var result = await http.SendAsync(request);
            if (result.StatusCode != status || result.Headers.Contains("Set-Cookie"))
                throw new InvalidOperationException($"External navigation changed the player identity at {path}.");
        }
        using var returning = new HttpRequestMessage(HttpMethod.Get, "/api/shanhe");
        returning.Headers.Add("Cookie", cookie);
        returning.Headers.Add("Sec-Fetch-Site", "same-origin");
        returning.Headers.Add("Sec-Fetch-Mode", "navigate");
        using var restored = await http.SendAsync(returning);
        if (restored.Headers.Contains("Set-Cookie") || await Version(restored) != savedVersion)
            throw new InvalidOperationException("Opening an invitation replaced the original campaign session.");

        using var library = await http.GetAsync("/api/custom");
        if (FirstCookie(library) == cookie) throw new InvalidOperationException("Two browsers shared an identity.");
        var data = await library.Content.ReadFromJsonAsync<JsonElement>();
        foreach (var path in new[] { "/api/custom/save", "/api/shanhe/command" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, path);
            var body = path == "/api/custom/save" ? data.GetProperty("library").GetRawText() : """{"operation":"retreat"}""";
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            request.Headers.Add("X-Card-Shanhe", "1");
            using var result = await http.SendAsync(request);
            if (result.StatusCode != HttpStatusCode.Forbidden || result.Headers.Contains("Set-Cookie") ||
                !(await result.Content.ReadAsStringAsync()).Contains("Cookie"))
                throw new InvalidOperationException($"A missing cookie could silently lose progress at {path}.");
        }
    }
}
