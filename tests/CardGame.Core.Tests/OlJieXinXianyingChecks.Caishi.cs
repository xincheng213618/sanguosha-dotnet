using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlJieXinXianyingChecks
{
    private static int Invocations(GameEngine game) =>
        game.Events.Count(e => e.Payload is ProgramBindingResolvedEvent { SkillId: Caishi, Activated: true });

    private static void RecoveryMenu(GameEngine game)
    {
        var pending = Next(game);
        Require(pending is { PlayerSeat: 0, SkillPrompt.SkillId: Caishi } &&
            pending.Choices.Any(c => c.Targets.Count == 0) &&
            pending.Choices.SelectMany(c => c.Targets).SequenceEqual([1]),
            $"Only the wounded seat or decline should be available. Got {pending.Kind} {pending.Prompt}.");
    }

    internal static void Categories()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, 5);
        int[] hand = Hand(probe, 0);
        stock[hand[0] - 1] = new("standard:offensive_horse", Suit.Spade, 5);
        stock[hand[1] - 1] = new("standard:crossbow", Suit.Heart, 1);
        stock[hand[2] - 1] = new("standard:iron_chain", Suit.Club, 10);
        stock[hand[3] - 1] = new("standard:fire_slash", Suit.Heart, 8);
        stock[hand[4] - 1] = new("standard:defensive_horse", Suit.Club, 5);
        var (game, registry) = Opening(stock, 5);
        var hp = Owner(game).Hp;
        Require(registry.Generals[Hero] is { FactionId: "wei", BaseHp: 3, Gender: GeneralGender.Female } general &&
            general.SkillIds.SequenceEqual([Caishi, Zhongjian]), "The two skills have the OL order.");
        Play(game, 0, hand[0]);
        AtPlay(game, 0);
        Require(Owner(game).HandLimit == hp + 1, "First equipment grants a bonus even without any wounded players.");
        Play(game, 0, hand[1]);
        AtPlay(game, 0);
        Require(Owner(game).HandLimit == hp + 1, "A different equipment slot is still equipment.");
        Play(game, 0, hand[2], 1);
        AtPlay(game, 0);
        Require(Owner(game).HandLimit == hp + 2, "A trick has its own first use.");
        Play(game, 0, hand[3], 1);
        Require(Next(game).Kind == DecisionKind.RespondDodge && Owner(game).HandLimit == hp + 2,
            "Caishi waits for completion of the basic card.");
        Answer(game, c => c.Cards.Count == 1);
        AtPlay(game, 0);
        Require(Owner(game).HandLimit == hp + 3 && Invocations(game) == 3, "Three categories give three bonuses.");
        game = Cold(game, registry);
        NextRound(game);
        Require(Owner(game).HandLimit == hp, "The next round clears all bonuses.");
        Play(game, 0, hand[4]);
        AtPlay(game, 0);
        Require(Owner(game).HandLimit == hp + 1 && Invocations(game) == 4, "Equipment qualifies again after rollover.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void Healing()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock);
        var hand = Hand(probe, 0);
        var other = Hand(probe, 1);
        var highest = Owner(probe).Hp + 1;
        stock[hand[0] - 1] = new("standard:offensive_horse", Suit.Spade, 5);
        stock[hand[1] - 1] = new("standard:iron_chain", Suit.Club, 9);
        stock[other[0] - 1] = new("standard:slash", Suit.Spade, 6);
        var (game, registry) = Opening(stock, otherHp: highest, wounded: true);
        Play(game, 0, hand[0]);
        RecoveryMenu(game);
        Require(Owner(game).HandLimit == highest, "A tie after the granted point suffices.");
        game = Cold(game, registry);
        Answer(game, c => c.Targets.SequenceEqual([1]));
        AtPlay(game, 0);
        Require(game.CreateSnapshot(0).Players[1].Hp == highest && Owner(game).HandLimit == highest,
            "Healing suppresses the ability, not the existing hand-limit point.");
        Play(game, 0, hand[1], 1);
        AtPlay(game, 0);
        Require(Owner(game).HandLimit == highest && Invocations(game) == 1, "No second category bonus during suppression.");
        Pass(game, 0);
        AtPlay(game, 1);
        Play(game, 1, other[0], 0);
        Require(Next(game).Kind == DecisionKind.RespondDodge, "Another turn in the same round starts a response use.");
        Answer(game, c => c.Cards.Count == 1);
        AtPlay(game, 1);
        Require(Invocations(game) == 2, "Suppression ends with that turn, not that round.");
        Cold(game, registry);
    }

    internal static void Refusal()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock);
        var hand = Hand(probe, 0);
        var highest = Owner(probe).Hp + 2;
        stock[hand[0] - 1] = new("standard:crossbow", Suit.Diamond, 1);
        stock[hand[1] - 1] = new("standard:iron_chain", Suit.Club, 9);
        stock[hand[2] - 1] = new("standard:slash", Suit.Heart, 8);
        var (game, registry) = Opening(stock, otherHp: highest, wounded: true);
        Play(game, 0, hand[0]);
        AtPlay(game, 0);
        Require(Owner(game).HandLimit == highest - 1, "A lower limit grants its point but cannot heal.");
        Play(game, 0, hand[1], 1);
        RecoveryMenu(game);
        Answer(game, c => c.Targets.Count == 0);
        AtPlay(game, 0);
        Require(game.CreateSnapshot(0).Players[1].Hp == highest - 1, "Decline leaves the wound intact.");
        Play(game, 0, hand[2], 1);
        Require(Next(game).Kind == DecisionKind.RespondDodge, "Slash can be dodged.");
        Answer(game, c => c.Cards.Count == 1);
        RecoveryMenu(game);
        Answer(game, c => c.Targets.SequenceEqual([1]));
        AtPlay(game, 0);
        Require(game.CreateSnapshot(0).Players[1].Hp == highest && Owner(game).HandLimit == highest + 1,
            "Declining does not suppress the next category.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void Responses()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, 3);
        var hand = Hand(probe, 0);
        var other = Hand(probe, 1);
        stock[hand[0] - 1] = new("standard:slash", Suit.Spade, 9);
        stock[other[0] - 1] = new("standard:duel", Suit.Club, 1);
        stock[other[1] - 1] = new("standard:slash", Suit.Heart, 8);
        var (game, registry) = Opening(stock, 3);
        Pass(game, 0);
        AtPlay(game, 1);
        Play(game, 1, other[0], 0);
        Require(Next(game) is { PlayerSeat: 0, Kind: DecisionKind.RespondSlash }, "Play a Slash for Duel.");
        Answer(game, c => c.Cards.SequenceEqual([hand[0]]));
        Require(Next(game) is { PlayerSeat: 1, Kind: DecisionKind.RespondSlash }, "The opponent concedes the Duel.");
        Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, 1);
        Require(Invocations(game) == 0, "Playing out a Slash spends no category.");
        Play(game, 1, other[1], 0);
        Require(Next(game) is { PlayerSeat: 0, Kind: DecisionKind.RespondDodge }, "Dodge is a genuine use.");
        Answer(game, c => c.Cards.SequenceEqual([hand[1]]));
        RecoveryMenu(game);
        game = Cold(game, registry);
        Answer(game, c => c.Targets.SequenceEqual([1]));
        AtPlay(game, 1);
        Require(Invocations(game) == 1 && game.CreateSnapshot(0).Players[1].Hp == 3,
            "The first basic use can heal during another seat's turn.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }
}
