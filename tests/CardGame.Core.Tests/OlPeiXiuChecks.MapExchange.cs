using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlPeiXiuChecks
{
    internal static void MapExchange()
    {
        const string qingzhou = "ol:map-qingzhou", bohai = "ol:map-bohai", hefei = "ol:map-hefei";
        var (game, registry) = ToReward(8, "→");
        var hand = Hand(game, 0);
        var equipment = game.CreateSnapshot(0).Players[0].Equipment.Single().Id;
        var all = Begin(game, qingzhou);
        Require(all.Choices.Count == 2 && all.ValidCardIds.Count == 0,
            "Qingzhou offers all hand cards or none.");
        Pay(game, hand, hand.Length);
        Require(game.CreateSnapshot(0).Players[0].Equipment.Single().Id == equipment &&
            !Hand(game, 0).Intersect(hand).Any(), "The whole-hand exchange preserves equipment.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        (game, registry) = ToReward(3, "→↑");
        equipment = game.CreateSnapshot(0).Players[0].Equipment.Single().Id;
        var weapon = Begin(game, bohai);
        Require(weapon.ValidCardIds.SequenceEqual([equipment]),
            "Bohai only permits the equipped weapon in a hand of basic cards.");
        Answer(game, c => c.Cards.SequenceEqual([equipment]));
        Require(Next(game).ValidCardIds.Count == 0, "Bohai never takes a second weapon.");
        game = Cold(game, registry);
        Pay(game, [equipment], 2);

        (game, registry) = ToReward(12, "↓←");
        var draft = Begin(game, hefei);
        hand = Hand(game, 0);
        equipment = game.CreateSnapshot(0).Players[0].Equipment.Single().Id;
        Require(draft.ValidCardIds.ToHashSet().SetEquals(hand.Append(equipment)) &&
            !draft.Choices.Any(c => c.Parameters["program-action"] == "map-exchange-pay"),
            "Hefei may select hand cards and equipment, but cannot pay zero.");
        var before = game.CardMovements.Count;
        var first = draft.Choices.Single(c => c.Cards.SequenceEqual([hand[0]]));
        Answer(game, c => c.Id == first.Id);
        var pending = Next(game);
        var revision = game.Revision;
        Require(!pending.ValidCardIds.Contains(hand[0]) &&
            !game.Submit(new AnswerPromptCommand(0, pending.PromptId, first.Id, revision)).Accepted &&
            game.Revision == revision && game.CardMovements.Count == before,
            "Selecting the same card twice cannot commit the pending cost.");
        var solo = Cold(game, registry);
        Pay(solo, [hand[0]], 1);
        Answer(game, c => c.Cards.SequenceEqual([equipment]));
        Require(Next(game).ValidCardIds.Count == 0 && game.CardMovements.Count == before,
            "The two-card maximum is binding even before payment.");
        var pass = Cold(game, registry);
        Answer(pass, c => c.Parameters["program-action"] == "map-exchange-pass");
        AtPlay(pass, 1);
        Require(Hand(pass, 0).SequenceEqual(hand) && pass.CreateSnapshot(0).Players[0].Equipment.Single().Id == equipment,
            "Declining the full draft spends nothing.");
        Pay(game, [hand[0], equipment], 2);
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        static PendingDecision Begin(GameEngine game, string id)
        {
            Answer(game, c => c.Parameters["map-skill"] == id);
            var prompt = Next(game);
            Require(prompt.IsPrivate && prompt.SkillPrompt?.SkillId == id &&
                Enumerable.Range(1, 3).All(s => game.CreateSnapshot(s).PendingDecision is null),
                "Only the new skill holder sees its payment selection.");
            return prompt;
        }

        static void Pay(GameEngine game, int[] cards, int amount)
        {
            var before = game.CardMovements.Count;
            var events = game.Events.Count;
            Answer(game, c => c.Parameters["program-action"] == "map-exchange-pay");
            AtPlay(game, 1);
            var moves = game.CardMovements.Skip(before).ToArray();
            var costs = moves.Where(m => m.To == CardLocation.DiscardPile).ToArray();
            var gains = moves.Where(m => m.From == CardLocation.DrawPile && m.To == CardLocation.Hand(0)).ToArray();
            Require(costs.Length == cards.Length && costs.Select(m => m.CardId).ToHashSet().SetEquals(cards) &&
                costs.All(m => m.BatchId > 0 && m.BatchId == costs[0].BatchId) &&
                game.Events.Skip(events).Count(e => e.Payload is NativeLogicalDiscardInvocationRecordedEvent
                    { ExecutorSeat: 0 } paid && paid.ActualCount == cards.Length) == 1 &&
                gains.Length == amount && gains.All(m => m.Sequence > costs.Max(c => c.Sequence)),
                "One real discard batch settles before the granted skill draws its exact reward.");
        }
    }
}
