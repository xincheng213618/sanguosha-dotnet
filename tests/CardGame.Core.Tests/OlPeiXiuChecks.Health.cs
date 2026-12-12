using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class OlPeiXiuChecks
{
    internal static void Health()
    {
        const string youzhou = "ol:map-youzhou", shouchun = "ol:map-shouchun",
            yangzhou = "ol:map-yangzhou", fengyi = "ol:map-fengyi";

        static void Grant(GameEngine game, string skill)
        {
            Pass(game, 0);
            Require(Next(game).SkillPrompt?.SkillId == Maozhu, "Choose the reward on the actual turn-end window.");
            Answer(game, choice => choice.Parameters.GetValueOrDefault("map-skill") == skill);
        }

        static (GameEngine, ContentRegistry) Visit(int seed, params Suit[] steps)
        {
            var stock = Stock();
            Array.Fill(stock, new("standard:dodge", Suit.Heart, 2));
            var ids = Hand(Opening(stock, seed: seed).Game, 0);
            for (var i = 0; i < steps.Length; i++)
                stock[ids[i] - 1] = new("standard:crossbow", steps[i], 1);
            var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, 4, 0, true));
            var game = Start(registry, seed, Wounded);
            foreach (var id in ids.Take(steps.Length))
            {
                Play(game, 0, id);
                Require(Next(game).SkillPrompt?.SkillId == Jinlan, "A suited use opens an eligible slide.");
                Activate(game);
                AtPlay(game, 0);
            }
            return (game, registry);
        }

        var (game, registry) = Opening(Stock(), seed: 1);
        var owner = game.State.Players[0];
        var maximum = owner.MaxHp;
        var hp = owner.Hp;
        Grant(game, youzhou);
        AtPlay(game, 1);
        Require(game.State.Players[0].MaxHp == maximum + 1 && game.State.Players[0].Hp == hp &&
            game.Events.Count(e => e.Payload is MaximumHpChangedEvent { PlayerSeat: 0, Delta: 1, SkillId: youzhou }) == 1,
            "Youzhou raises only the maximum, with no follow-up confirmation or healing.");
        Cold(game, registry);

        // Yangzhou 14 -> 9 -> 8 lights Shouchun. Its immediate healing has
        // already resolved before the owner separately grants the city skill.
        (game, registry) = Visit(12, Suit.Diamond, Suit.Heart);
        maximum = game.State.Players[1].MaxHp;
        hp = game.State.Players[1].Hp;
        Grant(game, shouchun);
        Require(Next(game) is { SkillPrompt.SkillId: shouchun, PlayerSeat: 0 } shou &&
            shou.ValidTargetSeats.Order().SequenceEqual([0, 1, 2, 3]),
            "Shouchun offers every living recipient, including the owner and healthy seats.");
        var declined = Cold(game, registry);
        Answer(declined, c => c.Targets.Count == 0);
        AtPlay(declined, 1);
        Require(!declined.Events.Any(e => e.Payload is MaximumHpChangedEvent { SkillId: shouchun }),
            "Declining leaves every maximum unchanged.");
        Answer(game, c => c.Targets.SequenceEqual([1]));
        AtPlay(game, 1);
        Require(game.State.Players[1].MaxHp == maximum + 1 && game.State.Players[1].Hp == hp &&
            game.Events.Count(e => e.Payload is MaximumHpChangedEvent { PlayerSeat: 1, Delta: 1, SkillId: shouchun }) == 1,
            "Shouchun changes the chosen other player's maximum once.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        (game, registry) = Visit(13, Suit.Spade, Suit.Diamond, Suit.Spade);
        hp = game.State.Players[0].Hp;
        Grant(game, fengyi);
        Require(Next(game) is { SkillPrompt.SkillId: fengyi, ValidTargetSeats: [0] },
            "Fengyi offers only the wounded skill holder.");
        game = Cold(game, registry);
        Answer(game, c => c.Targets.SequenceEqual([0]));
        AtPlay(game, 1);
        Require(game.State.Players[0].Hp == hp + 1, "Fengyi recovers exactly one HP.");

        var stock = Stock();
        Array.Fill(stock, new("standard:dodge", Suit.Heart, 2));
        var slash = Hand(Opening(stock, seed: 12).Game, 0)[0];
        stock[slash - 1] = new("standard:slash", Suit.Club, 3);
        registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, 4, 0, true));
        game = Start(registry, 12, Wounded);
        hp = game.State.Players[0].Hp;
        Play(game, 0, slash, 1);
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 1 }, "The future recipient can pass.");
        Answer(game, c => c.Cards.Count == 0);
        if (Next(game).SkillPrompt?.SkillId == Jinlan) Skip(game);
        Grant(game, yangzhou);
        Require(Next(game) is { SkillPrompt.SkillId: yangzhou, ValidTargetSeats: [1] },
            "Yangzhou excludes the wounded owner and unwounded other seats.");
        Answer(game, c => c.Targets.SequenceEqual([1]));
        AtPlay(game, 1);
        Require(game.State.Players[0].Hp == hp && game.State.Players[1].Hp == game.State.Players[1].MaxHp &&
            game.Events.Count(e => e.Payload is RecoveryAppliedEvent { SourceSeat: 0, TargetSeat: 1, Amount: 1 }) == 1,
            "Yangzhou issues one native recovery for the chosen other seat.");
        Cold(game, registry);
    }
}
