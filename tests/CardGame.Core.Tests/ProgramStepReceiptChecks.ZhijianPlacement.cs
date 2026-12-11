using System.Text.Json;
using CardGame.Core;

internal static partial class ProgramStepReceiptChecks
{
    private const string ClassicZhijian = "classic:zhijian", SlotGujing = "happy:gujing";
    private const string AbolishedZhijianSlot = "zhijian-abolished-slot";
    private const string SecondZhijianWeaponSlot = "zhijian-second-weapon-slot", Juanjia = "ol:juanjia";

    private static void ZhijianRejectsAbolishedWeaponSlotAndPlacesArmorCold()
    {
        const int recipient = 1;
        foreach (var skill in new[] { ClassicZhijian, Zhijian })
        {
            var (game, registry) = Start(skill, AbolishedZhijianSlot);
            Reach(game, () => P(game) is { PlayerSeat: 0, Kind: DecisionKind.PlayCard });
            var hand = game.CreateSnapshot(0).Players[0].Hand;
            var bone = hand.Single(card => card is { Kind: CardKind.Crossbow, Rank: 3 }).Id;
            var weapon = hand.Single(card => card is { Kind: CardKind.Crossbow, Rank: 5 }).Id;
            var armor = hand.Single(card => card.Kind == CardKind.BaguaFormation).Id;
            Need(game.CreateSnapshot(0).Players[recipient].Equipment.Count == 0,
                "Gujing starts with a genuinely empty recipient equipment field.");

            Accept(game, new UseProgramSkillCommand(0, SlotGujing, "bone-path", [], [recipient], game.Revision, P(game)!.PromptId));
            foreach (var option in new[] { $"card:{bone}", "slot:Weapon", $"abolish:{bone}", "finish" })
            {
                Reach(game, () => P(game)?.SkillPrompt?.SkillId == SlotGujing &&
                    P(game)!.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option") == option));
                Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option);
            }
            Reach(game, () => P(game) is { PlayerSeat: 0, Kind: DecisionKind.PlayCard });
            var target = game.CreateSnapshot(0).Players[recipient];
            Need(E<HappyWeiYanGujingAbolishedEvent>(game).Single() is { Holder: recipient, Slot: EquipmentSlot.Weapon } abolished &&
                game.CardMovements.Any(move => move.CardId == bone && move.Sequence == abolished.After &&
                    move.From == CardLocation.Equipment(recipient) && move.To == CardLocation.DiscardPile) &&
                target.Equipment.Count == 0 && target.EquipmentSlotCapacities is { } capacity &&
                capacity[EquipmentSlot.Weapon] == 0 && capacity.GetValueOrDefault(EquipmentSlot.Armor, 1) > 0,
                "The paid bone abolishes only the recipient's weapon slot, leaving the armor slot usable.");

            var offer = game.GetHumanLegalActions().Single(action => action.ProgramSkillId == skill && action.ProgramActivationId == "equip-target");
            Need(offer.SelectableTargetSeats.Contains(recipient),
                "The recipient remains a legal Zhijian target through its available armor slot.");
            Accept(game, new UseProgramSkillCommand(0, skill, "equip-target", [], [recipient], game.Revision, P(game)!.PromptId));
            Reach(game, () => P(game)?.SkillPrompt?.SkillId == skill &&
                P(game)!.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "select-and-move-owned-card"));
            var root = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == skill);
            Need(P(game)!.Choices.Any(choice => choice.Cards.SequenceEqual([armor])) &&
                P(game)!.Choices.All(choice => !choice.Cards.Contains(weapon)),
                "The chosen recipient's live slot capacity allows Bagua and excludes the blocked Crossbow.");

