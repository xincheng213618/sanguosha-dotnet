using System.Text.Json.Nodes;
using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class ClanXunGuanChecks
{
    private const string Hero = "clan:xun-guan", Dunji = "clan:dunji", YunyingSkill = "clan:yunying",
        SharedDaojie = "clan:xun-chen-daojie", Mode = "identity:classic-xun-guan";
    private const int Owner = 0;
    private static readonly string[] Generals = [Hero, "fixture:xun-guan-next", "fixture:xun-guan-peer", "fixture:xun-guan-last"];
    private static readonly ContentDeckPhysicalCard Slash = new("standard:slash", Suit.Spade, 7);
    private static readonly ContentDeckPhysicalCard Duel = new("standard:duel", Suit.Club, 1);
    private static readonly ContentDeckPhysicalCard BlackDodge = new("standard:dodge", Suit.Club, 8);

    internal static void Loader()
    {
        static string Read(string suffix)
        {
            var assembly = typeof(StandardContentPackage).Assembly;
            var resource = assembly.GetManifestResourceNames().Single(n =>
                n.EndsWith("clan-xun-guan." + suffix + ".json", StringComparison.Ordinal));
            using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
            return reader.ReadToEnd();
        }

        var rules = JsonNode.Parse(SkillProgramTestJson.VersionedEmbeddedRules(Read("rules")))!;
        var presentation = Read("presentation");
        _ = SkillProgramCatalog.Load(rules.ToJsonString(), presentation);
        Reject(0, t => t["includeResponseUses"] = false);
        Reject(0, t => t["ownerRelation"] = "observer");
        Reject(0, t => t["optional"] = true);
        Reject(1, t => t["turnOwnerScope"] = "own");
        Reject(1, t => t["effects"]!.AsArray().RemoveAt(0));
        Reject(1, t => t["effects"]!.AsArray().RemoveAt(1));

        void Reject(int index, Action<JsonNode> mutate)
        {
            var copy = rules.DeepClone();
            mutate(copy["skills"]![index]!["triggers"]![0]!);
            try { _ = SkillProgramCatalog.Load(copy.ToJsonString(), presentation); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException("The loader accepted a partial exchange or ending-phase contract.");
        }
    }

    internal static void Counterspell()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, 2);
        var counter = Hand(probe, Owner)[0];
        var trick = Hand(probe, 1)[0];
        var payment = Hand(probe, 2)[0];
        stock[counter - 1] = new("standard:nullification", Suit.Spade, 11);
        stock[trick - 1] = new("standard:draw_two", Suit.Heart, 7);
        var (game, registry) = Opening(stock, 2);
        End(game, Owner);
        AtPlay(game, 1);
        Play(game, 1, trick);
        Require(Next(game) is { Kind: DecisionKind.Nullification, PlayerSeat: Owner }, "Xun Guan can counter Draw Two.");
        Answer(game, c => c.Cards.SequenceEqual([counter]));
        PickHolder(game, 2);
        game = Cold(game, registry);
        Pay(game, payment);
        if (Next(game) is { Kind: DecisionKind.Nullification, PlayerSeat: 2 })
            Answer(game, c => c.Parameters.GetValueOrDefault("response") == "pass");
        AtPlay(game, 1);
        Require(Hand(game, 1).Length == 1 && Hand(game, 2).Contains(counter) &&
            game.CardMovements.Count(m => m.CardId == payment && m.To == CardLocation.DiscardPile) == 1,
            "The exchanged counterspell still cancels the original trick and remains in its new hand.");
        ReplayAll(game, registry);
    }

    internal static void Ai()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(Enumerable.Repeat(Slash, 64).ToArray(), 4));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = -1, HumanRole = null, ModeId = Mode,
            AiPolicyVersion = AiDecisionPolicy.CurrentVersion, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        bool Completed() => game.Events.Any(e => e.Payload is ProgramBindingResolvedEvent
            { SkillId: Dunji, Activated: true, Completed: true }) &&
            game.CardMovements.Any(m => m.From == CardLocation.Processing && m.To == CardLocation.DiscardPile);
        for (var step = 0; step < 350 && game.State.Winner == Winner.None && !Completed(); ++step)
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        var owner = game.State.Players.Single(p => p.GeneralId == Hero).Seat;
        Require(Completed() && game.CardMovements.Any(m => m.From == CardLocation.Processing &&
                m.To.Zone == CardZoneKind.Hand && game.CardMovements.Any(original =>
                    original.CardId == m.CardId && original.From == CardLocation.Hand(owner) &&
                    original.To == CardLocation.Processing && original.Sequence < m.Sequence)),
            "The AI selects a holder and completes a real Dunji exchange for Xun Guan's played Slash.");
        ReplayAll(game, registry);
    }

    internal static void Exchange()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, 3);
        var hand = Hand(probe, Owner);
        var other = Hand(probe, 2);
        var response = Hand(probe, 1)[0];
        stock[hand[0] - 1] = stock[response - 1] = Slash;
        stock[hand[1] - 1] = Duel;
        var (game, registry) = Opening(stock, 3);
        Require(registry.Generals[Hero] is { FactionId: "qun", BaseHp: 3, Gender: GeneralGender.Female } hero &&
            hero.SkillIds.SequenceEqual([Dunji, YunyingSkill, SharedDaojie]), "Clan Xun Guan uses the shared Xun clan Daojie.");
        Play(game, Owner, hand[0], 1);
        var offer = Next(game);
        Require(offer.PlayerSeat == Owner && offer.Choices.All(c => Action(c) == "dunji-target" && c.Cards.Count == 0) &&
            offer.Choices.Select(c => c.Targets.Single()).Order().SequenceEqual([0, 1, 2, 3]),
            "The mandatory first black use can select any player with hand cards, including its user.");
        var self = Cold(game, registry);
        PickHolder(game, 2);
        var privateChoice = Next(game);
        Require(privateChoice is { PlayerSeat: 2, IsPrivate: true } &&
            privateChoice.Choices.All(c => Action(c) == "dunji-exchange" && c.Cards.Count == 1) &&
            privateChoice.Choices.Select(c => c.Cards.Single()).Order().SequenceEqual(other.Order()) &&
            new[] { 0, 1, 3 }.All(seat => game.CreateSnapshot(seat) is { PendingDecision: null } view &&
                view.Players[2].Hand.Count == 0), "Only the chosen holder sees the mandatory private payment.");
        var revision = game.Revision;
        Require(!game.Submit(new AnswerPromptCommand(Owner, privateChoice.PromptId, privateChoice.Choices[0].Id, revision)).Accepted &&
            game.Revision == revision, "Xun Guan cannot answer the other player's private prompt.");
        game = Cold(game, registry);
        Pay(game, other[0]);
        Respond(game, 1, dodge: true);
        AtPlay(game, Owner);
        CheckExchange(game, hand[0], 2, other[0]);
        Play(game, Owner, hand[1], 1);
        PassDuel(game, 1);
        AtPlay(game, Owner);
        Require(View(game, 1).Hp == 7 && game.CardMovements.Any(m => m.CardId == hand[1] && m.To == CardLocation.DiscardPile),
            "The second black card in the same turn resolves normally without another exchange.");
        ReplayAll(game, registry);

        PickHolder(self, Owner);
        Pay(self, hand[2]);
        Respond(self, 1, dodge: true);
        AtPlay(self, Owner);
        CheckExchange(self, hand[0], Owner, hand[2]);
        Require(!self.GetLegalActions(Owner).Any(a => a.CardId == hand[0]), "Regaining the Slash does not refund its use.");
        for (var seat = 0; seat < 4; ++seat)
        {
            End(self, seat);
            AtPlay(self, (seat + 1) % 4);
        }
        self = Cold(self, registry);
        Play(self, Owner, hand[0], 3);
        PickHolder(self, 1);
        Pay(self, response);
        Respond(self, 3, dodge: true);
        AtPlay(self, Owner);
        CheckExchange(self, hand[0], 1, response);
        ReplayAll(self, registry);
    }

    internal static void Yunying()
    {
        foreach (var cap in new[] { false, true })
        {
            var stock = Stock();
            var size = cap ? 5 : 4;
            var (probe, _) = Opening(stock, size);
            var hand = Hand(probe, Owner);
            var exchange = Hand(probe, 1)[0];
            var avoid = Hand(probe, 2)[0];
            var materials = cap ? hand[2..] : hand[1..3];
            stock[hand[0] - 1] = Slash;
            stock[exchange - 1] = stock[avoid - 1] = BlackDodge;
            foreach (var id in materials) stock[id - 1] = BlackDodge;
            if (cap)
            {
                stock[hand[1] - 1] = Duel;
                stock[Hand(probe, 3)[0] - 1] = Slash;
            }
            var (game, registry) = Opening(stock, size);
            Play(game, Owner, hand[0], 1);
            PickHolder(game, 1);
            Pay(game, exchange);
            Respond(game, 1, dodge: false);
            AtPlay(game, Owner);
            Require(View(game, 1).Hp == 7, "The exchange leaves the original Slash target and damage intact.");
            if (cap)
            {
                Play(game, Owner, hand[1], 3);
                PassDuel(game, 3);
                AtPlay(game, Owner);
            }
            End(game, Owner);
            var targets = Next(game);
            Require(targets.PlayerSeat == Owner && targets.Choices.All(c => Action(c) == "yunying-slash") &&
                targets.Choices.Any(c => c.Targets.SequenceEqual([2])) && game.GetCombatDistance(Owner, 2) > game.GetAttackRange(Owner),
                "Having lost HP and a hand card, the last holder causes Yunying's mandatory unlimited-distance Slash before the draw.");
            game = Cold(game, registry);
            Answer(game, c => c.Targets.SequenceEqual([2]));
            DodgePrompt(game, 2);
            var action = game.Events.Select(e => e.Payload).OfType<CardActionAcceptedEvent>().Select(e => e.Action)
                .Last(a => a is { ActorSeat: Owner, Type: CardActionType.Use });
            Require(action.EffectiveKind == CardKind.Slash && action.TargetSeats.SequenceEqual([2]) &&
                action.PhysicalCards.Select(c => c.CardId).Order().SequenceEqual(materials.Order()) &&
                Hand(game, Owner).Length == (cap ? 0 : 1),
                "Every black hand card pays for one Slash, and the hand has not yet been replenished.");
            game = Cold(game, registry);
            var start = game.CardMovements.Count;
            Answer(game, c => c.Cards.SequenceEqual([avoid]));
            AtPlay(game, 1);
            var draws = game.CardMovements.Skip(start).Where(m => m.From == CardLocation.DrawPile &&
                m.To == CardLocation.Hand(Owner)).ToArray();
            Require(Hand(game, Owner).Length == (cap ? 5 : 4) && draws.Length == (cap ? 5 : 3) &&
                materials.Append(avoid).Append(exchange).All(id => game.CardMovements.Any(m =>
                    m.CardId == id && m.To == CardLocation.DiscardPile)) && Hand(game, 1).Contains(hand[0]),
                "The completed Slash materials and black Dodge count. The exchanged Slash in hand does not. Six black discards cap at five.");
            ReplayAll(game, registry);
        }
        LaterTurn();
        FirstBlackDuringAnotherTurn();
    }

    private static void FirstBlackDuringAnotherTurn()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, 3);
        var owner = Hand(probe, Owner);
        var holder = Hand(probe, 1);
        var counter = Hand(probe, 2)[0];
        var next = Hand(probe, 3);
        stock[owner[0] - 1] = stock[counter - 1] = Slash;
        stock[owner[1] - 1] = stock[holder[0] - 1] = stock[next[0] - 1] = BlackDodge;
        stock[holder[1] - 1] = Duel;
        var (game, registry) = Opening(stock, 3);
        Play(game, Owner, owner[0], 1);
        PickHolder(game, 1);
        Pay(game, holder[0]);
        Respond(game, 1, dodge: true);
        AtPlay(game, Owner);
        End(game, Owner);
        AtPlay(game, 1);

        // Seat 1 loses a hand card and HP in its own Duel. Xun Guan has not used a card this turn.
        Play(game, 1, holder[1], 2);
        Require(Next(game) is { PlayerSeat: 2, Kind: DecisionKind.RespondSlash }, "The second duelist answers first.");
        Answer(game, c => c.Cards.SequenceEqual([counter]));
        PassDuel(game, 1);
        AtPlay(game, 1);
        End(game, 1);
        Require(Next(game).SkillPrompt?.SkillId == YunyingSkill, "The previous holder qualifies for both Yunying effects.");
        Answer(game, c => Action(c) == "yunying-slash" && c.Targets.SequenceEqual([3]));
        PickHolder(game, 3);
        game = Cold(game, registry);
        Pay(game, next[0]);
        DodgePrompt(game, 3);
        Answer(game, c => c.Cards.SequenceEqual([next[1]]));
        AtPlay(game, 2);
        CheckExchange(game, owner[1], 3, next[0]);
        Require(Hand(game, Owner).Length == 3 && Hand(game, Owner).Contains(owner[2]),
            "The new Dunji exchange inside Yunying does not cancel the earlier holder's draw to three black discards.");
        ReplayAll(game, registry);
    }

    private static void LaterTurn()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, 2);
        var slash = Hand(probe, Owner)[0];
        var cost = Hand(probe, 1)[0];
        stock[slash - 1] = Slash;
        stock[cost - 1] = BlackDodge;
        var (game, registry) = Opening(stock, 2);
        Play(game, Owner, slash, 1);
        PickHolder(game, 1);
        Pay(game, cost);
        Respond(game, 1, dodge: true);
        AtPlay(game, Owner);
        End(game, Owner);
        AtPlay(game, 1);
        Require(Hand(game, Owner).Length == 1, "One earlier black discard does not grow an existing one-card hand.");
        game = Cold(game, registry);
        Play(game, 1, slash, Owner);
        Respond(game, Owner, dodge: true);
        AtPlay(game, 1);
        Require(Hand(game, Owner).Length == 0, "The previous holder lost a card, but no one lost HP.");
        End(game, 1);
        AtPlay(game, 2);
        Require(Hand(game, Owner).Length == 1, "Yunying retains the holder across turns and counts only this turn's black discard.");
        ReplayAll(game, registry);
    }

    internal static void Cards()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, 2);
        var hand = Hand(probe, Owner);
        var slash = Hand(probe, 1)[0];
        var payment = Hand(probe, 2)[0];
        stock[hand[0] - 1] = BlackDodge;
        stock[slash - 1] = Slash;
        var (response, responseRegistry) = Opening(stock, 2);
        var hp = View(response, Owner).Hp;
        End(response, Owner);
        AtPlay(response, 1);
        Play(response, 1, slash, Owner);
        DodgePrompt(response, Owner);
        Answer(response, c => c.Cards.SequenceEqual([hand[0]]));
        PickHolder(response, 2);
        Require(Next(response).PlayerSeat == 2, "The holder exchanges for the black Dodge during the attack.");
        response = Cold(response, responseRegistry);
        Pay(response, payment);
        AtPlay(response, 1);
        Require(View(response, Owner).Hp == hp && !response.Events.Any(e => e.Payload is DamageAppliedEvent) &&
            Hand(response, 2).Contains(hand[0]) && !Hand(response, 2).Contains(payment) &&
            response.CardMovements.Any(m => m.CardId == hand[0] && m.From.Zone is CardZoneKind.Processing or CardZoneKind.DiscardPile &&
                m.To == CardLocation.Hand(2)) &&
            response.CardMovements.Count(m => m.CardId == payment && m.From == CardLocation.Processing &&
                m.To == CardLocation.DiscardPile) == 1 &&
            response.CardMovements.Any(m => m.CardId == slash && m.To == CardLocation.DiscardPile),
            "The exchanged Dodge still prevents damage and its replacement finishes the response exactly once.");
        ReplayAll(response, responseRegistry);

        stock = Stock();
        stock[hand[0] - 1] = new("standard:crossbow", Suit.Club, 1);
        var (equipment, equipmentRegistry) = Opening(stock, 2);
        Play(equipment, Owner, hand[0]);
        PickHolder(equipment, 2);
        equipment = Cold(equipment, equipmentRegistry);
        Pay(equipment, payment);
        AtPlay(equipment, Owner);
        CheckExchange(equipment, hand[0], 2, payment);
        Require(View(equipment, Owner).Equipment.Count == 0 &&
            !equipment.CardMovements.Any(m => m.To == CardLocation.Equipment(Owner)),
            "Neither the exchanged Crossbow nor its replacement ever enters the equipment zone.");
        ReplayAll(equipment, equipmentRegistry);

        stock = Stock();
        stock[hand[0] - 1] = new("standard:draw_two", Suit.Club, 6);
        var (black, blackRegistry) = Opening(stock, 2);
        var hpBefore = View(black, Owner).Hp;
        Play(black, Owner, hand[0]);
        PickHolder(black, 2);
        Pay(black, payment);
        AtPlay(black, Owner);
        CheckExchange(black, hand[0], 2, payment);
        Require(Hand(black, Owner).Length == 3 && View(black, Owner).Hp == hpBefore,
            "The trick still draws two. Daojie cannot take the exchanged material a second time.");
        ReplayAll(black, blackRegistry);

        stock[hand[0] - 1] = new("standard:indulgence", Suit.Club, 6);
        var (delayed, delayedRegistry) = Opening(stock, 2);
        Play(delayed, Owner, hand[0], 1);
        PickHolder(delayed, 2);
        Pay(delayed, payment);
        AtPlay(delayed, Owner);
        CheckExchange(delayed, hand[0], 2, payment);
        Require(View(delayed, 1).Judgment.Count == 0, "An exchanged delayed trick cannot attach a second time.");
        ReplayAll(delayed, delayedRegistry);

        stock[hand[0] - 1] = new("standard:indulgence", Suit.Heart, 6);
        stock[hand[1] - 1] = new("standard:draw_two", Suit.Heart, 7);
        var (tricks, trickRegistry) = Opening(stock, 2);
        var before = View(tricks, Owner).Hp;
        Play(tricks, Owner, hand[0], 1);
        AtPlay(tricks, Owner);
        Require(View(tricks, 1).Judgment.Single().Id == hand[0], "The red delayed trick reaches the judgment zone.");
        Play(tricks, Owner, hand[1]);
        Require(Next(tricks).SkillPrompt?.SkillId == SharedDaojie,
            "A delayed trick does not spend Xun Guan's first non-damage ordinary trick opportunity.");
        Answer(tricks, c => c.Parameters.GetValueOrDefault("verb") == "lose-hp");
        Require(Next(tricks).Choices.Any(c => c.Parameters.GetValueOrDefault("verb") == "clansman" &&
            c.Targets.SequenceEqual([Owner])), "The shared clan delivery is available after paying HP.");
        tricks = Cold(tricks, trickRegistry);
        Answer(tricks, c => c.Targets.SequenceEqual([Owner]));
        AtPlay(tricks, Owner);
        Require(View(tricks, Owner).Hp == before - 1 && Hand(tricks, Owner).Contains(hand[1]) &&
            View(tricks, 1).Judgment.Single().Id == hand[0], "Daojie retrieves only the ordinary trick.");
        ReplayAll(tricks, trickRegistry);
    }

    internal static void Daojie()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, 2);
        var trick = Hand(probe, Owner)[0];
        stock[trick - 1] = new("standard:draw_two", Suit.Heart, 7);
        var (game, registry) = Opening(stock, 2);
        var hp = View(game, Owner).Hp;
        Play(game, Owner, trick);
        Require(Next(game).SkillPrompt?.SkillId == SharedDaojie, "A red support trick reaches the existing clan skill.");
        Answer(game, c => c.Parameters.GetValueOrDefault("verb") == "lose-skill" &&
            c.Parameters.GetValueOrDefault("lost-skill") == SharedDaojie);
        Require(Next(game).Choices.Any(c => c.Parameters.GetValueOrDefault("verb") == "clansman" && c.Targets.SequenceEqual([Owner])),
            "The original clan effect remains payable to Xun Guan after losing Daojie.");
        game = Cold(game, registry);
        Answer(game, c => c.Targets.SequenceEqual([Owner]));
        AtPlay(game, Owner);
        Require(View(game, Owner).Hp == hp && Hand(game, Owner).Length == 4 && Hand(game, Owner).Contains(trick) &&
            View(game, Owner).Skills!.All(s => s.ContentId != SharedDaojie) &&
            game.Events.Any(e => e.Payload is CharacterSkillsLostEvent lost && lost.Seat == Owner &&
                lost.SkillIds.SequenceEqual([SharedDaojie])), "Giving up Daojie returns the exact trick after its two-card draw.");
        ReplayAll(game, registry);
    }

    private static string? Action(PromptChoice c) => c.Parameters.GetValueOrDefault("program-action");
    private static void PickHolder(GameEngine game, int seat)
    {
        Require(Next(game).PlayerSeat == Owner, "Xun Guan chooses the holder.");
        Answer(game, c => Action(c) == "dunji-target" && c.Targets.SequenceEqual([seat]));
    }

    private static void Pay(GameEngine game, int id)
    {
        Next(game);
        Answer(game, c => Action(c) == "dunji-exchange" && c.Cards.SequenceEqual([id]));
    }

    private static void CheckExchange(GameEngine game, int original, int holder, int replacement) =>
        Require(Hand(game, holder).Contains(original) && !Hand(game, holder).Contains(replacement) &&
            game.CardMovements.Any(m => m.CardId == original && m.From == CardLocation.Processing && m.To == CardLocation.Hand(holder)) &&
            game.CardMovements.Any(m => m.CardId == replacement && m.From == CardLocation.Hand(holder) && m.To == CardLocation.Processing) &&
            game.CardMovements.Count(m => m.CardId == replacement && m.From == CardLocation.Processing && m.To == CardLocation.DiscardPile) == 1,
            "The used entity enters the selected hand and the replacement follows the original use into discard.");

    private static void DodgePrompt(GameEngine game, int seat) =>
        Require(Next(game) is { Kind: DecisionKind.RespondDodge } prompt && prompt.PlayerSeat == seat,
            $"Seat {seat} responds to the Slash.");

    private static void Respond(GameEngine game, int seat, bool dodge)
    {
        DodgePrompt(game, seat);
        Answer(game, c => c.Cards.Count == (dodge ? 1 : 0));
    }

    private static void PassDuel(GameEngine game, int seat)
    {
        Require(Next(game) is { Kind: DecisionKind.RespondSlash } prompt && prompt.PlayerSeat == seat,
            "The Duel proceeds to the requested Slash.");
        Answer(game, c => c.Cards.Count == 0);
    }

    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static void End(GameEngine game, int seat) =>
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
    private static void ReplayAll(GameEngine game, ContentRegistry registry) =>
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    private static ContentDeckPhysicalCard[] Stock() =>
        Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 64).ToArray();

    private static (GameEngine Game, ContentRegistry Registry) Opening(ContentDeckPhysicalCard[] stock, int hand)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, hand));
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

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, int hand) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-clan-xun-guan", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            foreach (var peer in Generals.Skip(1))
                builder.AddGeneral(new(peer, peer, "", "standard:none", "qun", 8));
            const string deck = "fixture:clan-xun-guan-deck";
            builder.AddDeck(new(deck, "族荀灌实牌", hand, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "族荀灌", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
