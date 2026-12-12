using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class ShanLiuHongChecks
{
    private static void GrantTo(GameEngine game, int recipient)
    {
        Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: Shenchong },
            "Shenchong opens in Liu Hong's Preparation.");
        Activate(game);
        var target = Next(game);
        Require(target.PlayerSeat == 0 &&
            target.Choices.SelectMany(c => c.Targets).Distinct().Order().SequenceEqual([1, 2, 3]),
            "Shenchong permits any other living character but the issuer.");
        Answer(game, c => c.Targets.SequenceEqual([recipient]));
        Require(Next(game).SkillPrompt?.SkillId == Chaozheng, "The grant completes before the Play opening.");
        Require(game.Events.Select(e => e.Payload).OfType<SkillsAcquiredEvent>().Any(e =>
            e.SourceSkillId == Shenchong && e.PlayerSeat == recipient && e.SkillIds.Order().SequenceEqual(new[] { Feiyang, Bahu }.Order())),
            "The selected seat gains the two actual skills together.");
    }

    internal static void ShenchongGrant()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 64).ToArray();
        var (game, registry) = Opening(stock);
        GrantTo(game, 1);
        game = Cold(game, registry);
        Skip(game);
        var before = Hand(game, 1).Length;
        for (var seat = 0; seat < 4; seat++)
        {
            while (Next(game).SkillPrompt?.SkillId == Julian) Skip(game);
            AtPlay(game, seat);
            if (seat == 1)
                Require(Hand(game, 1).Length == before + 1,
                    "Bahu's first Preparation draw survives a restored grant and a skipped Julian.");
            Accept(game, new EndPlayPhaseCommand(seat, game.Revision, Next(game).PromptId));
        }
        Require(Next(game).SkillPrompt?.SkillId == Chaozheng,
            "The next Preparation cannot offer the already spent Shenchong.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void ShenchongDeath()
    {
        string[] seats = [Hero, "fixture:shan-1", "classic:lu-bu", "fixture:shan-3"];
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 84).ToArray();
        var (probe, _) = Opening(stock, hand: 6, seats: seats, hp: 7, role: Role.Rebel);
        var duels = Hand(probe, 1).Take(probe.CreateSnapshot(0).Players[0].Hp).ToArray();
        foreach (var id in duels) stock[id - 1] = new("standard:duel", Suit.Spade, 1);
        var (game, registry) = Opening(stock, hand: 6, seats: seats, hp: 7, role: Role.Rebel);
        GrantTo(game, 2);
        Skip(game);
        AtPlay(game, 0);
        Accept(game, new EndPlayPhaseCommand(0, game.Revision, Next(game).PromptId));
        AtPlay(game, 1);
        var recipientHand = Hand(game, 2);
        var unspent = Hand(game, 1).Except(duels).ToArray();
        Require(unspent.Length > 0, "The killer must still hold cards beyond the lethal Duels.");
        foreach (var id in duels)
        {
            AtPlay(game, 1);
            if (id == duels[^1]) game = Cold(game, registry);
            Play(game, 1, id, 0);
            if (Next(game).Kind == DecisionKind.RespondSlash) Answer(game, c => c.Cards.Count == 0);
        }
        AtPlay(game, 1);
        Require(!game.CreateSnapshot(0).Players[0].IsAlive && Hand(game, 2).SequenceEqual(recipientHand) &&
            game.Events.Select(e => e.Payload).OfType<CharacterSkillsLostEvent>().Any(e =>
                e.Seat == 2 && e.SourceSeat == 0 && e.SkillIds.Contains("classic:wushuang") &&
                e.SkillIds.Contains(Feiyang) && e.SkillIds.Contains(Bahu)),
            "The original recipient loses innate and granted skills but keeps his hand.");
        Require(Hand(game, 1).Length == 0 && unspent.All(id => game.CardMovements.Any(m =>
            m.CardId == id && m.From == CardLocation.Hand(1) && m.To == CardLocation.DiscardPile &&
            m.Reason == new CardMoveReason("skill-program.shan:shenchong.discard"))),
            "The separate killer discards all his remaining hand, including any kill reward.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }
}
