using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;

internal static partial class ProgramStepReceiptChecks
{
    public static void MouQiaobianMovesNonEquipmentBoneAndKeepsItsFacePrivateCold()
    {
        const int recipient = 1, donor = 2, occupied = 3;
        var (game, registry) = StartMouQiaobianBoneMove();
        Reach(game, () => P(game) is { PlayerSeat: 0, Kind: DecisionKind.PlayCard });
        var hand = game.CreateSnapshot(0).Players[0].Hand;
        var bone = hand.Single(card => card is { Kind: CardKind.Dodge, Suit: Suit.Club, Rank: 3 }).Id;
        var cost = hand.Single(card => card is { Kind: CardKind.Dodge, Suit: Suit.Heart, Rank: 8 }).Id;
        var bagua = game.CreateSnapshot(0).Players[occupied].Equipment.Single(card => card.Kind == CardKind.BaguaFormation).Id;

        Accept(game, new UseProgramSkillCommand(0, SlotGujing, "bone-path", [], [donor], game.Revision, P(game)!.PromptId));
        foreach (var option in new[] { $"card:{bone}", "slot:Armor", "finish" })
        {
            Reach(game, () => P(game)?.SkillPrompt?.SkillId == SlotGujing &&
                P(game)!.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option") == option));
            Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option);
        }
        Reach(game, () => P(game) is { PlayerSeat: 0, Kind: DecisionKind.PlayCard });
        Need(E<HappyWeiYanBonePlacedEvent>(game).Single() is { Holder: donor, Slot: EquipmentSlot.Armor } &&
            game.CreateSnapshot(0).Players[recipient].Equipment.Count == 0,
            "The native Gujing places the sole donor card in Armor and leaves the intended recipient's Armor empty.");
        AssertBoneViews(game, donor);
        Accept(game, new EndPlayPhaseCommand(0, game.Revision, P(game)!.PromptId));

        Reach(game, () => P(game) is { PlayerSeat: 0, SkillPrompt.SkillId: MouQiaobian } prompt &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate"));
        var turn = game.State.TurnNumber;
        Answer(game, choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");
        Reach(game, () => P(game)?.Choices.Any(choice => MouBranch(choice) == "cost" && choice.Cards.SequenceEqual([cost])) == true);
        var plan = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == MouQiaobian);
        Answer(game, choice => MouBranch(choice) == "cost" && choice.Cards.SequenceEqual([cost]));
        Answer(game, choice => MouBranch(choice) == "confirm");
        Answer(game, choice => MouBranch(choice) == nameof(SkillProgramTurnPhase.Play));
        Answer(game, choice => MouBranch(choice) == "confirm");
        Reach(game, () => P(game) is { PlayerSeat: 0, SkillPrompt.SkillId: MouQiaobian } prompt &&
            prompt.Choices.Any(choice => MouBranch(choice) == "field"));
        var window = game.ResolutionStack.OfType<ProgramLifecycleTriggerWindowFrame>().Single(frame =>
            frame.Window == SkillProgramTriggerWindow.ActualPhaseSkipped);
        var reward = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == MouQiaobian);
        Need(E<MouZhangHeCostPaidEvent>(game).Single() is { CardId: var paid, FrameId: var costFrame } &&
            paid == cost && costFrame == plan.Id &&
            reward.MouZhangHe?.Entitlement is { Phase: SkillProgramTurnPhase.Play } issued &&
            issued.PlanFrameId == plan.Id && issued.ActualTurn == turn && window.MouZhangHeSkip?.Entitlement == issued,
            "The one real cost creates the actual skipped Play and its original relocation reward.");
        var field = P(game)!.Choices.SingleOrDefault(choice => MouBranch(choice) == "field" && choice.Cards.SequenceEqual([bone])) ??
            throw new InvalidOperationException("Mou Qiaobian did not offer the non-equipment Gujing bone with a free corresponding Armor slot.");
        Need(!field.Label.Contains("闪", StringComparison.Ordinal), "The field choice hides the bone's printed Dodge face.");
        Answer(game, choice => choice.Id == field.Id);
        var offer = P(game)!;
        Need(offer.Choices.Any(choice => MouBranch(choice) == "destination" && choice.Targets.SequenceEqual([recipient])) &&
            offer.Choices.All(choice => !choice.Targets.Contains(occupied)),
            "The selected Dodge bone uses its represented Armor slot and cannot replace the actual Bagua.");

        var views = Enumerable.Range(0, game.PlayerCount).Select(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat))).ToArray();
        game = Cold(game, registry);
        Need(game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == reward.Id).MouZhangHe is
                { Stage: MouZhangHeStage.FieldTarget, CardId: var selected } selectedBone &&
            selected == bone && selectedBone.From == CardLocation.Equipment(donor) &&
            Enumerable.Range(0, game.PlayerCount).Select(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat))).SequenceEqual(views),
            "Cold replay keeps the exact donor, selected bone and private destination menu.");
        AssertBoneViews(game, donor);
        var commands = game.AcceptedCommands.Count;
        var movements = game.CardMovements.ToArray();
        var forged = new ChoiceId($"mou-zhang-he.{reward.Id}.{MouZhangHeStage.FieldTarget}.destination..{occupied}");
        var result = game.Submit(new AnswerPromptCommand(0, P(game)!.PromptId, forged, game.Revision));
        Need(!result.Accepted && result.Error?.Code == CommandErrorCode.InvalidChoice &&
            game.AcceptedCommands.Count == commands && game.CardMovements.SequenceEqual(movements) &&
            Enumerable.Range(0, game.PlayerCount).Select(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat))).SequenceEqual(views),
            "A forged occupied Armor destination cannot alter the actual pending move or its prior payment.");

        Answer(game, choice => MouBranch(choice) == "destination" && choice.Targets.SequenceEqual([recipient]));
        Reach(game, () => P(game) is { PlayerSeat: 0, SkillPrompt.SkillId: MouQiaobian } prompt &&
            prompt.Choices.Any(choice => MouBranch(choice) == "draw" && choice.Targets.SequenceEqual([recipient])));
        var delivery = game.CardMovements.Single(move => move.Reason.Value == MouQiaobianMove);
        Need(delivery.CardId == bone && delivery.From == CardLocation.Equipment(donor) &&
            delivery.To == CardLocation.Equipment(recipient) &&
            game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == reward.Id).MouZhangHe?.FieldMovement == delivery &&
            E<MouZhangHeFieldMovedEvent>(game).Single() == new MouZhangHeFieldMovedEvent(reward.Id, bone, donor, recipient, delivery.Sequence) &&
            game.CreateSnapshot(0).Players[occupied].Equipment.Single().Id == bagua,
            "The actual delivered bone stays tied to its original skipped Play and leaves the existing Bagua in place.");
        game = Cold(game, registry);
        AssertBoneViews(game, recipient);
        Answer(game, choice => MouBranch(choice) == "draw" && choice.Targets.SequenceEqual([recipient]));
        FinishSkippedQiaobianTurn(game, turn);
        Need(E<MouZhangHeDrawReturnedEvent>(game).Single() is { Requested: 2, Actual: 2, RecipientSeat: recipient, FrameId: var drawFrame } &&
            drawFrame == reward.Id && E<MouZhangHeSkipReturnedEvent>(game).Single() ==
                new MouZhangHeSkipReturnedEvent(window.Id, plan.Id, SkillProgramTurnPhase.Play) &&
            game.CardMovements.Count(move => move.Reason.Value == MouQiaobianMove) == 1,
            "Only the original beneficiary receives two cards and the once-paid skip resumes without repeating the movement.");
        AssertBoneViews(Cold(game, registry), recipient);

        void AssertBoneViews(GameEngine state, int holder)
        {
            var known = state.CreateSnapshot(0).Players[holder].Equipment.Single();
            var hidden = state.CreateSnapshot(holder).Players[holder].Equipment.Single();
            Need(known is { Kind: CardKind.Dodge, IsBone: true, OccupiedEquipmentSlot: EquipmentSlot.Armor } && known.Id == bone &&
                hidden is { Kind: CardSnapshot.UndisclosedKind, IsBone: true, OccupiedEquipmentSlot: EquipmentSlot.Armor } && hidden.Id == bone,
                "The original Gujing source still knows the Dodge and the holder sees only its represented Armor slot.");
        }
    }

    private static (GameEngine Game, ContentRegistry Registry) StartMouQiaobianBoneMove()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(MouQiaobian, QiaobianBoneScenario));
        var setup = new ShanheBattleSetup(7, 1, "mou-qiaobian-move-gujing-bone", Hero(MouQiaobian), 3, 0, 0, 0, 0,
            [SlotGujing], [new(CardKind.Dodge, Suit.Club, 3), new(CardKind.Dodge, Suit.Heart, 8)], [],
            [new(Donor, Hp: 8) { StartingHand = [] }, new(Other, Hp: 8) { StartingHand = [],
                StartingEquipment = [new(CardKind.BaguaFormation, Suit.Spade, 2)] }],
            [new(Ally, Hp: 8) { StartingHand = [] }], new string('e', 64)) { ExtraSkillSlots = 1 };
        var game = GameEngine.CreateStandard(new GameOptions { Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = 0,
            HumanRole = null, HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId,
            ShanheBattle = setup, UseInteractiveSetup = false, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false,
            MaxTurns = 8 }, registry);
        Accept(game, new StartGameCommand());
        return (game, registry);
    }
}
