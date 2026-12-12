using System.Text.Json.Nodes;
using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class MobileSuYueChecks
{
    private const int Owner = 0;
    private const string Hero = "mobile:su-yue", Build = "mobile:zhudian", Collect = "mobile:luocai";
    private const string Mode = "identity:classic-su-yue";
    private static readonly string[] Generals = [Hero, "fixture:su-yue-next", "fixture:su-yue-peer", "fixture:su-yue-last"];

    internal static void Loader()
    {
        static string Read(string suffix)
        {
            var assembly = typeof(StandardContentPackage).Assembly;
            var name = assembly.GetManifestResourceNames().Single(n =>
                n.EndsWith("mobile-su-yue." + suffix + ".json", StringComparison.Ordinal));
            using var reader = new StreamReader(assembly.GetManifestResourceStream(name)!);
            return reader.ReadToEnd();
        }
        var rules = JsonNode.Parse(SkillProgramTestJson.VersionedEmbeddedRules(Read("rules")))!;
        var presentation = Read("presentation");
        _ = SkillProgramCatalog.Load(rules.ToJsonString(), presentation);
        Reject(s => s[0]!["activations"]![0]!["usesPerPhase"] = 2);
        Reject(s => s[0]!["activations"]![0]!["effects"]![1]!["awaitMovementTriggers"] = false);
        Reject(s => s[1]!["activations"]![0]!["effects"]![1]!["destination"] = "discardPile");
        Reject(s => s[1]!["triggers"]![0]!["optional"] = false);
        Reject(s => s[1]!["triggers"]![0]!["damageOccurrence"] = "perDamagePoint");

        void Reject(Action<JsonNode> mutate)
        {
            var copy = rules.DeepClone();
            mutate(copy["skills"]!);
            try { _ = SkillProgramCatalog.Load(copy.ToJsonString(), presentation); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException("The loader accepted a changed payment or reveal continuation.");
        }
    }

    internal static void Ai()
    {
        var stock = Enumerable.Repeat(Dodge(2), 64).ToArray();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, 4, 2));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = -1, HumanRole = null, ModeId = Mode,
            AiPolicyVersion = AiDecisionPolicy.CurrentVersion, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        bool Collected() => game.Events.Any(e => e.Payload is ProgramSkillResolvedEvent
            { SkillId: Collect, ActivationId: "luocai", Completed: true });
        for (var step = 0; step < 300 && game.State.Winner == Winner.None && !Collected(); ++step)
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        Require(Collected(), "An AI holder must actively use Luocai without a damage trigger.");
        var holder = game.State.Players.Single(p => p.GeneralId == Hero).Seat;
        var shown = game.Events.Select(e => e.Payload).OfType<ProgramCardsRevealedEvent>().First(e => e.SkillId == Collect);
        Require(game.CardMovements.Any(m => m.From == CardLocation.Hand(holder) && m.To == SuYueRules.Location(holder)) &&
            shown.OwnerSeat == holder && shown.Cards.Count == 3 && shown.Cards.All(card =>
                game.CardMovements.Any(m => m.CardId == card.Id && m.From == CardLocation.Processing && m.To == CardLocation.Hand(holder))),
            "AI Su Yue builds with one Dodge and obtains all three matching reveals.");
        ReplayAll(game, registry);
    }

    internal static void Zhudian()
    {
        var (game, registry, hand, top) = Opening(
            [new("standard:crossbow", Suit.Club, 7), Dodge(7), Dodge(5), Dodge(9)], normalDraw: 1);
        Require(registry.Generals[Hero] is { FactionId: "wei", Gender: GeneralGender.Male, BaseHp: 4 } hero &&
            hero.SkillIds.SequenceEqual([Build]) && View(game, Owner).HandLimit == View(game, Owner).Hp,
            "Su Yue starts with Zhudian alone and no Luocai hand-limit bonus.");
        Play(game, Owner, hand[0]);
        AtPlay(game, Owner);
        var revision = game.Revision;
        Require(!game.Submit(new UseProgramSkillCommand(Owner, Build, "zhudian", [hand[0]], [1],
                revision, P(game)!.PromptId)).Accepted && game.Revision == revision,
            "A direct command cannot bypass the source and payment choices.");
        Use(game, Owner, Build);
        Require(Option(Next(game).Choices.Single()) == "owned", "No source pile exists yet.");
        Choose(game, "owned");
        var first = Next(game);
        var duplicate = first.Choices.Single(c => c.Cards.SequenceEqual([hand[1]])).Id;
        Require(first.Choices.All(c => Option(c) != "finish") &&
            first.Choices.SelectMany(c => c.Cards).ToHashSet().SetEquals(hand),
            "The first payment includes both hand and equipment and cannot be empty.");
        Answer(game, c => c.Cards.SequenceEqual([hand[0]]));
        var second = Next(game);
        Require(!second.Choices.Any(c => c.Cards.Contains(hand[1])) && View(game, Owner).Equipment.Single().Id == hand[0],
            "An equal rank disappears from the draft before any cards move.");
        revision = game.Revision;
        Require(!game.Submit(new AnswerPromptCommand(Owner, second.PromptId, duplicate, revision)).Accepted &&
            game.Revision == revision && P(game)?.PromptId == second.PromptId,
            "Reusing the equal-rank choice cannot bypass the draft.");
        game = Cold(game, registry);
        Select(game, hand[2]);
        Require(Next(game).Choices.Select(Option).Order().SequenceEqual(["place-0", "place-1", "place-2", "place-3", "recast"]),
            "A first stack can be placed on any player, including Su Yue.");
        Recast(Cold(game, registry), registry, hand[0], hand[2]);
        Place(game, 1, 1);
        CheckPile(game, 1, hand[0], hand[2]);
        Require(View(game, Owner).HandLimit == View(game, Owner).Hp + 1 &&
            game.CardMovements.Any(m => m.CardId == hand[0] && m.From == CardLocation.Equipment(Owner) &&
                m.To == SuYueRules.Location(1)), "An equipped material reaches the public pile and the holder counts once.");
        for (var seat = 0; seat < 3; seat++) End(game, seat);
        var before = Hand(game, Owner).Length;
        End(game, 3);
        Require(Hand(game, Owner).Length == before + 2, "One Luocai holder adds one to the next normal draw.");
        Use(game, Owner, Build);
        var owned = Cold(game, registry);
        Choose(owned, "owned");
        Select(owned, top[0], hand[1]);
        Require(Next(owned).Choices.All(c => Option(c) != "place-1"),
            "A lower card does not make another equal or higher rank legal.");
        var lower = Cold(game, registry);
        Choose(lower, "owned");
        Select(lower, top[0]);
        Place(lower, 1, 1);
        CheckPile(lower, 1, hand[0], hand[2], top[0]);
        Require(View(lower, Owner).HandLimit == View(lower, Owner).Hp + 1,
            "Adding a lower card to an existing holder cannot grant another bonus.");
        Choose(game, "pile-1");
        Require(Next(game).Choices.SelectMany(c => c.Cards).ToHashSet().SetEquals([hand[0], hand[2]]),
            "A pile source cannot mix in Su Yue's hand.");
        var transfer = Cold(game, registry);
        Select(transfer, hand[2]);
        Require(Next(transfer).Choices.All(c => Option(c) != "place-1"), "A source pile cannot be its own destination.");
        Place(transfer, 2, 1);
        CheckPile(transfer, 1, hand[0]);
        CheckPile(transfer, 2, hand[2]);
        Require(Has(transfer, 1) && View(transfer, Owner).HandLimit == View(transfer, Owner).Hp + 2,
            "A partial transfer keeps the old grant and creates one additional holder.");
        ReplayAll(transfer, registry);
        Select(game, hand[0], hand[2]);
        Recast(game, registry, hand[0], hand[2]);
        CheckPile(game, 1);
        Require(!Has(game, 1) && View(game, Owner).HandLimit == View(game, Owner).Hp,
            "Recasting the last materials revokes Luocai and its bonus.");
        EmptyHand();
    }

    private static void EmptyHand()
    {
        var drink = new ContentDeckPhysicalCard("standard:alcohol", Suit.Spade, 9);
        var (game, registry, hand, _) = Opening([Dodge(8)], [drink, drink]);
        BuildFromHand(game, 1, 1, hand);
        Play(game, Owner, Hand(game, Owner).Single());
        AtPlay(game, Owner);
        for (var seat = 0; seat < 4; ++seat) End(game, seat);
        if (Hand(game, Owner) is [var bonus])
        {
            Play(game, Owner, bonus);
            AtPlay(game, Owner);
        }
        Require(View(game, Owner) is { HandCount: 0, Equipment.Count: 0 },
            "No hand card or equipment remains, but the public stack can pay.");
        Use(game, Owner, Build);
        Require(Next(game).Choices.Select(Option).SequenceEqual(["pile-1"]), "Only the public source is available.");
        Choose(game, "pile-1");
        Select(game, hand);
        Recast(game, registry, hand);
    }

    internal static void Luocai()
    {
        var (game, registry, hand, top) = Opening([new("standard:slash", Suit.Club, 7)],
            [Dodge(2), new("standard:fire_slash", Suit.Heart, 4), new("standard:peach", Suit.Heart, 7), Dodge(11)]);
        BuildFromHand(game, 1, 1, hand);
        End(game, Owner);
        game = Cold(game, registry);
        var original = Hand(game, 1);
        Use(game, 1, Collect);
        AtPlay(game, 1);
        Require(Hand(game, 1).Except(original).Order().SequenceEqual(new[] { top[1], top[2] }.Order()) &&
            game.CardMovements.Any(m => m.CardId == top[3] && m.To == CardLocation.DiscardPile) && !Can(game, 1, Collect),
            "Below five, Fire Slash shares a name character and Peach shares rank seven. Only the unmatched Dodge is discarded.");
        ReplayAll(game, registry);

        var (miss, missRegistry, own, shown) = Opening([new("standard:slash", Suit.Spade, 7)]);
        BuildFromHand(miss, Owner, 1, own);
        Use(miss, Owner, Collect);
        AtPlay(miss, Owner);
        Require(Hand(miss, Owner).Length == 1 && shown.Skip(1).Take(3).All(id =>
                miss.CardMovements.Any(m => m.CardId == id && m.To == CardLocation.DiscardPile)),
            "When no name or rank matches, all three revealed cards go to discard.");
        ReplayAll(miss, missRegistry);

        var (large, largeRegistry, cards, next) = Opening([Dodge(13), Dodge(12), Dodge(11), Dodge(10), Dodge(9)],
            [Dodge(2), Dodge(2), Dodge(4), new("standard:slash", Suit.Club, 3),
                new("standard:peach", Suit.Heart, 13), new("standard:duel", Suit.Spade, 1), Dodge(8)]);
        BuildFromHand(large, Owner, 2, cards);
        Use(large, Owner, Collect);
        Require(Next(large).Choices.SelectMany(c => c.Cards).Order().SequenceEqual(new[] { next[2], next[4], next[6] }.Order()),
            "At five, only matching names or ranks among all five revealed cards can be chosen.");
        large = Cold(large, largeRegistry);
        Take(large, next[4]);
        AtPlay(large, Owner);
        Require(Hand(large, Owner).Order().SequenceEqual(new[] { next[0], next[1], next[4] }.Order()) &&
            new[] { next[2], next[3], next[5], next[6] }.All(id =>
                large.CardMovements.Any(m => m.CardId == id && m.To == CardLocation.DiscardPile)) &&
            !Can(large, Owner, Collect), "Su Yue may use his own grant immediately and receives only the chosen match.");
        ReplayAll(large, largeRegistry);
    }

    internal static void Damage()
    {
        var (game, registry, hand, top) = Opening([.. Enumerable.Range(5, 9).Select(Dodge),
            new("standard:crossbow", Suit.Club, 1), new("standard:slash", Suit.Club, 2),
            new("standard:slash", Suit.Club, 3), new("standard:slash", Suit.Club, 4)]);
        var earlier = Cold(game, registry);
        Play(earlier, Owner, hand[9]);
        AtPlay(earlier, Owner);
        Hit(earlier, hand[10]);
        AtPlay(earlier, Owner);
        BuildFromHand(earlier, 1, 3, hand[..9]);
        Hit(earlier, hand[11]);
        AtPlay(earlier, Owner);
        ReplayAll(earlier, registry);

        BuildFromHand(game, 1, 3, hand[..9]);
        Play(game, Owner, hand[9]);
        AtPlay(game, Owner);
        var hp = View(game, 1).Hp;
        Hit(game, hand[10]);
        Require(Next(game) is { PlayerSeat: 1, SkillPrompt.SkillId: Collect } && View(game, 1).Hp == hp - 1,
            "The first damage of the round offers Luocai to the nine-card holder after damage.");
        var declined = Cold(game, registry);
        Skip(declined);
        AtPlay(declined, Owner);
        Hit(declined, hand[11]);
        AtPlay(declined, Owner);
        Require(View(declined, 1).Hp == hp - 2 && !Hand(declined, 1).Contains(top[3]),
            "Declining the first hit does not move the opportunity to the second.");
        for (var seat = 0; seat < 4; ++seat) End(declined, seat);
        declined = Cold(declined, registry);
        Hit(declined, hand[12]);
        Require(Next(declined) is { PlayerSeat: 1, SkillPrompt.SkillId: Collect },
            "The first injury in a new round offers the skill again.");
        Skip(declined);
        AtPlay(declined, Owner);
        ReplayAll(declined, registry);
        Activate(game);
        Require(Next(game).PlayerSeat == 1, "The damaged player chooses the match.");
        Take(game, top[3]);
        AtPlay(game, Owner);
        Require(Hand(game, 1).Contains(top[3]), "The off-turn activation grants the chosen card.");
        Hit(game, hand[11]);
        AtPlay(game, Owner);
        Require(View(game, 1).Hp == hp - 2, "The second damage resolves without another Luocai prompt.");
        End(game, Owner);
        Require(Can(game, 1, Collect), "The first-damage activation does not use the Play phase activation.");
        ReplayAll(game, registry);

        static void Hit(GameEngine match, int id)
        {
            Play(match, Owner, id, 1);
            Require(Next(match) is { PlayerSeat: 1, Kind: DecisionKind.RespondDodge }, "The target can decline Dodge.");
            Answer(match, choice => choice.Cards.Count == 0);
        }
    }

    internal static void Victory()
    {
        var (game, registry, hand, _) = Opening(Enumerable.Range(1, 13).Select(Dodge).ToArray());
        var rebel = Enumerable.Range(1, 3).First(seat => View(game, seat).Role == Role.Rebel);
        Use(game, Owner, Build);
        Choose(game, "owned");
        Select(game, hand);
        Require(Next(game).PlayerSeat == Owner && game.State.Winner == Winner.None, "Selecting thirteen is not placing them.");
        game = Cold(game, registry);
        Choose(game, $"place-{rebel}");
        for (var i = 0; i < 40 && game.State.Winner == Winner.None && P(game) is null; ++i)
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        Require(game.State.Winner == Winner.LordAndLoyalists && game.State.Status == EngineStatus.Completed &&
            game.Events.Count(e => e.Payload is WinnerDeterminedEvent { Winner: Winner.LordAndLoyalists }) == 1 &&
            game.Events.Count(e => e.Payload is GameEndedEvent) == 1 &&
            game.ResolutionStack.Count == 0 && P(game) is null &&
            game.CardMovements.Where(m => m.To == SuYueRules.Location(rebel)).Select(m => m.CardId).Order().SequenceEqual(hand.Order()),
            "All thirteen ranks reach a Rebel's pile, but the victory belongs to Su Yue's side.");
        ReplayAll(game, registry);
    }

    private static void BuildFromHand(GameEngine game, int seat, int draws, int[] cards)
    {
        Use(game, Owner, Build);
        Choose(game, "owned");
        Select(game, cards);
        Place(game, seat, draws);
    }

    private static void Take(GameEngine game, int id) => Answer(game, c =>
        c.Parameters.GetValueOrDefault("program-action") == "luocai-choose" && c.Cards.SequenceEqual([id]));

    private static void Recast(GameEngine game, ContentRegistry registry, params int[] ids)
    {
        var start = game.CardMovements.Count;
        Choose(game, "recast");
        AtPlay(game, Owner);
        var moves = game.CardMovements.Skip(start).ToArray();
        var recast = game.Events.Select(e => e.Payload).OfType<NativeRecastInvocationRecordedEvent>().Single();
        Require(recast.InitiatorSeat == Owner && recast.ExecutorSeat == Owner &&
            recast.PrimaryCount == ids.Length && recast.ActualRecastCount == ids.Length && recast.ActualDrawCount == ids.Length,
            "Su Yue executes one original recast, including when the pile belongs to another seat.");
        Require(moves.Where(m => m.Reason == CardMoveReasons.RecastDiscard && m.To == CardLocation.DiscardPile)
                .Select(m => m.CardId).Order().SequenceEqual(ids.Order()) &&
            moves.Count(m => m.Reason == CardMoveReasons.RecastDraw && m.To == CardLocation.Hand(Owner)) == ids.Length &&
            !Can(game, Owner, Build), "Recast pays exactly the selected cards and replaces each one.");
        ReplayAll(game, registry);
    }

    private static ContentDeckPhysicalCard Dodge(int rank) => new("standard:dodge", Suit.Heart, rank);
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static bool Has(GameEngine game, int seat) => View(game, seat).Skills!.Any(s => s.ContentId == Collect);
    private static bool Can(GameEngine game, int seat, string skill) =>
        game.GetLegalActions(seat).Any(a => a.ProgramSkillId == skill && a.MaxCardCount == 0 && a.MaxTargetCount == 0);

    private static void Use(GameEngine game, int seat, string skill)
    {
        Require(Can(game, seat, skill), $"{skill} must be available to seat {seat} without initial cards or targets.");
        Accept(game, new UseProgramSkillCommand(seat, skill, skill == Build ? "zhudian" : "luocai",
            [], [], game.Revision, P(game)!.PromptId));
    }

    private static void End(GameEngine game, int seat)
    {
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
        AtPlay(game, (seat + 1) % 4);
    }

    private static void ReplayAll(GameEngine game, ContentRegistry registry) =>
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

    private static string? Option(PromptChoice choice) => choice.Parameters.GetValueOrDefault("option-id");
    private static void Choose(GameEngine game, string id)
    {
        Require(Next(game).PlayerSeat == Owner, "Su Yue alone makes the construction choices.");
        Answer(game, choice => Option(choice) == id);
    }

    private static void Select(GameEngine game, params int[] cards)
    {
        foreach (var id in cards)
        {
            Require(Next(game).PlayerSeat == Owner, "Su Yue selects one material at a time.");
            Answer(game, choice => choice.Cards.SequenceEqual([id]));
        }
        Choose(game, "finish");
    }

    private static void Place(GameEngine game, int seat, int draws)
    {
        var start = game.CardMovements.Count;
        Choose(game, $"place-{seat}");
        AtPlay(game, Owner);
        Require(game.CardMovements.Skip(start).Count(m => m.From == CardLocation.DrawPile &&
                m.To == CardLocation.Hand(Owner)) == draws && Has(game, seat) && !Can(game, Owner, Build),
            $"Building for seat {seat} grants Luocai, draws {draws} and spends the Play phase use.");
    }

    private static void CheckPile(GameEngine game, int seat, params int[] expected)
    {
        foreach (var viewer in Enumerable.Range(0, 4))
        {
            var player = game.CreateSnapshot(viewer).Players[seat];
            var actual = (player.PublicPersistentPileCards ?? [])
                .Concat(player.PublicPersistentPiles?.SelectMany(p => p.Cards) ?? []).Select(c => c.Id).ToHashSet();
            Require(actual.SetEquals(expected), $"Seat {viewer} sees the exact public pile of seat {seat}.");
        }
    }

    private static (GameEngine Game, ContentRegistry Registry, int[] Hand, int[] Top) Opening(
        ContentDeckPhysicalCard[] own, ContentDeckPhysicalCard[]? top = null, int normalDraw = 0)
    {
        var stock = Enumerable.Repeat(Dodge(2), 4 * own.Length + 32).ToArray();
        var (probe, _) = Start();
        var hand = Hand(probe, Owner);
        var pile = Pile(probe);
        for (var i = 0; i < own.Length; ++i) stock[hand[i] - 1] = own[i];
        if (top is not null)
            for (var i = 0; i < top.Length; ++i) stock[pile[i] - 1] = top[i];
        var (game, registry) = Start();
        return (game, registry, hand, pile);

        (GameEngine Game, ContentRegistry Registry) Start()
        {
            var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, own.Length - normalDraw, normalDraw));
            var game = GameEngine.CreateStandard(new GameOptions
            {
                Seed = 7, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
                ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
            }, registry);
            Accept(game, new StartGameCommand());
            while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
                Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            AtPlay(game, Owner);
            return (game, registry);
        }
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, int initialHand, int normalDraw) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-su-yue", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            // Install the native recast observer without seating it. This keeps
            // the four actors unchanged and tests provenance in a full catalog.
            CharacterFixtureContent.Register(builder, Hero, "ol:li-yi");
            foreach (var peer in Generals.Skip(1))
                builder.AddGeneral(new(peer, peer, "", "standard:none", "qun", 8));
            const string deck = "fixture:su-yue-deck";
            builder.AddDeck(new(deck, "苏越实牌", initialHand, normalDraw, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "苏越", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
