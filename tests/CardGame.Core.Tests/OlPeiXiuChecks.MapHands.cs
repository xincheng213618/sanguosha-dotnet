using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlPeiXiuChecks
{
    internal static void MapHands()
    {
        const string sizhou = "ol:map-sizhou", jingzhou = "ol:map-jingzhou";
        var stock = Stock();
        Array.Fill(stock, new("standard:dodge", Suit.Heart, 2));
        var (game, registry) = Opening(stock, seed: 21);
        BeginReward(game, sizhou);
        var other = Hand(game, 2);
        Answer(game, c => c.Targets.SequenceEqual([2]));
        var hidden = Next(game);
        Require(hidden.ValidCardIds.Count == 0 && hidden.Choices.All(c => c.Cards.Count == 0) &&
            hidden.Choices.Count(c => c.Parameters.ContainsKey("slot-index")) == other.Length &&
            game.CreateSnapshot(0).Players[2].Hand.Count == 0 &&
            Enumerable.Range(1, 3).All(seat => game.CreateSnapshot(seat).PendingDecision is null),
            "Sizhou offers private hand slots only, with no foreign material ids.");
        game = Cold(game, registry);
        Answer(game, c => c.Parameters.GetValueOrDefault("slot-index") == "1");
        AtPlay(game, 1);
        Require(Hand(game, 0).Contains(other[1]) && Hand(game, 2).SequenceEqual(other.Except([other[1]])) &&
            !game.Events.Any(e => e.Payload is NativeCardsGivenEvent) &&
            game.CardMovements.Any(m => m.Reason.Value == "skill-program.ol:map-sizhou.take" &&
                m.CardId == other[1] && m.From == CardLocation.Hand(2) && m.To == CardLocation.Hand(0)),
            "The hidden slot resolves to the selected material without a Give.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        (game, registry) = Opening(stock, seed: 7);
        BeginReward(game, jingzhou);
        var own = Hand(game, 0);
        var before = game.CardMovements.Count;
        Answer(game, c => c.Targets.SequenceEqual([1]));
        var first = Next(game);
        var pick = first.Choices.Single(c => c.Cards.SequenceEqual([own[2]]));
        Require(!first.Choices.Any(c => c.Parameters["program-action"] == "map-hand-give"),
            "Jingzhou requires at least one card to confirm.");
        Answer(game, c => c.Id == pick.Id);
        var second = Next(game);
        var revision = game.Revision;
        Require(!second.ValidCardIds.Contains(own[2]) && !game.Submit(new AnswerPromptCommand(0,
            second.PromptId, pick.Id, revision)).Accepted && game.Revision == revision &&
            !game.Submit(new AnswerPromptCommand(1, second.PromptId, second.Choices[0].Id, revision)).Accepted &&
            game.Revision == revision && game.CardMovements.Count == before,
            "A duplicate card or a foreign chooser cannot pay or advance the draft.");
        var pass = Cold(game, registry);
        Answer(pass, c => c.Parameters["program-action"] == "map-hand-cancel");
        AtPlay(pass, 1);
        Require(Hand(pass, 0).SequenceEqual(own) && !pass.Events.Any(e => e.Payload is NativeCardsGivenEvent),
            "Declining after a partial selection gives no cards.");
        Answer(game, c => c.Cards.SequenceEqual([own[0]]));
        Require(Next(game).SkillPrompt?.SkillId == jingzhou && game.CardMovements.Count == before,
            "No material leaves the original hand before confirmation.");
        game = Cold(game, registry);
        Answer(game, c => c.Parameters["program-action"] == "map-hand-give");
        AtPlay(game, 1);
        var moves = game.CardMovements.Skip(before).Where(m => m.From == CardLocation.Hand(0)).ToArray();
        Require(moves.Select(m => m.CardId).ToHashSet().SetEquals([own[0], own[2]]) &&
            moves.Length == 2 && moves.All(m => m.To == CardLocation.Hand(1) && m.BatchId == moves[0].BatchId && m.BatchId > 0) &&
            game.Events.Count(e => e.Payload is NativeCardsGivenEvent { Giver: 0, Recipient: 1, Count: 2 }) == 1 &&
            Hand(game, 0).SequenceEqual([own[1], own[3]]) && game.CreateSnapshot(2).Players[1].Hand.Count == 0,
            "Jingzhou transfers one private two-card batch, issuing one logical Give.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        static void BeginReward(GameEngine game, string skill)
        {
            Pass(game, 0);
            Require(Next(game).SkillPrompt?.SkillId == Maozhu, "The owner may acquire the opened province.");
            Answer(game, c => c.Parameters.GetValueOrDefault("map-skill") == skill);
            var targets = Next(game);
            Require(targets is { IsPrivate: true, PlayerSeat: 0 } && targets.SkillPrompt?.SkillId == skill &&
                targets.ValidTargetSeats.Order().SequenceEqual([1, 2, 3]),
                "Only another living seat is eligible for a hand transfer.");
        }
    }
}
