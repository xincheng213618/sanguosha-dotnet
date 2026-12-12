using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MobilePeiXiuChecks
{
    private const int Owner = 0;
    private const string Hero = "mobile:pei-xiu", XingtuSkill = "mobile:xingtu", JuezhiSkill = "mobile:juezhi",
        Mode = "identity:classic-pei-xiu";
    private const string ExchangeDiscard = "skill-program.mobile:juezhi.DiscardSelected", ExchangeGain = "skill-program.mobile:juezhi.obtain";
    private static readonly string[] Generals = [Hero, "fixture:pei-xiu-next", "fixture:pei-xiu-peer", "fixture:pei-xiu-last"];

    internal static void Juezhi()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, 8);
        var hand = Hand(probe, Owner);
        var top = Pile(probe);
        stock[hand[0] - 1] = new("standard:crossbow", Suit.Club, 6);
        int[] ranks = [7, 11, 12, 8, 3, 4, 8];
        for (var i = 0; i < ranks.Length; ++i)
            stock[hand[i + 1] - 1] = new("standard:dodge", Suit.Heart, ranks[i]);
        stock[top[3] - 1] = new("standard:slash", Suit.Spade, 13);
        stock[top[9] - 1] = new("standard:peach", Suit.Diamond, 13);
        stock[top[7] - 1] = new("standard:duel", Suit.Club, 5);

        var (game, registry) = Opening(stock, 8);
        Require(registry.Generals[Hero] is { FactionId: "qun", Gender: GeneralGender.Male, BaseHp: 3 } hero &&
            hero.SkillIds.SequenceEqual([XingtuSkill, JuezhiSkill]), "The mobile general has Xingtu and Juezhi.");
        Play(game, Owner, hand[0]);
        AtPlay(game, Owner);
        var offer = game.GetLegalActions(Owner).Single(a => a.ProgramSkillId == JuezhiSkill);
        Require(offer is { ProgramActivationId: "exchange", MinCardCount: 2, MaxCardCount: >= 5, MaxTargetCount: 0 } &&
            offer.SelectableCardIds.Order().SequenceEqual(hand.Order()) && View(game, Owner).Equipment.Single().Id == hand[0],
            "The activation admits the equipped weapon and every hand card, with no target.");
        RejectExchange(game, []);
        RejectExchange(game, [hand[0]]);
        RejectExchange(game, [hand[1], hand[1]]);
        RejectExchange(game, [hand[0], Hand(game, 1)[0]]);
        RejectExchange(game, [hand[0], hand[1]], [1]);

        var many = Cold(game, registry);
        Exchange(many, hand[..5], [top[7]]);
        Require(Hand(many, Owner).Order().SequenceEqual(hand[5..].Append(top[7]).Order()),
            "A five-card payment totaling 44 can take the rank-five card buried in the draw pile.");
        ReplayAll(many, registry);

        // 6 + 7 gives K. Both kings are available. The first cold replay must reproduce the exact sampled entity.
        var first = Exchange(game, hand[..2], [top[3], top[9]]);
        Require(View(game, Owner).Equipment.Count == 0 && game.CardMovements.Any(m => m.CardId == hand[0] &&
            m.From == CardLocation.Equipment(Owner) && m.To == CardLocation.DiscardPile),
            "The weapon contributes its printed rank and leaves the actual equipment slot.");
        game = Cold(game, registry);
        Require(Hand(game, Owner).Contains(first), "Recovery preserves which of the two kings was obtained.");
        RejectExchange(game, [hand[0], hand[2]]);
        Exchange(game, hand[2..5], [top[7]]); // 11 + 12 + 8 = 31, remainder 5.
        var beforeMiss = Pile(game);
        Exchange(game, hand[5..7], []); // 3 + 4 = 7. The only seven is already in discard.
        Require(Pile(game).SequenceEqual(beforeMiss) && Hand(game, Owner).Order().SequenceEqual(new[] { first, top[7], hand[7] }.Order()),
            "The failed search keeps both payments in discard and neither reshuffles nor substitutes a different rank.");
        game = Cold(game, registry);
        var remaining = first == top[3] ? top[9] : top[3];
        Exchange(game, [first, top[7], hand[7]], [remaining]); // 13 + 5 + 8 = 26.
        Require(Hand(game, Owner).SequenceEqual([remaining]) && !game.GetLegalActions(Owner).Any(a => a.ProgramSkillId == JuezhiSkill) &&
            game.Events.Count(e => e.Payload is ProgramSkillResolvedEvent
                { SkillId: JuezhiSkill, ActivationId: "exchange", Completed: true }) == 4,
            "Four exchanges can resolve in one phase. With one card left the entry closes.");
        RejectExchange(game, [remaining]);
        ReplayAll(game, registry);
    }

    private static int Exchange(GameEngine game, int[] cards, int[] candidates)
    {
        var moves = game.CardMovements.Count;
        var events = game.Events.Count;
        var before = Hand(game, Owner).Length + View(game, Owner).Equipment.Count;
        Accept(game, new UseProgramSkillCommand(Owner, JuezhiSkill, "exchange", cards, [], game.Revision, P(game)!.PromptId));
        AtPlay(game, Owner);
        var actual = game.CardMovements.Skip(moves).ToArray();
        var costs = actual.Where(m => m.To == CardLocation.DiscardPile).ToArray();
        var gains = actual.Where(m => m.From == CardLocation.DrawPile && m.To == CardLocation.Hand(Owner)).ToArray();
        Require(costs.Select(m => m.CardId).Order().SequenceEqual(cards.Order()) &&
            costs.All(m => (m.From == CardLocation.Hand(Owner) || m.From == CardLocation.Equipment(Owner)) &&
                m.BatchId > 0 && m.BatchId == costs[0].BatchId && m.Reason.Value == ExchangeDiscard) &&
            gains.Length == (candidates.Length == 0 ? 0 : 1) &&
            gains.All(m => candidates.Contains(m.CardId) && m.Sequence > costs.Max(c => c.Sequence) && m.Reason.Value == ExchangeGain) &&
            Hand(game, Owner).Length + View(game, Owner).Equipment.Count == before - cards.Length + gains.Length &&
            !game.Events.Skip(events).Any(e => e.Payload is CardsDrawnEvent),
            "One batch pays the selected cards. Only a matching card can be obtained, without a normal draw.");
        return gains.Length == 0 ? 0 : gains[0].CardId;
    }

    private static void RejectExchange(GameEngine game, int[] cards, int[]? targets = null)
    {
        var revision = game.Revision;
        var prompt = P(game)!.PromptId;
        var moves = game.CardMovements.Count;
        Require(!game.Submit(new UseProgramSkillCommand(Owner, JuezhiSkill, "exchange", cards, targets ?? [], revision, prompt)).Accepted &&
            game.Revision == revision && P(game)?.PromptId == prompt && game.CardMovements.Count == moves,
            "An incomplete, repeated, foreign or spent payment, or an unsolicited target, cannot consume a card or the play prompt.");
    }

    internal static void Ai()
    {
        var stock = Enumerable.Range(0, 104).Select(i => new ContentDeckPhysicalCard("standard:slash", Suit.Club, i % 13 + 1)).ToArray();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, 4, 2, 4));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = -1, HumanRole = null, ModeId = Mode,
            AiPolicyVersion = AiDecisionPolicy.CurrentVersion, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
        }, registry);
        var result = game.Submit(new StartGameCommand(game.Revision));
        Require(result.Accepted && result.Status == EngineStatus.Completed && game.State.Winner != Winner.None &&
            game.Events.Any(e => e.Payload is ProgramSkillResolvedEvent
                { SkillId: JuezhiSkill, ActivationId: "exchange", Completed: true }) &&
            game.CardMovements.Any(m => m.Reason.Value == ExchangeGain && m.From == CardLocation.DrawPile),
            "The four AIs reach a normal winner after Pei Xiu has used Juezhi.");
        game = Cold(game, registry);
        var replay = GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry);
        Require(replay.State.Winner == game.State.Winner, "The full AI replay preserves the winner.");
        Same(game, replay);
    }

    private static void End(GameEngine game, int seat) =>
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static void ReplayAll(GameEngine game, ContentRegistry registry) =>
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    private static ContentDeckPhysicalCard[] Stock() =>
        Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 80).ToArray();
    private static (GameEngine Game, ContentRegistry Registry) Opening(ContentDeckPhysicalCard[] stock, int hand = 4, int draw = 0)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, hand, draw));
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

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, int hand, int draw, int peerHp = 8) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-mobile-pei-xiu", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            if (stock.Any(item => item.CardDefinitionId == Spear))
            {
                var definition = EquipmentCatalog.Get(CardKind.ZhangbaSerpentSpear);
                builder.AddCard(new(Spear, definition.DisplayName, "装备牌", definition.Description, CardKind.ZhangbaSerpentSpear));
            }
            foreach (var peer in Generals.Skip(1))
                builder.AddGeneral(new(peer, peer, "", "standard:none", "qun", peerHp));
            const string deck = "fixture:mobile-pei-xiu-deck";
            builder.AddDeck(new(deck, "裴秀实牌", hand, draw, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "裴秀", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
