using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static partial class MobileJiZhangLiaoChecks
{
    internal static void Ai()
    {
        var stock = Enumerable.Range(0, 80).Select(i => new ContentDeckPhysicalCard(
            i % 3 == 0 ? "standard:dodge" : "standard:slash",
            new[] { Suit.Spade, Suit.Club, Suit.Heart, Suit.Diamond }[i % 4], i % 13 + 1)).ToArray();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, Seats(), 4, 2));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = -1, HumanRole = null, ModeId = Mode,
            AiPolicyVersion = AiDecisionPolicy.CurrentVersion, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
        }, registry);
        var result = game.Submit(new StartGameCommand(game.Revision));
        Require(result.Accepted && result.Status == EngineStatus.Completed && game.State.Winner != Winner.None &&
            game.Events.Any(e => e.Payload is ProgramBindingResolvedEvent { SkillId: Chonglei,
                Window: SkillProgramTriggerWindow.CardResponseCompleted, Activated: true, Completed: true }),
            "The AI takes a hand card after an actual response and finishes the match.");
        ReplayAll(game, registry);
    }
}
