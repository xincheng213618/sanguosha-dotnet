using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Lan.Shanhe;
using CardGame.Presentation;

internal static class LanHarvestChecks
{
    public static void RoomDraft()
    {
        var rooms = new CardGame.Lan.RoomDirectory(() => 13);
        var (seat, view) = rooms.Create(new("五谷", "主公", "identity:lan-8") { HumanRole = Role.Lord }, quick: true);
        var room = rooms.Get(seat.RoomId);
        void Choose(Func<CardGame.Lan.LanAction, bool> select)
        {
            var choice = view.Actions.Single(select);
            var reply = room.Submit(seat.Token, new(Guid.NewGuid(), view.Game!.Revision,
                view.Game.PendingDecision!.PromptId.Value, choice.Id));
            if (!reply.Accepted) throw new InvalidOperationException(reply.Error);
            view = reply.View;
        }
        try
        {
            Choose(a => a.Id == "general:classic:lu-xun");
            if (view.PrintedFactions?.GetValueOrDefault("classic:lu-xun") != "wu")
                throw new InvalidOperationException("A public identity general needs its printed nameplate.");
            Choose(a => a.Kind == "FiveGrains");
            var open = view.Cues.Single(c => c.Harvest?.Stage == "Open");
            var faces = open.Harvest!.Cards!;
            if (view.Game is not { HarvestPickerSeat: 0, PendingDecision.Kind: DecisionKind.SelectHarvestCard } ||
                faces.Count != 8 || !faces.Select(c => c.Id).SequenceEqual(view.Game.PublicRevealedCards.Select(c => c.Id)) ||
                !faces.Select(c => c.Id).SequenceEqual(view.Actions.Select(a => a.FixedCardIds.Single())))
                throw new InvalidOperationException("Face order and seat-private inputs must refer to the same eight cards.");
            Choose(a => a.FixedCardIds is [var id] && id == faces[0].Id);
            var picks = view.Cues.Where(c => c.Harvest?.Stage == "Pick").ToArray();
            if (view.Game is not { HarvestPickerSeat: null, PendingDecision.Kind: DecisionKind.PlayCard } ||
                !view.Game.Players[0].Hand.Any(c => c.Id == faces[0].Id) ||
                !view.Cues.Any(c => c is { Kind: BattleCueKind.Response, CardKind: CardKind.Nullification,
                    EffectCardKind: CardKind.FiveGrains, EffectNullified: true, TargetSeats: [2], ChainDepth: > 0 }) ||
                !picks.Select(c => c.TargetSeats.Single()).SequenceEqual([0, 1, 3, 4, 5, 6, 7]) ||
                picks.Any(c => c.Harvest!.Key != open.Sequence || c.Harvest.Slot is null or < 0 or >= 8 || c.PublicCard != null) ||
                picks.Select(c => c.Harvest!.Slot).Distinct().Count() != 7 ||
                !view.Cues.Any(c => c.Harvest is { Stage: "Close" } close && close.Key == open.Sequence))
                throw new InvalidOperationException("A nullified seat must not consume a slot or prevent closing the public draft.");
            var hands = room.Read(seat.Token).PublicHands;
            // Seat 1 picked Lightning before publicly playing Nullification over seat 2.
            // That distinct, confirmed single-card response must not hide Lightning.
            if (view.Game is not { Status: EngineStatus.AwaitingHumanPlay, PendingDecision.PlayerSeat: 0 } ||
                view.PublicHands is not { Count: 6 } || hands is not { Count: 6 } || hands.ContainsKey(0) || hands.ContainsKey(2) ||
                hands.GetValueOrDefault(1) is not [{ Kind: CardKind.Lightning }] ||
                !view.Cues.Any(c => c is { Kind: BattleCueKind.Response, SourceSeat: 1, CardKind: CardKind.Nullification }
                    && c.Sequence > picks[1].Sequence))
                throw new InvalidOperationException("Only the other confirmed recipients can have public Harvest cards.");
            foreach (var pick in picks.Skip(1))
            {
                var player = pick.TargetSeats.Single();
                var face = faces[pick.Harvest!.Slot!.Value];
                if (hands.GetValueOrDefault(player) is not [var held] || held.Kind != face.Kind ||
                    held.Suit != face.Suit || held.Rank != face.Rank || view.Game.Players[player].Hand.Count != 0)
                    throw new InvalidOperationException("A public pickup must not open the recipient's actual hand.");
            }
            var wire = System.Text.Json.JsonSerializer.SerializeToElement(view, CardGame.Lan.LanProtocol.Json);
            var lightning = wire.GetProperty("publicHands").GetProperty("1")[0];
            if (lightning.GetProperty("kind").GetString() != "Lightning" || lightning.TryGetProperty("id", out _))
                throw new InvalidOperationException("The room payload should expose only the already public face.");
        }
        finally { room.Leave(seat.Token); }
    }

