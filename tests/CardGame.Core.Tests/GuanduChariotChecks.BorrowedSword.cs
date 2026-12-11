using CardGame.Core;
using static GuanduCardChecks;

internal static partial class GuanduChariotChecks
{
    public static void BorrowedSwordFallbackDestroysChariotWithoutTransferCold()
    {
        var (game, registry) = StartChariot(scenarioSkill: "standard:none", peerChariots: true,
            deckCardId: "classic:borrowed-sword");
        var ownChariot = Chariot(game);
        Accept(game, new EndPlayPhaseCommand(0, game.Revision, P(game)!.PromptId));
        Play(game);
        var foreign = E<GuanduChariotCreatedEvent>(game).Where(fact => fact.OwnerSeat != 0 &&
            V(game, fact.OwnerSeat).Equipment.Any(card => card.Id == fact.CardId)).ToDictionary(fact => fact.OwnerSeat);
        var card = V(game, 0).Hand.First(item => item.Kind == CardKind.BorrowedSword).Id;
        var action = game.GetHumanLegalActions().First(choice => choice is
            { Kind: LegalActionKind.BorrowedSword, TargetSeats: [var holder, 0] } &&
            choice.CardId == card && foreign.ContainsKey(holder));
        var donor = action.TargetSeats[0];
        var vehicle = foreign[donor].CardId;
        Need(V(game, donor).Equipment is [{ Kind: CardKind.ThunderChariot, Id: var stocked }] && stocked == vehicle &&
            V(game, donor).Hand.All(item => item.Kind == CardKind.BorrowedSword),
            "The real Borrowed Sword pair names a stock Polu chariot holder with no Slash material.");
        var views = Enumerable.Range(0, game.PlayerCount).Select(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat))).ToArray();
        game = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Need(Enumerable.Range(0, game.PlayerCount).Select(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat))).SequenceEqual(views),
            "Cold replay preserves the real physical trick, equipped target and original Play prompt.");
        Act(game, action);
        Play(game);

        var completed = E<BorrowedSwordResolvedEvent>(game).Single(fact =>
            fact.SourceSeat == 0 && fact.WeaponOwnerSeat == donor && fact.SlashTargetSeat == 0);
        Need(completed is { UsedSlash: false, SlashCardId: null, TransferredWeaponCardId: null, TransferredWeaponKind: null } &&
            !E<NativeCardsGivenEvent>(game).Any(fact => fact.ProducerId == completed.ResolutionId),
            "The no-Slash fallback publishes neither a phantom weapon nor any native Give receipt for the destroyed chariot.");
        var departure = game.CardMovements.Single(move => move.CardId == vehicle && move.From == CardLocation.Equipment(donor));
        Need(departure.Reason == CardMoveReasons.BorrowedSwordGive &&
            !game.CardMovements.Any(move => move.CardId == vehicle && move.To == CardLocation.Hand(0)) &&
            V(game, 0).Equipment.Any(item => item.Id == ownChariot),
            "The original target chariot pays one departure and never enters the trick source's hand.");
        DestroyedOnce(game, vehicle, departure.Sequence, donor);
        Need(E<CardUseFinishedEvent>(game).Single(fact => fact.ResolutionId == completed.ResolutionId) is
                { CardKind: CardKind.BorrowedSword, CardId: var finished } && finished == card &&
            game.CreateCardZoneDiagnostics().Single(item => item.CardId == card).Location == CardLocation.DiscardPile &&
            game.ResolutionStack.All(frame => frame.Id != completed.ResolutionId),
            "The actual original Borrowed Sword finishes and reaches discard after the fallback.");
        Cold(game, registry);
    }
}
