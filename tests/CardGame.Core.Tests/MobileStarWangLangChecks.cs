using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MobileStarWangLangChecks
{
    private const string Hero = "mobile:star-wang-lang", FuyuSkill = "mobile:star-fuyu",
        ZhanshiSkill = "mobile:star-zhanshi", Mode = "identity:classic-mobile-star-wang-lang";
    private const string BorrowedSword = "fixture:star-wang-lang-borrowed-sword";

    internal static void Fuyu()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: 8);
        var own = Hand(probe, 0);
        var peer = Hand(probe, 1);
        stock[own[0] - 1] = stock[peer[0] - 1] = new("standard:slash", Suit.Spade, 7);
        stock[own[1] - 1] = stock[own[6] - 1] = new("standard:iron_chain", Suit.Club, 10);
        stock[own[7] - 1] = new("standard:indulgence", Suit.Heart, 6);
        stock[own[2] - 1] = new("standard:dodge", Suit.Heart, 10);
        stock[own[3] - 1] = new("standard:dodge", Suit.Diamond, 9);
        stock[own[5] - 1] = stock[peer[1] - 1] = stock[peer[3] - 1] = new("standard:dodge", Suit.Heart, 5);
        stock[peer[4] - 1] = new("standard:dodge", Suit.Heart, 13);
        var (game, registry) = Opening(stock, hand: 8);
        Require(registry.Generals[Hero] is { BaseHp: 4, Gender: GeneralGender.Male, FactionId: "qun" } hero &&
            hero.SkillIds.SequenceEqual([FuyuSkill, ZhanshiSkill]), "Star Wang Lang has both mobile skills.");
        Play(game, 0, own[7], 3);
        AtPlay(game, 0);
        Accept(game, new PlayCardCommand(0, own[6], [2, 3], game.Revision, P(game)!.PromptId, CardKind.IronChain));
        AtPlay(game, 0);
        Require(View(game, 3).Judgment.Single().Id == own[7] && View(game, 2).IsChained && View(game, 3).IsChained,
            "A delayed trick and a multiple-target ordinary trick both resolve without offering Fuyu.");
        Play(game, 0, own[0], 1);
        Require(Next(game).SkillPrompt?.SkillId == FuyuSkill, "The first single-target Slash offers outgoing Fuyu.");

        var declined = Cold(game, registry);
        Skip(declined);
        DodgeFuyuSlash(declined, 1, peer[2]);
        AtPlay(declined, 0);
        Play(declined, 0, own[1], 1);
        declined = Contest(declined, registry, own[5], 1, peer[1]);
        AtPlay(declined, 0);
        Require(!View(declined, 1).IsChained && View(declined, 0).HandCount == 3,
            "Skipping preserves the outgoing opportunity. A tie nullifies the single-target trick without a first-use reward.");
        End(declined, 0);
        Play(declined, 1, peer[0], 0);
        ReturnSlash(declined, own[4], peer[5], repeat: false, reward: true);

        var won = FirstSlash(win: true);
        ReturnSlash(won, own[3], peer[3], repeat: false, reward: true);
        ReturnSlash(won, own[4], peer[4], repeat: true, reward: false);
        var lost = FirstSlash(win: false);
        ReturnSlash(lost, own[5], peer[4], repeat: true, reward: true);
        ReturnSlash(lost, own[5], peer[3], repeat: false, reward: false);

        GameEngine FirstSlash(bool win)
        {
            var copy = Contest(Cold(game, registry), registry, own[win ? 2 : 4], 1, peer[1]);
            if (win)
            {
                DodgeFuyuSlash(copy, 1, peer[2]);
                Next(copy);
                copy = Cold(copy, registry);
                DodgeFuyuSlash(copy, 1, peer[5]);
            }
            AtPlay(copy, 0);
            Require(View(copy, 1) is { Hp: 4 } target && target.HandCount == (win ? 5 : 7) &&
                View(copy, 0).HandCount == 4 && FinishedOnce(copy, own[0]),
                "A winning user obtains two Dodge windows on the one Slash. A losing user gets no effect.");
            Play(copy, 0, own[1], 1);
            AtPlay(copy, 0);
            Require(View(copy, 1).IsChained, "The next ordinary trick uses the already-spent outgoing allowance.");
            End(copy, 0);
            Play(copy, 1, peer[0], 0);
            Require(Next(copy).SkillPrompt?.SkillId == FuyuSkill, "Wang Lang may contest the other user's Slash.");
            return copy;
        }

        void ReturnSlash(GameEngine start, int ownCard, int otherCard, bool repeat, bool reward)
        {
            var draws = Pile(start).Take(reward ? 2 : 0);
            var before = start.CardMovements.Count;
            var copy = Contest(Cold(start, registry), registry, ownCard, 1, otherCard);
            if (repeat)
            {
                DodgeFuyuSlash(copy, 0);
                DodgeFuyuSlash(copy, 0);
            }
            AtPlay(copy, 1);
            Require(copy.CardMovements.Skip(before).Where(m => m.From == CardLocation.DrawPile && m.To == CardLocation.Hand(0))
                    .Select(m => m.CardId).SequenceEqual(draws) && View(copy, 0).Hp == View(copy, 0).MaxHp &&
                View(copy, 0).HandCount == 2 + (reward ? 2 : 0) - (repeat ? 2 : 0) && FinishedOnce(copy, peer[0]),
                "The user's win repeats the Slash. Only consecutive identical Wang Lang results draw two, with ties distinct from losses.");
            ReplayAll(copy, registry);
        }
    }

    internal static void FuyuTrick()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock);
        var own = Hand(probe, 0);
        var peer = Hand(probe, 1);
        stock[own[0] - 1] = new("standard:duel", Suit.Spade, 1);
        stock[own[1] - 1] = new("standard:dodge", Suit.Diamond, 13);
        var (game, registry) = Opening(stock);
        Play(game, 0, own[0], 1);
        game = Contest(game, registry, own[1], 1, peer[0]);
        AtPlay(game, 0);
        Require(View(game, 1).Hp == 2 && FinishedOnce(game, own[0]) &&
            game.Events.Count(e => e.Payload is CardUseDeclaredEvent { CardKind: CardKind.Duel }) == 1 &&
            game.Events.Count(e => e.Payload is DamageAppliedEvent { SourceSeat: 0, TargetSeat: 1 }) == 2,
            "A winning user repeats the Duel effect and pays the original card only once.");
        ReplayAll(Cold(game, registry), registry);

        // Playing the last card leaves the actor with no legal Pindian material.
        stock = Stock();
        (probe, _) = Opening(stock, hand: 1);
        var last = Hand(probe, 0)[0];
        stock[last - 1] = new("standard:duel", Suit.Spade, 1);
        (game, registry) = Opening(stock, hand: 1);
        Play(game, 0, last, 1);
        AtPlay(game, 0);
        Require(View(game, 1).Hp == 3 && !game.Events.Any(e => e.Payload is PindianResultDeterminedEvent),
            "The paid Duel itself cannot be selected for this contest.");
        ReplayAll(game, registry);
    }

    internal static void FuyuPaired()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock);
        var source = Hand(probe, 0);
        var target = Hand(probe, 1);
        stock[source[0] - 1] = new(BorrowedSword, Suit.Club, 12);
        stock[target[0] - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[target[1] - 1] = new("standard:dodge", Suit.Heart, 12);
        var (game, registry) = Opening(stock);
        foreach (var seat in new[] { 0, 1, 2, 3 })
        {
            if (seat == 1)
            {
                Play(game, seat, target[0]);
                AtPlay(game, seat);
            }
            End(game, seat);
        }

        Accept(game, new PlayCardCommand(0, source[0], [1, 2], game.Revision, P(game)!.PromptId, CardKind.BorrowedSword));
        game = Contest(game, registry, source[1], 1, target[1]);
        AtPlay(game, 0);
        Require(View(game, 1).Equipment.Single().Id == target[0] && FinishedOnce(game, source[0]) &&
            View(game, 2).Hp == 4, "A lost contest cancels the pair without requesting a Slash or transferring equipment.");
        ReplayAll(Cold(game, registry), registry);
    }

    internal static void FuyuBothDirections()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: 5);
        var own = Hand(probe, 0);
        var peer = Hand(probe, 1);
        var other = Hand(probe, 3);
        stock[own[0] - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[own[1] - 1] = stock[peer[0] - 1] = new("standard:slash", Suit.Spade, 7);
        stock[own[2] - 1] = new("standard:dodge", Suit.Heart, 13);
        stock[own[3] - 1] = new("standard:dodge", Suit.Heart, 12);
        stock[peer[2] - 1] = new(BorrowedSword, Suit.Club, 12);
        var (game, registry) = Opening(stock, hand: 5);
        Play(game, 0, own[0]);
        AtPlay(game, 0);
        End(game, 0);
        Play(game, 1, peer[0], 0);
        game = Contest(game, registry, own[2], 1, peer[1]);
        AtPlay(game, 1);
        Require(View(game, 0).HandCount == 3, "A first incoming win cancels the Slash and gives no reward.");
        Accept(game, new PlayCardCommand(1, peer[2], [0, 3], game.Revision, P(game)!.PromptId, CardKind.BorrowedSword));
        Require(Next(game) is { Kind: DecisionKind.RespondSlash, PlayerSeat: 0, TargetSeat: 3 },
            "With incoming Fuyu spent, Borrowed Sword requests Wang Lang's Slash.");
        Answer(game, c => c.Cards.SequenceEqual([own[1]]));
        game = Contest(game, registry, own[3], 3, other[0]);
        DodgeFuyuSlash(game, 3, other[1]);
        DodgeFuyuSlash(game, 3, other[2]);
        AtPlay(game, 1);
        Require(game.Events.Select(e => e.Payload).OfType<ProgramBindingResolvedEvent>()
                .Where(e => e is { SkillId: FuyuSkill, Activated: true, Completed: true }).Select(e => e.BindingId)
                .SequenceEqual(["incoming", "outgoing"]) && View(game, 0).HandCount == 3 &&
            View(game, 0).Equipment.Single().Id == own[0] && FinishedOnce(game, own[1]) && FinishedOnce(game, peer[2]),
            "Both directions can activate in one turn. Two wins pay two cards before the nested Slash returns to Borrowed Sword.");
        ReplayAll(game, registry);
    }

    private static bool FinishedOnce(GameEngine game, int card) => game.Events.Count(e =>
        e.Payload is CardUseFinishedEvent finished && finished.CardId == card) == 1;

    private static void DodgeFuyuSlash(GameEngine game, int seat, int? id = null)
    {
        Require(Next(game) is { Kind: DecisionKind.RespondDodge } prompt && prompt.PlayerSeat == seat,
            $"Seat {seat} receives a normal Dodge request.");
        Answer(game, c => c.Cards.Count == 1 && (id is null || c.Cards[0] == id));
    }

    private static GameEngine Contest(GameEngine game, ContentRegistry registry, int ownCard, int peer, int otherCard)
    {
        BeginFuyu(game);
        var source = Next(game);
        var pair = game.ResolutionStack.OfType<PindianFrame>().Single();
        Require(source is { Kind: DecisionKind.SkillModule, IsPrivate: true, PlayerSeat: 0 } &&
            pair.SkillId == FuyuSkill && pair.SourceSeat == 0 && pair.OpponentSeat == peer && source.ValidCardIds.Contains(ownCard),
            "Fuyu privately selects Wang Lang's remaining card against the actual other player.");
        Answer(game, c => c.Cards.SequenceEqual([ownCard]));
        var opponent = Next(game);
        Require(opponent is { Kind: DecisionKind.SkillModule, IsPrivate: true } && opponent.PlayerSeat == peer &&
            opponent.ValidCardIds.Contains(otherCard) && !opponent.ValidCardIds.Contains(ownCard) &&
            Enumerable.Range(0, 4).Where(s => s != peer).All(s => game.CreateSnapshot(s).PendingDecision is null),
            "The opponent privately commits while the first card is still concealed.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([otherCard]));
        if (Next(game).SkillPrompt?.SkillId == ZhanshiSkill) Skip(game);
        Next(game);
        Require(game.Events.Select(e => e.Payload).OfType<PindianResultDeterminedEvent>()
                .Single(e => e.FrameId == pair.Id).Result is { } result && result.CardOf(0) == ownCard && result.CardOf(peer) == otherCard &&
            game.CardMovements.Count(m => m.Reason == CardMoveReasons.PindianFinish &&
                (m.CardId == ownCard || m.CardId == otherCard)) == 2,
            "The suspended card resumes after exactly one real comparison and the two physical cards finish.");
        return game;
    }

    private static void BeginFuyu(GameEngine game, int owner = 0)
    {
        Require(Next(game) is { SkillPrompt.SkillId: FuyuSkill } prompt && prompt.PlayerSeat == owner &&
            prompt.Choices.Any(c => c.Parameters.GetValueOrDefault("program-action") == "skip"),
            "Only Wang Lang may choose whether to contest the original single target or card user.");
        Activate(game);
    }

    internal static void Ai()
    {
        var stock = Enumerable.Range(0, 80).Select(i => new ContentDeckPhysicalCard("standard:slash",
            i % 2 == 0 ? Suit.Heart : Suit.Spade, i % 13 + 1)).ToArray();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, Seats(0), 4, 2, null));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = -1, HumanRole = null, ModeId = Mode,
            AiPolicyVersion = AiDecisionPolicy.CurrentVersion, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
        }, registry);
        var result = game.Submit(new StartGameCommand(game.Revision));
        Require(result.Accepted && result.Status == EngineStatus.Completed && game.State.Winner != Winner.None &&
            game.Events.Any(e => e.Payload is PindianResultDeterminedEvent { SkillId: FuyuSkill }),
            "The all-AI game completes after an actual Fuyu contest.");
        ReplayAll(game, registry);
    }

    private static void End(GameEngine game, int seat)
    {
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
        AtPlay(game, (seat + 1) % game.PlayerCount);
    }

    private static void ReplayAll(GameEngine game, ContentRegistry registry)
    {
        var replay = GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry);
        Require(game.State.Winner == replay.State.Winner, "Replay preserves the winner.");
        Same(game, replay);
    }

    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static ContentDeckPhysicalCard[] Stock() =>
        Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 80).ToArray();
    private static string[] Seats(int ownerSeat) => Enumerable.Range(0, 4)
        .Select(seat => seat == ownerSeat ? Hero : $"fixture:star-wang-lang-peer-{seat}").ToArray();

    private static (GameEngine Game, ContentRegistry Registry) Opening(ContentDeckPhysicalCard[] stock, int hand = 4,
        int draw = 0, int ownerSeat = 0, string? firstHero = null)
    {
        var generals = Seats(ownerSeat);
        var registry = ContentRegistry.Build(new StandardContentPackage(),
            new Fixture(stock, generals, hand, draw, firstHero));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        AtPlay(game, 0);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, string[] generals, int hand, int draw,
        string? firstHero) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-mobile-star-wang-lang", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, firstHero switch
            {
                "classic:qin-mi" => [Hero, firstHero, "classic:taishi-ci"],
                "wumiao:lu-kang" => [Hero, firstHero, "ol:pang-ji"],
                null => [Hero],
                _ => [Hero, firstHero]
            });
            builder.AddCard(new(BorrowedSword, "借刀杀人", "锦囊牌", "指定持有武器者使用杀。", LegacyKind: CardKind.BorrowedSword));
            for (var seat = 0; seat < generals.Length; seat++)
            {
                var id = generals[seat];
                if (id == Hero) continue;
                var skill = (seat, firstHero) switch
                {
                    (0, "ol:wang-lang") => "ol:gushe",
                    (0, "wumiao:lu-kang") => "wumiao:shenduan",
                    _ => "standard:none"
                };
                builder.AddGeneral(new(id, id, "", skill, "qun", 4,
                    AdditionalSkillIds: (seat, firstHero) switch
                    {
                        (0, "classic:qin-mi") => ["classic:tianbian", "classic:tianyi"],
                        (0, "wumiao:lu-kang") => ["ol:douyu"],
                        _ => null
                    }));
            }
            const string deck = "fixture:mobile-star-wang-lang-deck";
            builder.AddDeck(new(deck, "星王朗实牌", hand, draw, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "星王朗", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }
}