    public static void PublicHands()
    {
        var registry = StandardShanheCampaignCatalog.PlayerRosterRegistry;
        var weapon = new CardSnapshot(1501, CardKind.Crossbow, Suit.Club, 1, "诸葛连弩", "A") { SkillMarkLabel = "私有标记" };
        var delay = new CardSnapshot(1502, CardKind.Indulgence, Suit.Heart, 6, "乐不思蜀", "6");
        var fire = new CardSnapshot(1503, CardKind.Slash, Suit.Spade, 9, "杀", "9");
        var secret = new CardSnapshot(1504, CardKind.Peach, Suit.Heart, 7, "桃", "7");
        PlayerSnapshot Seat(int seat) => new(seat, $"席位 {seat}", seat == 0, null, true,
            "classic:guan-yu", "关羽", "guan-yu", 4, 4, true, 4, []);
        var view = new GameSnapshot(null, 0, EngineStatus.AwaitingHumanResponse, Winner.None, 2, 1, default,
            50, 5, [Seat(0), Seat(1), Seat(2)], null) { PrivateRevealedCards = [secret] };
        var feed = new ShanheBattleFeed();
        long cursor = 0;
        EventEnvelope E(IGameEvent fact) => new(new(++cursor), null, cursor, 9, "public-hands", fact);
        EventEnvelope Show() => E(new FireAttackCardRevealedEvent(900, 0, 1, fire.Id, fire.Kind, fire.Suit));
        EventEnvelope Delivery(CardSnapshot card, int owner, CardMoveReason reason) =>
            E(new CardMovedEvent(card.Id, card.Kind, CardLocation.Processing, CardLocation.Hand(owner), reason));
        feed.Append([], view with { Players = [Seat(0) with
        {
            Equipment = [weapon, secret with { IsBone = true }], Judgment = [delay]
        }, Seat(1), Seat(2)] }, registry);
        feed.Append([
            E(new TargetCardTakenEvent(800, 1, 0, CardZoneKind.Equipment, weapon.Id, weapon.Kind)),
            Delivery(weapon, 1, CardMoveReasons.SnatchFinished),
            E(new TargetCardTakenEvent(801, 1, 0, CardZoneKind.Judgment, delay.Id, delay.Kind)),
            Delivery(delay, 1, CardMoveReasons.SnatchJudgmentFinished),
            E(new TargetCardTakenEvent(802, 1, 0, CardZoneKind.Equipment, secret.Id)),
            Delivery(secret, 1, CardMoveReasons.SnatchFinished), Show(), Show()
        ], view, registry);
        var original = feed.PublicHands;
        if (original is not { Count: 1 } || original[1] is not [
                { Kind: CardKind.Crossbow, Rank: 1 }, { Kind: CardKind.Indulgence, Rank: 6 },
                { Kind: CardKind.Slash, Suit: Suit.Spade, Rank: null, RankText: null }])
            throw new InvalidOperationException("Only delivered field cards and explicit reveals may become known faces.");
        var json = System.Text.Json.JsonSerializer.Serialize(original, CardGame.Lan.LanProtocol.Json);
        if (json.Contains("\"id\"") || json.Contains("150") || json.Contains("Peach") || json.Contains("skillMarkLabel"))
            throw new InvalidOperationException("Public hand cards cannot carry IDs, hidden bones or private skill marks.");
        feed.Append([Show()], view with { PublicRevealedCards = [fire] }, registry);
        if (feed.PublicHands?[1] is not [_, _, { Kind: CardKind.Slash, Rank: 9 }] || original[1][2].Rank is not null)
            throw new InvalidOperationException("A later public rank enriches this snapshot only, without duplicate cards.");
        feed.Append([], view with { Players = [Seat(0), Seat(1) with { ViewerCanUseHand = true }, Seat(2)] }, registry);
        if (feed.PublicHands is not null) throw new InvalidOperationException("Full hand access must not duplicate public faces.");
        feed.Append([], view with { Players = [Seat(0), Seat(1) with { Hand = [weapon, delay, secret, fire] }, Seat(2)] }, registry);
        if (feed.PublicHands is not null) throw new InvalidOperationException("An already fully shown hand must not gain a second display.");
        feed.Append([
            E(new CardMovedEvent(secret.Id, secret.Kind, CardLocation.Hand(1), CardLocation.Hand(2), new("test.exchange"))),
            E(new CardMovedEvent(9004, CardKind.Dodge, CardLocation.Hand(2), CardLocation.Hand(1), new("test.exchange")))
        ], view, registry);
        if (feed.PublicHands is not null) throw new InvalidOperationException("A hidden exchange invalidates even unchanged hand counts.");
        feed.Append([
            E(new TargetCardTakenEvent(803, 1, 0, CardZoneKind.Equipment, weapon.Id, weapon.Kind) { LeftGame = true }),
            E(new TargetCardTakenEvent(804, 1, 0, CardZoneKind.Judgment, delay.Id, delay.Kind)),
            Delivery(delay, 2, CardMoveReasons.SnatchJudgmentFinished),
            E(new TargetCardTakenEvent(805, 1, 0, CardZoneKind.Hand)), Delivery(secret, 1, CardMoveReasons.SnatchFinished)
        ], view, registry);
        if (feed.PublicHands is not null) throw new InvalidOperationException("Destroyed, redirected and hidden cards are not public hand gains.");

        var fresh = new ShanheBattleFeed();
        fresh.Append([], view with { PublicRevealedCards = [fire with { PublicHandOwnerSeat = 2 }] }, registry);
        if (fresh.PublicHands?[2] is not [{ Kind: CardKind.Slash, Rank: 9 }])
            throw new InvalidOperationException("The current snapshot can attest to a single explicitly shown hand card.");
        fresh.Append([], view, registry);
        if (fresh.PublicHands is not null) throw new InvalidOperationException("Do not retain a withdrawn skill-specific exposure.");
        fresh.Append([Show()], view, registry, movements: []);
        fresh.Append([], view, registry, movements: [
            new(1, 2, secret.Id, secret.Kind, CardLocation.Hand(1), CardLocation.Processing, new("test.private-reservation"))
        ]);
        if (fresh.PublicHands is not null) throw new InvalidOperationException("A suppressed departure invalidates public knowledge.");
        fresh.Append([Show()], view with { Players = [Seat(0), Seat(1) with { IdentityConcealed = true }, Seat(2)] }, registry);
        fresh.Append([], view, registry);
        if (fresh.PublicHands is not null) throw new InvalidOperationException("Concealment must not leave stale known faces.");

        // An explicit public reveal and its holder witness must agree. Neither
        // the skill owner nor a material-disclosure invoice establishes a hand.
        var copy = fire with { Id = fire.Id + 100 };
        PublicCardRevealHistoryFact Witness(CardSnapshot face) =>
            new(940, 2, 1, null, 40, face.Id, 1, 16, PublicCardRevealPurpose.Explicit);
        fresh.Append([
            E(new PublicCardRevealHistoryRecordedEvent([Witness(fire), Witness(copy), Witness(delay),
                Witness(secret) with { Purpose = PublicCardRevealPurpose.MaterialDisclosure }])),
            E(new ProgramCardsRevealedEvent(940, "test:show", "show", 0, "hand", [fire, copy, delay, secret]))
        ], view, registry);
        if (fresh.PublicHands is not { Count: 1 } explicitHands ||
            explicitHands[1] is not [{ Kind: CardKind.Slash }, { Kind: CardKind.Slash }, { Kind: CardKind.Indulgence }])
            throw new InvalidOperationException("Public hand ownership must come from the explicit reveal witness.");
        EventEnvelope[] Play(CardSnapshot card, bool converted) => [
            E(new CardMovedEvent(card.Id, card.Kind, CardLocation.Hand(1), CardLocation.Processing, CardMoveReasons.Use)),
            E(new CardUseDeclaredEvent(950, card.Id, card.Kind, 1) { PublicCard = card }),
            E(new CardActionAcceptedEvent(new(950, null, CardActionType.Use, 1, 1, null, null, null, card.Kind,
                [0], [new(card.Id, card.Kind, CardLocation.Hand(1))], converted ? [new("test:conversion", "play", 1, "grant")] : [])))
        ];
        fresh.Append(Play(fire with { Id = 2609 }, false), view, registry);
        if (fresh.PublicHands?[1] is not [{ Kind: CardKind.Slash, Rank: 9 }, { Kind: CardKind.Indulgence }])
            throw new InvalidOperationException("A public play of a duplicate removes exactly one matching face.");
        fresh.Append(Play(copy, true), view, registry);
        if (fresh.PublicHands is not null)
            throw new InvalidOperationException("A converted payment must never be inferred from the effective card.");
        fresh.Append([Show(), E(new CardMovedEvent(945, CardKind.Peach, CardLocation.DiscardPile,
            CardLocation.DrawPile, CardMoveReasons.Reshuffle))], view, registry);
        if (fresh.PublicHands is not null) throw new InvalidOperationException("A reshuffle must clear remembered faces.");
    }

