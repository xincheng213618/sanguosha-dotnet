using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;

internal static partial class ProgramStepReceiptChecks
{
    private const string OlShuzi = "ol:shuzi", ShuziActivation = "gift-two-return-one";
    private const string AbolishedShuziWeaponSlot = "shuzi-abolished-weapon-slot",
        FullShuziWeaponSlot = "shuzi-full-weapon-slot", SecondShuziWeaponSlot = "shuzi-spare-weapon-slot";
    private const string ShuziBoardMove = "skill-program.han-fu.shuzi.board";

    private static void ShuziMovesOnlyIntoAvailableSlotsCold()
    {
        const int recipient = 1, donor = 2;
        foreach (var scenario in new[] { AbolishedShuziWeaponSlot, FullShuziWeaponSlot, SecondShuziWeaponSlot })
        {
            var (game, registry) = StartShuziPlacement(scenario);
            Reach(game, () => P(game) is { PlayerSeat: 0, Kind: DecisionKind.PlayCard });
            if (scenario == AbolishedShuziWeaponSlot)
            {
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
                    "The real Gujing abolishes the recipient's empty weapon slot.");
            }

            var peer = game.CreateSnapshot(0).Players[recipient];
            var initial = peer.Equipment.Select(card => card.Id).ToArray();
            var expectedCapacity = scenario == AbolishedShuziWeaponSlot ? 0 : scenario == FullShuziWeaponSlot ? 1 : 2;
            Need((peer.EquipmentSlotCapacities?.GetValueOrDefault(EquipmentSlot.Weapon, 1) ?? 1) == expectedCapacity &&
                initial.Length == (expectedCapacity == 0 ? 0 : 1),
                "The recipient begins with the intended weapon capacity and physical occupancy.");
            if (scenario == SecondShuziWeaponSlot)
                Need(peer.EquipmentSlotCapacities?.GetValueOrDefault(EquipmentSlot.Armor, 1) == 0 &&
                    E<EquipmentSlotCapacityChangedEvent>(game).Any(fact =>
                        fact.Seat == recipient && fact.Slot == EquipmentSlot.Weapon && fact.Capacity == 2),
                    "Actual Juanjia leaves a second weapon slot free and abolishes armor.");

            var gifts = game.CreateSnapshot(0).Players[0].Hand
                .Where(card => card.Kind == CardKind.Dodge && card.Rank is 8 or 9).OrderBy(card => card.Rank)
                .Select(card => card.Id).ToArray();
            Need(gifts.Length == 2 && game.GetHumanLegalActions().Any(action => action.ProgramSkillId == OlShuzi &&
                action.ProgramActivationId == ShuziActivation && action.SelectableTargetSeats.Contains(recipient)),
                "The original active Shuzi offers the physical gift pair and this recipient.");
            Accept(game, new UseProgramSkillCommand(0, OlShuzi, ShuziActivation, gifts, [recipient], game.Revision, P(game)!.PromptId));
            Reach(game, () => P(game) is { PlayerSeat: recipient, SkillPrompt.SkillId: OlShuzi } prompt &&
                prompt.Choices.Any(choice => ShuziBranch(choice) == "return" && choice.Cards.SequenceEqual([gifts[0]])));
            var root = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == OlShuzi);
            Need(game.CreateSnapshot(0).PendingDecision is null, "Only the Shuzi recipient sees the return choice.");
            Need(P(game)!.Choices.All(choice => ShuziBranch(choice) == "return" &&
                    choice.Cards is [var card] && gifts.Contains(card)),
                "The recipient only has the two matching gifts, so its native policy returns a matching physical card.");
            Reach(game, () => P(game) is { PlayerSeat: 0, SkillPrompt.SkillId: OlShuzi } prompt &&
                prompt.Choices.Any(choice => ShuziBranch(choice) == "damage"));
            Need(E<HanFuMaterialPaidEvent>(game).Where(fact => fact.FrameId == root.Id && fact.Stage == HanFuStage.GiftChildren)
                    .Select(fact => fact.Material.CardId).Order().SequenceEqual(gifts.Order()) &&
                E<HanFuMaterialPaidEvent>(game).Single(fact => fact.FrameId == root.Id && fact.Stage == HanFuStage.ReturnChildren)
                    is { Material.CardId: var returned } && gifts.Contains(returned),
                "The actual two gifts and one same-name return qualify this Shuzi benefit.");

            var equipment = game.CreateSnapshot(0).Players[donor].Equipment;
            var weapon = equipment.Single(card => card.Kind == CardKind.Crossbow).Id;
            if (scenario == FullShuziWeaponSlot)
            {
                game = Cold(game, registry);
                Need(P(game)!.Choices.Select(ShuziBranch).ToHashSet().SetEquals(["damage", "skip"]),
                    "With only a Crossbow and a full corresponding slot, the benefit still offers damage and decline.");
                RejectShuziChoice(game, new ChoiceId($"hanfu.{root.Id}.{HanFuStage.Benefit}.board."));
                Answer(game, choice => ShuziBranch(choice) == "skip");
                Reach(game, () => P(game) is { PlayerSeat: 0, Kind: DecisionKind.PlayCard });
                Need(game.CreateSnapshot(0).Players[recipient].Equipment.Select(card => card.Id).SequenceEqual(initial) &&
                    game.CreateSnapshot(0).Players[donor].Equipment.Single().Id == weapon &&
                    !game.CardMovements.Any(move => move.Reason.Value == ShuziBoardMove) &&
                    E<HanFuCompletedEvent>(game).Count(fact => fact.FrameId == root.Id) == 1,
                    "Declining the real benefit leaves both equipped weapons in place and completes the exchange once.");
                continue;
            }

