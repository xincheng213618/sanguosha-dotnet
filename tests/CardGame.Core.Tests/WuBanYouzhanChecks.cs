using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class WuBanYouzhanChecks
{
    private const string Hero = "card:wu-ban", Skill = "card:youzhan", Mode = "identity:classic-youzhan";
    private const int Owner = 0, Victim = 1, Capped = 2, Responder = 3;
    private static readonly string[] Generals = [Hero, "fixture:youzhan-victim", "fixture:youzhan-capped", "fixture:youzhan-dodge"];

    internal static void ValidateDefinitions()
    {
        var payment = new { id = "other-loss", window = "cardsMoved", subject = "owner", optional = false,
            movementOccurrence = "perOtherOwnerLoss", sourceZones = new[] { "hand", "equipment" },
            effects = new[] { new { op = "grantNextDamageTakenBonus", target = "owner",
                targetRef = new { kind = "eventSource" }, amount = 1 } } };
        var ending = new { id = "compensate", window = "turnEnding", subject = "owner", optional = false,
            effects = new[] { new { op = "draw", target = "owner", numberExpression = "assignedRecipientDraws",
                awaitMovementTriggers = true } } };
        Load(payment);
        Load(ending);
        Reject(payment with { sourceZones = ["hand"] });
        Reject(payment with { movementOccurrence = "perOwnerBatch" });
        Reject(payment with { effects = [payment.effects[0] with { amount = 0 }] });
        Reject(payment with { effects = [payment.effects[0] with { targetRef = new { kind = "owner" } }] });
        Reject(ending with { id = "unknown-distribution" });
        Reject(ending with { effects = [ending.effects[0] with { awaitMovementTriggers = false }] });

        static void Reject(object trigger)
        {
            try { Load(trigger); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException($"Invalid declaration accepted: {JsonSerializer.Serialize(trigger)}");
        }

        static void Load(object trigger) => SkillProgramCatalog.Load(JsonSerializer.Serialize(new
        {
            schemaVersion = SkillProgramCatalog.RulesSchemaVersion,
            skills = new[] { new { id = Skill, revision = 1, triggers = new[] { trigger } } }
        }), JsonSerializer.Serialize(new
        {
            schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
            skills = new Dictionary<string, object> { [Skill] = new { name = "诱战", description = "失牌与受伤" } }
        }));
    }

    internal static void Run()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 64).ToArray();
        var (probe, _) = Start(stock);
        var opening = Hand(probe, Owner);
        var otherDuel = Hand(probe, Capped)[0];
        foreach (var id in opening.Take(6))
            stock[id - 1] = new("standard:dismantlement", Suit.Spade, 3);
        foreach (var id in new[] { opening[6], opening[7], otherDuel })
            stock[id - 1] = new("standard:duel", Suit.Spade, 1);
        stock[opening[8] - 1] = new("standard:slash", Suit.Club, 7);

        var (game, registry) = Start(stock);
        Require(registry.Generals[Hero] is { BaseHp: 4, FactionId: "shu", Gender: GeneralGender.Male } wuBan &&
            wuBan.SkillIds.SequenceEqual([Skill]), "Wu Ban has the locked Youzhan skill.");
        var earned = new List<int>
        {
            Dismantle(game, opening[0], Victim),
            Dismantle(game, opening[1], Victim)
        };
        CheckExpiry(Cold(game, registry), registry, earned, otherDuel);

        game = Cold(game, registry);
        Duel(game, Owner, opening[6], 3);
        Duel(game, Owner, opening[7], 1);
        foreach (var id in opening.Skip(2).Take(4))
            earned.Add(Dismantle(game, id, Capped));
        var start = game.CardMovements.Count;
        var hp = View(game, Responder).Hp;
        Play(game, Owner, opening[8], Responder);
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: Responder }, "The third opponent may answer Slash.");
        game = Cold(game, registry);
        Answer(game, choice => choice.Cards.Count == 1);
        AtPlay(game, Owner);
        earned.Add(Draws(game, start, Owner).Single());
        Require(View(game, Responder).Hp == hp && Hand(game, Responder).Length == 8 &&
            Hand(game, Owner).SequenceEqual(earned.Order()) && earned.Distinct().Count() == 7,
            "A physical Dodge counts as one loss, including when it finishes in the discard pile. All seven draws are in hand.");

        game = Cold(game, registry);
        start = game.CardMovements.Count;
        End(game, Owner);
        AtPlay(game, Victim);
        Require(Hand(game, Owner).SequenceEqual(earned.Order()) && Draws(game, start, Owner).Length == 0 &&
            Draws(game, start, Victim).Length == 0 && Hand(game, Victim).Length == 7 &&
            Draws(game, start, Capped).Length == 3 && Hand(game, Capped).Length == 8 &&
            Draws(game, start, Responder).Length == 1 && Hand(game, Responder).Length == 9,
            "With no ordinary draws, Wu Ban keeps all exempt cards. The damaged opponent draws zero, four losses pay three, one pays one.");
        ReplayAll(game, registry);
    }

    internal static void PairResponse()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 64).ToArray();
        var (probe, _) = Start(stock);
        var duel = Hand(probe, Owner)[0];
        var spear = Hand(probe, Victim)[0];
        stock[duel - 1] = new("standard:duel", Suit.Club, 1);
        stock[spear - 1] = new("fixture:youzhan-spear", Suit.Spade, 12);
        var (game, registry) = Start(stock);
        End(game, Owner);
        var discard = Next(game);
        Accept(game, new DiscardCardsCommand(Owner, discard.ValidCardIds.Where(id => id != duel)
            .Take(discard.RequiredCardCount).ToArray(), discard.PromptId, game.Revision));
        AtPlay(game, Victim);
        var equip = game.GetLegalActions(Victim).Single(a => a.CardId == spear && a.Kind == LegalActionKind.Equip);
        Accept(game, new PlayCardCommand(Victim, spear, equip.TargetSeats, game.Revision, P(game)!.PromptId, equip.PlayedCardKind));
        for (var i = 1; i <= 3; i++)
        {
            AtPlay(game, i);
            End(game, i);
        }
        AtPlay(game, Owner);
        var start = game.CardMovements.Count;
        Play(game, Owner, duel, Victim);
        Reach(game, p => p is { Kind: DecisionKind.RespondSlash, PlayerSeat: Victim });
        game = Cold(game, registry);
        Answer(game, c => c.Parameters.GetValueOrDefault("response") == "zhangba-slash");
        if (Next(game) is { Kind: DecisionKind.RespondSlash, PlayerSeat: Owner })
            Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, Owner);
        var costs = game.CardMovements.Skip(start).Where(m => m.From == CardLocation.Hand(Victim) &&
            m.To == CardLocation.Processing).ToArray();
        var draws = Draws(game, start, Owner).Length;
        Require(costs.Length == 2 && costs[0].BatchId == costs[1].BatchId && draws == 1,
            $"Two cards in one Slash response must give one draw. Batches {string.Join(",", costs.Select(m => m.BatchId))}, draws {draws}.");
        ReplayAll(game, registry);
    }

    private static void CheckExpiry(GameEngine game, ContentRegistry registry, IReadOnlyList<int> earned, int otherDuel)
    {
        var counted = Hand(game, Owner).Except(earned).ToArray();
        var limit = View(game, Owner).Hp;
        End(game, Owner);
        var discard = Next(game);
        Require(discard is { Kind: DecisionKind.DiscardCards, PlayerSeat: Owner } &&
            discard.RequiredCardCount == counted.Length - limit && discard.ValidCardIds.Order().SequenceEqual(counted) &&
            !game.Submit(new DiscardCardsCommand(Owner, [earned[0]], discard.PromptId, game.Revision)).Accepted,
            "Only the two cards drawn for actual losses are exempt. They cannot pay a hand-limit discard.");
        game = Cold(game, registry);
        var start = game.CardMovements.Count;
        Accept(game, new DiscardCardsCommand(Owner, counted.Take(discard.RequiredCardCount).ToArray(), discard.PromptId, game.Revision));
        AtPlay(game, Victim);
        Require(Draws(game, start, Victim).Length == 2 && Hand(game, Victim).Length == 9 &&
            Draws(game, start, Capped).Length == 0 && Draws(game, start, Responder).Length == 0,
            "The same two losses earn two cards if the opponent remains undamaged. Untouched players get nothing.");
        End(game, Victim);
        AtPlay(game, Capped);
        Duel(game, Capped, otherDuel, 1);
        End(game, Capped);
        AtPlay(game, Responder);
        End(game, Responder);
        AtPlay(game, Owner);
        End(game, Owner);
        var expired = Next(game);
        Require(expired is { Kind: DecisionKind.DiscardCards, PlayerSeat: Owner, RequiredCardCount: 2 } &&
            expired.ValidCardIds.Order().SequenceEqual(Hand(game, Owner)) && earned.All(id => expired.ValidCardIds.Contains(id)),
            "On Wu Ban's next turn both previously exempt physical cards count toward the limit again.");
        ReplayAll(game, registry);
    }

    private static int Dismantle(GameEngine game, int card, int target)
    {
        var start = game.CardMovements.Count;
        var before = Hand(game, target);
        Play(game, Owner, card, target);
        Require(Next(game) is { Kind: DecisionKind.SelectTargetCard } pick && pick.TargetSeat == target,
            "Dismantlement offers the target's real hand.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("slot-index") == "0");
        AtPlay(game, Owner);
        var draw = Draws(game, start, Owner).Single();
        Require(before.Except(Hand(game, target)).Count() == 1 && Hand(game, Owner).Contains(draw),
            "Losing one card to Dismantlement gives Wu Ban exactly one real card.");
        return draw;
    }

    private static void Duel(GameEngine game, int actor, int card, int expected)
    {
        var start = game.CardMovements.Count;
        var hp = View(game, Victim).Hp;
        Play(game, actor, card, Victim);
        if (Next(game) is { Kind: DecisionKind.RespondSlash, PlayerSeat: Victim })
            Answer(game, choice => choice.Cards.Count == 0);
        AtPlay(game, actor);
        Require(View(game, Victim).Hp == hp - expected && Draws(game, start, Owner).Length == 0,
            $"The actual Duel deals {expected} damage without rewarding Wu Ban for his own costs or out-of-turn losses.");
    }

    private static void Play(GameEngine game, int actor, int card, int target) =>
        Accept(game, new PlayCardCommand(actor, card, [target], game.Revision, P(game)!.PromptId));
    private static void End(GameEngine game, int seat) => Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static int[] Hand(GameEngine game, int seat) => View(game, seat).Hand.Select(card => card.Id).Order().ToArray();
    private static int[] Draws(GameEngine game, int start, int seat) => game.CardMovements.Skip(start)
        .Where(move => move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(seat)).Select(move => move.CardId).ToArray();
    private static void AtPlay(GameEngine game, int seat) =>
        Require(Next(game) is { Kind: DecisionKind.PlayCard } play && play.PlayerSeat == seat, $"Expected seat {seat}'s Play prompt.");

    private static PendingDecision Next(GameEngine game)
    {
        Reach(game, _ => true);
        return P(game)!;
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var copy = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, copy);
        return copy;
    }

    private static void ReplayAll(GameEngine game, ContentRegistry registry) =>
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

    private static void AssertSame(GameEngine game, GameEngine copy) => Require(game.CardMovements.SequenceEqual(copy.CardMovements) &&
        Enumerable.Range(0, 4).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(copy.CreateSnapshot(seat))),
        "Cold recovery and replay preserve actual cards, damage, pending choices and all four player views.");

    private static (GameEngine, ContentRegistry) Start(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = true, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        AtPlay(game, Owner);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-wu-ban-youzhan", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            builder.AddCard(new("fixture:youzhan-spear", "丈八蛇矛", "装备牌", "两张手牌当杀。",
                CardKind.ZhangbaSerpentSpear, AiTags: new Dictionary<string, string>
                { ["slot"] = "weapon", ["conversion"] = "two-hand-cards-as-slash" }));
            foreach (var peer in Generals.Skip(1))
                builder.AddGeneral(new(peer, peer, "", "standard:none", "qun", 12));
            const string deck = "fixture:wu-ban-youzhan-deck";
            builder.AddDeck(new(deck, "诱战实牌", 9, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "诱战失牌与伤害", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
