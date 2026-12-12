using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class CardCaiMaoZhangYunChecks
{
    private const string Hero = "card:cai-mao-zhang-yun", Chain = "card:lianzhou", Balance = "card:jinglan";
    private const string Mode = "identity:classic-cai-mao-zhang-yun";
    private const int Owner = 1;
    private static readonly string[] Seats = ["fixture:cmzy-lord", Hero, "fixture:cmzy-peer", "fixture:cmzy-other"];

    internal static void Rules()
    {
        Fire();
        Equal();
        Excess(false);
        Excess(true);
        Rescue();
    }

    private static void Fire()
    {
        var (game, registry, slash) = Prepare(0, 0);
        var chain = Next(game);
        Require(chain.Choices.Count == 4 && chain.Choices.SelectMany(c => c.Targets).ToHashSet().SetEquals([2, 3]),
            "Only peers at the owner's current HP can be chained, in every subset.");
        var nobody = Cold(game, registry);
        Answer(nobody, c => c.Targets.Count == 0);
        AtPlay(nobody, Owner);
        Require(Chained(nobody).SequenceEqual([Owner]), "An empty selection still chains the owner.");
        ReplayFourViews(nobody, registry);
        Answer(game, c => c.Targets.SequenceEqual([2, 3]));
        AtPlay(game, Owner);
        Require(Chained(game).SequenceEqual([Owner, 2, 3]), "Multiple peers are chained together.");
        var start = game.Events.Count;
        Play(game, Owner, slash, 0);
        AtPlay(game, Owner);
        var results = game.Events.Skip(start).Select(e => e.Payload).Where(e => e is DamageAppliedEvent or CardsDrawnEvent).ToArray();
        Require(results is [
            DamageAppliedEvent { SourceSeat: Owner, TargetSeat: 0, SourceLess: false, Amount: 1 },
            DamageAppliedEvent { TargetSeat: Owner, Nature: DamageNature.Fire, SourceLess: true, Amount: 1 },
            DamageAppliedEvent { TargetSeat: 2, Nature: DamageNature.Fire, SourceLess: true, Amount: 1 },
            DamageAppliedEvent { TargetSeat: 3, Nature: DamageNature.Fire, SourceLess: true, Amount: 1 },
            CardsDrawnEvent { PlayerSeat: Owner, Count: 5 }] && Hand(game, Owner).Length == 8 && Chained(game).Length == 0,
            "Only the original Slash has a source. The whole fire chain resolves before a single five-card draw.");
        ReplayFourViews(game, registry);
    }

    private static void Equal()
    {
        var (game, registry, slash) = Prepare(1, 1);
        Require(Next(game).Choices.SelectMany(c => c.Targets).ToHashSet().SetEquals([0]),
            "Lianzhou compares current HP even when maximum HP differs.");
        Answer(game, c => c.Targets.Count == 0);
        AtPlay(game, Owner);
        var equipment = Hand(game, Owner).First(id => id != slash);
        Play(game, Owner, equipment);
        AtPlay(game, Owner);
        Play(game, Owner, slash, 0);
        var discard = Next(game);
        Require(discard is { PlayerSeat: Owner, IsPrivate: true, SkillPrompt.SkillId: Balance } &&
            discard.ValidCardIds.ToHashSet().SetEquals(Hand(game, Owner).Append(equipment)) &&
            game.State.Players[Owner].Hp == 3 && game.CreateSnapshot(2).PendingDecision is null,
            "With three cards at three HP, the owner may discard equipment as well as a hand card.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([equipment]));
        AtPlay(game, Owner);
        Require(game.State.Players[Owner].Hp == 4 && Hand(game, Owner).Length == 3 &&
            game.CardMovements.Any(m => m.CardId == equipment && m.From.Zone == CardZoneKind.Equipment && m.To == CardLocation.DiscardPile),
            "The discard precedes healing. The changed hand-to-HP comparison cannot cause another branch.");
        ReplayFourViews(game, registry);
    }

    private static void Excess(bool shortHand)
    {
        var (game, registry, slash) = Prepare(shortHand ? 0 : 3, shortHand ? 2 : 0);
        Answer(game, c => c.Targets.Count == 0);
        AtPlay(game, Owner);
        var equipment = Hand(game, Owner).First(id => id != slash);
        if (!shortHand)
        {
            Play(game, Owner, equipment);
            AtPlay(game, Owner);
        }
        Play(game, Owner, slash, 0);
        var prompt = Next(game);
        var hand = Hand(game, Owner);
        var cost = hand.Take(4).ToArray();
        Require(prompt.SkillPrompt?.SkillId == Balance && prompt.ValidCardIds.ToHashSet().SetEquals(hand) &&
            cost.Length == (shortHand ? 3 : 4), "Only hand cards are eligible for the four-card discard.");
        foreach (var id in cost)
        {
            Require(Next(game).Choices.All(c => c.Cards.Count == 1), "The compulsory discard cannot stop early.");
            Answer(game, c => c.Cards.SequenceEqual([id]));
            if (id == cost[0]) game = Cold(game, registry);
        }
        AtPlay(game, Owner);
        Require(Hand(game, Owner).ToHashSet().SetEquals(hand.Except(cost)) &&
            game.CardMovements.Where(m => cost.Contains(m.CardId) && m.To == CardLocation.DiscardPile)
                .Select(m => m.BatchId).Distinct().Count() == 1 &&
            game.State.Players[Owner].Hp == (shortHand ? 2 : 4),
            "Discard four or the entire smaller hand in one batch, with no new comparison after payment.");
        ReplayFourViews(game, registry);
    }

    private static void Rescue()
    {
        var (game, registry, slash) = Prepare(0, 3);
        Answer(game, c => c.Targets.Count == 0);
        AtPlay(game, Owner);
        foreach (var id in Hand(game, Owner).Where(id => id != slash))
        {
            Play(game, Owner, id);
            AtPlay(game, Owner);
        }
        Play(game, Owner, slash, 0);
        Require(Next(game) is { Kind: DecisionKind.RescueDying, PlayerSeat: 2 } &&
            Hand(game, Owner).Length == 0 && game.State.Players[Owner].Hp == 0,
            "Lethal fire suspends the draw until the dying window returns.");
        var unrescued = Cold(game, registry);
        var start = unrescued.Events.Count;
        Answer(unrescued, c => c.Parameters.GetValueOrDefault("response") is "pass" or "let-die");
        AtPlay(unrescued, 2);
        var after = unrescued.Events.Skip(start).Select(e => e.Payload).ToArray();
        Require(!unrescued.State.Players[Owner].IsAlive &&
            after.OfType<PlayerDiedEvent>().Single() is { VictimSeat: Owner, KillerSeat: null } &&
            !after.OfType<CardsDrawnEvent>().Any(e => e.PlayerSeat == Owner),
            "A fatal sourceless attempt has no killer and cannot award the dead owner the five cards.");
        ReplayFourViews(unrescued, registry);

        game = Cold(game, registry);
        Answer(game, c => c.Parameters.GetValueOrDefault("response") == "peach");
        AtPlay(game, Owner);
        Require(game.State.Players[Owner].Hp == 1 && Hand(game, Owner).Length == 5,
            "A rescued source resumes once at the original draw.");
        ReplayFourViews(game, registry);
    }

    private static int[] Chained(GameEngine game) => Enumerable.Range(0, 4)
        .Where(seat => game.CreateSnapshot(0).Players[seat].IsChained).ToArray();

    private static (GameEngine, ContentRegistry, int) Prepare(int draw, int wounds)
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:crossbow", Suit.Club, 1), 48).ToArray();
        var (probe, _) = Open(stock, draw);
        var slash = Hand(probe, Owner)[0];
        stock[slash - 1] = new("standard:slash", Suit.Spade, 7);
        var duels = Hand(probe, 0).Take(wounds).ToArray();
        foreach (var id in duels) stock[id - 1] = new("standard:duel", Suit.Spade, 1);
        if (wounds == 3) stock[Hand(probe, 2)[0] - 1] = new("standard:peach", Suit.Heart, 2);
        var (game, registry) = Open(stock, draw);
        Require(registry.Generals[Hero] is { FactionId: "wei", BaseHp: 4 } hero && hero.SkillIds.SequenceEqual([Chain, Balance]),
            "One four-HP Wei general has both classic skills in order.");
        foreach (var id in duels)
        {
            Play(game, 0, id, Owner);
            Require(Next(game).Kind == DecisionKind.RespondSlash, "The owner can decline the Duel.");
            Answer(game, c => c.Cards.Count == 0);
            AtPlay(game, 0);
        }
        Accept(game, new EndPlayPhaseCommand(0, game.Revision, Next(game).PromptId));
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Chain } &&
            Chained(game).SequenceEqual([Owner]) && Hand(game, Owner).Length == 4,
            "The owner is chained before choosing peers and before the normal draw.");
        return (game, registry, slash);
    }

    private static (GameEngine, ContentRegistry) Open(ContentDeckPhysicalCard[] stock, int draw)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, draw));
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

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, int draw) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-cai-mao-zhang-yun", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            // Classic Lord setup adds one to both HP values. Begin at three out of five.
            builder.AddGeneral(new(Seats[0], Seats[0], "", "standard:none", "wei", 4) { InitialHp = 2 });
            foreach (var id in Seats.Skip(2))
                builder.AddGeneral(new(id, id, "", "standard:none", "wei", 4));
            const string deck = "fixture:cmzy-deck";
            builder.AddDeck(new(deck, "惊澜实牌", 4, draw, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "蔡瑁张允", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Seats));
        }
    }
}
