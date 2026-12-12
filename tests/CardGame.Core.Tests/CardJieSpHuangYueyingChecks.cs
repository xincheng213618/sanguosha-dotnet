using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class CardJieSpHuangYueyingChecks
{
    private const string Hero = "card:jie-sp-huang-yueying", Jiqiao = "card:jie-sp-jiqiao",
        Linglong = "card:jie-sp-linglong", Qicai = "boundary:qicai-current", Old = "ol:huang-yueying-sp";
    private const string Mode = "identity:classic-jie-sp-huang-yueying";

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, string[] seats) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-jie-sp-huang-yueying", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero, Old, "boundary:huang-yueying");
            foreach (var other in seats.Skip(1))
                builder.AddGeneral(new(other, other, "", "standard:none", "qun", 4));
            const string deck = "fixture:jie-sp-yueying";
            builder.AddDeck(new(deck, "界SP黄月英实牌", 6, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "界SP黄月英", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: seats));
        }
    }

    private static (GameEngine Game, ContentRegistry Registry) Opening(ContentDeckPhysicalCard[] stock, string hero = Hero)
    {
        string[] seats = [hero, "fixture:yueying-a", "fixture:yueying-b", "fixture:yueying-c"];
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, seats));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, seats[selection.PlayerSeat], game.Revision, selection.PromptId));
        return (game, registry);
    }

    private static void Replay(GameEngine game, ContentRegistry registry) =>
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

    internal static void Rules()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 80).ToArray();
        var probe = Opening(stock).Game;
        var owner = Hand(probe, 0);
        var top = Pile(probe);
        stock[owner[0] - 1] = new("standard:slash", Suit.Spade, 7);
        stock[owner[1] - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[owner[2] - 1] = new("standard:defensive_horse", Suit.Heart, 5);
        stock[owner[3] - 1] = new("standard:jade_seal", Suit.Spade, 1);
        stock[owner[4] - 1] = new("standard:duel", Suit.Spade, 1);
        stock[owner[5] - 1] = new("standard:snatch", Suit.Spade, 3);
        stock[Hand(probe, 1)[0] - 1] = new("standard:slash", Suit.Spade, 8);
        stock[Hand(probe, 2)[0] - 1] = new("standard:nullification", Suit.Club, 12);
        stock[top[0] - 1] = new("standard:duel", Suit.Club, 1);
        stock[top[1] - 1] = new("standard:crossbow", Suit.Club, 1);
        var (game, registry) = Opening(stock);
        Require(registry.Generals[Hero] is { FactionId: "qun", BaseHp: 3, SkillId: Jiqiao } hero &&
            hero.AdditionalSkillIds!.SequenceEqual([Linglong]) && Next(game).SkillPrompt?.SkillId == Jiqiao,
            "The three-HP Qun edition offers Jiqiao before Play.");
        MixedCost(Cold(game, registry), registry, owner, top);
        var old = Opening(stock, Old).Game;
        Activate(old);
        Require(Next(old).Choices.SelectMany(c => c.Cards).ToHashSet().SetEquals(owner[1..4]),
            "The OL edition still accepts only equipment.");
        Skip(game);
        AtPlay(game, 0);
        Slots(game, registry, owner);
        OwnResponse(stock.ToArray(), owner);
    }

    private static void OwnResponse(ContentDeckPhysicalCard[] stock, int[] owner)
    {
        stock[owner[0] - 1] = new("standard:nullification", Suit.Heart, 12);
        var (game, registry) = Opening(stock);
        Skip(game);
        AtPlay(game, 0);
        int before = game.State.Players[1].Hp;
        Play(game, 0, owner[4], 1);
        Require(Next(game) is { Kind: DecisionKind.Nullification, PlayerSeat: 0 },
            "Linglong still allows the user to answer her own Duel.");
        game = Cold(game, registry);
        Answer(game, c => c.Parameters.GetValueOrDefault("response") == "nullification" &&
            c.Cards.SequenceEqual([owner[0]]));
        AtPlay(game, 0);
        Require(game.State.Players[1].Hp == before && Hand(game, 2).Length == 6,
            "Her Nullification is itself an ordinary trick that others cannot counter.");
        Replay(game, registry);
    }

    private static void MixedCost(GameEngine game, ContentRegistry registry, int[] owner, int[] top)
    {
        Activate(game);
        var prompt = Next(game);
        PromptChoice AiChoice() => game.ProgramLifecycleEntries.SelectAiProgramOwnedCards(Next(game),
            game.ResolutionStack.OfType<ProgramSkillFrame>().Single(f => f.SkillId == Jiqiao));
        Require(owner[1..4].Contains(AiChoice().Cards.Single()),
            "When both kinds are affordable the AI prefers equipment for its extra reveal.");
        Require(prompt.IsPrivate && prompt.Choices.SelectMany(c => c.Cards).ToHashSet().SetEquals(owner) &&
            prompt.Choices.All(c => c.Cards.Count == 1) &&
            Enumerable.Range(1, 3).All(i => game.CreateSnapshot(i).PendingDecision is null),
            "After accepting Jiqiao at least one card is required, with faces offered only to the owner.");
        Answer(game, c => c.Cards.SequenceEqual([owner[0]]));
        Next(game);
        game = Cold(game, registry);
        Require(!Next(game).Choices.Any(c => c.Cards.Contains(owner[0])), "A cost cannot be selected twice.");
        Require(AiChoice().Parameters.GetValueOrDefault("program-action") == "finish-owned-cards",
            "The AI can finish after paying one card without spending the rest of the hand.");
        Answer(game, c => c.Cards.SequenceEqual([owner[1]]));
        Next(game);
        Answer(game, c => c.Parameters.GetValueOrDefault("program-action") == "finish-owned-cards");
        AtPlay(game, 0);
        Require(game.Events.Select(e => e.Payload).OfType<JiqiaoCompletedEvent>().Single() is
            { PaidCount: 2, RevealedCount: 3, ClaimedCount: 2 } &&
            Hand(game, 0).ToHashSet().SetEquals([.. owner[2..], top[0], top[2]]) && Pile(game).SequenceEqual(top.Skip(3)) &&
            game.CardMovements.Any(m => m.CardId == top[1] && m.From == CardLocation.Processing && m.To == CardLocation.DiscardPile),
            "Paying a basic and equipment reveals three cards, takes the trick and basic and discards the equipment.");
        Replay(game, registry);
    }

    private static void Slots(GameEngine game, ContentRegistry registry, int[] owner)
    {
        bool QicaiGranted(GameEngine current) =>
            current.CreateSnapshot(0).Players[0].Skills?.Any(s => s.ContentId == Qicai) == true;
        bool DistantSnatch(GameEngine current) =>
            current.GetLegalActions(0).Any(a => a.CardId == owner[5] && a.TargetSeats.Contains(2));
        var hp = game.State.Players[0].Hp;
        Require(game.CreateSnapshot(0).Players[0].HandLimit == hp + 2 && QicaiGranted(game) && DistantSnatch(game),
            "No mounts add two to hand limit and the empty treasure slot grants the actual distance-free Qicai.");
        var mounted = Cold(game, registry);
        Play(mounted, 0, owner[2]);
        AtPlay(mounted, 0);
        Require(mounted.CreateSnapshot(0).Players[0].HandLimit == hp && QicaiGranted(mounted),
            "Only the mount bonus is lost after equipping a mount.");
        Play(mounted, 0, owner[0], 1);
        Require(Next(mounted) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 1 },
            "A mount restores the other player's Dodge window.");
        Replay(mounted, registry);

        var treasure = Cold(game, registry);
        Play(treasure, 0, owner[3]);
        AtPlay(treasure, 0);
        Require(!QicaiGranted(treasure) && !DistantSnatch(treasure) &&
            treasure.CreateSnapshot(0).Players[0].HandLimit == hp + 2,
            "Equipping a treasure immediately retires the grant, independently of the empty mounts.");
        Replay(treasure, registry);

        var armor = Cold(game, registry);
        Accept(armor, new EndPlayPhaseCommand(0, armor.Revision, P(armor)!.PromptId));
        AtPlay(armor, 1);
        Play(armor, 1, Hand(armor, 1)[0], 0);
        Require(Next(armor).Choices.Any(c => c.Parameters.GetValueOrDefault("response") == "bagua"),
            "An unoccupied armor slot offers the native Eight Trigrams judgment.");
        Replay(armor, registry);

        int before = game.State.Players[1].Hp;
        Play(game, 0, owner[1]);
        AtPlay(game, 0);
        Play(game, 0, owner[0], 1);
        AtPlay(game, 0);
        Play(game, 0, owner[4], 1);
        AtPlay(game, 0);
        Require(game.State.Players[1].Hp == before - 2 && Hand(game, 1).Length == 6 && Hand(game, 2).Length == 6,
            "A weapon alone leaves Slash and Duel unanswered, including a bystander's Nullification.");
        Replay(game, registry);
    }
}
