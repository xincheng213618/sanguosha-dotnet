using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class ShanLiuHongChecks
{
    private static ContentDeckPhysicalCard[] JulianStock() =>
        Enumerable.Repeat(new ContentDeckPhysicalCard("standard:draw_two", Suit.Heart, 7), 80).ToArray();

    private static void EnterJulianPlay(GameEngine game)
    {
        Require(Next(game).SkillPrompt?.SkillId == Shenchong, "The opening preparation offers Shenchong.");
        Skip(game);
        Require(Next(game).SkillPrompt?.SkillId == Chaozheng, "Chaozheng precedes the first Play action.");
        Skip(game);
        AtPlay(game, 0);
    }

    private static void EndJulianPlay(GameEngine game, int seat) =>
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, Next(game).PromptId));

    private static void JulianOffer(GameEngine game, int seat)
    {
        var pending = Next(game);
        Require(pending is { SkillPrompt.SkillId: Julian, IsPrivate: true } && pending.PlayerSeat == seat &&
            game.CreateSnapshot((seat + 1) % 4).PendingDecision is null,
            $"Seat {seat} owns its Julian decision, saw {pending.PlayerSeat} {pending.Prompt}.");
    }

    internal static void JulianDraws()
    {
        var (game, registry) = Opening(JulianStock(), hand: 3, draw: 1);
        EnterJulianPlay(game);
        Play(game, 0, Hand(game, 0)[0]);
        AtPlay(game, 0);
        EndJulianPlay(game, 0);
        JulianOffer(game, 0);
        Skip(game);
        AtPlay(game, 1);
        var first = Hand(game, 1);
        var lord = Hand(game, 0);
        Require(first.Length == 4, "Neither the Lord's own draw nor a normal Draw phase produces a bonus.");
        Play(game, 1, first[0]);
        JulianOffer(game, 1);
        Skip(game);
        AtPlay(game, 1);
        Require(Hand(game, 1).Length == 5, "Declining the first draw leaves the opportunity open.");
        Play(game, 1, first[1]);
        JulianOffer(game, 1);
        game = Cold(game, registry);
        Activate(game);
        AtPlay(game, 1);
        Require(Hand(game, 1).Length == 7 && lord.SequenceEqual(Hand(game, 0)),
            "The recipient of Ex Nihilo gets exactly one extra card. The Lord gets none.");
        Play(game, 1, first[2]);
        AtPlay(game, 1);
        Require(Hand(game, 1).Length == 8, "A third Ex Nihilo cannot open Julian again this turn.");
        EndJulianPlay(game, 1);
        AtPlay(game, 2);
        var other = Hand(game, 2);
        Play(game, 2, other[0]);
        JulianOffer(game, 2);
        Activate(game);
        AtPlay(game, 2);
        Require(Hand(game, 2).Length == other.Length + 2, "The next Qun player receives a fresh turn limit.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void JulianCollect()
    {
        var (game, registry) = Opening(JulianStock(), hand: 3,
            seats: [Hero, "fixture:shan-1", "classic:zhao-yun", "fixture:shan-3"]);
        EnterJulianPlay(game);
        EndJulianPlay(game, 0);
        JulianOffer(game, 0);
        var before = Enumerable.Range(0, 4).Select(seat => Hand(game, seat)).ToArray();
        Activate(game);
        var first = Next(game);
        Pick(1, 1);
        var second = Next(game);
        Require(Enumerable.Range(0, 4).All(seat => before[seat].SequenceEqual(Hand(game, seat))),
            "Julian commits all positions before moving the first card.");
        game = Cold(game, registry);
        var revision = game.Revision;
        Require(!game.Submit(new AnswerPromptCommand(0, second.PromptId, first.Choices[0].Id, revision)).Accepted &&
            game.Revision == revision, "An earlier seat's position cannot answer the next selection.");
        Pick(3, 0);
        AtPlay(game, 1);
        Require(Hand(game, 0).ToHashSet().SetEquals([.. before[0], before[1][1], before[3][0]]) &&
            Hand(game, 1).SequenceEqual(before[1].Except([before[1][1]])) &&
            Hand(game, 2).SequenceEqual(before[2]) && Hand(game, 3).SequenceEqual(before[3].Skip(1)),
            "Only other Qun players transfer a hand card to the Lord.");
        EndJulianPlay(game, 1);
        AtPlay(game, 2);
        Play(game, 2, before[2][0]);
        AtPlay(game, 2);
        Require(Hand(game, 2).Length == 4, "A Shu draw outside Draw does not trigger Julian.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        void Pick(int seat, int index)
        {
            var pending = Next(game);
            Require(pending is { PlayerSeat: 0, IsPrivate: true, SkillPrompt.SkillId: Julian, ValidCardIds.Count: 0 } &&
                pending.Choices.Count == before[seat].Length && pending.Choices.All(c => c.Cards.Count == 0 &&
                    c.Targets.SequenceEqual([seat]) && c.Parameters["program-action"] == "julian-slot") &&
                game.CreateSnapshot(seat).PendingDecision is null,
                "The Lord receives opaque positions in table order.");
            Answer(game, c => c.Id == pending.Choices[index].Id);
        }
    }

    internal static void JulianNonLord()
    {
        var (game, registry) = Opening(JulianStock(), hand: 3, role: Role.Rebel);
        EnterJulianPlay(game);
        EndJulianPlay(game, 0);
        AtPlay(game, 1);
        var hand = Hand(game, 1);
        Play(game, 1, hand[0]);
        AtPlay(game, 1);
        Require(Hand(game, 1).Length == hand.Length + 1, "Printed Julian grants neither effect to a rebel.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }
}
