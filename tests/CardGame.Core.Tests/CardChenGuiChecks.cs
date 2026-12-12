using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class CardChenGuiChecks
{
    private const string Hero = "card:chen-gui", Skill = "card:yingtu", Mode = "identity:classic-chen-gui";
    private const int Owner = 1, Previous = 0, NextSeat = 2, Remote = 3;
    private static readonly string[] Seats = ["fixture:cg-previous", Hero, "fixture:cg-next", "fixture:cg-remote"];

    internal static void Rules()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:draw_two", Suit.Heart, 6), 72).ToArray();
        var (probe, _) = Open(stock);
        var weapon = Hand(probe, Owner)[0];
        var previous = Hand(probe, Previous);
        stock[weapon - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[previous[2] - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[previous[3] - 1] = new("standard:renwang_shield", Suit.Club, 2);
        var (game, registry) = Open(stock);
        Require(registry.Generals[Hero].SkillIds.SequenceEqual([Skill, "card:congshi"]),
            "Chen Gui has Yingtu and locked Congshi in the original order.");

        var own = Hand(game, Owner).Length;
        Play(game, Previous, previous[0]);
        Offer(game);
        Require(Hand(game, Previous).Length == previous.Length + 1, "The entire two-card gain precedes the offer.");
        var skip = Cold(game, registry);
        Skip(skip);
        var afterPass = Next(skip);
        var draws = skip.CardMovements.Where(m => m.To == CardLocation.Hand(Previous)).TakeLast(2).ToArray();
        Require(afterPass is { Kind: DecisionKind.PlayCard, PlayerSeat: Previous },
            $"One offer for one gain, saw {afterPass.SkillPrompt?.SkillId} {afterPass.Kind}/{afterPass.PlayerSeat} " +
            $"{afterPass.Prompt}, movement batches {draws[0].BatchId}, {draws[1].BatchId}.");
        Play(skip, Previous, previous[1]);
        Offer(skip);
        Skip(skip);
        AtPlay(skip, Previous);

        Take(game, Previous);
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([weapon]));
        AtPlay(game, Previous);
        Require(game.Events.Any(e => e.Payload is CardUseDeclaredEvent { SourceSeat: NextSeat } u && u.CardId == weapon) &&
            game.Events.Any(e => e.Payload is EquipmentChangedEvent { PlayerSeat: NextSeat } w && w.CardId == weapon) &&
            !Hand(game, NextSeat).Contains(weapon) && Hand(game, Owner).Length == own + 1,
            "The next neighbor uses the gift as equipment. Congshi draws once at the actual completion.");
        Play(game, Previous, DrawTwo(game, Previous));
        AtPlay(game, Previous);
        Require(Hand(game, Owner).Length == own + 1, "Further gains cannot repeat Yingtu this turn.");

        ReplayFourViews(game, registry);

        Play(skip, Previous, previous[2]);
        AtPlay(skip, Previous);
        Require(Hand(skip, Owner).Length == own + 1, "Taking the equipment lead qualifies.");
        var lower = Cold(skip, registry);
        End(skip, Previous);
        var tied = Hand(skip, Owner).Length;
        Play(skip, Owner, weapon);
        AtPlay(skip, Owner);
        Require(Hand(skip, Owner).Length == tied, "Tying the equipment leader qualifies.");
        Play(lower, Previous, previous[3]);
        AtPlay(lower, Previous);
        End(lower, Previous);
        var before = Hand(lower, Owner).Length;
        Play(lower, Owner, weapon);
        AtPlay(lower, Owner);
        Require(Hand(lower, Owner).Length == before - 1, "Equipping below the leader does not draw.");

        End(game, Previous);
        End(game, Owner);
        var held = Hand(game, Previous).Length;
        Play(game, NextSeat, Hand(game, NextSeat)[0]);
        Offer(game);
        Take(game, NextSeat);
        var gift = DrawTwo(game, Owner);
        Answer(game, c => c.Cards.SequenceEqual([gift]));
        AtPlay(game, NextSeat);
        Require(Hand(game, Previous).Length == held + 1 && Hand(game, Previous).Contains(gift) &&
            !game.CreateSnapshot(Remote).Players[Previous].Hand.Any(c => c.Id == gift) &&
            !game.Events.Any(e => e.Payload is CardUseDeclaredEvent use && use.CardId == gift),
            "In the reverse direction the previous neighbor retains the private non-equipment gift.");
        End(game, NextSeat);
        Play(game, Remote, Hand(game, Remote)[0]);
        AtPlay(game, Remote);
        ReplayFourViews(game, registry);
    }

    private static int DrawTwo(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat].Hand
        .First(card => card.Kind == CardKind.DrawTwo).Id;

    private static void Offer(GameEngine game)
    {
        var prompt = Next(game);
        Require(prompt.PlayerSeat == Owner && prompt.SkillPrompt?.SkillId == Skill,
            $"Expected Yingtu after the adjacent gain, received {prompt.Kind} for {prompt.PlayerSeat}, {prompt.Prompt}.");
    }

    private static void Take(GameEngine game, int gainer)
    {
        var before = Hand(game, Owner).Length;
        Activate(game);
        var prompt = Next(game);
        Require(prompt.PlayerSeat == Owner && prompt.Choices.Count(c => c.Cards.Count == 0) == Hand(game, gainer).Length &&
            !game.Submit(new AnswerPromptCommand(gainer, prompt.PromptId, prompt.Choices[0].Id, game.Revision)).Accepted,
            "Only Chen Gui can choose the adjacent gainer's hidden hand slot.");
        Answer(game, c => c.Cards.Count == 0);
        Require(Next(game).PlayerSeat == Owner && Hand(game, Owner).Length == before + 1,
            "Acquisition completes before the owner chooses a card to give.");
    }

    private static void End(GameEngine game, int seat)
    {
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, Next(game).PromptId));
        AtPlay(game, seat + 1);
    }

    private static (GameEngine, ContentRegistry) Open(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = Previous, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } select)
            Accept(game, new SelectGeneralCommand(select.PlayerSeat, Seats[select.PlayerSeat], game.Revision, select.PromptId));
        AtPlay(game, Previous);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-chen-gui", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            foreach (var id in Seats.Where(id => id != Hero))
                builder.AddGeneral(new(id, id, "", "standard:none", "qun", 9));
            const string deck = "fixture:cg-deck";
            builder.AddDeck(new(deck, "陈珪牌堆", 4, 2, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "陈珪", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Seats));
        }
    }
}
