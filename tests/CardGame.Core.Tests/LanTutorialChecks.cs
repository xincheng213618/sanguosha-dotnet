using System.Net;
using System.Net.Http.Json;
using CardGame.Core;
using CardGame.Lan;
using CardGame.Server;

internal static class LanTutorialChecks
{
    public static void PracticeActions() => Check().GetAwaiter().GetResult();

    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    private static async Task Check()
    {
        var rooms = new RoomDirectory(() => 337);
        var real = rooms.Create(new("联机牌桌", "房主", "identity:lan-5"));
        await using var app = LanServer.Build(["--urls", "http://127.0.0.1:0", "--Logging:LogLevel:Default", "Warning"], rooms);
        await app.StartAsync();
        try
        {
            using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()), Timeout = TimeSpan.FromSeconds(45) };
            var lessons = await client.GetFromJsonAsync<TutorialLesson[]>("/api/tutorial", LanProtocol.Json);
            Require(lessons is { Length: 4 } && lessons.All(l => l.Seed == 0), "Practice seeds should stay on the server.");
            using var missing = await client.GetAsync("/api/tutorial/99");
            Require(missing.StatusCode == HttpStatusCode.NotFound, "An unknown lesson was exposed.");
            foreach (var lesson in lessons!)
            {
                var path = "/api/tutorial/" + lesson.Action;
                var step = (await client.GetFromJsonAsync<TutorialStep>(path, LanProtocol.Json))!;
                var game = step.View.Game!;
                Require(!step.Completed && step.View.Summary is null && game.Seed is null && step.View.Actions.Count > 0 &&
                    step.View.Actions.All(a => a.Kind == (lesson.Action switch
                    {
                        TutorialAction.Attack => "Slash", TutorialAction.Dodge => "Choice",
                        TutorialAction.Recover => "Peach", _ => "DiscardCards"
                    })), "The lesson accepted a different action category.");
                var action = step.View.Actions[0];
                var input = new RoomInput(Guid.NewGuid(), game.Revision, game.PendingDecision!.PromptId.Value,
                    action.Id, action.CardIds?.Take(action.MinCards).ToArray());
                using var wrong = await client.PostAsJsonAsync(path, input with { ActionId = "play:999" }, LanProtocol.Json);
                Require(wrong.StatusCode == HttpStatusCode.BadRequest, "A fabricated action bypassed practice restrictions.");
                using var stale = await client.PostAsJsonAsync(path, input with { ExpectedRevision = -1 }, LanProtocol.Json);
                Require(stale.StatusCode == HttpStatusCode.Conflict, "The lesson accepted a stale input.");
                using var success = await client.PostAsJsonAsync(path, input, LanProtocol.Json);
                var result = (await success.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<TutorialStep>(LanProtocol.Json))!;
                var final = result.View.Game!;
                Require(result.Completed && result.View.Summary is null && result.View.Actions.Count == 0 &&
                    final.PendingDecision is null && final.Revision > game.Revision, "Practice action was not completed in isolation.");
                Require(game.Players[0].HandCount - final.Players[0].HandCount == Math.Max(1, action.MinCards),
                    "The command did not consume the selected cards.");
                if (lesson.Action == TutorialAction.Recover)
                    Require(final.Players[0].Hp == game.Players[0].Hp + 1, "The peach did not heal the player.");
                if (lesson.Action == TutorialAction.Dodge)
                    Require(final.Players[0].Hp == game.Players[0].Hp, "The dodge did not prevent damage.");
                var restart = (await client.GetFromJsonAsync<TutorialStep>(path, LanProtocol.Json))!;
                Require(!restart.Completed && restart.View.Game!.Revision == game.Revision &&
                    restart.View.Actions.Select(a => a.Id).SequenceEqual(step.View.Actions.Select(a => a.Id)),
                    "Practice restart did not reproduce the original decision.");
            }
            Require(rooms.List().Count == 1 && rooms.Get(real.Connection.RoomId).Read(real.Connection.Token).Version == real.View.Version,
                "Practice changed a live room.");
        }
        finally { await app.StopAsync(); }
    }
}
