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
                !view.Cues.Any(c => c is { Kind: BattleCueKind.Response, CardKind: CardKind.Nullification }) ||
                !picks.Select(c => c.TargetSeats.Single()).SequenceEqual([0, 1, 3, 4, 5, 6, 7]) ||
                picks.Any(c => c.Harvest!.Key != open.Sequence || c.Harvest.Slot is null or < 0 or >= 8 || c.PublicCard != null) ||
                picks.Select(c => c.Harvest!.Slot).Distinct().Count() != 7 ||
                !view.Cues.Any(c => c.Harvest is { Stage: "Close" } close && close.Key == open.Sequence))
                throw new InvalidOperationException("A nullified seat must not consume a slot or prevent closing the public draft.");
        }
        finally { room.Leave(seat.Token); }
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
        EventEnvelope Show(long sequence) => new(new(sequence), null, sequence, 6, "fire",
            new FireAttackCardRevealedEvent(900, 0, 1, shown.Id, shown.Kind, shown.Suit));
        feed.Append([Show(1)], view, registry);
        feed.Append([Show(2)], view with { PublicRevealedCards = [hidden] }, registry);
        if (feed.Snapshot.Count != 0)
            throw new InvalidOperationException("A private hand or unrelated reveal cannot supply a public Fire Attack face.");
        feed.Append([Show(3)], view with { PublicRevealedCards = [shown] }, registry);
        if (feed.Snapshot is not [{ Kind: BattleCueKind.PublicReveal, SourceSeat: 1, ActorName: "2 号位",
             PublicCard: { Id: 42, Kind: CardKind.Slash, Suit: Suit.Club, Rank: 10 }, Harvest: null }])
            throw new InvalidOperationException("Only the publicly shown face belongs beside Fire Attack.");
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
