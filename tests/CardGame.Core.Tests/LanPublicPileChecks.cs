using CardGame.Core;
using CardGame.Lan;
using static BoundaryLiDianChecks;

internal static class LanPublicPileChecks
{
    public static void GrainCounterspell()
    {
        var mode = LanContent.GetMode("identity:classic-dual-8");
        var content = LanContent.ForMode(mode);
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 930144299, PlayerCount = 8, HumanSeat = 0, HumanSeats = [0, 1],
            ModeId = mode.ContentModeId, HumanRole = null, UseInteractiveSetup = true,
            UseInteractiveDiscard = true, AiPolicyVersion = AiDecisionPolicy.CurrentVersion
        }, content);
        Accept(game, new StartGameCommand());
        Accept(game, new SelectGeneralCommand(0, "wumiao:zhuge-liang", 1, new(1)));
        Accept(game, new SelectGeneralCommand(0, "anniversary:hao-meng", 2, new(2)));
        Accept(game, new SelectGeneralCommand(1, "ol:li-feng", 3, new(3)));
        Accept(game, new SelectGeneralCommand(1, "card:xiang-lang", 4, new(4)));

        // Only the printed Nullification may answer from Li Feng's grain pile.
        var input = new RoomInput(Guid.NewGuid(), 5, 7, "choice:nullification.card-121.depth-0");
        var before = SnapshotJson.Serialize(game.CreateSnapshot(1));
        Require(LanActions.Describe(game, 0).Count == 0, "Another seat received Li Feng's choices.");
        Require(!game.Submit(new AnswerPromptCommand(1, new(7), new("nullification.card-81.depth-0"), 5)).Accepted &&
            SnapshotJson.Serialize(game.CreateSnapshot(1)) == before, "An unrelated grain could answer as Nullification.");
        Accept(game, LanActions.CreateCommand(game, 1, input));

        var facts = game.Events.Select(e => e.Payload);
        var paid = facts.OfType<NativePublicPileOriginalPaidEvent>().Single(e => e.CardId == 121);
        var bound = facts.OfType<NativePublicPileOriginalBoundEvent>().Single(e => e.CardId == 121);
        var response = facts.OfType<CardActionAcceptedEvent>().Single(e => e.Action.ActionId == bound.ActionId).Action;
        Require(paid is { Source: { SkillId: "ol:shuliang", OwnerSeat: 1 }, Direction: NativePublicPileDirection.Use,
                From: { Zone: CardZoneKind.PublicPersistentPile, OwnerSeat: 1 } } &&
            bound.ParentFrameId == paid.ParentFrameId && bound.EntrySequence == paid.EntrySequence &&
            response is { Type: CardActionType.Response, ActorSeat: 1, ProviderSeat: 1, EffectiveKind: CardKind.Nullification,
                ConversionChain.Count: 0, PhysicalCards: [{ CardId: 121, CardKind: CardKind.Nullification } cost] } &&
            cost.From == paid.From, "The counterspell lost its original grain or became a conversion.");
        var movement = game.CardMovements.Single(m => m.Sequence == paid.EntrySequence);
        Require(movement.CardId == 121 && movement.From == paid.From && movement.To == CardLocation.Processing &&
            movement.Reason == CardMoveReasons.Nullification, "The counterspell paid from the wrong zone.");
        Require(facts.OfType<WuZhangFeiUseRankCapturedEvent>().Single(e => e.ActionId == response.ActionId)
                is { MaterialCount: 1, RankSum: 13 } &&
            !facts.OfType<WuZhangFeiUseQualifiedEvent>().Any(e => e.Qualification.ActionId == response.ActionId),
            "A rank observer lost the printed King or granted Li Feng a foreign skill.");

        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        for (var seat = 0; seat < 8; seat++)
            Require(SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(restored.CreateSnapshot(seat)),
                $"A grain counterspell changed seat {seat} after replay.");
    }
}
