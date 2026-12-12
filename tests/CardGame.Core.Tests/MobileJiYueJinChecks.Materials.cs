using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MobileJiYueJinChecks
{
    internal static void Materials()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock);
        var slash = Hand(probe, 0)[0];
        stock[slash - 1] = new("standard:slash", Suit.Spade, 7);
        var seats = Seats();
        seats[1] = "classic:cao-cao";
        var (game, registry) = Opening(stock, seats: seats);
        BeginPlacement(game, slash);
        Answer(game, c => c.Cards.Count == 0);
        Require(Next(game) is { PlayerSeat: 1, SkillPrompt.SkillId: "classic:jianxiong" } &&
            View(game, 1).Hp == 3 && !game.Events.Any(e => e.Payload is CardUseFinishedEvent end && end.CardId == slash),
            "Cao Cao can claim the damaging Slash before its pending Xianjian placement.");
        var declined = Cold(game, registry);
        Skip(declined);
        CheckSlots(declined, Xianjian, Enum.GetValues<EquipmentSlot>());
        ChooseSlot(declined, EquipmentSlot.Treasure);
        AtPlay(declined, 0);
        CheckPlacement(declined, slash, EquipmentSlot.Treasure);
        ReplayAll(declined, registry);

        game = Cold(game, registry);
        Activate(game);
        AtPlay(game, 0);
        Require(Hand(game, 1).Contains(slash) && View(game, 1).Equipment.Count == 0 &&
            game.CardMovements.Count(m => m.CardId == slash && m.From == CardLocation.Processing &&
                m.To == CardLocation.Hand(1)) == 1 &&
            !game.CardMovements.Any(m => m.CardId == slash && m.To.Zone is CardZoneKind.Equipment or CardZoneKind.DiscardPile) &&
            game.Events.Count(e => e.Payload is CardUseFinishedEvent end && end.CardId == slash) == 1,
            "After Jianxiong takes the original Slash, no discard or slot selection may reclaim it.");
        ReplayAll(Cold(game, registry), registry);

        seats = Seats();
        seats[1] = "classic:guan-yu";
        (game, registry) = Opening(stock, seats: seats);
        var red = Hand(game, 1);
        BeginPlacement(game, slash);
        Dodge(game, 1, red[0]);
        ChooseSlot(game, EquipmentSlot.Armor);
        AtPlay(game, 0);
        EndToNext(game, 0);
        AtPlay(game, 1);
        CheckPlacement(game, slash, EquipmentSlot.Armor);
        var converted = game.GetLegalActions(1).Single(a => a.CardId == red[1] &&
            a.ConversionSource?.SkillId == "classic:wusheng" && a.PlayedCardKind == CardKind.Slash &&
            a.TargetSeats.SequenceEqual([2]));
        Accept(game, new PlayCardCommand(1, red[1], converted.TargetSeats, game.Revision, P(game)!.PromptId,
            converted.PlayedCardKind) { ConversionSource = converted.ConversionSource });
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 2, IncomingCard: CardKind.Slash } &&
            game.Events.Any(e => e.Payload is CardActionAcceptedEvent { Action: { ActorSeat: 1, Type: CardActionType.Use,
                EffectiveKind: CardKind.Slash, ConversionChain: [{ SkillId: "classic:wusheng" }],
                PhysicalCards: [{ CardKind: CardKind.Dodge } cost] } } && cost.CardId == red[1]),
            "Guan Yu's Wusheng turns a red Dodge into a Slash and goes straight to the target's response.");
        game = Cold(game, registry);
        Dodge(game, 2, Hand(game, 2)[0]);
        AtPlay(game, 1);
        CheckPlacement(game, slash, EquipmentSlot.Armor);
        Require(!game.Events.Any(e => e.Payload is ProgramBindingStartedEvent { SkillId: ZheruiSkill }) &&
            !Hand(game, 1).Contains(red[1]) && View(game, 2).Hp == 4,
            "A converted Slash never triggers Zherui, even with a real Xianjian card still equipped.");
        ReplayAll(game, registry);
    }
}
