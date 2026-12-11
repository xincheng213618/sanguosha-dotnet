using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;

internal static partial class ProgramStepReceiptChecks
{
    private const string QiaobianBoneScenario = "qiaobian-move-gujing-bone";

    public static void QiaobianMovesNonEquipmentBoneAndKeepsItsFacePrivateCold()
    {
        const int recipient = 1, donor = 2, armorOccupied = 3;
        var (game, registry) = StartQiaobianBoneMove();
        Reach(game, () => P(game) is { PlayerSeat: 0, Kind: DecisionKind.PlayCard });
        var hand = game.CreateSnapshot(0).Players[0].Hand;
        var bone = hand.Single(card => card is { Kind: CardKind.Dodge, Suit: Suit.Club, Rank: 3 }).Id;
        var cost = hand.Single(card => card is { Kind: CardKind.Dodge, Suit: Suit.Heart, Rank: 8 }).Id;
        var armor = game.CreateSnapshot(0).Players[armorOccupied].Equipment.Single(card => card.Kind == CardKind.BaguaFormation).Id;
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
            "The real Gujing fills only the original donor's armor slot with the non-equipment printed Dodge.");
        AssertBoneViews(game, donor);

        Accept(game, new EndPlayPhaseCommand(0, game.Revision, P(game)!.PromptId));
        Reach(game, () => P(game) is { PlayerSeat: 0, SkillPrompt.SkillId: ClassicQiaobian } prompt &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate") &&
            game.ResolutionStack.OfType<ProgramLifecycleTriggerWindowFrame>().Any(frame =>
                frame is { OwnerSeat: 0, Window: SkillProgramTriggerWindow.AfterNormalDraw }));
        var turn = game.State.TurnNumber;
        Answer(game, choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");
        Reach(game, () => P(game)?.Choices.Any(choice => choice.Cards.SequenceEqual([cost])) == true);
        Answer(game, choice => choice.Cards.SequenceEqual([cost]));
        Reach(game, () => P(game)?.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "select-targets") == true);
        var owner = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == ClassicQiaobian);
        Need(P(game)!.Choices.Any(choice => choice.Targets.SequenceEqual([donor, recipient])) &&
            P(game)!.Choices.Any(choice => choice.Targets.SequenceEqual([donor, armorOccupied])),
            "Qiaobian offers its original ordered living pairs and checks the exact equipment after the target choice.");
        var occupiedPair = Cold(game, registry);

        Answer(game, choice => choice.Targets.SequenceEqual([donor, recipient]));
        Reach(game, () => P(game)?.Choices.Any(choice => choice.Cards.SequenceEqual([bone])) == true ||
            E<TurnEndedEvent>(game).Any(fact => fact.ActorSeat == 0 && fact.TurnNumber == turn));
        var fieldChoice = P(game)?.Choices.SingleOrDefault(choice => choice.Cards.SequenceEqual([bone])) ??
            throw new InvalidOperationException("Qiaobian did not offer the non-equipment bone for the free represented Armor slot.");
        Need(fieldChoice.Label.Contains("骨", StringComparison.Ordinal) &&
            !fieldChoice.Label.Contains("闪", StringComparison.Ordinal),
            "The corresponding free Armor slot admits the real Dodge bone under a masked bone label.");
        var choiceId = fieldChoice.Id;
        game = Cold(game, registry);
        Need(P(game)!.Choices.Any(choice => choice.Id == choiceId && choice.Cards.SequenceEqual([bone]) && choice.Label == fieldChoice.Label) &&
            game.CreateSnapshot(donor).PendingDecision is null && game.CreateSnapshot(recipient).PendingDecision is null,
            "Cold replay preserves the original chooser's private physical bone selection.");
        AssertBoneViews(game, donor);
        Answer(game, choice => choice.Id == choiceId);
        FinishSkippedQiaobianTurn(game, turn);
        Need(game.CardMovements.Where(move => move.Reason.Value == QiaobianMove).ToArray() is [var delivery] &&
            delivery.CardId == bone && delivery.From == CardLocation.Equipment(donor) && delivery.To == CardLocation.Equipment(recipient) &&
            game.CreateSnapshot(0).Players[donor].Equipment.Count == 0 &&
            game.CreateSnapshot(0).Players[armorOccupied].Equipment.Single().Id == armor &&
            E<ProgramBindingResolvedEvent>(game).Count(fact => fact.FrameId == owner.Id && fact.SkillId == ClassicQiaobian &&
                fact.BindingId == "skip-play-phase-and-move-field-card" && fact.Activated && fact.Completed) == 1,
            "The original paid Qiaobian moves one physical bone and completes once without replacing the other real armor.");
        AssertBoneViews(game, recipient);
        AssertBoneViews(Cold(game, registry), recipient);

        Answer(occupiedPair, choice => choice.Targets.SequenceEqual([donor, armorOccupied]));
        Reach(occupiedPair, () => P(occupiedPair)?.Choices.Any(choice => choice.Cards.SequenceEqual([bone])) == true ||
            E<TurnEndedEvent>(occupiedPair).Any(fact => fact.ActorSeat == 0 && fact.TurnNumber == turn));
        Need(P(occupiedPair)?.Choices.Any(choice => choice.Cards.SequenceEqual([bone])) != true &&
            !occupiedPair.CardMovements.Any(move => move.Reason.Value == QiaobianMove) &&
            occupiedPair.CreateSnapshot(0).Players[armorOccupied].Equipment.Single().Id == armor,
            "The same paid skill cannot move the Armor bone when the chosen destination already has real Bagua.");
        AssertBoneViews(Cold(occupiedPair, registry), donor);

        void AssertBoneViews(GameEngine state, int holder)
        {
            Need(state.CreateSnapshot(0).Players[holder].Equipment.Single() is
                    { Id: var known, Kind: CardKind.Dodge, IsBone: true, OccupiedEquipmentSlot: EquipmentSlot.Armor } && known == bone &&
                state.CreateSnapshot(holder).Players[holder].Equipment.Single() is
                    { Id: var hidden, Kind: CardSnapshot.UndisclosedKind, IsBone: true, OccupiedEquipmentSlot: EquipmentSlot.Armor } && hidden == bone,
                "The represented Armor slot stays public while only the original Gujing source sees the printed Dodge.");
        }
    }

    private static (GameEngine Game, ContentRegistry Registry) StartQiaobianBoneMove()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(ClassicQiaobian, QiaobianBoneScenario));
        var setup = new ShanheBattleSetup(7, 1, QiaobianBoneScenario, Hero(ClassicQiaobian), 3, 0, 0, 0, 0,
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
