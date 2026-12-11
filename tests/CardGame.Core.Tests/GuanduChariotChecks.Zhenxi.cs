using CardGame.Core;
using static GuanduCardChecks;

internal static partial class GuanduChariotChecks
{
    private const string Zhenxi = "mou-mobile:zhenxi";
    private const string ZhenxiMove = "skill-program.mou-mobile:zhenxi.field";

    public static void ZhenxiOffersOnlySurvivingFieldMovesCold()
    {
        foreach (var mixed in new[] { false, true })
        {
            var (g, registry) = StartChariot(replaceFromDeck: mixed, scenarioSkill: Zhenxi, peerChariots: true);
            var ownVehicle = Chariot(g);
            Accept(g, new EndPlayPhaseCommand(0, g.Revision, P(g)!.PromptId));
            Play(g);
            var stock = E<GuanduChariotCreatedEvent>(g).Where(fact => fact.OwnerSeat != 0 &&
                V(g, fact.OwnerSeat).Equipment.Any(card => card.Id == fact.CardId))
                .MinBy(fact => g.GetCombatDistance(0, fact.OwnerSeat))!;
            var donor = stock.OwnerSeat;
            var recipientWithoutWeapon = Enumerable.Range(1, g.PlayerCount - 1).First(seat =>
                seat != donor && V(g, seat).Equipment.All(card => card.Kind != CardKind.ThunderChariot));
            var armor = mixed ? V(g, donor).Equipment.Single(card => card.Kind == CardKind.BaguaFormation).Id : (int?)null;
            Need(V(g, donor).Equipment.Count == (mixed ? 2 : 1) && g.GetCombatDistance(0, donor) <= g.GetAttackRange(0),
                "The real nearest enemy has Polu's equipped chariot and only the intended mixed case has a physical Bagua.");
            var material = V(g, 0).Hand.First(card => card is { Kind: CardKind.BaguaFormation, Suit: Suit.Heart }).Id;
            var slash = g.GetHumanLegalActions().Single(action => action.CardId == material &&
                action.ConversionSource?.SkillId == Wusheng && action.PlayedCardKind == CardKind.Slash &&
                action.TargetSeats.SequenceEqual([donor]));
            Act(g, slash);
            Until(g, () => IsWatcher(g, "committed") || P(g)?.SkillPrompt?.SkillId == Zhenxi);
            if (IsWatcher(g, "committed"))
                Continue(g);
            Until(g, () => P(g) is { PlayerSeat: 0, SkillPrompt.SkillId: Zhenxi } prompt &&
                prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate"));
            Answer(g, choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");
            Until(g, () => P(g)?.Choices.Any(choice => ZhenxiVerb(choice) == "discard") == true);
            var original = E<MouTianYuStartedEvent>(g).Single(fact => fact.Source.SkillId == Zhenxi);
            var use = g.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == original.UseId);
            Need(original.TargetSeat == donor && original.Backwater && use.CardKind == CardKind.Slash &&
                use.TargetSeats.SequenceEqual([donor]) && P(g)!.Choices.Any(choice => ZhenxiVerb(choice) == "backwater") &&
                P(g)!.Choices.Any(choice => ZhenxiVerb(choice) == "move") == mixed,
                "Zhenxi retains the normal Slash target and HP-based backwater, and offers direct move only with a transferable field card.");

            if (armor is { } bagua)
            {
                Answer(g, choice => ZhenxiVerb(choice) == "move");
                var offer = P(g)!;
                Need(offer.Choices.SelectMany(choice => choice.Cards).Distinct().SequenceEqual([bagua]) &&
                    offer.Choices.Any(choice => choice.Cards.SequenceEqual([bagua]) && choice.Targets.SequenceEqual([0])),
                    "The actual field choice includes the enemy's Bagua for the vacant owner armor slot and excludes its chariot.");
                var views = Enumerable.Range(0, g.PlayerCount).Select(seat => SnapshotJson.Serialize(g.CreateSnapshot(seat))).ToArray();
                g = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(g.CreateCheckpoint())), registry);
                Need(g.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == original.FrameId).MouTianYu is
                        { Stage: MouTianYuStage.Move } receipt && receipt.UseId == use.Id && receipt.TargetSeat == donor &&
                    Enumerable.Range(0, g.PlayerCount).Select(seat => SnapshotJson.Serialize(g.CreateSnapshot(seat))).SequenceEqual(views),
                    "Cold replay preserves the original Slash-bound legal field menu.");
                var commands = g.AcceptedCommands.Count;
                var moves = g.CardMovements.Count;
                var forged = new ChoiceId($"mou-tian-yu.{original.FrameId}.{MouTianYuStage.Move}.field.{stock.CardId}.{recipientWithoutWeapon}.");
                var rejected = g.Submit(new AnswerPromptCommand(0, P(g)!.PromptId, forged, g.Revision));
                Need(!rejected.Accepted && rejected.Error?.Code == CommandErrorCode.InvalidChoice &&
                    g.AcceptedCommands.Count == commands && g.CardMovements.Count == moves &&
                    Enumerable.Range(0, g.PlayerCount).Select(seat => SnapshotJson.Serialize(g.CreateSnapshot(seat))).SequenceEqual(views),
                    "A forced chariot choice for a genuinely empty weapon slot leaves the original prompt and field intact.");
                Answer(g, choice => choice.Cards.SequenceEqual([bagua]) && choice.Targets.SequenceEqual([0]));
            }
            else
            {
                Answer(g, choice => ZhenxiVerb(choice) == "backwater");
                Answer(g, choice => ZhenxiVerb(choice) == "toggle");
                Answer(g, choice => ZhenxiVerb(choice) == "confirm");
            }

