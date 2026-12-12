using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static partial class ClanLuYuShengChecks
{
    internal static void Ai()
    {
        Suit[] suits = [Suit.Spade, Suit.Heart, Suit.Club, Suit.Diamond];
        var stock = Enumerable.Range(0, 80).Select(i => new ContentDeckPhysicalCard(
            (i % 7) switch
            {
                0 => "standard:draw_two",
                1 => "standard:duel",
                2 => "standard:dodge",
                _ => "standard:slash"
            }, suits[i % suits.Length], i % 13 + 1)).ToArray();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, Seats(), 4, 2));
        Require(registry.Generals[Hero] is { Gender: GeneralGender.Female, BaseHp: 3, FactionId: "wu" } hero &&
            hero.SkillIds.Order().SequenceEqual(new[] { Shixi, Jianbai, Zelie }.Order()),
            "Clan Lu Yusheng is a three-HP Wu woman with Shixi, Jianbai and Zelie.");
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = -1, HumanRole = null, ModeId = Mode,
            AiPolicyVersion = AiDecisionPolicy.CurrentVersion, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
        }, registry);
        var result = game.Submit(new StartGameCommand(game.Revision));
        Require(result.Accepted && result.Status == EngineStatus.Completed && game.State.Winner != Winner.None,
            result.Error?.Message ?? "The fixed-seed AI match with Clan Lu Yusheng must reach a winner.");
        Require(Facts<ProgramBindingResolvedEvent>(game).Any(e => e is { SkillId: Jianbai, Activated: true, Completed: true } &&
            game.CardMovements.Any(move => move.From == CardLocation.Hand(e.OwnerSeat) && move.Reason == CardMoveReasons.RecastDiscard) &&
            game.CardMovements.Any(move => move.To == CardLocation.Hand(e.OwnerSeat) && move.Reason == CardMoveReasons.RecastDraw)),
            "The AI resolves Jianbai and exchanges off-suit hand cards for fresh draws.");
        ReplayAll(game, registry);
    }
}
