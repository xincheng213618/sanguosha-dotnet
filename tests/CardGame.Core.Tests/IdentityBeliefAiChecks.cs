using CardGame.Content.Standard;
using CardGame.Core;

internal static class IdentityBeliefAiChecks
{

    public static void NativeSnapshotsPublishOnlyPublicCompositionAndViewerRoles()
    {
        const string customMode = "fixture:identity-composition-six";
        var standard = StandardContentRegistry.CreateWithTeamModes();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new StandardTeamModePackage(),
            new CompositionModePackage(standard.Modes["identity:standard-8"] with
            {
                Id = customMode, Name = "Six-player public identity composition", MinPlayers = 6, MaxPlayers = 6,
                RoleCounts = new Dictionary<string, int>
                {
                    [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 2,
                    [nameof(Role.Rebel)] = 2, [nameof(Role.Renegade)] = 1
                }
            }));
        foreach (var modeId in new[] { "identity:standard-5", "identity:standard-8", customMode })
        {
            var mode = registry.Modes[modeId];
            var players = mode.RoleCounts.Values.Sum();
            var expected = new PublicIdentityComposition(mode.RoleCounts.GetValueOrDefault(nameof(Role.Lord)),
                mode.RoleCounts.GetValueOrDefault(nameof(Role.Loyalist)), mode.RoleCounts.GetValueOrDefault(nameof(Role.Rebel)),
                mode.RoleCounts.GetValueOrDefault(nameof(Role.Renegade)));
            var game = GameEngine.CreateStandard(new GameOptions
            {
                Seed = 531, PlayerCount = players, ModeId = modeId, HumanSeat = 0, HumanRole = null,
                HumanSeats = Enumerable.Range(0, players).ToArray(), UseInteractiveSetup = false,
                AdvanceAfterHumanCommands = false, AiPolicyVersion = AiDecisionPolicy.IdentityStrategyVersion
            }, registry);
            var started = game.Submit(new StartGameCommand());
            Need(started.Accepted, started.Error?.ToString() ?? "Native identity opening was rejected.");
            var trusted = game.CreateSnapshot(-1, revealAll: true);
            var lordSeat = trusted.Players.Single(player => player.Role == Role.Lord).Seat;
            Need(trusted.Players.All(player => player.IsAlive) && trusted.IdentityComposition == expected,
                "The real opening must project the selected public mode's exact role composition, including custom table sizes.");
            foreach (var role in new[] { Role.Lord, Role.Loyalist, Role.Rebel, Role.Renegade })
                Need(trusted.Players.Count(player => player.Role == role) == mode.RoleCounts.GetValueOrDefault(role.ToString()),
                    "The public composition must match the actual native role allocation.");
            foreach (var viewer in Enumerable.Range(0, players))
            {
                var view = game.CreateSnapshot(viewer);
                Need(view.IdentityComposition == expected && view.Players.All(player =>
                    player.Role == (player.Seat == viewer || player.Seat == lordSeat
                        ? trusted.Players.Single(actual => actual.Seat == player.Seat).Role : null)),
                    "Every native viewer receives the same public quota while only their own role and the Lord are revealed.");
            }
            Need(game.CreateSnapshot(-1).Players.All(player => player.Seat == lordSeat ? player.Role == Role.Lord : player.Role is null),
                "An unprivileged observer must not acquire hidden identities from public composition metadata.");
        }

        var team = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 531, PlayerCount = 4, ModeId = "team:standard-2v2", HumanRole = null,
            HumanTeamId = "team:blue",
            AdvanceAfterHumanCommands = false, AiPolicyVersion = AiDecisionPolicy.IdentityStrategyVersion
        }, registry);
        var teamStarted = team.Submit(new StartGameCommand());
        Need(teamStarted.Accepted, teamStarted.Error?.ToString() ?? "Native public-team opening was rejected.");
        Need(Enumerable.Range(0, 4).All(viewer => team.CreateSnapshot(viewer).IdentityComposition is null) &&
             team.CreateSnapshot(-1, revealAll: true).IdentityComposition is null,
            "Public-team snapshots must not advertise identity quotas, even in trusted diagnostics.");
    }
    private static void Need(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed class CompositionModePackage(ContentModeDefinition mode) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture:identity-composition", new(1, 0, 0), []);
        public void Register(IContentRegistryBuilder builder) => builder.AddMode(mode);
    }
}
