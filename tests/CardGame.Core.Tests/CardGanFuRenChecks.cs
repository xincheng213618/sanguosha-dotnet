using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class CardGanFuRenChecks
{
    private const string Hero = "card:gan-fu-ren", Shushen = "card:shushen", Shenzhi = "card:shenzhi";
    private const string Mode = "identity:classic-gan-fu-ren";
    private const int Owner = 1, Wounded = 2;
    private static readonly string[] Seats = ["fixture:gan-actor", Hero, "fixture:gan-wounded", "fixture:gan-full"];

    internal static void Rules()
    {
        var (game, registry) = Start();
        Require(registry.Generals[Hero] is { FactionId: "shu", Gender: GeneralGender.Female, BaseHp: 3 } hero &&
            hero.SkillIds.SequenceEqual([Shushen, Shenzhi]), "Gan Furen uses the two classic Shu skills in order.");
        var equal = Cold(game, registry);
        EndFirstTurn(equal);
        AtPlay(equal, Owner);
        Require(Hand(equal, Owner).Length == 3, "Three hand cards at three HP cannot pay for Shenzhi.");

        Play(game, 0, Hand(game, 0)[0], Owner);
        if (Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: Owner })
            Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, 0);
        Require(game.Events.Select(e => e.Payload).OfType<DamageAppliedEvent>().Single() is
            { SourceSeat: 0, TargetSeat: Owner, Amount: 1 }, "A real Slash damages Gan Furen once.");
        EndFirstTurn(game);
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Shenzhi } && Hp(game, Owner) == 2,
            "Three hand cards at two HP offer Shenzhi at preparation.");
        var pass = Cold(game, registry);
        Skip(pass);
        AtPlay(pass, Owner);
        Require(Hand(pass, Owner).Length == 3 && Hp(pass, Owner) == 2, "A declined payment leaves HP and cards unchanged.");

        Activate(game);
        var cards = Hand(game, Owner);
        var cost = Next(game);
        Require(cost.Choices.SelectMany(c => c.Cards).ToHashSet().SetEquals(cards),
            "Only Gan Furen's hand is eligible for the discard.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([cards[0]]));
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Shushen } &&
            Hp(game, Owner) == 3 && Hand(game, Owner).Length == 2 &&
            game.CardMovements.Count(m => m.CardId == cards[0] && m.From == CardLocation.Hand(Owner) &&
                m.To == CardLocation.DiscardPile) == 1, "One real discard and one recovery precede Shushen.");
        var noShare = Cold(game, registry);
        Skip(noShare);
        AtPlay(noShare, Owner);
        Require(Hand(noShare, Owner).Length == 2 && Hp(noShare, Wounded) == 2,
            "Declining Shushen leaves the paid recovery intact.");

        Activate(game);
        Require(Next(game).Choices.SelectMany(c => c.Targets).ToHashSet().SetEquals([0, Wounded, 3]),
            "All other living players, including those at full HP, may share the benefit.");
        var full = Cold(game, registry);
        Answer(full, c => c.Targets.SequenceEqual([3]));
        Require(Next(full).Choices.Select(Option).SequenceEqual(["draw"]), "A full target can only share the draw.");
        Answer(full, c => Option(c) == "draw");
        AtPlay(full, Owner);
        Require(Hand(full, Owner).Length == 3 && Hand(full, 3).Length == 4, "Both players draw exactly once.");

        Answer(game, c => c.Targets.SequenceEqual([Wounded]));
        Require(Next(game).Choices.Select(Option).ToHashSet().SetEquals(["draw", "recover"]),
            "Gan Furen chooses either benefit for a wounded target.");
        game = Cold(game, registry);
        Answer(game, c => Option(c) == "recover");
        AtPlay(game, Owner);
        Require(Hp(game, Wounded) == 3 && Hand(game, Wounded).Length == 3 && Hand(game, Owner).Length == 2,
            "The target's recovery neither draws cards nor triggers Gan Furen's Shushen again.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static string? Option(PromptChoice choice) => choice.Parameters.GetValueOrDefault("option-id");
    private static int Hp(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat].Hp;

    private static void EndFirstTurn(GameEngine game)
    {
        AtPlay(game, 0);
        Accept(game, new EndPlayPhaseCommand(0, game.Revision, Next(game).PromptId));
    }

    private static (GameEngine, ContentRegistry) Start()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } select)
            Accept(game, new SelectGeneralCommand(select.PlayerSeat, Seats[select.PlayerSeat], game.Revision, select.PromptId));
        AtPlay(game, 0);
        return (game, registry);
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-gan-fu-ren", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            builder.AddGeneral(new(Seats[0], "主公", "", "standard:none", "wei", 4));
            builder.AddGeneral(new(Seats[Wounded], "受伤角色", "", "standard:none", "wu", 4) { InitialHp = 2 });
            builder.AddGeneral(new(Seats[3], "满体力角色", "", "standard:none", "qun", 4));
            const string deck = "fixture:gan-deck";
            builder.AddDeck(new(deck, "甘夫人牌堆", 3, 0, [new("standard:slash", 40)]));
            builder.AddMode(new(Mode, "甘夫人", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Seats));
        }
    }
}
