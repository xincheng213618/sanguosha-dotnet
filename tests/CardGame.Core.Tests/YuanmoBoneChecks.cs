using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class YuanmoBoneChecks
{
    private const string Gujing = "happy:gujing", Yuanmo = "mobile:shi-yuanmo", YangHong = "mobile:shi-yang-hong";
    private const string BoneOwner = "fixture:yuanmo-bone-gujing", Holder = "fixture:yuanmo-bone-holder", Recipient = "fixture:yuanmo-bone-recipient";
    private const string Watch = "fixture:yuanmo-bone-watch", MovementReason = "skill-program.mobile:shi-yuanmo.move";
    private const string Mode = "identity:classic-yuanmo-bone", Deck = "fixture:yuanmo-bone-deck";
    private static readonly string[] Generals = [BoneOwner, YangHong, Holder, Recipient];

    public static void YuanmoMovesOtherOwnersBoneWithoutDrawCold()
    {
        const int source = 0, actor = 1, holder = 2, recipient = 3;
        var (game, registry) = Start();
        var hand = game.CreateSnapshot(source).Players[source].Hand;
        var bone = hand[0].Id;
        var slash = hand[1].Id;
        Accept(game, new UseProgramSkillCommand(source, Gujing, "bone-path", [], [holder], game.Revision, P(game)!.PromptId));
        foreach (var option in new[] { $"card:{bone}", "slot:Armor", "finish" })
        {
            Reach(game, prompt => prompt.SkillPrompt?.SkillId == Gujing &&
                prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option") == option));
            Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option);
        }
        Settle(game);
        Require(Events<HappyWeiYanBonePlacedEvent>(game).Single() is { Holder: holder, Slot: EquipmentSlot.Armor } &&
            game.CreateCardZoneDiagnostics().Where(card => card.Location.Zone is CardZoneKind.Equipment or CardZoneKind.Judgment)
                .Select(card => card.CardId).SequenceEqual([bone]),
            "Gujing places a physical Slash as Armor, the only card on the field.");
        AssertBoneViews(game, holder);
        var originalCoverage = Coverage(game);
        var holderHandCount = game.CreateSnapshot(holder).Players[holder].HandCount;

        var attack = game.GetLegalActions(source).Single(action => action.CardId == slash && action.TargetSeats.SequenceEqual([actor]));
        Accept(game, new PlayCardCommand(source, slash, attack.TargetSeats, game.Revision, P(game)!.PromptId, attack.PlayedCardKind));
        Reach(game, prompt => prompt is { PlayerSeat: actor, Kind: DecisionKind.RespondDodge } || AtYuanmoOrPlay(prompt));
        if (P(game) is { PlayerSeat: actor, Kind: DecisionKind.RespondDodge })
        {
            Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "take-damage");
            Reach(game, AtYuanmoOrPlay);
        }
        Require(Events<DamageAppliedEvent>(game).Single() is { SourceSeat: source, TargetSeat: actor, Amount: 1 } &&
            P(game) is { PlayerSeat: actor, SkillPrompt.SkillId: Yuanmo },
            "Real damage opens stock Yuanmo when the only field card is an Armor bone printed as Slash.");
        var producer = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Yuanmo);
        var damage = game.ResolutionStack.OfType<DamageTriggerWindowFrame>().Single(frame => frame.Id == producer.WindowContext?.ParentFrameId);
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.CardId == slash && frame.CardKind == CardKind.Slash);
        Require(producer is { TriggerId: "yuanmo-damage", YangHong.Stage: ShiYhStage.MoveChoice } &&
            damage is { SourceSeat: source, TargetSeat: actor, TriggerWindow: SkillProgramTriggerWindow.AfterDamageApplied } &&
            !Events<ShiYhYuanmoUsedEvent>(game).Any(), "The exact damage owns the original unpaid Yuanmo choice.");
        var fieldChoice = FindFieldChoice(game);
        game = Cold(game, registry);
        Require(FindFieldChoice(game) == fieldChoice, "The original masked field choice survives cold replay.");
        Answer(game, choice => choice.Id == fieldChoice);
        Reach(game, prompt => prompt is { PlayerSeat: holder, SkillPrompt.SkillId: Watch });

        var moved = game.CardMovements.Single(move => move.Reason.Value == MovementReason);
        Require(moved.CardId == bone && moved.From == CardLocation.Equipment(holder) && moved.To == CardLocation.Equipment(recipient) &&
            Events<ShiYhYuanmoMovedEvent>(game).Single() == new ShiYhYuanmoMovedEvent(producer.Id, actor, bone, moved.From, moved.To, 0) &&
            Events<ShiYhYuanmoUsedEvent>(game).Single() == new ShiYhYuanmoUsedEvent(producer.Id, actor, game.State.TurnNumber),
            "The committed physical delivery spends exactly one use and moves the bone between the two original Armor slots.");
        AssertBoneViews(game, recipient);
        game = Cold(game, registry);
        var movementWindow = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Batch.Id == moved.BatchId);
        Require(movementWindow.Batch.ParentFrameId == producer.Id && movementWindow.Batch.AwaitingProgramFrameId == producer.Id &&
            movementWindow.Batch.Movements.SequenceEqual([moved]) &&
            !Events<CardUseFinishedEvent>(game).Any(fact => fact.ResolutionId == use.Id),
            "Cold replay restores the exact delivered movement child before the original Slash finishes.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        Reach(game, prompt => prompt is { PlayerSeat: actor, SkillPrompt.SkillId: Yuanmo });
        Require(game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == producer.Id).YangHong is
                { Stage: ShiYhStage.DrawChoice, MoverSeat: holder, Drawn: 0 } && Coverage(game).SequenceEqual(originalCoverage) &&
            P(game)!.Choices.Select(choice => choice.Parameters.GetValueOrDefault("branch")).SequenceEqual(["pass"]),
            "The original holder's actual attack coverage is unchanged, so the returning Yuanmo offers no draw.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == "pass");
        Settle(game);
        Require(game.CreateSnapshot(holder).Players[holder].HandCount == holderHandCount &&
            game.CardMovements.Count(move => move.Reason.Value == MovementReason) == 1 &&
            Events<ShiYhYuanmoUsedEvent>(game).Count() == 1 &&
            Events<ProgramBindingResolvedEvent>(game).Count(fact => fact.FrameId == producer.Id && fact.SkillId == Yuanmo &&
                fact.BindingId == "yuanmo-damage" && fact.Activated && fact.Completed) == 1 &&
            Events<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == use.Id && fact.CardId == slash) == 1,
            "Yuanmo and the original Slash each finish once without any draw or repeated move.");
        AssertBoneViews(Cold(game, registry), recipient);

        static bool AtYuanmoOrPlay(PendingDecision prompt) => prompt is { PlayerSeat: actor, SkillPrompt.SkillId: Yuanmo } or
            { PlayerSeat: source, Kind: DecisionKind.PlayCard };

        static int[] Coverage(GameEngine state) => Enumerable.Range(0, state.PlayerCount)
            .Where(seat => seat != holder && state.GetCombatDistance(holder, seat) <= state.GetAttackRange(holder)).ToArray();

        ChoiceId FindFieldChoice(GameEngine state)
        {
            var choices = P(state)!.Choices.Where(choice => choice.Cards.Count != 0).ToArray();
            Require(choices.Length > 0 && choices.All(choice => choice.Cards.SequenceEqual([bone]) &&
                choice.Label.Contains("骨", StringComparison.Ordinal) && !choice.Label.Contains("杀", StringComparison.Ordinal)) &&
                Enumerable.Range(0, state.PlayerCount).All(seat => state.CreateSnapshot(seat).PendingDecision?.Choices
                    .All(choice => !choice.Label.Contains("杀", StringComparison.Ordinal)) != false),
                "Yuanmo's visible field choices identify the represented bone and never show its printed Slash name.");
            return choices.Single(choice => choice.Targets.SequenceEqual([recipient])).Id;
        }

        void AssertBoneViews(GameEngine state, int seat)
        {
            var known = state.CreateSnapshot(source).Players[seat].Equipment.Single();
            Require(known.Id == bone && known is { Kind: CardKind.Slash, Suit: Suit.Club, IsBone: true } &&
                Enumerable.Range(1, state.PlayerCount - 1).All(viewer =>
                    state.CreateSnapshot(viewer).Players[seat].Equipment.Single() is
                        { Id: var id, Kind: CardSnapshot.UndisclosedKind, IsBone: true, OccupiedEquipmentSlot: EquipmentSlot.Armor } && id == bone),
                "Only the original Gujing owner sees the printed Slash while all other seats see the represented Armor bone.");
        }
    }

    private static IEnumerable<T> Events<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(Enumerable.Range(0, game.PlayerCount).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) ==
            SnapshotJson.Serialize(restored.CreateSnapshot(seat))), "Every original seat view survives cold command replay.");
        return restored;
    }

    private static (GameEngine Game, ContentRegistry Registry) Start()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = 0,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 8 }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, _ => true);
        }
        Settle(game);
        return (game, registry);
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-yuanmo-bone", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, "happy:shen-wei-yan", YangHong);
            var catalog = SkillProgramCatalog.Load($$"""
                {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[{"id":"{{Watch}}","revision":1,"triggers":[
                  {"id":"bone-move","window":"cardsMoved","subject":"owner","sourceZones":["equipment"],"movementReasons":["{{MovementReason}}"],
                   "movementOccurrence":"perOwnerBatch","optional":false,
                   "effects":[{"op":"chooseOption","target":"owner","resultBind":"returned","options":[{"id":"continue"}]}]}]}]}
                """, $$"""
                {"schemaVersion":{{SkillProgramCatalog.PresentationSchemaVersion}},"skills":{"{{Watch}}":{
                 "name":"远谟移动","description":"等待场上牌移动结算。","optionLabels":{"continue":"继续"} } } }
                """);
            builder.AddSkill(new(Watch, "远谟移动", "等待场上牌移动结算。")
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            builder.AddGeneral(new(BoneOwner, "骨径场景", "", Gujing, "shu", 4));
            builder.AddGeneral(new(Holder, "骨钉持有人", "", Watch, "qun", 4));
            builder.AddGeneral(new(Recipient, "远谟移动目标", "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "远谟骨钉测试牌堆", 2, 0, []) { PhysicalCards = Enumerable.Range(0, 32)
                .Select(index => new ContentDeckPhysicalCard("standard:slash", Suit.Club, index % 13 + 1)).ToArray() });
            builder.AddMode(new(Mode, "远谟骨钉场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
