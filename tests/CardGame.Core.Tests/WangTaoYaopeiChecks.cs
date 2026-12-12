using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class WangTaoYaopeiChecks
{
    private const string Hero = "card:wang-tao", Huguan = "card:huguan", Yaopei = "card:yaopei";
    private const string Deck = "fixture:yaopei-deck", Mode = "identity:classic-yaopei";
    private const int Actor = 0, Owner = 1;
    private static readonly string[] Generals = ["fixture:yaopei-actor", Hero, "fixture:yaopei-next", "fixture:yaopei-last"];

    internal static void PaysAnAbsentSuitAndHandlesAnEmptyDiscardPhase()
    {
        var stock = Enumerable.Range(0, 40)
            .Select(i => new ContentDeckPhysicalCard("standard:slash", Suit.Spade, i % 13 + 1)).ToArray();
        var (probe, _) = Start(stock);
        var redSlash = Hand(probe, Actor)[0];
        var heart = Hand(probe, Owner)[0];
        stock[redSlash - 1] = new("standard:slash", Suit.Heart, 7);

        var (blocked, _) = Start(stock);
        OpenHuguan(blocked, redSlash);
        EndWithDeclaration(blocked, "heart");
        ExpectNextTurn(blocked, "No Yaopei prompt when every owned card matches the actual discard suit.");

        stock[heart - 1] = new("standard:slash", Suit.Heart, 9);
        var (game, registry) = Start(stock);
        Require(registry.Generals[Hero] is { BaseHp: 3, FactionId: "shu" } general &&
            general.SkillIds.SequenceEqual([Huguan, Yaopei]), "Wang Tao uses the shared Huguan and her own Yaopei.");
        OpenHuguan(game, redSlash);
        var skipped = Cold(game, registry);
        Skip(skipped);
        EndAndDiscard(skipped, empty: false);
        ExpectNextTurn(skipped, "Declining Huguan cannot qualify Yaopei, even with a payable suit.");

        var empty = Cold(game, registry);
        EndWithDeclaration(game, "heart");
        Resolve(game, registry, [heart], heart, recoverSelf: true);

        EndWithDeclaration(empty, "spade");
        var all = Hand(empty, Owner);
        Resolve(empty, registry, all, all.First(id => id != heart), recoverSelf: false);
    }

    private static void OpenHuguan(GameEngine game, int redSlash)
    {
        var action = game.GetLegalActions(Actor).Single(a => a.CardId == redSlash && a.TargetSeats.SequenceEqual([Owner]));
        Accept(game, new PlayCardCommand(Actor, redSlash, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Huguan },
            "The first red Slash in the other player's Play phase offers Huguan.");
    }

    private static void EndWithDeclaration(GameEngine game, string suit)
    {
        Activate(game);
        Choose(game, suit);
        EndAndDiscard(game, empty: suit == "spade");
    }

    private static void EndAndDiscard(GameEngine game, bool empty)
    {
        if (Next(game).Kind == DecisionKind.RespondDodge)
            Answer(game, c => c.Cards.Count == 0);
        Require(Next(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: Actor } && View(game, Owner).Hp == 2,
            "The real Slash wounds Wang Tao before the other player's discard phase.");
        Accept(game, new EndPlayPhaseCommand(Actor, game.Revision, P(game)!.PromptId));
        if (!empty)
        {
            var discard = Next(game);
            Require(discard is { PlayerSeat: Actor, Kind: DecisionKind.DiscardCards, RequiredCardCount: > 0 },
                "Unprotected spades require a real hand-limit discard.");
            Accept(game, new DiscardCardsCommand(Actor, discard.ValidCardIds.Take(discard.RequiredCardCount).ToArray(),
                discard.PromptId, game.Revision));
        }
        Next(game);
        Require(game.CardMovements.Any(m => m.Reason == CardMoveReasons.HandLimitDiscard) == !empty,
            "Declaring spades removes the entire discard obligation without skipping the phase.");
    }

    private static void Resolve(GameEngine game, ContentRegistry registry, int[] payable, int paid, bool recoverSelf)
    {
        Require(P(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Yaopei },
            "The owner's declaration qualifies Yaopei even when no card was discarded.");
        Activate(game);
        var payment = Next(game);
        Require(payment is { PlayerSeat: Owner, IsPrivate: true, SkillPrompt.SkillId: Yaopei } &&
            payment.ValidCardIds.Order().SequenceEqual(payable.Order()) &&
            payment.Choices.Select(c => c.Cards.Single()).Order().SequenceEqual(payable.Order()) &&
            Enumerable.Range(0, 4).Where(seat => seat != Owner).All(seat => game.CreateSnapshot(seat).PendingDecision is null),
            "The private payment includes only suits absent from the actual discard phase.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([paid]));
        var choice = Next(game);
        Require(choice.PlayerSeat == Owner && choice.Choices.Count == 2 &&
            game.CardMovements.Count(m => m.CardId == paid && m.From == CardLocation.Hand(Owner) &&
                m.To == CardLocation.DiscardPile) == 1,
            "The selected card reaches the discard pile once before the benefit decision.");
        game = Cold(game, registry);
        int healed = recoverSelf ? Owner : Actor, drawing = recoverSelf ? Actor : Owner;
        var hp = View(game, healed).Hp;
        var before = Hand(game, drawing).Length;
        var unchanged = Hand(game, healed);
        Choose(game, recoverSelf ? "recover-self" : "recover-other");
        ExpectNextTurn(game, "Yaopei resumes the next actual turn.");
        Require(View(game, healed).Hp == hp + 1 && Hand(game, drawing).Length == before + 2 &&
            Hand(game, healed).SequenceEqual(unchanged) && !Hand(game, Owner).Contains(paid),
            "Only the chosen player recovers and only the other draws two, with no duplicated payment.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void Choose(GameEngine game, string id)
    {
        Next(game);
        Answer(game, c => c.Parameters.GetValueOrDefault("option-id") == id);
    }

    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }
    private static void ExpectNextTurn(GameEngine game, string reason) =>
        Require(Next(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner }, reason);
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static int[] Hand(GameEngine game, int seat) => View(game, seat).Hand.Select(c => c.Id).ToArray();
    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var copy = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, copy);
        return copy;
    }
    private static void AssertSame(GameEngine game, GameEngine copy) => Require(
        game.CardMovements.SequenceEqual(copy.CardMovements) &&
        JsonSerializer.Serialize(game.ResolutionStack) == JsonSerializer.Serialize(copy.ResolutionStack) &&
        Enumerable.Range(0, 4).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(copy.CreateSnapshot(seat))),
        "Cold restoration and replay preserve all four seat views, pending frames and exact card movements.");

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 47, PlayerCount = 4, HumanSeat = Actor,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = true, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } setup)
            Accept(game, new SelectGeneralCommand(setup.PlayerSeat, Generals[setup.PlayerSeat], game.Revision, setup.PromptId));
        Settle(game);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-wang-tao-yaopei", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, "card:wang-yue", Hero);
            builder.AddGeneral(new(Generals[Actor], "弃牌角色", "", "standard:none", "qun", 4) { InitialHp = 2 });
            foreach (var peer in Generals.Skip(2))
                builder.AddGeneral(new(peer, "同桌", "", "standard:none", "wei", 4));
            builder.AddDeck(new(Deck, "摇佩固定牌堆", 5, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "摇佩回归场景", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
