using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlPeiXiuChecks
{
    internal static void Placement()
    {
        XiangyangEquipment();
        XiangyangJudgment();
        MianzhuSelection();
    }

    private static void XiangyangEquipment()
    {
        var (game, registry) = ToReward(7, "↓←");
        Answer(game, c => c.Parameters["map-skill"] == "ol:map-xiangyang");
        var prompt = Next(game);
        var card = game.CreateSnapshot(0).Players[0].Equipment.Single().Id;
        Require(prompt is { SkillPrompt.SkillId: "ol:map-xiangyang", PlayerSeat: 0, IsPrivate: true } &&
            prompt.ValidCardIds.SequenceEqual([card]) && prompt.ValidTargetSeats.ToHashSet().SetEquals([1, 2, 3]) &&
            Enumerable.Range(1, 3).All(s => game.CreateSnapshot(s).PendingDecision is null),
            "Xiangyang offers the equipped card once for each different living recipient.");
        var before = game.CardMovements.Count;
        var decline = Cold(game, registry);
        Answer(decline, c => c.Cards.Count == 0);
        AtPlay(decline, 1);
        Require(decline.CardMovements.Count == before && decline.CreateSnapshot(0).Players[0].Equipment.Single().Id == card,
            "Xiangyang may decline the move.");

        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([card]) && c.Targets.SequenceEqual([2]));
        AtPlay(game, 1);
        var moved = game.CardMovements.Skip(before).Single();
        Require(moved.CardId == card && moved.From == CardLocation.Equipment(0) && moved.To == CardLocation.Equipment(2) &&
            game.CreateSnapshot(0).Players[2].Equipment.Single().Id == card,
            "The equipment travels directly between equipment zones.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void XiangyangJudgment()
    {
        var stock = Stock();
        Array.Fill(stock, new("standard:dodge", Suit.Heart, 2));
        var hand = Hand(Opening(stock).Game, 0);
        stock[hand[0] - 1] = new("standard:indulgence", OlPeiXiuMapChecks.Direction('↓'), 6);
        stock[hand[1] - 1] = new("standard:indulgence", OlPeiXiuMapChecks.Direction('←'), 6);
        var (game, registry) = Opening(stock);
        for (int i = 0; i < 2; i++)
        {
            Play(game, 0, hand[i], i + 2);
            Require(Next(game).SkillPrompt?.SkillId == Jinlan, "The two delayed tricks visit Xiangyang.");
            Activate(game);
            AtPlay(game, 0);
        }
        Pass(game, 0);
        Require(Next(game).SkillPrompt?.SkillId == Maozhu, "The city choice follows the actual turn.");
        Answer(game, c => c.Parameters["map-skill"] == "ol:map-xiangyang");
        var prompt = Next(game);
        Require(prompt.ValidCardIds.ToHashSet().SetEquals(hand.Take(2)) &&
            prompt.ValidTargetSeats.ToHashSet().SetEquals([0, 1]),
            "A judgment area containing the same delayed trick is unavailable.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([hand[0]]) && c.Targets.SequenceEqual([0]));
        AtPlay(game, 1);
        Require(game.CardMovements.Any(m => m.CardId == hand[0] && m.From == CardLocation.Judgment(2) &&
            m.To == CardLocation.Judgment(0)), "The owner may move a delayed trick onto their own field.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void MianzhuSelection()
    {
        var stock = Stock();
        var (probe, _) = WithMapSkills(stock, 2, "mianzhu");
        var pile = Pile(probe);
        stock[pile[0] - 1] = new("standard:duel", Suit.Club, 1);
        stock[pile[1] - 1] = new("standard:crossbow", Suit.Diamond, 1);
        stock[pile[2] - 1] = new("standard:indulgence", Suit.Heart, 6);
        var (game, registry) = WithMapSkills(stock, 2, "mianzhu");
        Pass(game, 0);
        var prompt = Next(game);
        Require(prompt is { IsPrivate: true, PlayerSeat: 0, SkillPrompt.SkillId: "ol:map-mianzhu" } &&
            prompt.Choices.Count == 6 && !prompt.Choices.Any(c => c.Cards.Contains(pile[0]) && c.Cards.Contains(pile[2])) &&
            game.CreateSnapshot(0).PrivateRevealedCards!.Select(c => c.Id).SequenceEqual(pile.Take(3)) &&
            Enumerable.Range(1, 3).All(s => game.CreateSnapshot(s) is { PendingDecision: null, PrivateRevealedCards: null }),
            "Only the owner sees the top three. Ordinary and delayed tricks share a category.");
        var before = game.CardMovements.Count;
        var pick = prompt.Choices.Single(c => c.Cards.SequenceEqual([pile[1], pile[2]]));
        Require(!game.Submit(new AnswerPromptCommand(1, prompt.PromptId, pick.Id, game.Revision)).Accepted &&
            game.CardMovements.Count == before && Pile(game).SequenceEqual(pile),
            "Viewing cards and unauthorized answers do not move any physical card.");

        var decline = Cold(game, registry);
        Answer(decline, c => c.Cards.Count == 0);
        AtPlay(decline, 1);
        Require(Pile(decline).SequenceEqual(pile) && decline.CardMovements.Count == before,
            "Declining the gain leaves the entire draw pile intact.");
        var partial = Cold(game, registry);
        Answer(partial, c => c.Cards.SequenceEqual([pile[1]]));
        AtPlay(partial, 1);
        Require(Pile(partial).SequenceEqual(pile.Except([pile[1]])),
            "Taking the middle card preserves both unselected cards in order.");

        game = Cold(game, registry);
        Answer(game, c => c.Id == pick.Id);
        AtPlay(game, 1);
        var moves = game.CardMovements.Skip(before).ToArray();
        Require(moves.Select(m => m.CardId).SequenceEqual(pick.Cards) &&
            moves.All(m => m.From == CardLocation.DrawPile && m.To == CardLocation.Hand(0) &&
                m.BatchId > 0 && m.BatchId == moves[0].BatchId && m.Reason.Value == "skill-program.ol:map-mianzhu.obtain") &&
            Pile(game).SequenceEqual(pile.Except(pick.Cards)) && game.CreateSnapshot(0).PrivateRevealedCards is null &&
            !game.Submit(new AnswerPromptCommand(0, prompt.PromptId, pick.Id, game.Revision)).Accepted,
            "The private view closes after one gain batch and its old answer cannot be reused.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }
}
