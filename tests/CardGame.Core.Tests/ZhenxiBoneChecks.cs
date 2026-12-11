using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class ZhenxiBoneChecks
{
    private const string Gujing = "happy:gujing", Zhenxi = "mou-mobile:zhenxi", TianYu = "mou:tian-yu-mobile";
    private const string BoneOwner = "fixture:zhenxi-bone-gujing", Donor = "fixture:zhenxi-bone-donor", Recipient = "fixture:zhenxi-bone-recipient";
    private const string Watch = "fixture:zhenxi-bone-watch", FieldMove = "skill-program.mou-mobile:zhenxi.field";
    private const string Mode = "identity:classic-zhenxi-bone", Deck = "fixture:zhenxi-bone-deck";
    private static readonly string[] Generals = [BoneOwner, TianYu, Donor, Recipient];

    public static void ZhenxiRelocatesOtherOwnersBoneAndResumesSlashCold()
    {
        const int source = 0, actor = 1, holder = 2, recipient = 3;
        var (game, registry) = Start();
        var bone = game.CreateSnapshot(source).Players[source].Hand.Single().Id;
        var slash = game.CreateSnapshot(actor).Players[actor].Hand.Single().Id;
        var discard = game.CreateSnapshot(holder).Players[holder].Hand.Single().Id;
        var beforeHp = game.CreateSnapshot(holder).Players[holder].Hp;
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
            "Real Gujing places a physical Slash in the target's represented Armor as the sole field card.");
        AssertBoneViews(game, holder);
        Accept(game, new EndPlayPhaseCommand(source, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: actor });

        var attack = game.GetLegalActions(actor).Single(action => action.CardId == slash && action.TargetSeats.SequenceEqual([holder]));
        Accept(game, new PlayCardCommand(actor, slash, attack.TargetSeats, game.Revision, P(game)!.PromptId, attack.PlayedCardKind));
        Reach(game, prompt => prompt is { PlayerSeat: actor, SkillPrompt.SkillId: Zhenxi } &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate"));
        Answer(game, choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");
        Reach(game, prompt => prompt is { PlayerSeat: actor, SkillPrompt.SkillId: Zhenxi } &&
            prompt.Choices.Any(choice => Verb(choice) == "discard"));
        var start = Events<MouTianYuStartedEvent>(game).Single(fact => fact.Source.SkillId == Zhenxi);
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == start.UseId);
        Require(use.CardId == slash && use.CardKind == CardKind.Slash && use.TargetSeats.SequenceEqual([holder]) &&
            start.Source.OwnerSeat == actor && start.TargetSeat == holder && start.Distance == 1 && start.Backwater,
            "Stock Tian Yu's actual adjacent Slash owns the expected one-card, HP-qualified Zhenxi choice.");
        Require(P(game)!.Choices.Any(choice => Verb(choice) == "move") && P(game)!.Choices.Any(choice => Verb(choice) == "backwater"),
            "Zhenxi offers direct field movement when the targeted player's only field card is a non-equipment bone.");
        var backwater = Cold(game, registry);

        Answer(game, choice => Verb(choice) == "move");
        game = MoveBoneAndFinishSlash(game);
        Require(!Events<MouTianYuDiscardPaidEvent>(game).Any(), "The direct movement branch pays no hand discard.");

        Answer(backwater, choice => Verb(choice) == "backwater");
        Reach(backwater, prompt => prompt is { PlayerSeat: actor, SkillPrompt.SkillId: Zhenxi } &&
            prompt.Choices.Any(choice => Verb(choice) == "toggle"));
        Answer(backwater, choice => Verb(choice) == "toggle");
        Answer(backwater, choice => Verb(choice) == "confirm");
        backwater = MoveBoneAndFinishSlash(backwater);
        Require(Events<MouTianYuDiscardPaidEvent>(backwater).Single() == new MouTianYuDiscardPaidEvent(start.FrameId, actor, holder, 1) &&
            backwater.CardMovements.Count(move => move.CardId == discard && move.From == CardLocation.Hand(holder) &&
                move.To == CardLocation.DiscardPile && move.Reason.Value == "skill-program.mou-mobile:zhenxi.discard") == 1,
            "Cold Backwater pays the actual original hand discard, then moves the same hidden bone.");

        GameEngine MoveBoneAndFinishSlash(GameEngine state)
        {
            Reach(state, prompt => prompt is { PlayerSeat: actor, SkillPrompt.SkillId: Zhenxi } &&
                prompt.Choices.Any(choice => Verb(choice) == "field"));
            var choiceId = AssertFieldChoice(state);
            state = Cold(state, registry);
            Require(AssertFieldChoice(state) == choiceId &&
                state.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == start.FrameId).MouTianYu is
                    { Stage: MouTianYuStage.Move } receipt && receipt.UseId == use.Id && receipt.TargetSeat == holder,
                "Cold replay keeps the masked destination menu on the exact original Slash.");
            AssertBoneViews(state, holder);
            Answer(state, choice => choice.Id == choiceId);
            Reach(state, prompt => prompt is { PlayerSeat: holder, SkillPrompt.SkillId: Watch });
            var movement = state.CardMovements.Single(move => move.Reason.Value == FieldMove);
            var child = state.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Batch.Id == movement.BatchId);
            Require(movement.CardId == bone && movement.From == CardLocation.Equipment(holder) &&
                movement.To == CardLocation.Equipment(recipient) && child.Batch.ParentFrameId == start.FrameId &&
                child.Batch.Movements.SequenceEqual([movement]) &&
                Events<MouTianYuFieldMovedEvent>(state).Single() ==
                    new MouTianYuFieldMovedEvent(start.FrameId, bone, movement.From, movement.To) &&
                !Events<CardUseFinishedEvent>(state).Any(fact => fact.ResolutionId == use.Id),
                "The exact successful bone delivery is observed before the original Slash resumes.");
            state = Cold(state, registry);
            Require(state.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Id == child.Id).Batch.Movements.SequenceEqual([movement]),
                "Cold replay preserves the original delivered movement and pending observer.");
            AssertBoneViews(state, recipient);
            Answer(state, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
            Reach(state, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: actor } or
                { Kind: DecisionKind.RespondDodge, PlayerSeat: holder });
            if (P(state) is { Kind: DecisionKind.RespondDodge, PlayerSeat: holder })
            {
                Answer(state, choice => choice.Parameters.GetValueOrDefault("response") == "take-damage");
                Reach(state, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: actor });
            }
            Require(Events<CardUseFinishedEvent>(state).Count(fact => fact.ResolutionId == use.Id && fact.CardId == slash &&
                    fact.CardKind == CardKind.Slash) == 1 &&
                Events<MouTianYuCompletedEvent>(state).Count(fact => fact.FrameId == start.FrameId) == 1 &&
                state.CardMovements.Count(move => move.Reason.Value == FieldMove) == 1 &&
                state.CreateSnapshot(holder).Players[holder].Hp == beforeHp - 1,
                "The same real Slash damages its original target once and the movement is never repeated.");
            AssertBoneViews(Cold(state, registry), recipient);
            return state;
        }

        ChoiceId AssertFieldChoice(GameEngine state)
        {
            var choices = P(state)!.Choices.Where(choice => Verb(choice) == "field").ToArray();
            Require(choices.Length > 0 && choices.All(choice => choice.Cards.SequenceEqual([bone]) &&
                choice.Label.Contains("骨", StringComparison.Ordinal) && !choice.Label.Contains("杀", StringComparison.Ordinal)) &&
                state.CreateSnapshot(holder).PendingDecision is null && state.CreateSnapshot(recipient).PendingDecision is null,
                "The native field prompt shows the real bone without exposing its privately printed Slash name.");
            return choices.Single(choice => choice.Targets.SequenceEqual([recipient])).Id;
        }

        void AssertBoneViews(GameEngine state, int seat)
        {
            var known = state.CreateSnapshot(source).Players[seat].Equipment.Single();
            var hidden = state.CreateSnapshot(actor).Players[seat].Equipment.Single();
            var holderView = state.CreateSnapshot(seat).Players[seat].Equipment.Single();
            Require(known.Id == bone && known is { Kind: CardKind.Slash, Suit: Suit.Club, IsBone: true } &&
                hidden.Id == bone && holderView.Id == bone &&
                hidden is { Kind: CardSnapshot.UndisclosedKind, IsBone: true, OccupiedEquipmentSlot: EquipmentSlot.Armor } &&
                holderView is { Kind: CardSnapshot.UndisclosedKind, IsBone: true, OccupiedEquipmentSlot: EquipmentSlot.Armor },
                "Only the original Gujing source sees the printed Slash while Tian Yu and the actual holder see represented Armor.");
        }
    }

    private static string? Verb(PromptChoice choice) => choice.Parameters.GetValueOrDefault("verb");
    private static IEnumerable<T> Events<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(Enumerable.Range(0, game.PlayerCount).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) ==
            SnapshotJson.Serialize(restored.CreateSnapshot(seat))), "Every original private view survives cold command replay.");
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
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision,
                selection.PromptId));
            Reach(game, _ => true);
        }
        Settle(game);
        return (game, registry);
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-zhenxi-bone", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, "happy:shen-wei-yan", TianYu);
            var catalog = SkillProgramCatalog.Load($$"""
                {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[{"id":"{{Watch}}","revision":1,"triggers":[
                  {"id":"bone-move","window":"cardsMoved","subject":"owner","sourceZones":["equipment"],"movementReasons":["{{FieldMove}}"],
                   "movementOccurrence":"perOwnerBatch","optional":false,
                   "effects":[{"op":"chooseOption","target":"owner","resultBind":"returned","options":[{"id":"continue"}]}]}]}]}
                """, $$"""
                {"schemaVersion":{{SkillProgramCatalog.PresentationSchemaVersion}},"skills":{"{{Watch}}":{
                 "name":"震袭移动","description":"等待场上牌移动结算。","optionLabels":{"continue":"继续"} } } }
                """);
            builder.AddSkill(new(Watch, "震袭移动", "等待场上牌移动结算。")
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            builder.AddGeneral(new(BoneOwner, "骨径场景", "", Gujing, "shu", 4));
            builder.AddGeneral(new(Donor, "场上牌持有人", "", Watch, "qun", 6));
            builder.AddGeneral(new(Recipient, "震袭移动目标", "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "震袭骨钉测试牌堆", 1, 0, []) { PhysicalCards = Enumerable.Range(0, 32)
                .Select(index => new ContentDeckPhysicalCard("standard:slash", Suit.Club, index % 13 + 1)).ToArray() });
            builder.AddMode(new(Mode, "震袭骨钉场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