    public static void FireAttack()
    {
        var registry = StandardShanheCampaignCatalog.PlayerRosterRegistry;
        var shown = new CardSnapshot(42, CardKind.Slash, Suit.Club, 10, "杀", "10");
        var hidden = new CardSnapshot(47, CardKind.Peach, Suit.Heart, 7, "桃", "7");
        PlayerSnapshot Seat(int seat) => new(seat, $"席位 {seat}", seat == 0, null, true,
            "classic:guan-yu", "隐藏武将", "guan-yu", 4, 4, true, 2, [shown, hidden]) { IdentityConcealed = true };
        var view = new GameSnapshot(null, 0, EngineStatus.Running, Winner.None, 2, 0, default, 50, 5, [Seat(0), Seat(1)], null);
        var feed = new ShanheBattleFeed();
        long sequence = 0;
        EventEnvelope E(IGameEvent fact) => new(new(++sequence), null, sequence, 6, "fire", fact);
        EventEnvelope Show(long use) => E(new FireAttackCardRevealedEvent(use, 0, 1, shown.Id, shown.Kind, shown.Suit));
        EventEnvelope Result(long use, int? id) => E(new FireAttackResolvedEvent(use, 0, 1, shown.Id, shown.Suit, id, id.HasValue));
        feed.Append([Show(900), Result(900, null), Show(901)], view, registry);
        feed.Append([Result(901, hidden.Id), Show(902)], view with { PublicRevealedCards = [hidden] }, registry);
        if (feed.Snapshot.Count != 4 || feed.Snapshot[1] is not { Kind: BattleCueKind.FireAttackResult,
                FireAttackPayment: FireAttackPaymentCue.None } ||
            feed.Snapshot.Where(c => c.Kind == BattleCueKind.PublicReveal).Any(c => c is not
                { SourceSeat: 1, OriginSeat: 0, CardKind: CardKind.Slash, RevealedSuit: Suit.Club, PublicCard: null, PublicCardId: null }))
            throw new InvalidOperationException("A finished AI reveal publishes only its known kind and suit. An ambiguous payment stays private.");
        feed.Append([Show(903)], view with { PublicRevealedCards = [shown] }, registry);
        if (feed.Snapshot[^1] is not { Kind: BattleCueKind.PublicReveal, SourceSeat: 1, OriginSeat: 0, ActorName: "2 号位",
             PublicCard: { Id: 42, Kind: CardKind.Slash, Suit: Suit.Club, Rank: 10 }, Harvest: null })
            throw new InvalidOperationException("Only the publicly shown face belongs beside Fire Attack.");
        var paid = hidden with { Suit = shown.Suit };
        feed.Append([E(new CardMovedEvent(paid.Id, paid.Kind, CardLocation.Hand(0), CardLocation.Processing, CardMoveReasons.FireAttackDiscard)),
            E(new CardMovedEvent(paid.Id, paid.Kind, CardLocation.Processing, CardLocation.DiscardPile, CardMoveReasons.FireAttackDiscardFinished))], view, registry);
        feed.Append([Result(903, paid.Id), Show(904), E(new CardsRevealedEvent(904, [paid])), Result(904, paid.Id),
            Show(905), E(new ColorFireAttackPaidEvent(905, 0, 1, false, true)), Result(905, paid.Id)], view, registry);
        var results = feed.Snapshot.Where(c => c.Kind == BattleCueKind.FireAttackResult).ToArray();
        if (!results.Select(c => c.FireAttackPayment).SequenceEqual(
                [FireAttackPaymentCue.None, FireAttackPaymentCue.Discard, FireAttackPaymentCue.Reveal, FireAttackPaymentCue.ColorDiscard]) ||
            results.Any(c => c is not { SourceSeat: 0, TargetSeats: [1], CardKind: CardKind.FireAttack, PublicCardId: null,
                PublicCard: null, HpDelta: 0, SkillId: null } || c.Label.Contains("桃")) ||
            feed.Snapshot.Any(c => c.Kind == BattleCueKind.Damage))
            throw new InvalidOperationException("Fire Attack distinguishes its payment without leaking a cost or predicting real damage.");
    }

