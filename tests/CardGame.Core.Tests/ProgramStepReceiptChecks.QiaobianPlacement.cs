using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;

internal static partial class ProgramStepReceiptChecks
{
    private const string ClassicQiaobian = "classic:qiaobian";
    private const string AbolishedQiaobianWeaponSlot = "qiaobian-abolished-weapon-slot",
        FullQiaobianWeaponSlot = "qiaobian-full-weapon-slot", SecondQiaobianWeaponSlot = "qiaobian-spare-weapon-slot";
    private const string QiaobianMove = "skill-program.classic:qiaobian.SelectAndMoveOwnedCard";

    private static void QiaobianMovesOnlyIntoAvailableSlotsCold()
    {
        const int donor = 2, recipient = 1;
        foreach (var scenario in new[] { AbolishedQiaobianWeaponSlot, FullQiaobianWeaponSlot, SecondQiaobianWeaponSlot })
        {
            var (game, registry) = StartQiaobianPlacement(scenario);
            if (scenario == AbolishedQiaobianWeaponSlot)
            {
                Reach(game, () => P(game) is { PlayerSeat: 0, Kind: DecisionKind.PlayCard });
                Need(game.CreateSnapshot(0).Players[recipient].Equipment.Count == 0, "Gujing starts with an empty recipient weapon slot.");
                var bone = game.CreateSnapshot(0).Players[0].Hand.Single(card => card.Kind == CardKind.Crossbow).Id;
                Accept(game, new UseProgramSkillCommand(0, SlotGujing, "bone-path", [], [recipient], game.Revision, P(game)!.PromptId));
                foreach (var option in new[] { $"card:{bone}", "slot:Weapon", $"abolish:{bone}", "finish" })
                {
                    Reach(game, () => P(game)?.SkillPrompt?.SkillId == SlotGujing &&
                        P(game)!.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option") == option));
                    Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option);
                }
                Reach(game, () => P(game) is { PlayerSeat: 0, Kind: DecisionKind.PlayCard });
                Need(E<HappyWeiYanGujingAbolishedEvent>(game).Single() is { Holder: recipient, Slot: EquipmentSlot.Weapon },
                    "The real Gujing pays its bone and abolishes the intended recipient's weapon slot.");
                Accept(game, new EndPlayPhaseCommand(0, game.Revision, P(game)!.PromptId));
            }
            Reach(game, () => P(game) is { PlayerSeat: 0, SkillPrompt.SkillId: ClassicQiaobian } prompt &&
                prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate") &&
                game.ResolutionStack.OfType<ProgramLifecycleTriggerWindowFrame>().Any(frame =>
                    frame is { OwnerSeat: 0, Window: SkillProgramTriggerWindow.AfterNormalDraw }));

            var peer = game.CreateSnapshot(0).Players[recipient];
            var initial = peer.Equipment.Select(card => card.Id).ToArray();
            var expectedCapacity = scenario == AbolishedQiaobianWeaponSlot ? 0 : scenario == SecondQiaobianWeaponSlot ? 2 : 1;
            Need((peer.EquipmentSlotCapacities?.GetValueOrDefault(EquipmentSlot.Weapon, 1) ?? 1) == expectedCapacity &&
                initial.Length == (expectedCapacity == 0 ? 0 : 1),
                $"Recipient slot and equipment must match the actual {scenario} scenario.");
            if (scenario == SecondQiaobianWeaponSlot)
                Need(peer.EquipmentSlotCapacities!.GetValueOrDefault(EquipmentSlot.Armor, 1) == 0 &&
                    E<EquipmentSlotCapacityChangedEvent>(game).Any(fact =>
                        fact.Seat == recipient && fact.Slot == EquipmentSlot.Weapon && fact.Capacity == 2),
                    "Stock Juanjia abolishes armor while creating the real spare weapon slot.");
            var equipment = game.CreateSnapshot(0).Players[donor].Equipment;
            var weapon = equipment.Single(card => card.Kind == CardKind.Crossbow).Id;
            var armor = equipment.Single(card => card.Kind == CardKind.BaguaFormation).Id;
            var allowed = scenario == SecondQiaobianWeaponSlot ? weapon : armor;
            var blocked = allowed == weapon ? armor : weapon;
            var cost = game.CreateSnapshot(0).Players[0].Hand.Single(card => card is { Kind: CardKind.Dodge, Suit: Suit.Heart, Rank: 8 }).Id;
            var turn = game.State.TurnNumber;
            Answer(game, choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");
            Reach(game, () => P(game)?.Choices.Any(choice => choice.Cards.SequenceEqual([cost])) == true);
            Answer(game, choice => choice.Cards.SequenceEqual([cost]));
            Reach(game, () => P(game)?.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "select-targets") == true);
            var producer = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == ClassicQiaobian);
            Need(producer.TriggerId == "skip-play-phase-and-move-field-card" &&
                game.CardMovements.Count(move => move.CardId == cost && move.From == CardLocation.Hand(0) && move.To == CardLocation.DiscardPile) == 1 &&
                P(game)!.Choices.Any(choice => choice.Targets.SequenceEqual([donor, recipient])),
                "The paid classic Qiaobian's original ordered field pair remains available through its legal material.");
            Answer(game, choice => choice.Targets.SequenceEqual([donor, recipient]));
            Reach(game, () => P(game)?.Choices.Any(choice =>
                choice.Parameters.GetValueOrDefault("program-action") == "select-and-move-owned-card") == true);
            var legal = P(game)!.Choices.Single(choice => choice.Cards.SequenceEqual([allowed]));
            Need(P(game)!.Choices.All(choice => !choice.Cards.Contains(blocked)),
                "The real Qiaobian offer excludes an abolished or occupied corresponding slot, and permits a spare one.");

            var cold = Cold(game, registry);
            var before = Enumerable.Range(0, 4).Select(seat => SnapshotJson.Serialize(cold.CreateSnapshot(seat))).ToArray();
            var accepted = cold.AcceptedCommands.Count;
            var moveCount = cold.CardMovements.Count;
            var blockedSlot = 1 - int.Parse(legal.Parameters["slot-index"], System.Globalization.CultureInfo.InvariantCulture);
            var rejected = cold.Submit(new AnswerPromptCommand(0, P(cold)!.PromptId,
                new ChoiceId($"program-owned-card.frame-{producer.Id}.zone-Equipment.slot-{blockedSlot}"), cold.Revision));
            Need(!rejected.Accepted && rejected.Error?.Code == CommandErrorCode.InvalidChoice &&
                cold.AcceptedCommands.Count == accepted && cold.CardMovements.Count == moveCount &&
                Enumerable.Range(0, 4).Select(seat => SnapshotJson.Serialize(cold.CreateSnapshot(seat))).SequenceEqual(before),
                "Forcing the unoffered slot in the original cold field prompt leaves state and commands unchanged.");

            if (scenario == FullQiaobianWeaponSlot)
            {
                Answer(cold, choice => choice.Parameters.GetValueOrDefault("program-action") == "decline-owned-field-move");
                FinishSkippedQiaobianTurn(cold, turn);
                Need(!cold.CardMovements.Any(move => move.Reason.Value == QiaobianMove) &&
                    cold.CardMovements.Count(move => move.CardId == cost && move.To == CardLocation.DiscardPile) == 1 &&
                    cold.CreateSnapshot(0).Players[recipient].Equipment.Select(card => card.Id).SequenceEqual(initial),
                    "Declining the real field move keeps the paid discard and actual Play skip with no equipment movement.");
                _ = Cold(cold, registry);
            }

            game = Cold(game, registry);
            Answer(game, choice => choice.Cards.SequenceEqual([allowed]));
            FinishSkippedQiaobianTurn(game, turn);
            Need(game.CardMovements.Where(move => move.Reason.Value == QiaobianMove).ToArray() is [var delivery] &&
                delivery.CardId == allowed && delivery.From == CardLocation.Equipment(donor) && delivery.To == CardLocation.Equipment(recipient) &&
                !game.CardMovements.Any(move => move.From == CardLocation.Equipment(recipient) && initial.Contains(move.CardId)) &&
                game.CreateSnapshot(0).Players[recipient].Equipment.Select(card => card.Id).ToHashSet().SetEquals(initial.Append(allowed)) &&
                game.CreateSnapshot(0).Players[donor].Equipment.Any(card => card.Id == blocked) &&
                E<ProgramBindingResolvedEvent>(game).Count(fact => fact.SkillId == ClassicQiaobian && fact.BindingId == producer.TriggerId &&
                    fact.Activated && fact.Completed) == 1,
                "Cold Qiaobian transfers only the selected equipment, never evicts an occupied slot, and returns once.");
            _ = Cold(game, registry);
        }
    }

    private static void FinishSkippedQiaobianTurn(GameEngine game, int turn) =>
        Reach(game, () =>
        {
            Need(P(game) is not { PlayerSeat: 0, Kind: DecisionKind.PlayCard },
                "The accepted Qiaobian discard skips the original Play phase.");
            return E<TurnEndedEvent>(game).Any(fact => fact.ActorSeat == 0 && fact.TurnNumber == turn);
        });

    private static (GameEngine Game, ContentRegistry Registry) StartQiaobianPlacement(string scenario, string skill = ClassicQiaobian)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(skill, scenario));
        var abolished = scenario == AbolishedQiaobianWeaponSlot;
        var setup = new ShanheBattleSetup(7, 1, "qiaobian-field-placement", Hero(skill), 3, 0, 0, 0, 0,
            abolished ? [SlotGujing] : [],
            abolished ? [new(CardKind.Crossbow, Suit.Club, 3), new(CardKind.Dodge, Suit.Heart, 8)] : [new(CardKind.Dodge, Suit.Heart, 8)],
            [], [new(Donor, Hp: 8) { StartingHand = [], StartingEquipment = [new(CardKind.Crossbow, Suit.Club, 5),
                    new(CardKind.BaguaFormation, Suit.Spade, 2)] }, new(Other, Hp: 8) { StartingHand = [] }],
            [new(Ally, Hp: 8) { StartingHand = [], StartingEquipment = abolished ? [] : [new(CardKind.Crossbow, Suit.Spade, 6)] }],
            new string('e', 64)) { ExtraSkillSlots = abolished ? 1 : 0 };
        var game = GameEngine.CreateStandard(new GameOptions { Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = 0,
            HumanRole = null, HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId,
            ShanheBattle = setup, UseInteractiveSetup = false, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 8 }, registry);
        Accept(game, new StartGameCommand());
        return (game, registry);
    }
}
