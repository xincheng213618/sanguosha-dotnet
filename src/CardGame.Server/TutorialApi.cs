using CardGame.Lan;

namespace CardGame.Server;

internal static class TutorialApi
{
    internal static void MapTutorial(this WebApplication app)
    {
        app.MapGet("/api/tutorial", () => TutorialScenario.Lessons);
        app.MapGet("/api/tutorial/{lesson}", (string lesson, IGameExceptionReportStore reports) =>
            TutorialScenario.Play(lesson, reports: reports));
        app.MapPost("/api/tutorial/{lesson}", (string lesson, RoomInput input, IGameExceptionReportStore reports) =>
            TutorialScenario.Play(lesson, input, reports));
    }
}
