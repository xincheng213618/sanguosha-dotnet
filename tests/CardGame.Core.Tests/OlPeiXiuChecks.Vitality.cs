using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlPeiXiuChecks
{
    internal static void Vitality()
    {
        const string juting = "ol:map-juting", ailao = "ol:map-ailao", fanyang = "ol:map-fanyang";
        var (game, registry) = ToReward(2, "↓→");
        Answer(game, c => c.Parameters["map-skill"] == juting);
        Require(Next(game) is { SkillPrompt.SkillId: juting, ValidTargetSeats: [0] }, "Juting offers only the holder.");
        var hp = game.State.Players[0].Hp;
        var hand = Hand(game, 0);
        var skip = Cold(game, registry);
        Answer(skip, c => c.Targets.Count == 0);
        AtPlay(skip, 1);
        Require(skip.State.Players[0].Hp == hp && Hand(skip, 0).SequenceEqual(hand),
            "Declining Juting neither costs HP nor draws.");
        Answer(game, c => c.Targets.SequenceEqual([0]));
        AtPlay(game, 1);
        Require(game.State.Players[0].Hp == hp - 1 && Hand(game, 0).Length == hand.Length + 3 &&
            game.Events.Count(e => e.Payload is ProgramSkillHpLostEvent { TargetSeat: 0, Amount: 1 }) == 1 &&
            !game.Events.Any(e => e.Payload is DamageAppliedEvent), "Juting loses one HP before drawing three cards.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        (game, registry) = ToReward(2, "↓");
        Answer(game, c => c.Parameters["map-skill"] == ailao);
        Require(Next(game) is { SkillPrompt.SkillId: ailao, ValidTargetSeats.Count: 4 }, "Ailao includes its holder.");
        hp = game.State.Players[2].Hp;
        hand = Hand(game, 2);
        Answer(game, c => c.Targets.SequenceEqual([2]));
        var first = Next(game);
        Require(first is { PlayerSeat: 2, IsPrivate: true } && first.ValidCardIds.ToHashSet().SetEquals(hand) &&
            new[] { 0, 1, 3 }.All(viewer => game.CreateSnapshot(viewer).PendingDecision is null) &&
            !game.Submit(new AnswerPromptCommand(0, first.PromptId, first.Choices[0].Id, game.Revision)).Accepted,
            "Only the chosen payer can see or answer Ailao.");
        var before = game.CardMovements.Count;
        Answer(game, c => c.Cards.SequenceEqual([hand[0]]));
        Require(Next(game).ValidCardIds.ToHashSet().SetEquals(hand.Skip(1)) && game.CardMovements.Count == before,
            "One reserved card cannot be spent twice or moved early.");
        var loss = Cold(game, registry);
        Answer(loss, c => c.Cards.Count == 0);
        AtPlay(loss, 1);
        Require(loss.State.Players[2].Hp == hp - 1 && Hand(loss, 2).SequenceEqual(hand) &&
            !loss.Events.Any(e => e.Payload is DamageAppliedEvent), "Choosing HP loss releases the draft.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([hand[1]]));
        AtPlay(game, 1);
        Require(game.State.Players[2].Hp == hp && Hand(game, 2).SequenceEqual(hand.Skip(2)) &&
            game.CardMovements.Skip(before).Count(m => m.From == CardLocation.Hand(2) &&
                m.To == CardLocation.DiscardPile) == 2, "Ailao pays two distinct cards together.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        (game, registry) = ToReward(2, "↓", 1);
        Answer(game, c => c.Parameters["map-skill"] == ailao);
        Next(game);
        Answer(game, c => c.Targets.SequenceEqual([3]));
        Require(Next(game) is { PlayerSeat: 3, ValidCardIds.Count: 0, Choices.Count: 1 },
            "A single legal card cannot pay Ailao.");
        hp = game.State.Players[3].Hp;
        Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, 1);
        Require(game.State.Players[3].Hp == hp - 1 && Hand(game, 3).Length == 1, "An unpaid Ailao loses one HP.");

        (game, registry) = ToReward(1, "→");
        Answer(game, c => c.Parameters["map-skill"] == fanyang);
        var targets = Next(game);
        Require(targets.SkillPrompt?.SkillId == fanyang && targets.ValidTargetSeats.ToHashSet().SetEquals([1, 3]),
            "Fanyang excludes both the holder and the opposite seat at range one.");
        game = Cold(game, registry);
        Answer(game, c => c.Targets.SequenceEqual([3]));
        AtPlay(game, 1);
        Require(game.Events.Count(e => e.Payload is DamageAppliedEvent
            { SourceSeat: 0, TargetSeat: 3, Amount: 1, Nature: DamageNature.Normal }) == 1 &&
            !game.Events.Any(e => e.Payload is ProgramSkillHpLostEvent), "Fanyang deals sourced normal damage.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
        JutingRescue();
    }

    private static void JutingRescue()
    {
        var stock = Stock();
        Array.Fill(stock, new("standard:peach", Suit.Heart, 6));
        var probe = Opening(stock, seed: 2).Game;
        var ids = Hand(probe, 0);
        var slash = Hand(probe, 1)[0];
        stock[ids[0] - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[ids[1] - 1] = new("standard:crossbow", Suit.Spade, 1);
        stock[ids[2] - 1] = new("standard:duel", Suit.Heart, 1);
        stock[slash - 1] = new("standard:slash", Suit.Heart, 7);
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, 4, 0, true));
        var game = Start(registry, 2, Wounded);
        // The lord receives one bonus HP on top of the fixture's initial one.
        Play(game, 0, ids[2], 1);
        Require(Next(game) is { Kind: DecisionKind.RespondSlash, PlayerSeat: 1 }, "Seat one can win the Duel.");
        Answer(game, c => c.Cards.SequenceEqual([slash]));
        if (Next(game).Kind == DecisionKind.RespondSlash) Answer(game, c => c.Cards.Count == 0);
        if (Next(game).SkillPrompt?.SkillId == Jinlan) Skip(game);
        AtPlay(game, 0);
        Require(game.State.Players[0].Hp == 1, "The Duel leaves the holder at exactly one HP.");
        foreach (var card in ids.Take(2))
        {
            Play(game, 0, card);
            Require(Next(game).SkillPrompt?.SkillId == Jinlan, "A road towards Juting is open.");
            Activate(game);
            AtPlay(game, 0);
        }
        Pass(game, 0);
        Require(Next(game).SkillPrompt?.SkillId == Maozhu, "The wounded holder reached Juting.");
        Answer(game, c => c.Parameters["map-skill"] == "ol:map-juting");
        Next(game);
        var start = game.CardMovements.Count;
        int Draws() => game.CardMovements.Skip(start).Count(m => m.From == CardLocation.DrawPile &&
            m.To == CardLocation.Hand(0));
        Answer(game, c => c.Targets.SequenceEqual([0]));
        var rescue = Next(game);
        Require(rescue.Kind == DecisionKind.RescueDying && game.State.Players[0].Hp == 0 && Draws() == 0,
            $"Expected rescue before Juting draws. Got {rescue.Kind}, HP {game.State.Players[0].Hp}, draws {Draws()}.");
        game = Cold(game, registry);
        Answer(game, c => c.Parameters.GetValueOrDefault("response") == "peach");
        if (Next(game).SkillPrompt?.SkillId == Jinlan) Skip(game);
        AtPlay(game, 1);
        Require(game.State.Players[0].Hp == 1 && Draws() == 3, "A rescued Juting holder draws exactly once.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }
}
