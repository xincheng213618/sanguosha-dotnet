using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class WuBanPreventionChecks
{
    private const string Mode = "identity:classic-youzhan-prevention";
    private const int WuBan = 0, DengZhi = 1;
    private static readonly string[] Generals = ["card:wu-ban", "ol:deng-zhi", "fixture:prevention-two", "fixture:prevention-three"];

    internal static void Run()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 40).ToArray();
        var (probe, _) = StartGame(stock);
        var hand = probe.CreateSnapshot(WuBan).Players[WuBan].Hand.Select(c => c.Id).ToArray();
        stock[hand[0] - 1] = new("standard:dismantlement", Suit.Spade, 3);
        foreach (var id in new[] { hand[1], hand[2], hand[4] })
            stock[id - 1] = new("standard:duel", Suit.Club, 1);
        stock[hand[3] - 1] = new("standard:peach_garden", Suit.Heart, 7);

        var (game, registry) = StartGame(stock);
        Play(game, hand[0]);
        Reach(game, p => p is { Kind: DecisionKind.SelectTargetCard, TargetSeat: DengZhi });
        Answer(game, c => c.Parameters.GetValueOrDefault("slot-index") == "0");
        Settle(game);
        Require(game.CreateSnapshot(DengZhi).Players[DengZhi].HandCount == 4,
            "Dismantlement creates a single actual card loss for Deng Zhi.");

        Duel(game, hand[1]);
        Reach(game, p => p is { PlayerSeat: DengZhi, SkillPrompt.SkillId: "ol:xiuhao" });
        Require(game.ResolutionStack.OfType<BeforeDamageProgramWindowFrame>().Single().Amount == 2,
            "The pending Xiuhao decision sees Duel's original damage plus Youzhan.");
        game = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Activate(game);
        Settle(game);
        Require(Facts<ProgramDamagePreventedEvent>(game).Single() is { SkillId: "ol:xiuhao", TargetSeat: DengZhi, Amount: 2 } &&
            !Facts<DamageAppliedEvent>(game).Any() && game.CreateSnapshot(DengZhi).Players[DengZhi].Hp == 3,
            "Xiuhao prevents the full modified hit and no damage is applied.");

        game = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Duel(game, hand[2]);
        Settle(game);
        Require(Facts<DamageAppliedEvent>(game).Single() is { TargetSeat: DengZhi, Amount: 2, RemainingHp: 1 },
            "The first unprevented Duel still receives the same bonus after cold recovery.");

        // Keep the real three-HP general alive for one more hit without another card loss.
        Play(game, hand[3], target: null);
        Settle(game);
        Duel(game, hand[4]);
        Settle(game);
        Require(Facts<DamageAppliedEvent>(game).Select(e => e.Amount).SequenceEqual([2, 1]) &&
            Facts<ProgramCardDamageModifiedEvent>(game).Count(e => e.Source.SkillId == "card:youzhan" && e.TargetSeat == DengZhi) == 2 &&
            game.CreateSnapshot(DengZhi).Players[DengZhi] is { Hp: 1, HandCount: 4 },
            "Only the prevented attempt and the first actual hit receive Youzhan. The third Duel has ordinary damage.");
        ReplayFourViews(game, registry);
    }

    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(e => e.Payload).OfType<T>();
    private static void Play(GameEngine game, int id, int? target = DengZhi)
    {
        var action = game.GetLegalActions(WuBan).Single(a => a.CardId == id &&
            (target is null || a.TargetSeats.SequenceEqual([target.Value])));
        Accept(game, new PlayCardCommand(WuBan, id, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
    }

    private static void Duel(GameEngine game, int id)
    {
        Play(game, id);
        Reach(game, _ => true);
        if (P(game) is { Kind: DecisionKind.RespondSlash, PlayerSeat: DengZhi })
            Answer(game, c => c.Cards.Count == 0);
    }

    private static (GameEngine, ContentRegistry) StartGame(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = WuBan, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } p)
        {
            Accept(game, new SelectGeneralCommand(p.PlayerSeat, Generals[p.PlayerSeat], game.Revision, p.PromptId));
            Reach(game, _ => true);
        }
        Settle(game);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-wu-ban-prevention", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Generals[WuBan], Generals[DengZhi]);
            foreach (var peer in Generals.Skip(2))
                builder.AddGeneral(new(peer, peer, "", "standard:none", "qun", 4));
            const string deck = "fixture:youzhan-prevention";
            builder.AddDeck(new(deck, "诱战防止伤害", 5, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "诱战与修好", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
