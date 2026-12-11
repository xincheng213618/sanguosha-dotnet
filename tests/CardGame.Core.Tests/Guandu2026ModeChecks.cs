using CardGame.Content.Standard;
using CardGame.Core;
using static GuanduCardChecks;

internal static class Guandu2026ModeChecks
{
    public static void FixedSeedAllAiMatchAndCommandReplay()
    {
        const int seed = 561923;
        var content = ComposedSkillContentRegistry.CreateShowcase(includeGuandu2026Activity: true);
        var mode = content.Modes[StandardGuandu2026ActivityPackage.ModeId];
        var activity = mode.GuanduActivity!;
        var legacy = content.Modes[StandardGuanduActivityPackage.ModeId].GuanduActivity!;
        Need(activity is { RuleSet: GuanduRuleSet.Activity2026, PlayerTier: 1, CandidateCount: 6 } &&
            activity.GeneralPools.Values.All(pool => pool.Count == 22) &&
            activity.GeneralPools["team:yuan"].Contains("mou:tian-feng-ol") &&
            activity.GeneralPools["team:yuan"].Contains("clan:xun-chen") &&
            content.Generals["mou:tian-feng-ol"].BaseHp == 3 && content.Generals["clan:xun-chen"].BaseHp == 3 &&
            legacy.GeneralPools.Values.SelectMany(pool => pool).All(id => id is not ("mou:tian-feng-ol" or "clan:xun-chen")) &&
            activity.GeneralPools["team:yuan"].Contains("ol:pang-ji") &&
            activity.GeneralPools["team:yuan"].Contains("ol:guo-tu") &&
            activity.Events.SequenceEqual(new[] { GuanduBattleEvent.TenWinsTenLosses, GuanduBattleEvent.WuchaoFire,
                GuanduBattleEvent.GrainShortage, GuanduBattleEvent.SlayTheGenerals, GuanduBattleEvent.HoldTheLine,
                GuanduBattleEvent.Standoff, GuanduBattleEvent.SlowAdvance }) &&
            legacy is { RuleSet: GuanduRuleSet.Legacy, PlayerTier: 5, Events.Count: 9 },
            "The 2026 rules must use independent pools and the seven verified event choices alongside 2023.");

        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = seed,
            PlayerCount = 8,
            ModeId = mode.Id,
            HumanSeat = -1,
            HumanRole = null,
            UseInteractiveSetup = true,
            AiPolicyVersion = AiDecisionPolicy.CurrentVersion
        }, content);
        var result = game.Submit(new StartGameCommand(game.Revision));
        Need(result.Accepted && result.Status == EngineStatus.Completed && result.Winner is Winner.TeamA or Winner.TeamB,
            $"Expected a completed battle with a winning army, got {result.Status}/{result.Winner} on turn {result.State.TurnNumber}. {result.Error?.Message}");

        var config = E<GuanduBattleConfiguredEvent>(game).Single();
        var final = game.CreateSnapshot(0);
        var activityState = final.GuanduActivity!;
        var cards = game.CreateCardZoneDiagnostics();
        Need(config.CaoCommanderSeat == 0 && E<TurnStartedEvent>(game).First().ActorSeat == config.CaoCommanderSeat &&
            final.Players[config.CaoCommanderSeat].GeneralId == activity.Commanders["team:cao"] &&
            final.Players[config.YuanCommanderSeat].GeneralId == activity.Commanders["team:yuan"] &&
            activity.Events.Contains(activityState.Event) &&
            game.CardMovements.Count(move => move.Reason == CardMoveReasons.InitialDeal) == 32 &&
            new[] { CardKind.Intoxication, CardKind.StoreGrain, CardKind.Reinforcements, CardKind.UnitedEffort }
                .All(kind => cards.Any(card => card.CardKind == kind)) &&
            (activityState.DeckExhausted || !final.Players[config.CaoCommanderSeat].IsAlive || !final.Players[config.YuanCommanderSeat].IsAlive),
            "Cao must actually open the first turn. The normal mode must deal four opening cards, include the four activity cards, and reach an in-rule terminal state.");

        var checkpoint = GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint()));
        var recoveredContent = ComposedSkillContentRegistry.CreateShowcaseForCheckpoint(checkpoint);
        var replay = GameReplay.Restore(checkpoint, recoveredContent);
        Need(replay.State.Winner == final.Winner && replay.State.WinnerTeamId == final.WinnerTeamId,
            "Command replay changed the winning army.");
        for (var seat = 0; seat < game.PlayerCount; seat++)
            Need(SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(replay.CreateSnapshot(seat)),
                $"Command replay changed the final view for seat {seat}.");

        Console.WriteLine($"{mode.Id}, seed {seed}, event {activityState.Event}: {final.WinnerTeamId}, " +
            $"round {activityState.RoundNumber}, turn {final.TurnNumber} " +
            $"({(activityState.DeckExhausted ? "deck exhausted" : "commander defeated")}); " +
            $"replayed {checkpoint.Commands.Count} host command(s); all {game.PlayerCount} seat views match.");
        Console.WriteLine($"Guandu draft: {string.Join(", ", final.Players.Select(player => player.GeneralId))}.");
    }
}
