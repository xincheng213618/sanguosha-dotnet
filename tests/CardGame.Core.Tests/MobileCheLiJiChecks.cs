using System.Text.Json.Nodes;
using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class MobileCheLiJiChecks
{
    private const int Owner = 0;
    private const string Hero = "mobile:che-li-ji", Mode = "identity:classic-che-li-ji";
    private static readonly string[] Generals = [Hero, "fixture:che-li-ji-next", "fixture:che-li-ji-peer", "fixture:che-li-ji-previous"];

    internal static void Loader()
    {
        static string Read(string suffix)
        {
            var assembly = typeof(StandardContentPackage).Assembly;
            var name = assembly.GetManifestResourceNames().Single(n =>
                n.EndsWith("mobile-che-li-ji." + suffix + ".json", StringComparison.Ordinal));
            using var reader = new StreamReader(assembly.GetManifestResourceStream(name)!);
            return reader.ReadToEnd();
        }
        var rules = JsonNode.Parse(SkillProgramTestJson.VersionedEmbeddedRules(Read("rules")))!;
        var presentation = Read("presentation");
        _ = SkillProgramCatalog.Load(rules.ToJsonString(), presentation);
        Reject(s => s[0]!["triggers"]![0]!["condition"] = new JsonObject { ["kind"] = "cardUseCausedDamage" });
        Reject(s => s[0]!["triggers"]![0]!["cardKinds"]![0] = "duel");
        Reject(s => s[1]!["triggers"]![0]!["effects"]![1]!["awaitMovementTriggers"] = false);
        Reject(s => s[1]!["triggers"]![0]!["effects"]![1]!["sourceBind"] = "other");

        void Reject(Action<JsonNode> mutate)
        {
            var copy = rules.DeepClone();
            mutate(copy["skills"]!);
            try { _ = SkillProgramCatalog.Load(copy.ToJsonString(), presentation); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException("The loader accepted an invalid pursuit or intervening discard.");
        }
    }

    internal static void Ai()
    {
        // Either initial neighbor can Dodge. The opposite player cannot.
        var stock = Stock();
        var (probe, _) = Start();
        for (var i = 0; i < 100 && probe.State.Players.Count(p => p.HandCount == 4) != 4; ++i)
            Accept(probe, new AdvanceOneStepCommand(probe.Revision));
        var actor = probe.State.Players.Single(p => p.GeneralId == Hero).Seat;
        var opposite = (actor + 2) % 4;
        foreach (var id in Hand(probe, actor).Concat(Hand(probe, opposite)))
            stock[id - 1] = new("standard:slash", Suit.Spade, 7);

        var (game, registry) = Start();
        bool Hit() => game.Events.Any(e => e.Payload is DamageAppliedEvent hit &&
            hit.SourceSeat == actor && hit.TargetSeat == opposite);
        for (var step = 0; step < 400 && game.State.Winner == Winner.None && !Hit(); ++step)
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        // The host command may advance several turns. Inspect only the first pursuit through its damage.
        var beforeHit = game.Events.Select(e => e.Payload).TakeWhile(e => e is not DamageAppliedEvent hit ||
            hit.SourceSeat != actor || hit.TargetSeat != opposite).ToArray();
        Require(Hit() && View(game, actor).GeneralId == Hero &&
            beforeHit.OfType<CardActionAcceptedEvent>().Any(e =>
                e.Action is { Type: CardActionType.Use, EffectiveKind: CardKind.Slash, PhysicalCards.Count: 0 } chase &&
                chase.ActorSeat == actor && chase.TargetSeats.SequenceEqual([opposite])) &&
            beforeHit.OfType<CardMovedEvent>().Count(m =>
                m.From == CardLocation.Hand(opposite) && m.To == CardLocation.DiscardPile) == 2,
            "AI Che Li Ji pursues past a Dodge, strips two cards from the opposite player and hits.");
        ReplayAll(game, registry);

        (GameEngine, ContentRegistry) Start()
        {
            var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, 4));
            var game = GameEngine.CreateStandard(new GameOptions
            {
                Seed = 7, PlayerCount = 4, HumanSeat = -1, HumanRole = null, ModeId = Mode,
                AiPolicyVersion = AiDecisionPolicy.CurrentVersion, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
            }, registry);
            Accept(game, new StartGameCommand());
            return (game, registry);
        }
    }

    internal static void Chase()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, 3);
        var hand = Hand(probe, Owner);
        stock[hand[0] - 1] = new("standard:fire_slash", Suit.Heart, 4);
        stock[hand[1] - 1] = new("standard:slash", Suit.Spade, 7);
        var (opening, registry) = Opening(stock, 3);
        Require(registry.Generals[Hero] is { FactionId: "qun", Gender: GeneralGender.Male, BaseHp: 4 } hero &&
            hero.SkillIds.SequenceEqual(["mobile:qucheng", "mobile:qiangyong"]) &&
            opening.GetAttackRange(Owner) < opening.GetCombatDistance(Owner, 2),
            "Che Li Ji starts with both skills and cannot normally reach the opposite seat.");
        foreach (var first in new[] { 1, 3 })
        {
            var last = 4 - first;
            var game = Cold(opening, registry);
            Play(game, Owner, hand[0], first);
            Respond(game, first, dodge: true);
            DodgePrompt(game, 2);
            var two = Cold(game, registry);
            Respond(two, 2, dodge: false);
            AtPlay(two, Owner);
            Require(Hand(two, 2).Length == 1 && View(two, 2).Hp == 7 &&
                View(two, last).Hp == 8 && Hand(two, last).Length == 3,
                "The first follow-up discards two, deals one normal damage, and stops when it hits.");
            VerifyChain(two, registry, hand[1], first, 2);

            Respond(game, 2, dodge: true);
            DodgePrompt(game, last);
            var loop = Cold(game, registry);
            Respond(loop, last, dodge: true);
            AtPlay(loop, Owner);
            Require(Enumerable.Range(1, 3).All(s => View(loop, s).Hp == 8 && Hand(loop, s).Length == 2) &&
                !loop.Events.Any(e => e.Payload is DamageAppliedEvent),
                "Three Dodges stop the chain before it can attack its source.");
            VerifyChain(loop, registry, hand[1], first, 2, last);

            game = Cold(game, registry);
            var original = Hand(game, last);
            var start = game.CardMovements.Count;
            Respond(game, last, dodge: false);
            AtPlay(game, Owner);
            var lost = game.CardMovements.Skip(start).Where(m => m.From == CardLocation.Hand(last) &&
                m.To == CardLocation.DiscardPile).Select(m => m.CardId);
            Require(lost.Order().SequenceEqual(original.Order()) && original.Length == 3 && Hand(game, last).Length == 0 &&
                game.Events.Select(e => e.Payload).OfType<DamageAppliedEvent>().Single() is
                    { SourceSeat: Owner, Amount: 2, Nature: DamageNature.Normal } hit && hit.TargetSeat == last &&
                View(game, last).Hp == 6,
                "Both refunded Slashes still count. The third strips all three cards before the empty-hand damage bonus.");
            VerifyChain(game, registry, hand[1], first, 2, last);
        }
        SeparateUses();
    }

    private static void SeparateUses()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, 4);
        var hand = Hand(probe, Owner);
        stock[hand[0] - 1] = new("standard:crossbow", Suit.Club, 1);
        foreach (var id in hand.Skip(1)) stock[id - 1] = new("standard:slash", Suit.Spade, 7);
        var (game, registry) = Opening(stock, 4);
        Play(game, Owner, hand[0]);
        AtPlay(game, Owner);
        var empty = Cold(game, registry);
        Play(empty, Owner, hand[1], 3);
        Respond(empty, 3, dodge: true);
        Respond(empty, 2, dodge: true);
        Respond(empty, 1, dodge: false);
        AtPlay(empty, Owner);
        Require(View(empty, 1) is { HandCount: 1, Hp: 7 }, "The third Slash leaves one card.");
        Play(empty, Owner, hand[2], 1);
        Respond(empty, 1, dodge: false);
        AtPlay(empty, Owner);
        Require(View(empty, 1) is { HandCount: 0, Hp: 5 }, "Discard fewer than X when only one card remains.");
        Play(empty, Owner, hand[3], 1);
        if (Next(empty).Kind == DecisionKind.RespondDodge) Respond(empty, 1, dodge: false);
        AtPlay(empty, Owner);
        Require(View(empty, 1) is { HandCount: 0, Hp: 3 },
            "An empty recipient takes two damage without a discard prompt.");
        ReplayAll(empty, registry);

        for (var i = 1; i <= 2; ++i)
        {
            Play(game, Owner, hand[i], 1);
            Respond(game, 1, dodge: false);
            AtPlay(game, Owner);
        }
        Require(Hand(game, 1).Length == 1 && View(game, 1).Hp == 6,
            "Two independent hits discard one then two cards, even without a pursuit.");
        for (var seat = 0; seat < 4; ++seat) End(game, seat);
        game = Cold(game, registry);
        Play(game, Owner, hand[3], 3);
        Respond(game, 3, dodge: false);
        AtPlay(game, Owner);
        Require(Hand(game, 3).Length == 3 && View(game, 3).Hp == 7,
            "The first Slash of a new turn uses a fresh count.");
        ReplayAll(game, registry);
    }

    private static void VerifyChain(GameEngine game, ContentRegistry registry, int spare, params int[] targets)
    {
        var uses = game.Events.Select(e => e.Payload).OfType<CardActionAcceptedEvent>().Select(e => e.Action)
            .Where(a => a is { ActorSeat: Owner, Type: CardActionType.Use }).ToArray();
        var recorded = game.Events.Select(e => e.Payload).OfType<CardUseDebitRecordedEvent>().Select(e => e.Debit);
        var refunded = game.Events.Select(e => e.Payload).OfType<CardUseDebitRefundedEvent>().Select(e => e.Debit);
        Require(recorded.Select(d => d.CardActionId).SequenceEqual(uses.Select(a => a.ActionId)) &&
            refunded.SequenceEqual(recorded.SkipLast(1)),
            "Refund only the exact debit of each missed Slash with a successor.");
        Require(uses.Select(a => a.TargetSeats.Single()).SequenceEqual(targets) &&
            uses[0] is { EffectiveKind: CardKind.FireSlash, PhysicalCards.Count: 1 } &&
            uses.Skip(1).All(a => a is { EffectiveKind: CardKind.Slash, PhysicalCards.Count: 0 } &&
                a.ConversionChain.Any(s => s is { SkillId: "mobile:qucheng", OwnerSeat: Owner })) &&
            Hand(game, Owner).Contains(spare) && !game.GetLegalActions(Owner).Any(a => a.CardId == spare),
            "Only the initial elemental Slash spends a card. Each pursuit is an ordinary Slash and the final use spends the quota.");
        ReplayAll(game, registry);
    }

    internal static void Distance()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, 2);
        var hand = Hand(probe, Owner);
        var horse = Hand(probe, 1)[0];
        stock[hand[0] - 1] = new("standard:slash", Suit.Spade, 7);
        stock[hand[1] - 1] = new("standard:qinggang_sword", Suit.Spade, 6);
        stock[horse - 1] = new("standard:defensive_horse", Suit.Heart, 5);
        var (game, registry) = Opening(stock, 2);
        End(game, Owner);
        Play(game, 1, horse);
        AtPlay(game, 1);
        for (var seat = 1; seat < 4; ++seat) End(game, seat);
        Require(game.GetAttackRange(Owner) < game.GetCombatDistance(Owner, 1) && NeighborsOnly(game),
            "A defensive mount does not remove a living neighbor from the initial Slash targets.");
        var armed = Cold(game, registry);
        Play(armed, Owner, hand[1]);
        AtPlay(armed, Owner);
        Require(armed.GetAttackRange(Owner) >= armed.GetCombatDistance(Owner, 2) && NeighborsOnly(armed),
            "Even with sufficient weapon range, the initial Slash cannot choose the opposite seat.");
        var revision = armed.Revision;
        Require(!armed.Submit(new PlayCardCommand(Owner, hand[0], [2], revision, P(armed)!.PromptId)).Accepted &&
            armed.Revision == revision && Hand(armed, Owner).Contains(hand[0]),
            "A forged opposite-seat target cannot pay the Slash.");

        Play(game, Owner, hand[0], 1);
        Respond(game, 1, dodge: false);
        var payment = Next(game);
        Require(payment is { PlayerSeat: Owner, Choices.Count: 2 } && payment.Choices.All(c =>
            c.Parameters.GetValueOrDefault("program-action") == "qiangyong-discard" && c.Targets.SequenceEqual([1])) &&
            payment.Choices.SelectMany(c => c.Cards).SequenceEqual([horse]) &&
            !payment.ValidCardIds.Contains(Hand(game, 1).Single()) && game.CreateSnapshot(Owner).Players[1].Hand.Count == 0,
            "Che Li Ji may choose the public mount or a hidden hand card without seeing the card's identity.");
        var equipment = Cold(game, registry);
        Answer(equipment, c => c.Cards.SequenceEqual([horse]) && c.Parameters["hand-count"] == "0");
        AtPlay(equipment, Owner);
        Require(View(equipment, 1) is { Equipment.Count: 0, HandCount: 1, Hp: 7 } &&
            equipment.CardMovements.Any(m => m.CardId == horse && m.From == CardLocation.Equipment(1) && m.To == CardLocation.DiscardPile),
            "Discarding the mount leaves one hand card, so damage remains one.");
        ReplayAll(equipment, registry);
        Answer(game, c => c.Cards.Count == 0 && c.Parameters["hand-count"] == "1");
        AtPlay(game, Owner);
        Require(View(game, 1) is { Equipment.Count: 1, HandCount: 0, Hp: 6 },
            "Discarding the last hand card increases damage even with equipment remaining.");
        ReplayAll(game, registry);
        LivingNeighbors();

        bool NeighborsOnly(GameEngine match) => match.GetLegalActions(Owner).Where(a => a.CardId == hand[0])
            .Select(a => a.TargetSeats.Single()).Order().SequenceEqual([1, 3]);
    }

    private static void LivingNeighbors()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, 2);
        var fallen = View(probe, 1).Role == Role.Rebel ? 1 : 3;
        var hand = Hand(probe, Owner);
        stock[hand[0] - 1] = new("standard:duel", Suit.Club, 1);
        stock[hand[1] - 1] = stock[Hand(probe, fallen)[0] - 1] = new("standard:slash", Suit.Spade, 7);
        var (game, registry) = Opening(stock, 2, fallen);
        Play(game, Owner, hand[0], fallen);
        Require(Next(game) is { Kind: DecisionKind.RespondSlash } duel && duel.PlayerSeat == fallen,
            "The one-HP Rebel can decline the Duel.");
        Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, Owner);
        Require(!View(game, fallen).IsAlive && game.GetLegalActions(Owner).Where(a => a.CardId == hand[1])
                .Select(a => a.TargetSeats.Single()).ToHashSet().SetEquals([2, 4 - fallen]),
            "Once a neighbor dies, the opposite seat becomes a legal initial target.");
        game = Cold(game, registry);
        Play(game, Owner, hand[1], 2);
        Respond(game, 2, dodge: true);
        Respond(game, 4 - fallen, dodge: true);
        AtPlay(game, Owner);
        ReplayAll(game, registry);
    }

    internal static void Longyin()
    {
        const int guanPing = 3;
        var stock = Stock();
        var (probe, _) = Opening(stock, 3, withGuanPing: true);
        var hand = Hand(probe, Owner);
        var cost = Hand(probe, guanPing)[0];
        stock[hand[0] - 1] = new("standard:fire_slash", Suit.Heart, 4);
        stock[hand[1] - 1] = new("standard:slash", Suit.Spade, 7);
        var (game, registry) = Opening(stock, 3, withGuanPing: true);
        Play(game, Owner, hand[0], 1);
        Require(Next(game) is { PlayerSeat: guanPing, SkillPrompt.SkillId: "classic:longyin" },
            "Guan Ping can refund Che Li Ji's first Slash.");
        Activate(game);
        Require(Next(game).PlayerSeat == guanPing, "Guan Ping pays his own card.");
        Answer(game, c => c.Cards.SequenceEqual([cost]) && c.Parameters.GetValueOrDefault("program-action") == "select-and-move-owned-card");
        DodgePrompt(game, 1);
        Require(game.CardMovements.Any(m => m.CardId == cost && m.From == CardLocation.Hand(guanPing) &&
                m.To == CardLocation.DiscardPile) &&
            game.Events.Select(e => e.Payload).OfType<CardUseDebitRefundedEvent>().Single().Debit ==
                game.Events.Select(e => e.Payload).OfType<CardUseDebitRecordedEvent>().Single().Debit,
            "Longyin has already refunded the original debit before the first Dodge.");
        game = Cold(game, registry);
        Respond(game, 1, dodge: true);
        Require(Next(game) is { PlayerSeat: guanPing, SkillPrompt.SkillId: "classic:longyin" },
            "The pursuit offers an independent Longyin decision.");
        Skip(game);
        Respond(game, 2, dodge: false);
        AtPlay(game, Owner);
        Require(View(game, 2) is { Hp: 7, HandCount: 1 },
            "Both Slashes count toward Qiangyong even though Longyin refunded the first.");
        var revision = game.Revision;
        Require(!game.Submit(new PlayCardCommand(Owner, hand[1], [1], revision, P(game)!.PromptId)).Accepted &&
            game.Revision == revision, "The pursuit spent the available quota and blocks another Slash.");
        VerifyChain(game, registry, hand[1], 1, 2);
    }

    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];

    private static void DodgePrompt(GameEngine game, int seat) =>
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, SourceSeat: Owner } prompt && prompt.PlayerSeat == seat,
            $"Seat {seat} must receive the next Slash from Che Li Ji. Got {P(game)?.Kind} for {P(game)?.PlayerSeat}.");

    private static void Respond(GameEngine game, int seat, bool dodge)
    {
        DodgePrompt(game, seat);
        Answer(game, c => c.Cards.Count == (dodge ? 1 : 0));
    }

    private static void End(GameEngine game, int seat)
    {
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
        AtPlay(game, (seat + 1) % 4);
    }

    private static void ReplayAll(GameEngine game, ContentRegistry registry) =>
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

    private static ContentDeckPhysicalCard[] Stock() =>
        Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 64).ToArray();

    private static (GameEngine Game, ContentRegistry Registry) Opening(ContentDeckPhysicalCard[] stock, int initialHand,
        int fragileSeat = -1, bool withGuanPing = false)
    {
        var fixture = new Fixture(stock, initialHand, fragileSeat, withGuanPing);
        var registry = ContentRegistry.Build(new StandardContentPackage(), fixture);
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, fixture.Seats[selection.PlayerSeat], game.Revision, selection.PromptId));
        AtPlay(game, Owner);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, int initialHand, int fragileSeat = -1,
        bool withGuanPing = false) : IGameContentPackage
    {
        internal string[] Seats { get; } = withGuanPing ? [.. Generals[..3], "classic:guan-ping"] : Generals;
        public PackageManifest Manifest { get; } = new("fixture-che-li-ji", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, withGuanPing ? [Hero, Seats[3]] : [Hero]);
            for (var seat = 1; seat < (withGuanPing ? 3 : 4); ++seat)
                builder.AddGeneral(new(Seats[seat], Seats[seat], "", "standard:none", "qun", seat == fragileSeat ? 1 : 8));
            const string deck = "fixture:che-li-ji-deck";
            builder.AddDeck(new(deck, "彻里吉实牌", initialHand, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "彻里吉", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Seats));
        }
    }
}
