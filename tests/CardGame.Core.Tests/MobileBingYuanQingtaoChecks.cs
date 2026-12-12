using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class MobileBingYuanQingtaoChecks
{
    internal const string Mode = "identity:classic-qingtao";
    private const string Hero = "mobile:bing-yuan", Skill = "mobile:qingtao";
    private const int Owner = 0;
    private static readonly string[] Generals = [Hero, "fixture:qingtao-next", "fixture:qingtao-peer", "fixture:qingtao-last"];

    internal static void Run()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 48).ToArray();
        var (probe, _) = Opening(stock, 3, 1);
        var hand = Hand(probe, Owner);
        var supply = Hand(probe, 1)[0];
        stock[hand[1] - 1] = new("standard:alcohol", Suit.Spade, 9);
        stock[hand[2] - 1] = new("standard:duel", Suit.Club, 1);
        stock[hand[3] - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[supply - 1] = new("standard:supply_shortage", Suit.Spade, 10);

        var (game, registry) = Opening(stock, 3, 1, skipQingtao: false);
        Require(registry.Generals[Hero] is { FactionId: "qun", Gender: GeneralGender.Male, BaseHp: 3 } definition &&
            definition.SkillIds.SequenceEqual(["mobile:bingde", Skill]) && Hand(game, Owner).Length == 4,
            "Bing Yuan receives his normal draw before Qingtao is offered.");
        Offer(game);
        Recast(game, registry, hand[0], CardLocation.Hand(Owner), bonus: 0);
        Recast(game, registry, hand[1], CardLocation.Hand(Owner), bonus: 1);
        Recast(game, registry, hand[2], CardLocation.Hand(Owner), bonus: 1);

        Skip(game);
        AtPlay(game, Owner);
        Play(game, Owner, hand[3]);
        AtPlay(game, Owner);
        End(game, Owner);
        Offer(game);
        Recast(game, registry, hand[3], CardLocation.Equipment(Owner), bonus: 1, ending: true);

        Skip(game);
        AtPlay(game, 1);
        Require(!game.CardMovements.Any(m => m.Reason == CardMoveReasons.RecastDiscard) &&
            game.CreateSnapshot(Owner).Players[Owner].Equipment.Single().Id == hand[3],
            "Declining both offers leaves the equipped card in place.");
        Play(game, 1, supply, Owner);
        for (var seat = 1; seat < 4; ++seat)
        {
            AtPlay(game, seat);
            End(game, seat);
        }
        AtPlay(game, Owner);
        Require(game.Events.Any(e => e.Payload is DelayedCardResolvedEvent
            { TargetSeat: Owner, CardKind: CardKind.SupplyShortage, SkippedDrawPhase: true }),
            "The non-Club judgment skips Draw and its Qingtao offer.");
        End(game, Owner);
        Offer(game);
        Recast(game, registry, hand[0], CardLocation.Hand(Owner), bonus: 0, ending: true);

        // A zero-card Draw still ends normally. Its use cannot block the following turn's Ending.
        var (single, singleRegistry) = Opening(Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 16).ToArray(),
            1, 0, skipQingtao: false);
        Offer(single);
        single = Recast(single, singleRegistry, Hand(single, Owner).Single(), CardLocation.Hand(Owner), bonus: 0);
        for (var seat = 1; seat < 4; ++seat)
        {
            AtPlay(single, seat);
            End(single, seat);
        }
        Offer(single);
        Skip(single);
        AtPlay(single, Owner);
        End(single, Owner);
        Offer(single);
        Skip(single);
        AtPlay(single, 1);
        Same(single, GameReplay.Replay(single.CreateCheckpoint().Options, single.AcceptedCommands, singleRegistry));
    }

    private static void Offer(GameEngine game) =>
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Skill } offer &&
            offer.Choices.Any(c => c.Parameters.GetValueOrDefault("program-action") == "activate") &&
            offer.Choices.Any(c => c.Parameters.GetValueOrDefault("program-action") == "skip"),
            "Only Bing Yuan may accept or skip Qingtao.");

    private static GameEngine Recast(GameEngine offer, ContentRegistry registry, int id, CardLocation from, int bonus, bool ending = false)
    {
        var game = Cold(offer, registry);
        Activate(game);
        var draft = Next(game);
        var frame = Frame(game);
        var owner = game.CreateSnapshot(Owner).Players[Owner];
        Require(frame.SkillId == Skill && frame.WindowContext?.Window ==
                (ending ? SkillProgramTriggerWindow.TurnEnding : SkillProgramTriggerWindow.DrawPhaseEnded) &&
            draft.IsPrivate && draft.PlayerSeat == Owner &&
            draft.ValidCardIds.ToHashSet().SetEquals(owner.Hand.Concat(owner.Equipment).Select(c => c.Id)) &&
            Enumerable.Range(1, 3).All(seat => game.CreateSnapshot(seat).PendingDecision is null),
            "The original phase offers a private choice of exactly the owner's hand and equipment.");
        game = Cold(game, registry);
        var start = game.CardMovements.Count;
        Answer(game, c => c.Parameters.GetValueOrDefault("program-action") == "select-owned-cards" &&
            c.Cards.SequenceEqual([id]));
        AtPlay(game, ending ? 1 : Owner);
        var moves = game.CardMovements.Skip(start).ToArray();
        var cost = moves.Single(m => m.Reason == CardMoveReasons.RecastDiscard);
        var draws = moves.Where(m => m.From == CardLocation.DrawPile && m.To == CardLocation.Hand(Owner)).ToArray();
        Require(cost.CardId == id && cost.From == from && cost.To == CardLocation.DiscardPile &&
            draws.Length == 1 + bonus && draws[0].Sequence > cost.Sequence && draws[0].Reason == CardMoveReasons.RecastDraw &&
            draws.Skip(1).All(m => m.Reason != CardMoveReasons.RecastDraw) &&
            game.Events.Select(e => e.Payload).OfType<CardRecastEvent>().Single() is
                { ActorSeat: Owner, DrawCount: 1 } recast && recast.CardId == id &&
            game.Events.Count(e => e.Payload is ProgramDrawCompletedEvent
                { RecipientSeat: Owner, RequestedCount: 1, ActualDrawCount: 1 } extra && extra.FrameId == frame.Id) == bonus,
            $"Qingtao recasts card {id} once, then makes {bonus} separate bonus draws.");
        if (!ending)
        {
            End(game, Owner);
            AtPlay(game, 1);
        }
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
        return game;
    }

    private static void End(GameEngine game, int seat) =>
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));

    internal static ContentRegistry Build(ContentDeckPhysicalCard[] stock, int initialHand = 4, int normalDraw = 2) =>
        ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, initialHand, normalDraw));

    internal static (GameEngine Game, ContentRegistry Registry) Opening(ContentDeckPhysicalCard[] stock,
        int initialHand = 4, int normalDraw = 2, bool skipQingtao = true)
    {
        var registry = Build(stock, initialHand, normalDraw);
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        if (skipQingtao)
        {
            if (Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Skill }) Skip(game);
            AtPlay(game, Owner);
        }
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, int initialHand, int normalDraw) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-qingtao", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            foreach (var peer in Generals.Skip(1))
                builder.AddGeneral(new(peer, peer, "", "standard:none", "qun", 8));
            const string deck = "fixture:qingtao-deck";
            builder.AddDeck(new(deck, "邴原实牌", initialHand, normalDraw, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "邴原", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
