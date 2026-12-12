using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class ClanLuYuShengChecks
{
    internal static void JianbaiKeep()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: 5);
        var own = Hand(probe, 0);
        var top = Pile(probe);
        stock[own[0] - 1] = new("standard:crossbow", Suit.Heart, 1);
        stock[own[1] - 1] = stock[own[2] - 1] = new("standard:slash", Suit.Heart, 7);
        stock[own[4] - 1] = new("standard:dodge", Suit.Spade, 3);
        stock[top[0] - 1] = new("standard:dodge", Suit.Club, 4);
        var (game, registry) = Opening(stock, hand: 5);
        Play(game, 0, own[0]);
        CheckJianbaiSuits(game, 0, Suit.Heart, Suit.Spade);
        game = Cold(game, registry);
        Choose(game, "jianbai-suit", c => c.Parameters["suit"] == nameof(Suit.Heart));
        AtPlay(game, 0);
        Require(Hand(game, 0).Contains(top[0]) && !Hand(game, 0).Contains(own[4]),
            "A committed equipment use recasts the off-suit hand card and installs the original equipment.");
        Play(game, 0, own[1], 1);
        CheckJianbaiSuits(game, 0, Suit.Heart, Suit.Club);
        var equipment = Cold(game, registry);
        Choose(equipment, "jianbai-suit", c => c.Parameters["suit"] == nameof(Suit.Club));
        if (Next(equipment).SkillPrompt?.SkillId == Zelie) Skip(equipment);
        Require(Next(equipment).PlayerSeat == 1 &&
            equipment.CardMovements.Any(m => m.CardId == own[0] && m.From == CardLocation.Equipment(0) &&
                m.Reason == CardMoveReasons.RecastDiscard) &&
            equipment.CardMovements.Where(m => m.Reason == CardMoveReasons.RecastDiscard && m.CardId != own[4])
                .Select(m => m.BatchId).Distinct().Single() > 0 &&
            Facts<CardRecastEvent>(equipment).Select(e => e.CardId).ToHashSet().SetEquals([own[4], own[0], own[2], own[3]]),
            "Changing suit recasts both hand cards and the equipped crossbow, excluding the committed Slash.");
        ReplayAll(equipment, registry);

        Choose(game, "jianbai-suit", c => c.Parameters["suit"] == nameof(Suit.Heart));
        Answer(game, c => c.Cards.Count == 1);
        AtPlay(game, 0);
        Play(game, 0, own[2], 1);
        Require(Next(game).PlayerSeat == 1, "The second basic card proceeds directly to the target's response.");
        Answer(game, c => c.Cards.Count == 1);
        AtPlay(game, 0);
        Require(Facts<CardRecastEvent>(game).Select(e => e.CardId).SequenceEqual([own[4], top[0]]) &&
            Hand(game, 0).ToHashSet().SetEquals([own[3], top[1]]), "Each category contributed one physical recast.");
        EndToNext(game, 0);
        Require(Next(game) is { PlayerSeat: 0, IsPrivate: true, SkillPrompt.SkillId: Jianbai } target &&
            target.Choices.SelectMany(c => c.Targets).ToHashSet().SetEquals([1, 2, 3]),
            "Only other living players may receive the mandatory gift.");
        Choose(game, "jianbai-target", c => c.Targets.SequenceEqual([2]));
        Require(Next(game) is { PlayerSeat: 0, IsPrivate: true } give &&
            give.Choices.SelectMany(c => c.Cards).ToHashSet().SetEquals([own[3], top[1], own[0]]) &&
            game.CreateSnapshot(2).PendingDecision is null, "Gift choices and counts are private, including equipment.");
        foreach (var (id, count) in new[] { (own[3], 2), (top[1], 0), (own[0], 1) })
        {
            var copy = Cold(game, registry);
            var before = Pile(copy);
            Choose(copy, "jianbai-give", c => c.Cards.SequenceEqual([id]));
            if (Next(copy).SkillPrompt?.SkillId == Zelie) Skip(copy);
            AtPlay(copy, 1);
            Require(Hand(copy, 2).Contains(id) && Pile(copy).SequenceEqual(before.Skip(count)) &&
                Facts<NativeCardsGivenEvent>(copy).Single() is { Giver: 0, Recipient: 2, Count: 1 } &&
                before.Take(count).All(Hand(copy, 0).Contains),
                "The original card, a same-suit redraw and installed equipment earn two, zero and one draw respectively.");
            ReplayAll(copy, registry);
        }
    }

    internal static void JianbaiResponse()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, owner: 1);
        var own = Hand(probe, 1);
        var actor = Hand(probe, 0);
        var top = Pile(probe);
        stock[actor[0] - 1] = new("standard:duel", Suit.Spade, 1);
        stock[actor[1] - 1] = stock[own[0] - 1] = stock[top[0] - 1] = new("standard:slash", Suit.Heart, 7);
        stock[own[1] - 1] = new("standard:dodge", Suit.Diamond, 8);
        stock[own[3] - 1] = new("standard:dodge", Suit.Club, 3);
        var (game, registry) = Opening(stock, owner: 1);
        Play(game, 0, actor[0], 1);
        Answer(game, c => c.Cards.SequenceEqual([own[0]]));
        Require(Next(game).PlayerSeat == 0, "Playing a Slash in Duel does not consume Jianbai's basic category.");
        Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, 0);
        Play(game, 0, actor[1], 1);
        Answer(game, c => c.Cards.SequenceEqual([own[1]]));
        CheckJianbaiSuits(game, 1, Suit.Heart, Suit.Club);
        game = Cold(game, registry);
        Choose(game, "jianbai-suit", c => c.Parameters["suit"] == nameof(Suit.Heart));
        AtPlay(game, 0);
        EndToNext(game, 0);
        Choose(game, "jianbai-target", c => c.Targets.SequenceEqual([2]));
        Choose(game, "jianbai-give", c => c.Cards.SequenceEqual([own[2]]));
        AtPlay(game, 1);
        Require(Hand(game, 1).ToHashSet().SetEquals([top[0], top[1]]) && Hand(game, 2).Contains(own[2]),
            "The response use keeps one card, recasts another and rewards the gift at the other player's turn end.");
        Play(game, 1, top[0], 2);
        Require(Next(game).PlayerSeat == 2, "With one suit remaining the forced retention needs no suit choice.");
        Answer(game, c => c.Cards.Count == 1);
        AtPlay(game, 1);
        EndToNext(game, 1);
        Choose(game, "jianbai-target", c => c.Targets.SequenceEqual([3]));
        Choose(game, "jianbai-give", c => c.Cards.SequenceEqual([top[1]]));
        AtPlay(game, 2);
        Require(Hand(game, 1).SequenceEqual([top[2]]) && Hand(game, 3).Contains(top[1]) &&
            Facts<CardRecastEvent>(game).Single().CardId == own[3],
            "A fresh actual turn can retain a basic use again without recasting an empty set.");
        ReplayAll(game, registry);
    }

    private static void CheckJianbaiSuits(GameEngine game, int seat, params Suit[] suits)
    {
        var prompt = Next(game);
        Require(prompt is { IsPrivate: true, SkillPrompt.SkillId: Jianbai } && prompt.PlayerSeat == seat &&
            prompt.Choices.Count == suits.Length && prompt.Choices.Select(c => c.Parameters["suit"])
                .ToHashSet().SetEquals(suits.Select(s => s.ToString())) &&
            game.CreateSnapshot((seat + 1) % 4).PendingDecision is null,
            "Only the owner can see and choose the suits still present after the committed card's cost.");
    }
}