            Until(g, () => IsPlay(g) || IsWatcher(g, "committed"));
            if (IsWatcher(g, "committed"))
                Continue(g);
            Play(g);
            Need(E<CardUseFinishedEvent>(g).Count(fact => fact.ResolutionId == use.Id && fact.CardKind == CardKind.Slash) == 1 &&
                E<MouTianYuCompletedEvent>(g).Count(fact => fact.FrameId == original.FrameId) == 1 &&
                E<DamageAppliedEvent>(g).Count(fact => fact.SourceSeat == 0 && fact.TargetSeat == donor) == 1,
                "The original Slash and Zhenxi each resolve once and the original target takes the real damage.");
            Need(V(g, donor).Equipment.Single().Id == stock.CardId && V(g, 0).Equipment.Any(card => card.Id == ownVehicle) &&
                !g.CardMovements.Any(move => move.CardId == stock.CardId && move.From == CardLocation.Equipment(donor)) &&
                !E<GuanduChariotDestroyedEvent>(g).Any(fact => fact.CardId == stock.CardId),
                "The target's actual Polu chariot remains equipped throughout the original Slash.");
            if (armor is { } delivered)
                Need(g.CardMovements.Where(move => move.Reason.Value == ZhenxiMove).ToArray() is [var entry] &&
                    entry.CardId == delivered && entry.From == CardLocation.Equipment(donor) && entry.To == CardLocation.Equipment(0) &&
                    E<MouTianYuFieldMovedEvent>(g).Single() ==
                        new MouTianYuFieldMovedEvent(original.FrameId, delivered, entry.From, entry.To) &&
                    V(g, 0).Equipment.Any(card => card.Id == delivered),
                    "The exact original Bagua travels once to the vacant armor slot and signs the actual movement.");
            else
                Need(E<MouTianYuDiscardPaidEvent>(g).Single() == new MouTianYuDiscardPaidEvent(original.FrameId, 0, donor, 1) &&
                    !E<MouTianYuFieldMovedEvent>(g).Any() && !g.CardMovements.Any(move => move.Reason.Value == ZhenxiMove),
                    "Backwater pays its real hand discard then skips its unavailable move.");
            Cold(g, registry);
        }
    }

    private static string? ZhenxiVerb(PromptChoice choice) => choice.Parameters.GetValueOrDefault("verb");
}
