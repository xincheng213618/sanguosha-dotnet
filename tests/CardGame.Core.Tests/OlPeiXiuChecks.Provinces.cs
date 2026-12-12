using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlPeiXiuChecks
{
    internal static void Yuzhou()
    {
        var stock = Stock();
        Array.Fill(stock, new("standard:dodge", Suit.Heart, 2));
        int slash = Hand(Opening(stock, seed: 15).Game, 0)[0];
        stock[slash - 1] = new("standard:slash", Suit.Heart, 5);
        var (game, registry) = Opening(stock, seed: 15);
        Play(game, 0, slash, 1);
        Require(Next(game).Kind == DecisionKind.RespondDodge, "The beneficiary may take the hit.");
        Answer(game, c => c.Cards.Count == 0);
        if (Next(game).SkillPrompt?.SkillId == Jinlan) Skip(game);
        Pass(game, 0);
        Next(game);
        Answer(game, c => c.Parameters["map-skill"] == "ol:map-yuzhou");
        Require(Next(game) is { ValidTargetSeats: [1] }, "Only a wounded player with lower HP can recover.");
        var declined = Cold(game, registry);
        Answer(declined, c => c.Targets.Count == 0);
        AtPlay(declined, 1);
        Require(!Holder(declined).IsChained && declined.State.Players[1].Hp == 3, "Declining spends no chain cost.");
        Answer(game, c => c.Targets.SequenceEqual([1]));
        AtPlay(game, 1);
        Require(Holder(game).IsChained && game.State.Players[1].Hp == 4 &&
            game.Events.Select(e => e.Payload).Where(e => e is ProgramChainedStateSetEvent or RecoveryAppliedEvent)
                .ToArray() is [ProgramChainedStateSetEvent, RecoveryAppliedEvent],
            "Yuzhou chains the owner before healing the beneficiary.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void Yongzhou()
    {
        var (game, registry) = ToReward(13, "", 5);
        Answer(game, c => c.Parameters["map-skill"] == "ol:map-yongzhou");
        Next(game);
        var hand = Hand(game, 0);
        var top = Pile(game).Take(2).ToArray();
        var declined = Cold(game, registry);
        Answer(declined, c => c.Parameters["program-action"] == "map-exchange-pass");
        AtPlay(declined, 1);
        Require(Hand(declined, 0).SequenceEqual(hand), "Declining Yongzhou leaves the original hand.");
        Answer(game, c => c.Parameters["program-action"] == "map-exchange-draw");
        var prompt = Next(game);
        Require(prompt is { IsPrivate: true, PlayerSeat: 0 } && hand.Length == 5 &&
            Hand(game, 0).SequenceEqual(hand.Concat(top)) && prompt.Choices.All(c => c.Cards.Count == 1),
            "The full draw precedes the mandatory payment, including newly drawn cards.");
        Answer(game, c => c.Cards.SequenceEqual([hand[0]]));
        game = Cold(game, registry);
        Require(!P(game)!.ValidCardIds.Contains(hand[0]) && Hand(game, 0).Length == 7,
            "The partial selection is private and no payment is committed yet.");
        Answer(game, c => c.Cards.SequenceEqual([top[1]]));
        Require(Next(game).Choices is [{ Cards.Count: 0 }], "Only confirmation remains at the hand limit.");
        Answer(game, _ => true);
        AtPlay(game, 1);
        Require(Hand(game, 0).SequenceEqual(hand.Skip(1).Append(top[0])) &&
            game.Events.Any(e => e.Payload is NativeLogicalDiscardInvocationRecordedEvent
                { ExecutorSeat: 0, ActualCount: 2, HandCount: 2 }),
            "Yongzhou pays one batch and never draws a second time.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        (game, _) = ToReward(13, "", 2);
        Answer(game, c => c.Parameters["map-skill"] == "ol:map-yongzhou");
        Next(game);
        Answer(game, c => c.Parameters["program-action"] == "map-exchange-draw");
        AtPlay(game, 1);
        Require(Hand(game, 0).Length == 4, "Below the limit there is no discard prompt.");
    }

    internal static void Zangke()
    {
        var stock = Stock();
        var probe = WithMapSkills(stock, 3, "zangke").Game;
        var hand = Hand(probe, 1);
        stock[hand[0] - 1] = new("standard:slash", Suit.Spade, 5);
        var (game, registry) = WithMapSkills(stock, 3, "zangke");
        Pass(game, 0);
        AtPlay(game, 1);
        Play(game, 1, hand[0], 0);
        Require(Next(game).Kind == DecisionKind.RespondDodge, "Only actual damage can trigger Zangke.");
        Answer(game, c => c.Cards.Count == 0);
        Require(Next(game).SkillPrompt?.SkillId == "ol:map-zangke", "The damaged owner can discard both cards.");
        Activate(game);
        Next(game);
        var own = Hand(game, 0)[0];
        Answer(game, c => c.Cards.SequenceEqual([own]));
        Require(Next(game) is { PlayerSeat: 0, TargetSeat: 1, ValidCardIds.Count: 0 } && Hand(game, 0).Contains(own),
            "The damage source is frozen and only its anonymous hand slots can be seen.");
        game = Cold(game, registry);
        Answer(game, c => c.Parameters["slot-index"] == "0");
        AtPlay(game, 1);
        Require(Hand(game, 1).SequenceEqual([hand[2]]) && !Hand(game, 0).Contains(own) &&
            game.Events.Any(e => e.Payload is NativeLogicalDiscardInvocationRecordedEvent
                { InitiatorSeat: 0, ExecutorSeat: 0, ActualCount: 2, HandCount: 2 }),
            "Zangke discards from the owner and damage source together.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void Fuling()
    {
        var stock = Stock();
        var probe = WithMapSkills(stock, 3, "fuling").Game;
        var hand = Hand(probe, 0);
        var user = Hand(probe, 1);
        foreach (var id in hand.Take(2)) stock[id - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[user[0] - 1] = new("standard:dismantlement", Suit.Spade, 3);
        stock[user[1] - 1] = new("standard:snatch", Suit.Spade, 4);
        var (game, registry) = WithMapSkills(stock, 3, "fuling");
        Play(game, 0, hand[0]);
        Pass(game, 0);
        AtPlay(game, 1);
        Require(game.GetLegalActions(1).All(a => a.CardId != user[0] || a.TargetCardId != hand[0]),
            "Fuling must prevent discarding an equipped weapon.");
        Play(game, 1, user[0], 0);
        var discard = Next(game);
        Require(discard is { Kind: DecisionKind.SelectTargetCard, PlayerSeat: 1, Choices.Count: 2 } &&
            discard.Choices.All(c => c.Cards.Count == 0), "The two anonymous slots cannot reveal which card is protected.");
        var protectedSlot = Cold(game, registry);
        Answer(protectedSlot, c => c.Parameters["slot-index"] == "0");
        AtPlay(protectedSlot, 1);
        Require(Hand(protectedSlot, 0).SequenceEqual(hand.Skip(1)), "A protected hand card stays with its owner.");
        Answer(game, c => c.Parameters["slot-index"] == "1");
        AtPlay(game, 1);
        Require(Hand(game, 0).SequenceEqual([hand[1]]), "Only the ordinary hand card can be discarded.");
        var snatch = game.GetLegalActions(1).First(a => a.CardId == user[1] && a.TargetCardId == hand[0]);
        Accept(game, new PlayCardCommand(1, user[1], snatch.TargetSeats, game.Revision, P(game)!.PromptId,
            snatch.PlayedCardKind, snatch.TargetCardId));
        AtPlay(game, 1);
        Require(Hand(game, 1).Contains(hand[0]), "Fuling does not prevent taking equipment.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void Zhuti()
    {
        var stock = Stock();
        var ids = Hand(WithMapSkills(stock, 5, "zhuti").Game, 1);
        stock[ids[0] - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[ids[1] - 1] = new("standard:slash", Suit.Spade, 8);
        stock[ids[2] - 1] = new("standard:alcohol", Suit.Spade, 9);
        stock[ids[3] - 1] = new("standard:fire_slash", Suit.Heart, 4);
        stock[ids[4] - 1] = new("standard:thunder_slash", Suit.Club, 5);
        var (game, registry) = WithMapSkills(stock, 5, "zhuti");
        Pass(game, 0);
        AtPlay(game, 1);
        Play(game, 1, ids[0]);
        AtPlay(game, 1);
        int hp = game.State.Players[0].Hp;
        Hit(ids[1]);
        Require(game.State.Players[0].Hp == hp - 1, "A normal hit does not consume Zhuti.");
        Play(game, 1, ids[2]);
        AtPlay(game, 1);
        game = Cold(game, registry);
        Hit(ids[3]);
        Require(game.State.Players[0].Hp == hp + 1 &&
            game.Events.Count(e => e.Payload is DamageAppliedEvent) == 1 &&
            game.Events.Count(e => e.Payload is RecoveryAppliedEvent) == 1,
            $"A two-point elemental hit should heal two. Got HP {game.State.Players[0].Hp}, expected {hp + 1}.");
        Hit(ids[4]);
        Require(game.State.Players[0].Hp == hp && game.Events.Count(e => e.Payload is DamageAppliedEvent) == 2,
            "The second elemental hit that turn causes damage normally.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        void Hit(int slash)
        {
            Play(game, 1, slash, 0);
            Require(Next(game).Kind == DecisionKind.RespondDodge, "The defender may decline Dodge.");
            Answer(game, c => c.Cards.Count == 0);
            AtPlay(game, 1);
        }
    }

    internal static void Ningzhou()
    {
        var stock = Stock();
        var ids = Hand(WithMapSkills(stock, 3, "ningzhou").Game, 0);
        stock[ids[0] - 1] = new("standard:slash", Suit.Spade, 9);
        stock[ids[1] - 1] = new("standard:duel", Suit.Club, 6);
        var (game, registry) = WithMapSkills(stock, 3, "ningzhou");
        Play(game, 0, ids[0], 1);
        if (Next(game).Kind == DecisionKind.RespondDodge) Answer(game, c => c.Cards.Count == 1);
        AtPlay(game, 0);
        Require(game.State.Players[1].Hp == 3, "A Dodge cannot cancel the Ningzhou Slash.");
        game = Cold(game, registry);
        Play(game, 0, ids[1], 2);
        if (Next(game).Kind == DecisionKind.RespondSlash) Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, 0);
        Require(game.State.Players[2].Hp == 3 && !game.Events.Any(e => e.Payload is DamageAppliedEvent),
            "Both Slash and Duel cause HP loss without a damage event.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }
}
