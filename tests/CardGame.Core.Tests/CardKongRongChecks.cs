using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class CardKongRongChecks
{
    private const string Hero = "card:kong-rong", Mingshi = "card:mingshi", Lirang = "card:lirang";
    private const string Mode = "identity:classic-kong-rong";
    private const int Owner = 1;
    private static readonly string[] Seats = ["fixture:kr-lord", Hero, "fixture:kr-peer", "fixture:kr-other"];

    internal static void Rules()
    {
        Loader();
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:slash", Suit.Spade, 6), 52).ToArray();
        var (game, registry) = Open(stock);
        Require(registry.Generals[Hero] is { Gender: GeneralGender.Male, BaseHp: 3, FactionId: "qun" } hero &&
            hero.SkillIds.SequenceEqual([Mingshi, Lirang]), "Kong Rong uses the classic pair.");
        Distribute(Cold(game, registry), registry);
        int slash = Hand(game, 0)[0];
        Hit(game, slash);
        var payment = Next(game);
        var hand = Hand(game, 0);
        Require(payment is { IsPrivate: true, PlayerSeat: 0, SkillPrompt.SkillId: Mingshi } &&
            payment.ValidCardIds.ToHashSet().SetEquals(hand) && payment.Choices.Count == hand.Length + 1 &&
            Enumerable.Range(1, 3).All(s => game.CreateSnapshot(s).PendingDecision is null) &&
            !game.Submit(new AnswerPromptCommand(Owner, payment.PromptId, payment.Choices[0].Id, game.Revision)).Accepted,
            "Only the source sees and can pay with its hand after committing Slash.");

        var reduced = Cold(game, registry);
        Answer(reduced, c => c.Cards.Count == 0);
        AtPlay(reduced, 0);
        Require(reduced.State.Players[Owner].Hp == 3 && Hand(reduced, 0).SequenceEqual(hand),
            "A declined payment reduces the one-point hit to zero.");
        ReplayFourViews(reduced, registry);

        Answer(game, c => c.Cards.SequenceEqual([hand[0]]));
        AtPlay(game, 0);
        Require(game.State.Players[Owner].Hp == 2 && Hand(game, 0).Length == hand.Length - 1 &&
            game.CardMovements.Count(m => m.CardId == hand[0] && m.From == CardLocation.Hand(0) &&
                m.To == CardLocation.DiscardPile) == 1, "Paying one real hand discard keeps the damage.");
        ReplayFourViews(game, registry);

        stock[slash - 1] = new("standard:alcohol", Suit.Spade, 9);
        foreach (var draw in new[] { 2, 3 })
        {
            var (wine, reg) = Open(stock, draw);
            Play(wine, 0, slash);
            AtPlay(wine, 0);
            Hit(wine, Hand(wine, 0)[0]);
            if (draw == 3)
            {
                Require(Next(wine).SkillPrompt?.SkillId == Mingshi, "A larger hand qualifies after using Alcohol and Slash.");
                Answer(wine, c => c.Cards.Count == 0);
            }
            AtPlay(wine, 0);
            Require(wine.State.Players[Owner].Hp == (draw == 3 ? 2 : 1),
                "Equal hand sizes do not qualify. A larger hand reduces two damage by one.");
            ReplayFourViews(wine, reg);
        }

        stock[slash - 1] = new("standard:dismantlement", Suit.Spade, 4);
        var (foreign, otherRegistry) = Open(stock);
        Play(foreign, 0, slash, Owner);
        Require(Next(foreign).Kind == DecisionKind.SelectTargetCard, "Dismantlement selects a card to discard.");
        Answer(foreign, c => c.Parameters.GetValueOrDefault("slot-index") == "0");
        Require(Next(foreign).SkillPrompt?.SkillId == Lirang, "A discard by another actor still belongs to Kong Rong.");
        Activate(foreign);
        var fromHand = Next(foreign).ValidCardIds.Single();
        Answer(foreign, c => c.Targets.SequenceEqual([3]));
        AtPlay(foreign, 0);
        Require(Hand(foreign, 3).Contains(fromHand), "The discarded hand entity reaches the chosen player.");
        ReplayFourViews(foreign, otherRegistry);
        EquipmentDiscard();
    }

    private static void Loader()
    {
        var gift = new
        {
            id = "share", window = "discardPileReceived", subject = "owner", optional = true,
            movementOccurrence = "perBatch", movementDiscardOnly = true, discardOwnerScope = "own",
            sourceZones = new[] { "hand", "equipment" },
            effects = new[] { new { op = "assignOwnDiscardEntries", target = "owner" } }
        };
        Load(gift);
        Reject(gift with { discardOwnerScope = "other" });
        Reject(gift with { movementOccurrence = "perCard" });
        Reject(gift with { movementDiscardOnly = false });
        Reject(gift with { sourceZones = ["hand", "equipment", "judgment"] });

        static void Reject(object trigger)
        {
            try { Load(trigger); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException($"Invalid Lirang trigger accepted: {JsonSerializer.Serialize(trigger)}");
        }

        static void Load(object trigger) => SkillProgramCatalog.Load(JsonSerializer.Serialize(new
        {
            schemaVersion = SkillProgramCatalog.RulesSchemaVersion,
            skills = new[] { new { id = Lirang, revision = 1, triggers = new[] { trigger } } }
        }), JsonSerializer.Serialize(new
        {
            schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
            skills = new Dictionary<string, object> { [Lirang] = new { name = "礼让", description = "分配自己的弃牌" } }
        }));
    }

    private static void EquipmentDiscard()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:crossbow", Suit.Club, 1), 36).ToArray();
        var (probe, _) = Open(stock, 0);
        var weapons = Hand(probe, Owner);
        int dismantle = Hand(probe, 2)[0];
        stock[dismantle - 1] = new("standard:dismantlement", Suit.Spade, 4);
        var (game, registry) = Open(stock, 0);
        Accept(game, new EndPlayPhaseCommand(0, game.Revision, Next(game).PromptId));
        AtPlay(game, Owner);
        foreach (var weapon in weapons.Take(2))
        {
            Play(game, Owner, weapon);
            AtPlay(game, Owner);
        }
        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, Next(game).PromptId));
        AtPlay(game, 2);
        Accept(game, new PlayCardCommand(2, dismantle, [Owner], game.Revision, Next(game).PromptId,
            TargetCardId: weapons[1]));
        Require(Next(game).SkillPrompt?.SkillId == Lirang, "Being dismantled qualifies after a replacement did not.");
        Activate(game);
        Require(Next(game).ValidCardIds.SequenceEqual([weapons[1]]), "Only the equipped card discarded by the trick qualifies.");
        Answer(game, c => c.Targets.SequenceEqual([3]));
        AtPlay(game, 2);
        Require(Hand(game, 3).Contains(weapons[1]), "The dismantled equipment can be given to another player.");
        ReplayFourViews(game, registry);
    }

    private static void Hit(GameEngine game, int slash)
    {
        Play(game, 0, slash, Owner);
        if (Next(game).Kind == DecisionKind.RespondDodge) Answer(game, c => c.Cards.Count == 0);
    }

    private static void Distribute(GameEngine game, ContentRegistry registry)
    {
        foreach (int seat in new[] { 0, Owner })
        {
            AtPlay(game, seat);
            Accept(game, new EndPlayPhaseCommand(seat, game.Revision, Next(game).PromptId));
            var discard = Next(game);
            Require(discard.Kind == DecisionKind.DiscardCards && discard.PlayerSeat == seat,
                "The phase asks its owner to make the ordinary discard.");
            Accept(game, new DiscardCardsCommand(seat, discard.ValidCardIds.Take(discard.RequiredCardCount).ToArray(),
                discard.PromptId, game.Revision));
        }
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Lirang }, "One own batch opens one optional gift.");
        var pass = Cold(game, registry);
        Skip(pass);
        AtPlay(pass, 2);
        Require(!pass.CardMovements.Any(m => m.Reason.Value == "skill-program.card:lirang.give"), "Skipping leaves every discard.");

        Activate(game);
        var offer = Next(game);
        var ids = offer.ValidCardIds.ToArray();
        Require(offer is { PlayerSeat: Owner, IsPrivate: true } && ids.Length == 3 &&
            ids.All(id => game.CardMovements.Any(m => m.CardId == id && m.From == CardLocation.Hand(Owner) &&
                m.To == CardLocation.DiscardPile)) && offer.Choices.SelectMany(c => c.Targets).ToHashSet().SetEquals([0, 2, 3]),
            "Only this batch is selectable. All other living recipients qualify.");
        Answer(game, c => c.Cards.SequenceEqual([ids[0]]) && c.Targets.SequenceEqual([0]));
        Require(!Next(game).ValidCardIds.Contains(ids[0]) && !Hand(game, 0).Contains(ids[0]),
            "A provisional gift cannot be selected twice or moved early.");
        var partial = Cold(game, registry);
        Answer(partial, c => c.Cards.Count == 0);
        AtPlay(partial, 2);
        Require(Hand(partial, 0).Contains(ids[0]) && partial.CardMovements.Count(m =>
            m.Reason.Value == "skill-program.card:lirang.give") == 1, "A proper subset may be assigned.");
        ReplayFourViews(partial, registry);

        Answer(game, c => c.Cards.SequenceEqual([ids[1]]) && c.Targets.SequenceEqual([3]));
        Require(Next(game).ValidCardIds.SequenceEqual([ids[2]]), "Only the final discard remains.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([ids[2]]) && c.Targets.SequenceEqual([0]));
        AtPlay(game, 2);
        var moves = game.CardMovements.Where(m => m.Reason.Value == "skill-program.card:lirang.give").ToArray();
        Require(moves.Length == 3 && moves.All(m => m.From == CardLocation.DiscardPile) &&
            Hand(game, 0).Contains(ids[0]) && Hand(game, 0).Contains(ids[2]) && Hand(game, 3).Contains(ids[1]) &&
            moves.Where(m => m.To == CardLocation.Hand(0)).Select(m => m.BatchId).Distinct().Count() == 1,
            "Multiple recipients receive the original entities, grouped by recipient.");
        ReplayFourViews(game, registry);
    }

    private static (GameEngine, ContentRegistry) Open(ContentDeckPhysicalCard[] stock, int draw = 2)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, draw));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = true, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } select)
            Accept(game, new SelectGeneralCommand(select.PlayerSeat, Seats[select.PlayerSeat], game.Revision, select.PromptId));
        AtPlay(game, 0);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, int draw) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-kong-rong", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            foreach (var id in Seats.Where(id => id != Hero))
                builder.AddGeneral(new(id, id, "", "standard:none", "wei", 4));
            const string deck = "fixture:kong-rong-deck";
            builder.AddDeck(new(deck, "孔融实牌", 4, draw, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "孔融", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Seats));
        }
    }
}