            var armor = equipment.Single(card => card.Kind == CardKind.BaguaFormation).Id;
            var (allowed, blocked) = scenario == AbolishedShuziWeaponSlot ? (armor, weapon) : (weapon, armor);
            Need(P(game)!.Choices.Any(choice => ShuziBranch(choice) == "board"),
                "The same exchange target retains its board-move branch when another corresponding slot is available.");
            Answer(game, choice => ShuziBranch(choice) == "board");
            var offer = P(game)!;
            Need(offer.Choices.Where(choice => ShuziBranch(choice) == "move").SelectMany(choice => choice.Cards).SequenceEqual([allowed]),
                "The board prompt offers the exact transferable equipment for the recipient's available slot.");
            game = Cold(game, registry);
            Need(P(game)!.Choices.Select(choice => choice.Id).SequenceEqual(offer.Choices.Select(choice => choice.Id)) &&
                game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == root.Id).HanFu is
                    { Stage: HanFuStage.BoardChoice, TargetSeat: recipient },
                "Cold replay keeps the original Shuzi target, board stage and private menu.");
            RejectShuziChoice(game, new ChoiceId($"hanfu.{root.Id}.{HanFuStage.BoardChoice}.move.{blocked}"));
            Answer(game, choice => ShuziBranch(choice) == "move" && choice.Cards.SequenceEqual([allowed]));
            Reach(game, () => P(game) is { PlayerSeat: 0, Kind: DecisionKind.PlayCard });
            Need(game.CardMovements.Where(move => move.Reason.Value == ShuziBoardMove).ToArray() is [var moved] &&
                moved.CardId == allowed && moved.From == CardLocation.Equipment(donor) && moved.To == CardLocation.Equipment(recipient) &&
                E<HanFuMaterialPaidEvent>(game).Where(fact => fact.FrameId == root.Id && fact.Stage == HanFuStage.BoardChildren)
                    .ToArray() is [var paid] && paid.Material.CardId == allowed && paid.Material.From == moved.From &&
                paid.To == moved.To && paid.MovementSequence == moved.Sequence &&
                E<EquipmentChangedEvent>(game).Where(fact => fact.ResolutionId == root.Id).ToArray()
                    is [{ ReplacedCardId: null } changed] && changed.CardId == allowed && changed.PlayerSeat == recipient &&
                changed.Slot == (scenario == SecondShuziWeaponSlot ? EquipmentSlot.Weapon : EquipmentSlot.Armor) &&
                game.CreateSnapshot(0).Players[recipient].Equipment.Select(card => card.Id).ToHashSet().SetEquals(initial.Append(allowed)) &&
                game.CreateSnapshot(0).Players[donor].Equipment.Single().Id == blocked &&
                !game.CardMovements.Any(move => move.From == CardLocation.Equipment(recipient) && initial.Contains(move.CardId)) &&
                E<HanFuCompletedEvent>(game).Count(fact => fact.FrameId == root.Id) == 1 &&
                game.GetHumanLegalActions().All(action => action.ProgramSkillId != OlShuzi),
                "Shuzi transfers the original eligible equipment once, keeps the occupied equipment, and spends its Play activation.");
            _ = Cold(game, registry);
        }
    }

    private static string? ShuziBranch(PromptChoice choice) => choice.Parameters.GetValueOrDefault("branch");

    private static void RejectShuziChoice(GameEngine game, ChoiceId choice)
    {
        var before = Enumerable.Range(0, 4).Select(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat))).ToArray();
        var accepted = game.AcceptedCommands.Count;
        var movementCount = game.CardMovements.Count;
        var result = game.Submit(new AnswerPromptCommand(0, P(game)!.PromptId, choice, game.Revision));
        Need(!result.Accepted && result.Error?.Code == CommandErrorCode.InvalidChoice &&
            game.AcceptedCommands.Count == accepted && game.CardMovements.Count == movementCount &&
            Enumerable.Range(0, 4).Select(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat))).SequenceEqual(before),
            "A forged Shuzi choice leaves the accepted commands, movement and private views untouched.");
    }

    private static (GameEngine Game, ContentRegistry Registry) StartShuziPlacement(string scenario)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(OlShuzi, scenario));
        var abolished = scenario == AbolishedShuziWeaponSlot;
        ShanheStartingCard[] gifts = [new(CardKind.Dodge, Suit.Heart, 8), new(CardKind.Dodge, Suit.Club, 9)];
        var setup = new ShanheBattleSetup(7, 1, "shuzi-field-placement", Hero(OlShuzi), 3, 0, 0, 0, 0,
            abolished ? [SlotGujing] : [], abolished ? [.. gifts, new(CardKind.Crossbow, Suit.Club, 3)] : gifts,
            [], [new(Donor, Hp: 8) { StartingHand = [], StartingEquipment = scenario == FullShuziWeaponSlot
                    ? [new(CardKind.Crossbow, Suit.Club, 5)]
                    : [new(CardKind.Crossbow, Suit.Club, 5), new(CardKind.BaguaFormation, Suit.Spade, 2)] },
                new(Other, Hp: 8) { StartingHand = [] }],
            [new(Ally, Hp: 8) { StartingHand = [], StartingEquipment = abolished ? [] : [new(CardKind.Crossbow, Suit.Spade, 6)] }],
            new string('e', 64)) { ExtraSkillSlots = abolished ? 1 : 0 };
        var game = GameEngine.CreateStandard(new GameOptions { Seed = setup.BattleSeed, PlayerCount = 4,
            HumanSeat = 0, HumanRole = null, HumanTeamId = ShanheBattleSetup.PlayerTeamId,
            ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup, UseInteractiveSetup = false,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 8 }, registry);
        Accept(game, new StartGameCommand());
        return (game, registry);
    }
}
