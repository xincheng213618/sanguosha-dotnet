using CardGame.Core;
using CardGame.Lan;

internal static class LanProvidedSlashChecks
{
    public static void OwnUse()
    {
        var mode = LanContent.GetMode("identity:classic-dual-8");
        var content = LanContent.ForMode(mode);
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 44320506, PlayerCount = 8, HumanSeat = 0, HumanSeats = [0, 1],
            ModeId = mode.ContentModeId, HumanRole = null, UseInteractiveSetup = true,
            UseInteractiveDiscard = true, AiPolicyVersion = AiDecisionPolicy.CurrentVersion
        }, content);

        void Accept(GameEngine table, GameCommand command)
        {
            var result = table.Submit(command);
            if (!result.Accepted) throw new InvalidOperationException(result.Error?.Message);
        }
        Accept(game, new StartGameCommand());
        Accept(game, new SelectGeneralCommand(0, "ol:liu-pan", 1, new(1)));
        Accept(game, new SelectGeneralCommand(0, "card:cai-mao-zhang-yun", 2, new(2)));
        Accept(game, new SelectGeneralCommand(1, "ol:du-yu", 3, new(3)));
        Accept(game, new SelectGeneralCommand(1, "ol:ding-yuan", 4, new(4)));
        var restored = GameReplay.Restore(game.CreateCheckpoint(), content);
        var answer = new AnswerPromptCommand(0, new(6), new("nullification.card-50.depth-0"), 5);
        Accept(game, answer);
        Accept(restored, answer);
        // The active program returns to its own instruction when nobody can
        // supply a Slash. It need not publish a secondary response event.
        if (!game.Log.Any(item => item is { Type: "ActiveSkill", ActorSeat: 2, TurnNumber: 1 } &&
                item.Message.Contains("激将", StringComparison.Ordinal)))
            throw new InvalidOperationException("The dual-general fixture did not reach the active faction request.");
        if (game.Events.Select(e => e.Payload).OfType<CardActionAcceptedEvent>().Any(e =>
                e.Action.ActorSeat != e.Action.ProviderSeat &&
                e.Action.ConversionChain.Any(s => s.SkillId == "ol:wuniang")))
            throw new InvalidOperationException("An own-use conversion crossed seats during faction assistance.");
        for (var seat = 0; seat < 8; seat++)
            if (SnapshotJson.Serialize(game.CreateSnapshot(seat)) != SnapshotJson.Serialize(restored.CreateSnapshot(seat)))
                throw new InvalidOperationException($"A provided Slash changed seat {seat} after replay.");
    }
}
