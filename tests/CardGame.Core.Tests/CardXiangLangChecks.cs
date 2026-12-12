using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class CardXiangLangChecks
{
    private const string Hero = "card:xiang-lang", Kanji = "card:kanji", Qianzheng = "card:qianzheng";
    private const string Mode = "identity:classic-xiang-lang", Chain = "standard:iron_chain";
    private const string Spear = "classic:zhangba-serpent-spear";
    private static readonly string[] Seats = [Hero, "fixture:xl-one", "fixture:xl-two", "fixture:xl-three"];

    internal static void Rules()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard(Chain, Suit.Club, 6), 44).ToArray();
        var (probe, cards) = Open(stock);
        Require(cards.Generals[Hero] is { BaseHp: 3, FactionId: "shu" } hero &&
            hero.SkillIds.SequenceEqual([Kanji, Qianzheng]), "Xiang Lang has both classic skills.");
        var own = Hand(probe, 0);
        var actor = Hand(probe, 1);
        var pile = Pile(probe);
        Accept(probe, Show(probe));
        AtPlay(probe, 0);
        Require(Hand(probe, 0).SequenceEqual(own), "A repeated suit reveals the hand without drawing.");
        foreach (var id in own)
        {
            Play(probe, 0, id, 2);
            AtPlay(probe, 0);
        }
        Require(!probe.GetLegalActions(0).Any(a => a.ProgramSkillId == Kanji) && !probe.Submit(Show(probe)).Accepted,
            "The second reveal needs a nonempty hand.");
        End(probe, 0);
        Play(probe, 1, actor[0], 0);
        AtPlay(probe, 1);
        ReplayFourViews(probe, cards);

        stock[own[0] - 1] = new("standard:crossbow", Suit.Heart, 1);
        stock[own[1] - 1] = new(Chain, Suit.Spade, 6);
        stock[own[2] - 1] = new("standard:dodge", Suit.Diamond, 8);
        stock[own[3] - 1] = new("standard:peach", Suit.Club, 5);
        stock[actor[0] - 1] = new("standard:slash", Suit.Spade, 7);
        var (game, registry) = Open(stock);
        Reveal(Cold(game, registry), registry, own, pile);
        Recast(game, registry, own, actor);

        // The two draws complete the fourth suit only in the first branch.
        stock[pile[0] - 1] = new(Chain, Suit.Heart, 5);
        CheckDrawnSuits(stock, own[0], true);
        stock[pile[0] - 1] = new(Chain, Suit.Spade, 5);
        CheckDrawnSuits(stock, own[0], false);
        stock[actor[0] - 1] = new(Spear, Suit.Spade, 12);
        ConvertedUse(stock, own, actor);
    }

    private static UseProgramSkillCommand Show(GameEngine game) =>
        new(0, Kanji, "show", [], [], game.Revision, Next(game).PromptId);

    private static void CheckDrawnSuits(ContentDeckPhysicalCard[] stock, int equipment, bool skip)
    {
        var (game, registry) = Open(stock);
        Play(game, 0, equipment);
        AtPlay(game, 0);
        Accept(game, Show(game));
        AtPlay(game, 0);
        Require(Hand(game, 0).Length == 5, "Three distinct hand suits earn two cards.");
        End(game, 0);
        Require((Hand(game, 0).Length == 5) == skip,
            "Use the live hand after drawing, excluding the equipped heart.");
        ReplayFourViews(game, registry);
    }

    private static void Reveal(GameEngine game, ContentRegistry registry, int[] own, int[] pile)
    {
        Accept(game, Show(game));
        AtPlay(game, 0);
        var revealed = game.Events.Select(e => e.Payload).OfType<ProgramCardsRevealedEvent>()
            .Single(e => e.SkillId == Kanji);
        Require(revealed.Cards.Select(c => c.Id).SequenceEqual(own) &&
            Hand(game, 0).SequenceEqual(own.Concat(pile.Take(2))) && game.CreateSnapshot(1).Players[0].Hand.Count == 0,
            "Only the original four distinct cards are shown before the two new private draws.");
        game = Cold(game, registry);
        Accept(game, Show(game));
        AtPlay(game, 0);
        Require(Hand(game, 0).Length == 6 && !game.GetLegalActions(0).Any(a => a.ProgramSkillId == Kanji) &&
            !game.Submit(Show(game)).Accepted, "A failed second reveal consumes the phase allowance.");
        End(game, 0);
        Require(Hand(game, 0).Length == 6, "The four-suit reward skips this turn's discard.");
        for (int seat = 1; seat < 4; seat++) End(game, seat);
        Require(game.GetLegalActions(0).Any(a => a.ProgramSkillId == Kanji), "The next Play phase gets a fresh allowance.");
        End(game, 0);
        Require(Hand(game, 0).Length < 6, "The discard waiver expires with its original turn.");
        ReplayFourViews(game, registry);
    }

    private static void Recast(GameEngine game, ContentRegistry registry, int[] own, int[] actor)
    {
        Play(game, 0, own[0]);
        AtPlay(game, 0);
        End(game, 0);
        Play(game, 1, actor[0], 0);
        Offer(game);
        Activate(game);
        var prompt = Next(game);
        Require(prompt.IsPrivate && prompt.PlayerSeat == 0 && prompt.ValidCardIds.ToHashSet().SetEquals(own) &&
            game.CreateSnapshot(1).PendingDecision is null &&
            !game.Submit(new AnswerPromptCommand(1, prompt.PromptId, prompt.Choices[0].Id, game.Revision)).Accepted,
            "Only Xiang Lang can choose the two recast cards from hand and equipment.");
        Answer(game, c => c.Cards.SequenceEqual([own[0]]));
        game = Cold(game, registry);
        Require(!Next(game).Choices.Any(c => c.Cards.Count == 0 || c.Cards.Contains(own[0])),
            "The exact second payment cannot repeat the first card or stop early.");

        var mismatch = Cold(game, registry);
        Answer(mismatch, c => c.Cards.SequenceEqual([own[3]]));
        Respond(mismatch, own[2]);
        AtPlay(mismatch, 1);
        Require(!Hand(mismatch, 0).Contains(actor[0]), "A single matching category prevents the claim.");
        ReplayFourViews(mismatch, registry);

        Answer(game, c => c.Cards.SequenceEqual([own[1]]));
        Require(Next(game).Kind == DecisionKind.RespondDodge, "The original Slash resumes after recasting.");
        var paid = game.CardMovements.Where(m => m.Reason == CardMoveReasons.RecastDiscard).ToArray();
        Require(paid.Length == 2 && paid[0].BatchId == paid[1].BatchId &&
            paid.Select(m => m.CardId).ToHashSet().SetEquals(own.Take(2)),
            $"Expected a single recast batch for {own[0]} and {own[1]}, saw " +
            string.Join(", ", game.CardMovements.TakeLast(8).Select(m => $"{m.CardId} {m.Reason.Value} #{m.BatchId}")));
        Require(game.CardMovements.Count(m => m.Reason == CardMoveReasons.RecastDraw && m.To == CardLocation.Hand(0)) == 2,
            "The native recast must draw two cards.");
        Require(!Hand(game, 0).Contains(actor[0]), "The Slash is still resolving when Dodge is requested.");
        game = Cold(game, registry);
        Respond(game, own[2]);
        Offer(game);
        var declined = Cold(game, registry);
        Skip(declined);
        AtPlay(declined, 1);
        Require(!Hand(declined, 0).Contains(actor[0]), "Gaining the used card is a separate optional decision.");
        ReplayFourViews(declined, registry);

        Activate(game);
        AtPlay(game, 1);
        Require(Hand(game, 0).Contains(actor[0]), "The dodged Slash can be obtained after it enters Discard.");
        Play(game, 1, actor[1], 0);
        Offer(game);
        Activate(game);
        Next(game);
        Answer(game, c => c.Cards.SequenceEqual([own[3]]));
        Next(game);
        Answer(game, c => c.Cards.SequenceEqual([actor[0]]));
        Offer(game);
        game = Cold(game, registry);
        Activate(game);
        AtPlay(game, 1);
        Require(game.CardMovements.Where(m => m.CardId == actor[1]).TakeLast(2).Select(m => m.To)
            .SequenceEqual([CardLocation.DiscardPile, CardLocation.Hand(0)]),
            "Two basic cards qualify together. Iron Chain's own finish entry precedes its claim.");
        Play(game, 1, actor[2], 0);
        AtPlay(game, 1);
        End(game, 1);
        Play(game, 2, Hand(game, 2)[0], 0);
        Offer(game);
        Skip(game);
        AtPlay(game, 2);
        ReplayFourViews(game, registry);
    }

    private static void Respond(GameEngine game, int id)
    {
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 0 }, "The hand still has a Dodge.");
        Answer(game, c => c.Cards.SequenceEqual([id]));
    }

    private static void ConvertedUse(ContentDeckPhysicalCard[] stock, int[] own, int[] actor)
    {
        var (game, registry) = Open(stock);
        Play(game, 0, own[0]);
        AtPlay(game, 0);
        End(game, 0);
        Play(game, 1, actor[0]);
        AtPlay(game, 1);
        var pair = actor[1..3];
        Accept(game, new UseEquipmentEffectCommand(1, CardKind.ZhangbaSerpentSpear, pair, [0],
            game.Revision, Next(game).PromptId));
        Offer(game);
        Activate(game);
        foreach (int id in own.Take(2))
        {
            Next(game);
            Answer(game, c => c.Cards.SequenceEqual([id]));
        }
        Respond(game, own[2]);
        Offer(game);
        game = Cold(game, registry);
        Activate(game);
        AtPlay(game, 1);
        var gain = game.CardMovements.Where(m => m.Reason.Value == "skill-program.card:qianzheng.obtain").ToArray();
        Require(gain.Length == 2 && gain[0].BatchId == gain[1].BatchId &&
            gain.Select(m => m.CardId).ToHashSet().SetEquals(pair) && pair.All(id => Hand(game, 0).Contains(id)),
            "A converted Slash compares as basic, then delivers both original physical tricks in one gain.");
        ReplayFourViews(game, registry);
    }

    private static void Offer(GameEngine game) =>
        Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: Qianzheng }, $"Expected Qianzheng, saw {Next(game).Prompt}.");

    private static void End(GameEngine game, int seat)
    {
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, Next(game).PromptId));
        AtPlay(game, (seat + 1) % 4);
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
        public PackageManifest Manifest { get; } = new("fixture-xiang-lang", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            var definition = EquipmentCatalog.Get(CardKind.ZhangbaSerpentSpear);
            builder.AddCard(new(Spear, definition.DisplayName, "装备牌", definition.Description, CardKind.ZhangbaSerpentSpear));
            foreach (var id in Seats.Skip(1))
                builder.AddGeneral(new(id, id, "", "standard:none", "wei", 8));
            const string deck = "fixture:xiang-lang-deck";
            builder.AddDeck(new(deck, "向朗牌堆", 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "向朗", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Seats));
        }
    }
}
