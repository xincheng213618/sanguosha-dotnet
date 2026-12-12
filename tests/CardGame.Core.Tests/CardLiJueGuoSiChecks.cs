using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class CardLiJueGuoSiChecks
{
    private const string Hero = "card:li-jue-guo-si", Skill = "card:xiongsuan", Mode = "identity:classic-xiongsuan";
    private static readonly string[] Seats = [Hero, "fixture:xs-neighbor", "fixture:xs-victim", "fixture:xs-rescuer"];

    internal static void Rules()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 48).ToArray();
        var (probe, _) = Open(stock);
        var equipment = Hand(probe, 0)[0];
        stock[equipment - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[Hand(probe, 3)[0] - 1] = new("standard:peach", Suit.Heart, 3);
        var (game, registry) = Open(stock);
        Play(game, 0, equipment);
        AtPlay(game, 0);
        var hand = Hand(game, 0);
        var hp = game.State.Players[0].Hp;
        var start = game.Events.Count;
        Require(game.State.Players[2].Hp == 1, "The chosen victim starts at one HP.");
        Require(!game.Submit(Use(game, equipment, 1)).Accepted &&
            !game.Submit(Use(game, Hand(game, 1)[0], 1)).Accepted &&
            !game.Submit(Use(game, hand[0], 1, 2)).Accepted && game.Events.Count == start,
            "Only one of the owner's hand cards and exactly one living target are legal.");

        var self = Cold(game, registry);
        Accept(self, Use(self, hand[0], 0));
        AtPlay(self, 0);
        VerifyPayment(self, hand, hp);
        Require(Effects(self, start) is [DamageAppliedEvent { SourceSeat: 0, TargetSeat: 0, Amount: 1 },
            CardsDrawnEvent { PlayerSeat: 0, Count: 3 }], "Self damage does not incur a second HP payment.");
        ReplayFourViews(self, registry);

        Accept(game, Use(game, hand[0], 2));
        var pending = Next(game);
        Require(pending is { Kind: DecisionKind.RescueDying, PlayerSeat: 3 } &&
            Hand(game, 0).Length == hand.Length - 1 && game.State.Players[0].Hp == hp &&
            game.State.Players[2].Hp == 0, $"Expected rescue before the draw. Got {pending.Kind} seat {pending.PlayerSeat}, " +
            $"hand {hand.Length}->{Hand(game, 0).Length}, HP {hp}->{game.State.Players[0].Hp}, target {game.State.Players[2].Hp}.");
        var unrescued = Cold(game, registry);
        Answer(unrescued, c => c.Parameters.GetValueOrDefault("response") is "pass" or "let-die");
        AtPlay(unrescued, 0);
        Require(!unrescued.State.Players[2].IsAlive && unrescued.State.Players[0].Hp == hp - 1 &&
            Effects(unrescued, start) is [.., CardsDrawnEvent { PlayerSeat: 0, Count: 3 },
                ProgramSkillHpLostEvent { SkillId: Skill, TargetSeat: 0, Amount: 1 }],
            "Losing the selected target during damage cannot waive the user's HP loss.");
        ReplayFourViews(unrescued, registry);

        Answer(game, c => c.Parameters.GetValueOrDefault("response") == "peach");
        AtPlay(game, 0);
        VerifyPayment(game, hand, hp);
        Require(game.State.Players[2].Hp == 1 && Effects(game, start) is [
            DamageAppliedEvent { SourceSeat: 0, TargetSeat: 2, Amount: 1 },
            CardsDrawnEvent { PlayerSeat: 0, Count: 3 },
            ProgramSkillHpLostEvent { SkillId: Skill, TargetSeat: 0, Amount: 1 }],
            "After rescue the original activation draws three and loses HP without another damage event.");
        for (var seat = 0; seat < 4; seat++)
        {
            AtPlay(game, seat);
            Accept(game, new EndPlayPhaseCommand(seat, game.Revision, Next(game).PromptId));
        }
        AtPlay(game, 0);
        Accept(game, Use(game, Hand(game, 0)[0], 1));
        AtPlay(game, 0);
        Require(game.State.Players[0].Hp == hp - 2 && game.State.Players[1].Hp == 3,
            "The next Play phase grants a new activation.");
        ReplayFourViews(game, registry);
    }

    private static IGameEvent[] Effects(GameEngine game, int start) => game.Events.Skip(start).Select(e => e.Payload)
        .Where(e => e is DamageAppliedEvent or CardsDrawnEvent or ProgramSkillHpLostEvent).ToArray();

    private static UseProgramSkillCommand Use(GameEngine game, int card, params int[] targets) =>
        new(0, Skill, "strike", [card], targets, game.Revision, Next(game).PromptId);

    private static void VerifyPayment(GameEngine game, int[] hand, int hp)
    {
        Require(game.State.Players[0].Hp == hp - 1 && Hand(game, 0).Length == hand.Length + 2 &&
            game.CardMovements.Count(m => m.CardId == hand[0] && m.From == CardLocation.Hand(0) &&
                m.To == CardLocation.DiscardPile) == 1 &&
            !game.GetLegalActions(0).Any(a => a.ProgramSkillId == Skill) &&
            !game.Submit(Use(game, hand[1], 1)).Accepted, "The activation pays once and spends the entire phase limit.");
    }

    private static (GameEngine, ContentRegistry) Open(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } prompt)
            Accept(game, new SelectGeneralCommand(prompt.PlayerSeat, Seats[prompt.PlayerSeat], game.Revision, prompt.PromptId));
        AtPlay(game, 0);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-xiongsuan", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            foreach (var id in Seats.Skip(1))
                builder.AddGeneral(new(id, id, "", "standard:none", "wei", 4) { InitialHp = id == Seats[2] ? 1 : 4 });
            const string deck = "fixture:xs-deck";
            builder.AddDeck(new(deck, "凶算牌堆", 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "凶算", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Seats));
        }
    }
}
