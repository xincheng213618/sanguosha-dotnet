using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;

internal static class EngineFaultChecks
{
    public static void CommittedObserversSeeTheAcceptedCommand()
    {
        var game = CreateGame();
        var observed = 0;
        game.EventCommitted += _ =>
        {
            observed++;
            Check(game.AcceptedCommands.Count == game.Revision,
                "A committed event must expose the matching accepted command prefix.");
            Check(game.CreateCheckpoint().Revision == game.Revision,
                "A committed event must permit a consistent checkpoint.");
        };

        var result = game.Submit(new StartGameCommand(game.Revision));
        Check(result.Accepted && observed > 0, "The start command must commit observable events.");
    }

    private static GameEngine CreateGame(ContentRegistry? registry = null, bool interactiveSetup = false) =>
        GameEngine.CreateStandard(new GameOptions
        {
            Seed = 337,
            HumanSeat = 0,
            HumanRole = Role.Lord,
            UseInteractiveSetup = interactiveSetup,
            AdvanceAfterHumanCommands = false,
            UseInteractiveDiscard = false,
            MaxTurns = 100
        }, registry ?? StandardContentRegistry.Create());

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