    public static void TargetEffects()
    {
        var registry = StandardShanheCampaignCatalog.PlayerRosterRegistry;
        var weapon = new CardSnapshot(15, CardKind.Crossbow, Suit.Club, 1, "诸葛连弩", "A")
            { SkillMarkLabel = "不可出现在战报" };
        var delay = new CardSnapshot(28, CardKind.Indulgence, Suit.Heart, 6, "乐不思蜀", "6");
        var hidden = new CardSnapshot(42, CardKind.Peach, Suit.Heart, 7, "桃", "7");
        PlayerSnapshot Seat(int seat) => new(seat, $"席位 {seat}", seat == 0, null, true,
            "classic:guan-yu", "隐藏武将", "guan-yu", 4, 4, true, 1, [hidden]) { IdentityConcealed = true };
        var view = new GameSnapshot(null, 0, EngineStatus.Running, Winner.None, 2, 0, default, 50, 5, [Seat(0), Seat(1)], null);
        var feed = new ShanheBattleFeed();
        var sequence = 0L;
        EventEnvelope E(IGameEvent payload) => new(new(++sequence), null, sequence, 6, "target-effect", payload);
        feed.Append([], view with { Players = [Seat(0), Seat(1) with
        {
            Equipment = [weapon, hidden with { IsBone = true }], Judgment = [delay]
        }], PublicRevealedCards = [hidden] }, registry);
        feed.Append([
            E(new CardMovedEvent(hidden.Id, hidden.Kind, CardLocation.Hand(1), CardLocation.Hand(0),
                new CardMoveReason("skill-program.standard:rende.GiveSelected"))),
            E(new TargetCardTakenEvent(410, 0, 1, CardZoneKind.Equipment, weapon.Id, weapon.Kind)),
            E(new TargetCardDiscardedEvent(420, 0, 1, CardZoneKind.Judgment, delay.Id, delay.Kind)),
            E(new TargetCardDiscardedEvent(420, 0, 1, CardZoneKind.Hand, hidden.Id, hidden.Kind)),
            E(new TargetCardTakenEvent(430, 0, 1, CardZoneKind.Equipment, hidden.Id)),
            E(new TargetCardTakenEvent(440, 0, 1, CardZoneKind.PrivateReserve, hidden.Id, hidden.Kind)),
            E(new TargetCardTakenEvent(450, 0, 1, CardZoneKind.Equipment, weapon.Id, weapon.Kind) { LeftGame = true }),
            E(new TargetCardDiscardedEvent(451, 0, 1, CardZoneKind.Equipment, weapon.Id, weapon.Kind) { LeftGame = true }),
            E(new CardMovedEvent(hidden.Id, hidden.Kind, CardLocation.Hand(1), CardLocation.DiscardPile,
                CardMoveReasons.IceSwordDiscard)),
            E(new CardMovedEvent(hidden.Id, hidden.Kind, CardLocation.Equipment(1), CardLocation.DiscardPile,
                new CardMoveReason("damage.cold.discard"))),
            E(new CardMovedEvent(hidden.Id, hidden.Kind, CardLocation.Hand(1), CardLocation.Hand(0),
                new CardMoveReason("skill-program.test.take-selected-target-cards"))),
            E(new CardMovedEvent(hidden.Id, hidden.Kind, CardLocation.Equipment(1), CardLocation.OutsideGame,
                new CardMoveReason("skill-program.test.take-selected-target-cards"))),
            E(new CardMovedEvent(hidden.Id, hidden.Kind, CardLocation.Hand(1), CardLocation.Hand(0),
                new CardMoveReason("other.take-selected-target-cards"))),
        ], view, registry);
        if (feed.Snapshot is not [
            { Kind: BattleCueKind.CardTransfer, Sequence: 1, SourceSeat: 1, TargetSeats: [0], OriginSeat: 0,
                OriginZone: CardZoneKind.Equipment, CardKind: CardKind.Crossbow, PublicCardId: 15,
                PublicCard: { Id: 15, Suit: Suit.Club, Rank: 1, SkillMarkLabel: null }, Harvest: null },
            { Kind: BattleCueKind.CardDiscard, SourceSeat: 1, TargetSeats: [], OriginSeat: 0,
                OriginZone: CardZoneKind.Judgment, PublicCard: { Id: 28, Kind: CardKind.Indulgence }, Harvest: null },
            { Kind: BattleCueKind.CardDiscard, SourceSeat: 1, TargetSeats: [], OriginSeat: 0,
                OriginZone: CardZoneKind.Hand, PublicCard: null, PublicCardId: null, CardKind: null, Label: "弃置一张手牌" },
            { Kind: BattleCueKind.CardTransfer, Sequence: 4, OriginZone: CardZoneKind.Equipment,
                PublicCardId: 42, PublicCard: null, CardKind: null, Label: "获得一张装备牌" },
            { Kind: BattleCueKind.CardRemoved, TargetSeats: [], PublicCardId: 15, Label: "【诸葛连弩】移出游戏" },
            { Kind: BattleCueKind.CardRemoved, TargetSeats: [], PublicCardId: 15, Label: "【诸葛连弩】移出游戏" },
            { Kind: BattleCueKind.CardDiscard, OriginSeat: null, PublicCard: null, PublicCardId: null,
                OriginZone: CardZoneKind.Hand, CardKind: null, Label: "弃置一张手牌" },
            { Kind: BattleCueKind.CardDiscard, OriginSeat: null, PublicCard: null, PublicCardId: 42,
                OriginZone: CardZoneKind.Equipment, CardKind: null, Label: "弃置一张装备牌" },
            { Kind: BattleCueKind.CardTransfer, TargetSeats: [0], OriginSeat: 0, SourceSeat: 1,
                PublicCard: null, PublicCardId: null, CardKind: null, Label: "获得一张手牌" },
            { Kind: BattleCueKind.CardRemoved, TargetSeats: [], PublicCard: null, PublicCardId: 42,
                CardKind: null, Label: "一张装备牌移出游戏" }])
            throw new InvalidOperationException("Only committed public target facts and known field faces may appear in the feed.");
    }

