using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class BianXiSourceLossChecks
{
    private const int Lord = 0, Owner = 1, Opponent = 2, User = 3;

    internal static void Run()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 40).ToArray();
        var (probe, _) = BianXiDunxiChecks.Start(stock);
        var assault = Hand(probe, Owner)[0];
        var duels = Hand(probe, Opponent).Take(4).ToArray();
        var drawTwo = Hand(probe, User)[0];
        stock[assault - 1] = new("standard:barbarian_assault", Suit.Spade, 7);
        foreach (var id in duels) stock[id - 1] = new("standard:duel", Suit.Club, 1);
        stock[drawTwo - 1] = new("standard:draw_two", Suit.Heart, 7);

        foreach (var seat in Enumerable.Range(0, 4))
            stock[Hand(probe, seat)[4] - 1] = new("standard:slash", Suit.Club, 8);

        // Swap only the first two general choices. The lord survives and at least one rebel remains.
        var (opening, registry) = BianXiDunxiChecks.Start(stock);
        var generals = opening.CreateSnapshot(Lord).Players.Select(p => p.GeneralId).ToArray();
        (generals[Lord], generals[Owner]) = (generals[Owner], generals[Lord]);
        var game = GameEngine.CreateStandard(opening.CreateCheckpoint().Options, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } pick)
            Accept(game, new SelectGeneralCommand(pick.PlayerSeat, generals[pick.PlayerSeat], game.Revision, pick.PromptId));
        AtPlay(game, Lord);
        Accept(game, new EndPlayPhaseCommand(Lord, game.Revision, P(game)!.PromptId));
        AtPlay(game, Owner);
        Play(game, Owner, assault);
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: "card:dunxi" }, "The non-lord Bian Xi can issue Dun.");
        Activate(game);
        Next(game);
        Answer(game, choice => choice.Targets.SequenceEqual([User]));
        ResolveGroup(game, Owner, User, 1);
        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, P(game)!.PromptId));
        AtPlay(game, Opponent);
        foreach (var duel in duels)
        {
            Play(game, Opponent, duel, Owner);
            Require(Next(game) is { Kind: DecisionKind.RespondSlash, PlayerSeat: Owner }, "Bian Xi receives the Duel.");
            Answer(game, choice => choice.Cards.Count == 0);
            AtPlay(game, Opponent);
        }
        Require(!game.CreateSnapshot(User).Players[Owner].IsAlive, "The original Dun source died before the marked turn.");
        CheckMarks(game, User, 1);
        game = Cold(game, registry);
        Accept(game, new EndPlayPhaseCommand(Opponent, game.Revision, P(game)!.PromptId));
        AtPlay(game, User);
        var hp = game.CreateSnapshot(User).Players[User].Hp;
        var start = game.CardMovements.Count;
        Play(game, User, drawTwo);
        AtPlay(game, Lord);
        CheckMarks(game, User, 0);
        Require(game.CreateSnapshot(User).Players[User].Hp == hp - 1 &&
            game.CardMovements.Skip(start).Count(move => move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(User)) == 2,
            "Dun survives its source, costs the user one HP and ends Play after the original Draw Two resolves.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }
}
