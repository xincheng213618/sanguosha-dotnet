using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static partial class MouZhangRangChecks
{
    internal static void Ai()
    {
        Suit[] suits = [Suit.Spade, Suit.Heart, Suit.Club, Suit.Diamond];
        var stock = Enumerable.Range(0, 80).Select(i => new ContentDeckPhysicalCard(
            i % 3 == 0 ? "standard:dodge" : "standard:slash", suits[i % suits.Length], i % 13 + 1)).ToArray();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, Seats(), 4, 2));
        Require(registry.Generals[Hero] is { Gender: GeneralGender.Male, BaseHp: 3, FactionId: "qun" } hero &&
            hero.SkillIds.Order().SequenceEqual(new[] { Lucun, Tuisheng }.Order()),
            "Mou Zhang Rang is a three-HP Qun man with Lucun and Tuisheng.");
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = -1, HumanRole = null, ModeId = Mode,
            AiPolicyVersion = AiDecisionPolicy.CurrentVersion, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
        }, registry);
        var result = game.Submit(new StartGameCommand(game.Revision));
        Require(result.Accepted && result.Status == EngineStatus.Completed && game.State.Winner != Winner.None,
            result.Error?.Message ?? "The fixed-seed AI game with Mou Zhang Rang must finish with a winner.");
        Require(Facts<ProgramSkillResolvedEvent>(game).Any(e => e is { SkillId: Lucun, ActivationId: "use", Completed: true } &&
            Facts<CardUseDeclaredEvent>(game).Any(use => use.SourceSeat == e.OwnerSeat && use.CardId == 0 &&
                Facts<CardUseFinishedEvent>(game).Any(f => f.ResolutionId == use.ResolutionId && f.CardKind == use.CardKind))),
            "The AI completes a Lucun activation and its native virtual card use.");
        ReplayAll(game, registry);
    }
}
