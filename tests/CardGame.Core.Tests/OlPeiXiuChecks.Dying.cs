using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlPeiXiuChecks
{
    private const string Xuantu = "ol:map-xuantu";

    internal static void Dying()
    {
        XuantuSelf();
        XuantuOther(false);
        XuantuOther(true);
    }

    private static void XuantuSelf()
    {
        var stock = Stock();
        var (probe, _) = WithMapSkills(stock, 6, "xuantu");
        foreach (int id in Hand(probe, 0)) stock[id - 1] = new("standard:peach", Suit.Heart, 6);
        var attacks = Hand(probe, 1);
        foreach (int id in attacks) stock[id - 1] = new("standard:duel", Suit.Club, 1);
        var next = Hand(probe, 2)[0];
        stock[next - 1] = new("standard:duel", Suit.Club, 1);
        stock[Hand(probe, 2)[1] - 1] = new("standard:peach", Suit.Heart, 6);
        var (game, registry) = WithMapSkills(stock, 6, "xuantu");
        Pass(game, 0);
        AtPlay(game, 1);
        var lethal = game.State.Players[0].Hp - 1;
        Require(lethal > 0 && lethal + 1 < attacks.Length, $"Need two lethal Duels for starting HP {lethal + 1}.");
        for (int i = 0; i < lethal; i++)
        {
            Play(game, 1, attacks[i], 0);
            AtPlay(game, 1);
            Require(game.State.Players[0].Hp == lethal - i && !Hand(game, 0).Contains(attacks[i]),
                $"Nonlethal Duel {attacks[i]} should leave {lethal - i} HP without a claim. {XuantuState(game)}");
        }

        for (int i = lethal; i <= lethal + 1; i++)
        {
            Play(game, 1, attacks[i], 0);
            Require(Next(game) is { Kind: DecisionKind.RescueDying, PlayerSeat: 0 } &&
                Hand(game, 0).Contains(attacks[lethal]) && !Hand(game, 0).Contains(attacks[lethal + 1]),
                $"Only the first lethal Duel {attacks[lethal]} should be claimed after {attacks[i]}. {XuantuState(game)}");
            game = Cold(game, registry);
            Answer(game, c => c.Parameters.GetValueOrDefault("response") == "peach");
            AtPlay(game, 1);
        }
        Pass(game, 1);
        AtPlay(game, 2);
        Play(game, 2, next, 0);
        Require(Next(game).Kind == DecisionKind.RescueDying && Hand(game, 0).Contains(next) &&
            game.Events.Count(e => e.Payload is ProgramDamageCardsClaimedEvent { SkillId: Xuantu, OwnerSeat: 0 }) == 2,
            $"A new turn allows a new claim on {next}. {XuantuState(game)}");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void XuantuOther(bool hpLoss)
    {
        var stock = Stock();
        string[] skills = hpLoss ? ["xuantu", "ningzhou"] : ["xuantu"];
        var (probe, _) = WithMapSkills(stock, 4, skills);
        var cards = Hand(probe, 0);
        foreach (int id in cards) stock[id - 1] = new("standard:duel", Suit.Club, 1);
        if (!hpLoss) stock[cards[^1] - 1] = new("standard:barbarian_assault", Suit.Spade, 7);
        var peach = Hand(probe, 1)[0];
        stock[peach - 1] = new("standard:peach", Suit.Heart, 6);
        var (game, registry) = WithMapSkills(stock, 4, skills);
        foreach (int id in cards[..^1])
        {
            Play(game, 0, id, 1);
            AtPlay(game, 0);
        }
        Play(game, 0, cards[^1], hpLoss ? 1 : null);
        Require(Next(game) is { Kind: DecisionKind.RescueDying, PlayerSeat: 1 } &&
            Hand(game, 0).Contains(cards[^1]) == !hpLoss &&
            game.Events.Count(e => e.Payload is ProgramBindingResolvedEvent
                { SkillId: Xuantu, Activated: true }) == (hpLoss ? 0 : 1),
            $"Another player's dying claims {cards[^1]} only for damage. HP loss = {hpLoss}. {XuantuState(game)}");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([peach]));
        AtPlay(game, 0);
        Require(game.State.Players[1].Hp == 1 &&
            game.CardMovements.Count(m => m.CardId == cards[^1] && m.From == CardLocation.Processing) == 1 &&
            (hpLoss || game.State.Players[2].Hp == 3 && game.State.Players[3].Hp == 3 &&
                Hand(game, 0).Contains(cards[^1])),
            $"The group use must continue after claiming {cards[^1]} only once. HP loss = {hpLoss}. {XuantuState(game)}");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static string XuantuState(GameEngine game) =>
        $"HP [{string.Join(",", game.State.Players.Select(p => p.Hp))}], hand [{string.Join(",", Hand(game, 0))}], " +
        $"decision {P(game)?.Kind} for {P(game)?.PlayerSeat}, " +
        $"claims {game.Events.Count(e => e.Payload is ProgramDamageCardsClaimedEvent { SkillId: Xuantu })}.";
}
