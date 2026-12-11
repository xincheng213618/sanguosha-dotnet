using CardGame.Core;

internal static partial class ProgramStepReceiptChecks
{
    private const string MouQiaobian = "mou-mobile:qiaobian";
    private const string MouQiaobianMove = "skill-program.mou-mobile:qiaobian.field";
    private const string MouQiaobianDraw = "skill-program.mou-mobile:qiaobian.draw";

    private static void MouQiaobianMovesOnlyIntoAvailableSlotsCold()
    {
        const int occupied = 1, donor = 2, empty = 3;
        foreach (var scenario in new[] { FullQiaobianWeaponSlot, SecondQiaobianWeaponSlot })
        {
            var (game, registry) = StartQiaobianPlacement(scenario, MouQiaobian);
            var spare = scenario == SecondQiaobianWeaponSlot;
            var recipient = spare ? occupied : empty;
            Reach(game, () => P(game) is { PlayerSeat: 0, SkillPrompt.SkillId: MouQiaobian } prompt &&
                prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate"));
            var turn = game.State.TurnNumber;
            var board = game.CreateSnapshot(0).Players;
            var original = board[occupied].Equipment.Single(card => card.Kind == CardKind.Crossbow).Id;
            var weapon = board[donor].Equipment.Single(card => card.Kind == CardKind.Crossbow).Id;
            Need((board[occupied].EquipmentSlotCapacities?.GetValueOrDefault(EquipmentSlot.Weapon, 1) ?? 1) == (spare ? 2 : 1) &&
                board[empty].Equipment.Count == 0,
                "The destination setup has a genuine occupied weapon slot and a separate empty recipient.");
            if (spare)
                Need(E<EquipmentSlotCapacityChangedEvent>(game).Any(fact =>
                        fact.Seat == occupied && fact.Slot == EquipmentSlot.Weapon && fact.Capacity == 2),
                    "Actual Juanjia grants a second weapon slot.");
            var cost = board[0].Hand.Single(card => card is { Kind: CardKind.Dodge, Suit: Suit.Heart, Rank: 8 }).Id;

            Answer(game, choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");
            Reach(game, () => P(game)?.Choices.Any(choice => MouBranch(choice) == "cost" && choice.Cards.SequenceEqual([cost])) == true);
            var plan = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == MouQiaobian);
            Answer(game, choice => MouBranch(choice) == "cost" && choice.Cards.SequenceEqual([cost]));
            Answer(game, choice => MouBranch(choice) == "confirm");
            Answer(game, choice => MouBranch(choice) == nameof(SkillProgramTurnPhase.Play));
            Answer(game, choice => MouBranch(choice) == "confirm");
            Reach(game, () => P(game) is { PlayerSeat: 0, SkillPrompt.SkillId: MouQiaobian } prompt &&
                prompt.Choices.Any(choice => MouBranch(choice) == "field" && choice.Cards.SequenceEqual([weapon])));
            var window = game.ResolutionStack.OfType<ProgramLifecycleTriggerWindowFrame>().Single(frame =>
                frame.Window == SkillProgramTriggerWindow.ActualPhaseSkipped);
            var issued = E<MouZhangHeSkipIssuedEvent>(game).Single().Entitlement;
            var reward = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == MouQiaobian);
            Need(issued is { Phase: SkillProgramTurnPhase.Play } && issued.PlanFrameId == plan.Id && issued.ActualTurn == turn &&
                window.MouZhangHeSkip?.Entitlement == issued && reward.MouZhangHe?.Entitlement == issued &&
                E<MouZhangHeCostPaidEvent>(game).Single() is { CardId: var paid, FrameId: var costFrame } &&
                paid == cost && costFrame == plan.Id &&
                E<MouZhangHeSkipObservedEvent>(game).Single().WindowId == window.Id,
                "One physical payment earns this original native skipped Play and its exact field reward.");
            Answer(game, choice => MouBranch(choice) == "field" && choice.Cards.SequenceEqual([weapon]));

            var offer = P(game)!;
            Need(offer.Choices.Any(choice => MouBranch(choice) == "destination" && choice.Targets.SequenceEqual([empty])) &&
                offer.Choices.Any(choice => MouBranch(choice) == "destination" && choice.Targets.SequenceEqual([occupied])) == spare,
                "The full weapon slot is excluded, and the occupied slot is available only with a free second place.");
            game = Cold(game, registry);
            Need(P(game)!.Choices.Select(choice => choice.Id).SequenceEqual(offer.Choices.Select(choice => choice.Id)) &&
                game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == reward.Id).MouZhangHe is
                    { Stage: MouZhangHeStage.FieldTarget, CardId: var selected } && selected == weapon,
                "Cold replay preserves the original selected field card and legal destinations.");
            if (!spare)
            {
                var before = Enumerable.Range(0, 4).Select(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat))).ToArray();
                var commands = game.AcceptedCommands.Count;
                var movementCount = game.CardMovements.Count;
                var forged = new ChoiceId($"mou-zhang-he.{reward.Id}.{MouZhangHeStage.FieldTarget}.destination..{occupied}");
                var result = game.Submit(new AnswerPromptCommand(0, P(game)!.PromptId, forged, game.Revision));
                Need(!result.Accepted && result.Error?.Code == CommandErrorCode.InvalidChoice &&
                    game.AcceptedCommands.Count == commands && game.CardMovements.Count == movementCount &&
                    Enumerable.Range(0, 4).Select(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat))).SequenceEqual(before),
                    "Forcing the full recipient leaves the cold prompt, accepted commands and physical zones untouched.");
            }

            Answer(game, choice => MouBranch(choice) == "destination" && choice.Targets.SequenceEqual([recipient]));
            Reach(game, () => P(game) is { PlayerSeat: 0, SkillPrompt.SkillId: MouQiaobian } prompt &&
                prompt.Choices.Any(choice => MouBranch(choice) == "draw" && choice.Targets.SequenceEqual([recipient])));
            var placement = game.CardMovements.Single(move => move.Reason.Value == MouQiaobianMove);
            var occupants = game.CreateSnapshot(0).Players[occupied].Equipment.Select(card => card.Id).ToHashSet();
            Need(placement.CardId == weapon && placement.From == CardLocation.Equipment(donor) &&
                placement.To == CardLocation.Equipment(recipient) &&
                game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == reward.Id).MouZhangHe?.FieldMovement == placement &&
                E<MouZhangHeFieldMovedEvent>(game).Single() == new MouZhangHeFieldMovedEvent(reward.Id, weapon, donor, recipient, placement.Sequence) &&
                occupants.SetEquals(spare ? [original, weapon] : [original]) &&
                !game.CardMovements.Any(move => move.CardId == original && move.From == CardLocation.Equipment(occupied)),
                "The original Crossbow is transferred once, and the previously equipped Crossbow stays in place.");
            game = Cold(game, registry);
            Need(game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == reward.Id).MouZhangHe?.FieldMovement == placement,
                "The rehydrated skipped-Play reward retains the exact delivery before drawing.");
            Answer(game, choice => MouBranch(choice) == "draw" && choice.Targets.SequenceEqual([recipient]));
            FinishSkippedQiaobianTurn(game, turn);
            Need(E<MouZhangHeDrawReturnedEvent>(game).Single() is { Requested: 2, Actual: 2, RecipientSeat: var drawer, FrameId: var drawParent } &&
                drawer == recipient && drawParent == reward.Id &&
                game.CardMovements.Count(move => move.Reason.Value == MouQiaobianDraw && move.To == CardLocation.Hand(recipient)) == 2 &&
                E<MouZhangHeSkipReturnedEvent>(game).Single() == new MouZhangHeSkipReturnedEvent(window.Id, plan.Id, SkillProgramTurnPhase.Play) &&
                E<MouZhangHeCompletedEvent>(game).Count(fact => fact.FrameId == reward.Id) == 1 &&
                game.CardMovements.Count(move => move.Reason.Value == MouQiaobianMove) == 1,
                "The exact beneficial entry grants two cards and returns to the original skipped phase once after cold replay.");
            _ = Cold(game, registry);
        }
    }

    private static string? MouBranch(PromptChoice choice) => choice.Parameters.GetValueOrDefault("branch");
}
