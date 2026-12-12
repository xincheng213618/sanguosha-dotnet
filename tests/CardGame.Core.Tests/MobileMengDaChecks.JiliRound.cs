using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MobileMengDaChecks
{
    internal static void JiliRound()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock);
        var sword = Hand(probe, 1)[0];
        stock[sword - 1] = new("standard:qinggang_sword", Suit.Spade, 6);
        var (game, registry) = Opening(stock, start: true);
        Offer(0, game);

        var declined = Cold(game, registry);
        Skip(declined);
        AtPlay(declined, 0);
        EndToNext(declined, 0);
        AtPlay(declined, 1);
        EndToNext(declined, 1);
        Offer(2, declined);
        var inRange = Cold(declined, registry);
        Numbers(inRange, "0", "1", "2");
        ReplayAll(inRange, registry);
        Skip(declined);
        AtPlay(declined, 2);
        EndToNext(declined, 2);
        AtPlay(declined, 3);
        Require(Hand(declined, 1).Length == 4 && View(declined, 1).Equipment.Count == 0,
            "A decline spends no number, and the opposite seat is out of range without the sword.");
        ReplayAll(declined, registry);

        var first = Numbers(game, "0", "1", "2");
        var zero = first.Choices.Single(c => Number(c) == "0").Id;
        Reject(game, 0, zero);
        game = Cold(game, registry);
        var different = Cold(game, registry);
        Answer(game, c => Number(c) == "0");
        Answer(different, c => Number(c) == "2");
        AtPlay(game, 0);
        AtPlay(different, 0);
        Require(new[] { -1, 0, 2, 3 }.All(viewer =>
                SnapshotJson.Serialize(game.CreateSnapshot(viewer)) == SnapshotJson.Serialize(different.CreateSnapshot(viewer))),
            "Before settlement the spectator, turn owner and other seats cannot distinguish zero from two.");
        var top = Pile(game);
        EndToNext(different, 0);
        AtPlay(different, 1);
        Require(Hand(different, 1).Length == 6 && Pile(different).SequenceEqual(top.Skip(2)),
            "Two predicted targets and no uses draw exactly two cards at the end of the turn.");
        ReplayAll(different, registry);

        EndToNext(game, 0);
        AtPlay(game, 1);
        Require(Hand(game, 1).Length == 4 && Pile(game).SequenceEqual(top),
            "An exact zero requires no gift, draw or Slash.");
        Play(game, 1, sword);
        AtPlay(game, 1);
        EndToNext(game, 1);
        Offer(2, game);
        Numbers(game, "1", "2");
        Reject(game, 1, zero);
        Answer(game, c => Number(c) == "1");
        AtPlay(game, 2);
        game = Cold(game, registry);
        EndToNext(game, 2);
        Offer(3, game);
        Require(Hand(game, 1).Length == 6 && Pile(game).SequenceEqual(top.Skip(3)),
            "A prediction of one draws three cards, and the equipped sword brings seat three in range.");
        Numbers(game, "2");
        game = Cold(game, registry);
        Answer(game, c => Number(c) == "2");
        AtPlay(game, 3);
        EndToNext(game, 3);
        Offer(0, game);
        Require(Hand(game, 1).Length == 8 && Pile(game).SequenceEqual(top.Skip(5)),
            "The last turn of the round pays its own two cards before the next round opens.");
        Numbers(game, "0", "1", "2");
        Answer(game, c => Number(c) == "0");
        AtPlay(game, 0);
        ReplayAll(Cold(game, registry), registry);

        static void Offer(int actor, GameEngine game) =>
            Require(Next(game) is { SkillPrompt.SkillId: Jili, PlayerSeat: 1 } prompt &&
                game.State.CurrentSeat == actor && prompt.Choices.Any(c => c.Parameters.GetValueOrDefault("program-action") == "skip"),
                $"At seat {actor}'s turn start Meng Da can decline Jili.");

        static string? Number(PromptChoice choice) => choice.Parameters.GetValueOrDefault("number");

        static PendingDecision Numbers(GameEngine game, params string[] expected)
        {
            Activate(game);
            var prompt = Next(game);
            Require(prompt is { PlayerSeat: 1, IsPrivate: true, SkillPrompt.SkillId: Jili } &&
                prompt.Choices.All(c => c.Parameters.GetValueOrDefault("program-action") == "predict-target-count") &&
                prompt.Choices.Select(Number).Order().SequenceEqual(expected) &&
                game.CreateSnapshot(1).PendingDecision?.PromptId == prompt.PromptId &&
                new[] { -1, 0, 2, 3 }.All(viewer => game.CreateSnapshot(viewer).PendingDecision is null),
                $"Only Meng Da can choose from the remaining round numbers {string.Join(",", expected)}.");
            return prompt;
        }

        static void Reject(GameEngine game, int seat, ChoiceId choice)
        {
            var prompt = P(game)!;
            var revision = game.Revision;
            Require(!game.Submit(new AnswerPromptCommand(seat, prompt.PromptId, choice, revision)).Accepted &&
                game.Revision == revision && P(game)?.PromptId == prompt.PromptId,
                "A foreign answer or a used round number must leave the private choice intact.");
        }
    }
}