            var before = Enumerable.Range(0, 4).Select(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat))).ToArray();
            game = Cold(game, registry);
            Need(Enumerable.Range(0, 4).Select(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat))).SequenceEqual(before),
                "Cold replay preserves the precise pending Zhijian menu for every seat.");
            var slot = game.CreateSnapshot(0).Players[0].Hand.ToList().FindIndex(card => card.Id == weapon);
            Need(slot >= 0, "The excluded weapon still occupies a concrete original hand slot.");
            var commandCount = game.AcceptedCommands.Count;
            var moveCount = game.CardMovements.Count;
            var rejected = game.Submit(new AnswerPromptCommand(0, P(game)!.PromptId,
                new ChoiceId($"program-owned-card.frame-{root.Id}.zone-Hand.slot-{slot}"), game.Revision));
            Need(!rejected.Accepted && rejected.Error?.Code == CommandErrorCode.InvalidChoice &&
                game.AcceptedCommands.Count == commandCount && game.CardMovements.Count == moveCount &&
                Enumerable.Range(0, 4).Select(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat))).SequenceEqual(before),
                "A forced answer for the abolishment-filtered weapon leaves the original prompt, zones and journal untouched.");

            Answer(game, choice => choice.Cards.SequenceEqual([armor]));
            var reason = "skill-program." + skill + ".SelectAndMoveOwnedCard";
            if (skill == Zhijian)
            {
                Reach(game, () => P(game)?.SkillPrompt?.SkillId == Watch);
                var paid = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == root.Id);
                Need(paid.SelectedCardPayment is { MovementCommitted: true, Movement: { Delivered: true } movement } &&
                    movement.CardId == armor && movement.To == CardLocation.Equipment(recipient) &&
                    !E<ProgramDrawCompletedEvent>(game).Any(fact => fact.FrameId == root.Id),
                    "Mobile Zhijian preserves its real delivered armor on the original frame until the movement observer returns.");
                game = Cold(game, registry);
                Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
            }
            Reach(game, () => P(game) is { PlayerSeat: 0, Kind: DecisionKind.PlayCard });
            Need(game.CardMovements.Where(move => move.Reason.Value == reason).ToArray() is [var entered] &&
                entered.CardId == armor && entered.From == CardLocation.Hand(0) && entered.To == CardLocation.Equipment(recipient) &&
                game.CreateSnapshot(0).Players[0].Hand.Any(card => card.Id == weapon) &&
                game.CreateSnapshot(0).Players[recipient].Equipment is [{ Id: var installed }] && installed == armor &&
                E<ProgramSkillResolvedEvent>(game).Count(fact => fact.FrameId == root.Id && fact.Completed) == 1 &&
                E<ProgramDrawCompletedEvent>(game).Count(fact => fact.FrameId == root.Id && fact.RecipientSeat == 0 && fact.ActualDrawCount == 1) == 1,
                "The exact Bagua enters the available slot once, the weapon stays in hand and Zhijian draws once.");
            var remaining = game.GetHumanLegalActions().Single(action =>
                action.ProgramSkillId == skill && action.ProgramActivationId == "equip-target");
            Need(game.CreateSnapshot(0).Players[0].Hand.Where(card => EquipmentCatalog.IsEquipment(card.Kind))
                    .Select(card => card.Id).SequenceEqual([weapon]) &&
                remaining.SelectableTargetSeats.Count > 0 && !remaining.SelectableTargetSeats.Contains(recipient),
                "Once only the Crossbow remains, the blocked recipient disappears while targets with an available weapon slot remain selectable.");
            var afterPlacement = Enumerable.Range(0, 4).Select(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat))).ToArray();
            var commandsAfterPlacement = game.AcceptedCommands.Count;
            var movesAfterPlacement = game.CardMovements.Count;
            var forcedTarget = game.Submit(new UseProgramSkillCommand(0, skill, "equip-target", [], [recipient], game.Revision, P(game)!.PromptId));
            Need(!forcedTarget.Accepted && game.AcceptedCommands.Count == commandsAfterPlacement &&
                game.CardMovements.Count == movesAfterPlacement &&
                Enumerable.Range(0, 4).Select(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat))).SequenceEqual(afterPlacement),
                "A public activation cannot select the original recipient once its only compatible payment has left hand.");
            _ = Cold(game, registry);
        }
        ZhijianUsesSecondWeaponSlotWithoutReplacementCold();
    }

    private static void ZhijianUsesSecondWeaponSlotWithoutReplacementCold()
    {
        const int recipient = 1;
        var (game, registry) = Start(ClassicZhijian, SecondZhijianWeaponSlot);
        Reach(game, () => P(game) is { PlayerSeat: 0, Kind: DecisionKind.PlayCard });
        var original = game.CreateSnapshot(0).Players[recipient].Equipment.Single(card => card.Kind == CardKind.Crossbow).Id;
        var gift = game.CreateSnapshot(0).Players[0].Hand.Single(card => card.Kind == CardKind.Crossbow).Id;
        Need(game.CreateSnapshot(0).Players[recipient].EquipmentSlotCapacities?.GetValueOrDefault(EquipmentSlot.Weapon) == 2 &&
            E<EquipmentSlotCapacityChangedEvent>(game).Any(fact => fact.Seat == recipient && fact.Slot == EquipmentSlot.Weapon && fact.Capacity == 2),
            "The real Juanjia startup grants two weapon slots while the original physical Crossbow occupies one.");
        var action = game.GetHumanLegalActions().Single(offer => offer.ProgramSkillId == ClassicZhijian &&
            offer.ProgramActivationId == "equip-target");
        Need(action.SelectableTargetSeats.Contains(recipient), "An occupied weapon remains a valid Zhijian target with room for a second.");
        Accept(game, new UseProgramSkillCommand(0, ClassicZhijian, "equip-target", [], [recipient], game.Revision, P(game)!.PromptId));
        Reach(game, () => P(game)?.SkillPrompt?.SkillId == ClassicZhijian &&
            P(game)!.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "select-and-move-owned-card"));
        var ownerId = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == ClassicZhijian).Id;
        game = Cold(game, registry);
        Answer(game, choice => choice.Cards.SequenceEqual([gift]));
        Reach(game, () => P(game) is { PlayerSeat: 0, Kind: DecisionKind.PlayCard });
        Need(game.CreateSnapshot(0).Players[recipient].Equipment.Select(card => card.Id).ToHashSet().SetEquals([original, gift]) &&
            game.CardMovements.Count(move => move.CardId == gift && move.From == CardLocation.Hand(0) &&
                move.To == CardLocation.Equipment(recipient) && move.Reason.Value == "skill-program.classic:zhijian.SelectAndMoveOwnedCard") == 1 &&
            !game.CardMovements.Any(move => move.CardId == original && move.From == CardLocation.Equipment(recipient)) &&
            E<ProgramDrawCompletedEvent>(game).Count(fact => fact.FrameId == ownerId && fact.ActualDrawCount == 1) == 1 &&
            E<ProgramSkillResolvedEvent>(game).Count(fact => fact.FrameId == ownerId && fact.Completed) == 1,
            "The second physical weapon enters without replacement and the original Zhijian draw resolves once.");
        _ = Cold(game, registry);
    }
}