    public static void PublicDraft()
    {
        var registry = StandardShanheCampaignCatalog.PlayerRosterRegistry;
        PlayerSnapshot Seat(int seat) => new(seat, $"席位 {seat}", seat == 0, null, true,
            "classic:guan-yu", "隐藏武将", "guan-yu", 4, 4, true, 0, []) { IdentityConcealed = true };
        var view = new GameSnapshot(null, 0, EngineStatus.Running, Winner.None, 2, 0, default, 50, 5, [Seat(0), Seat(1)], null);
        var feed = new ShanheBattleFeed();
        var cursor = 500L;
        EventEnvelope E(IGameEvent payload) => new(new(++cursor), null, cursor, 6, "public-harvest", payload);
        var first = new CardSnapshot(41, CardKind.Slash, Suit.Heart, 7, "杀", "7");
        var second = new CardSnapshot(42, CardKind.Slash, Suit.Spade, 8, "杀", "8");
        var other = new CardSnapshot(98, CardKind.Dodge, Suit.Diamond, 3, "闪", "3");
        feed.Append([E(new GroupCardUsedEvent(900, 99, CardKind.FiveGrains, 0, [0, 1])),
            E(new CardsRevealedEvent(900, [second, first])), E(new CardsRevealedEvent(901, [other]))], view, registry);
        feed.Append([E(new HarvestCardSelectedEvent(900, 1, 41)), E(new HarvestCardSelectedEvent(900, 0, 42)),
            E(new HarvestCardSelectedEvent(900, 1, 41)), E(new HarvestCardSelectedEvent(900, 0, 98)),
            E(new CardsRevealedEvent(900, [first])), E(new HarvestCardSelectedEvent(900, 0, 41)),
            E(new CardUseFinishedEvent(900, 99, CardKind.FiveGrains)), E(new CardsRevealedEvent(900, [other]))], view, registry);
        if (feed.Snapshot is not [
            { Kind: BattleCueKind.PublicReveal, Sequence: 1, Harvest: { Stage: "Open", Key: 1, Cards: [{Id: 42}, {Id: 41}] } },
            { Kind: BattleCueKind.CardTransfer, TargetSeats: [1], TargetNames: ["2 号位"], PublicCard: null, Harvest: { Stage: "Pick", Key: 1, Slot: 1 } },
            { Kind: BattleCueKind.CardTransfer, TargetSeats: [0], PublicCard: null, Label: "获得【杀】", Harvest: { Stage: "Pick", Key: 1, Slot: 0 } },
            { Sequence: 4, Harvest: { Stage: "Open", Key: 4, Cards: [{Id: 41}] } },
            { TargetSeats: [0], PublicCard: null, Harvest: { Stage: "Pick", Key: 4, Slot: 0 } },
            { Harvest: { Stage: "Close", Key: 4 } }])
            throw new InvalidOperationException("Harvest cues must retain the public order, recipients and fresh pool, excluding unrelated reveals.");
    }
}
