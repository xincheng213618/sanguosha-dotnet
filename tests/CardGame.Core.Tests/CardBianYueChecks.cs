using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class CardBianYueChecks
{
    private const string Hero = "card:bian-yue", Mode = "identity:classic-bian-yue";
    private const string Bizu = "card:bizu", Wuxie = "card:wuxie";
    private const int Owner = 1, Peer = 2;
    private static readonly string[] Seats = ["fixture:by-lord", Hero, "fixture:by-peer", "fixture:by-other"];

    internal static void Rules()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:slash", Suit.Club, 7), 64).ToArray();
        var (probe, _) = Open(stock);
        var equips = Hand(probe, Owner).Append(Pile(probe)[0]).ToArray();
        foreach (var id in equips) stock[id - 1] = new("standard:crossbow", Suit.Club, 1);
        var peer = Hand(probe, Peer);
        stock[peer[0] - 1] = new("standard:duel", Suit.Spade, 1);
        stock[peer[1] - 1] = new("standard:dodge", Suit.Heart, 2);
        stock[peer[2] - 1] = new("standard:dodge", Suit.Heart, 3);
        var (game, registry) = Open(stock);
        Require(registry.Generals[Hero].SkillIds.SequenceEqual([Bizu, Wuxie]), "Bian Yue has the classic skill pair.");
        Play(game, 0, Hand(game, 0)[0], Owner);
        if (Next(game).Kind == DecisionKind.RespondDodge) Answer(game, c => c.Cards.Count == 0);
        EndPlay(game, 0);
        AtPlay(game, Owner);
        var hp = game.State.Players[Owner].Hp;
        Require(hp == 2, "The owner starts wounded.");
        Share(game, [Owner]);
        Equip(game, equips.Take(3));
        var four = Enumerable.Range(0, 4).Where(s => Hand(game, s).Length == 4).ToArray();
        Require(four.Contains(Peer) && four.Contains(Owner), "The second group has multiple recipients.");
        Share(game, four);
        Require(game.State.Players[Owner].Hp == hp, "Overlapping groups are distinct.");
        Equip(game, equips.Skip(3));
        game = Cold(game, registry);
        Share(game, [Owner]);
        Require(game.State.Players[Owner].Hp == hp + 1 && !game.GetLegalActions(Owner).Any(a => a.ProgramSkillId == Bizu) &&
            !game.Submit(Use(game)).Accepted, "A repeated non-adjacent set heals once and locks the rest of the turn.");

        EndPlay(game, Owner);
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Wuxie }, "Only her own turn end offers Wuxie.");
        var mine = Hand(game, Owner);
        var theirs = Hand(game, Peer);
        var skip = Cold(game, registry);
        Skip(skip);
        AtPlay(skip, Peer);
        Require(Hand(skip, Owner).SequenceEqual(mine), "Declining leaves the hands intact.");
        foreach (var seat in new[] { Peer, 3, 0 }) EndPlay(skip, seat);
        AtPlay(skip, Owner);
        Require(skip.GetLegalActions(Owner).Any(a => a.ProgramSkillId == Bizu), "Turn cleanup removes the restriction.");
        ReplayFourViews(skip, registry);

        Activate(game);
        Require(Next(game).Choices.SelectMany(c => c.Targets).ToHashSet().SetEquals([0, Peer, 3]),
            "The owner cannot exchange hands with herself.");
        Answer(game, c => c.Targets.SequenceEqual([Peer]));
        var damage = theirs.Except([peer[1], peer[2]]).Reverse().ToArray();
        var order = Next(game);
        Require(order.IsPrivate && order.PlayerSeat == Owner && order.Choices.SelectMany(c => c.Cards).ToHashSet().SetEquals(damage) &&
            Hand(game, Peer).Order().SequenceEqual(mine.Order()) && Hand(game, Owner).Order().SequenceEqual(theirs.Order()),
            "Both hands exchange first. Only the owner's new damage cards may be ordered.");
        Require(game.CreateSnapshot(3).PendingDecision?.Choices.All(c => c.Cards.Count == 0) != false,
            "Uninvolved players cannot see the order.");
        Answer(game, c => c.Cards.SequenceEqual([damage[0]]));
        Require(Next(game).Choices.Count == 2, "The private prompt excludes an already ordered card.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([damage[1]]));
        AtPlay(game, Peer);
        Require(Hand(game, Owner).ToHashSet().SetEquals([peer[1], peer[2]]) && mine.All(Hand(game, Peer).Contains) &&
            Pile(game).Reverse().Take(damage.Length).SequenceEqual(damage),
            "Slash and Duel go to the chosen bottom slots. Dodge stays and the counterpart keeps every received card.");
        ReplayFourViews(game, registry);

        EmptyExchange(false);
        EmptyExchange(true);
    }

    private static void EmptyExchange(bool oneDamageCard)
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:crossbow", Suit.Club, 1), 40).ToArray();
        var (probe, _) = Open(stock);
        int[] received = Hand(probe, Peer);
        if (oneDamageCard) stock[received[0] - 1] = new("standard:slash", Suit.Spade, 8);
        var (game, registry) = Open(stock);
        EndPlay(game, 0);
        AtPlay(game, Owner);
        Equip(game, Hand(game, Owner));
        EndPlay(game, Owner);
        Require(Next(game).SkillPrompt?.SkillId == Wuxie && Hand(game, Owner).Length == 0,
            "An empty hand can be exchanged.");
        Activate(game);
        Next(game);
        Answer(game, c => c.Targets.SequenceEqual([Peer]));
        AtPlay(game, Peer);
        Require(Hand(game, Owner).ToHashSet().SetEquals(received.Skip(oneDamageCard ? 1 : 0)) &&
            !Hand(game, Peer).Intersect(received).Any() && (!oneDamageCard || Pile(game).Last() == received[0]),
            "Zero or one damage card needs no order prompt.");
        ReplayFourViews(game, registry);
    }

    private static void EndPlay(GameEngine game, int seat)
    {
        AtPlay(game, seat);
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, Next(game).PromptId));
    }

    private static UseProgramSkillCommand Use(GameEngine game) =>
        new(Owner, Bizu, "share", [], [], game.Revision, Next(game).PromptId);

    private static void Share(GameEngine game, int[] group)
    {
        var before = Enumerable.Range(0, 4).Select(s => Hand(game, s).Length).ToArray();
        Accept(game, Use(game));
        AtPlay(game, Owner);
        Require(Enumerable.Range(0, 4).All(s => Hand(game, s).Length == before[s] + (group.Contains(s) ? 1 : 0)),
            $"Freeze before the first draw. Before {string.Join(",", before)}, after {string.Join(",", Enumerable.Range(0,4).Select(s => Hand(game,s).Length))}, expected group {string.Join(",", group)}.");
    }

    private static void Equip(GameEngine game, IEnumerable<int> ids)
    {
        foreach (var id in ids)
        {
            Play(game, Owner, id);
            AtPlay(game, Owner);
        }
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
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } select)
            Accept(game, new SelectGeneralCommand(select.PlayerSeat, Seats[select.PlayerSeat], game.Revision, select.PromptId));
        AtPlay(game, 0);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-bian-yue", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            foreach (var id in Seats.Where(id => id != Hero))
                builder.AddGeneral(new(id, id, "", "standard:none", "wei", 4));
            const string deck = "fixture:bian-yue-deck";
            builder.AddDeck(new(deck, "庇族实牌", 4, 2, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "卞玥", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Seats));
        }
    }
}
