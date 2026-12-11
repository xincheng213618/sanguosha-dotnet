using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class JieweiBoneChecks
{
    private const string Gujing = "happy:gujing", Jiewei = "boundary:jiewei-current", CaoRen = "boundary:cao-ren";
    private const string BoneOwner = "fixture:jiewei-bone-gujing", Donor = "fixture:jiewei-bone-donor", Recipient = "fixture:jiewei-bone-recipient";
    private const string Turnover = "fixture:jiewei-bone-turnover", SealArmor = "fixture:jiewei-bone-seal-armor";
    private const string FieldMove = "skill-program.boundary:jiewei-current.jiewei-move";
    private const string Mode = "identity:classic-jiewei-bone", Deck = "fixture:jiewei-bone-deck";
    private static readonly string[] Generals = [BoneOwner, CaoRen, Donor, Recipient];

    public static void JieweiMovesOtherOwnersBoneWithoutRevealingItsFaceCold()
    {
        const int source = 0, actor = 1, holder = 2, recipient = 3;
        var (game, registry) = Start();
        var bone = game.CreateSnapshot(source).Players[source].Hand.Single().Id;
        var cost = game.CreateSnapshot(actor).Players[actor].Hand.Single().Id;
        Accept(game, new UseProgramSkillCommand(source, Gujing, "bone-path", [], [holder], game.Revision, P(game)!.PromptId));
        foreach (var option in new[] { $"card:{bone}", "slot:Armor", "finish" })
        {
            Reach(game, prompt => prompt.SkillPrompt?.SkillId == Gujing &&
                prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option") == option));
            Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option);
        }
        Settle(game);
        Require(Events<HappyWeiYanBonePlacedEvent>(game).Single() is { Holder: holder, Slot: EquipmentSlot.Armor } &&
            Events<EquipmentSlotCapacityChangedEvent>(game).Any(fact => fact is { Seat: source, Slot: EquipmentSlot.Armor, Capacity: 0 }) &&
            game.CreateCardZoneDiagnostics().Where(card => card.Location.Zone is CardZoneKind.Equipment or CardZoneKind.Judgment)
                .Select(card => card.CardId).SequenceEqual([bone]),
            "The real Gujing puts the sole field card in another participant's Armor, with a separate sealed destination.");
        AssertBoneViews(game, holder);
        Accept(game, new EndPlayPhaseCommand(source, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: actor });

        Accept(game, new UseProgramSkillCommand(actor, Turnover, "flip-down-and-up", [], [], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { PlayerSeat: actor, SkillPrompt.SkillId: Jiewei } &&
            prompt.Choices.Any(choice => Action(choice) == "activate"));
        var driver = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Turnover);
        var faceUp = game.ResolutionStack.OfType<ProgramLifecycleTriggerWindowFrame>().Single(frame =>
            frame.Window == SkillProgramTriggerWindow.CharacterTurnedFaceUp);
        Require(!game.CreateSnapshot(actor).Players[actor].IsFaceDown && faceUp.ResumeProgramFrameId == driver.Id &&
            Events<CharacterStateChangedEvent>(game).Count(fact => fact.Change ==
                new CharacterStateChangeContext(faceUp.Id, driver.Id, actor, SkillProgramTriggerWindow.CharacterTurnedFaceUp)) == 1,
            "The real face-up state change owns the original Cao Ren Jiewei opportunity.");
        Answer(game, choice => Action(choice) == "activate");
        Reach(game, prompt => prompt.Choices.Any(choice => Action(choice) == "select-and-move-owned-card" && choice.Cards.SequenceEqual([cost])));
        Answer(game, choice => Action(choice) == "select-and-move-owned-card" && choice.Cards.SequenceEqual([cost]));
        Reach(game, prompt => prompt.Choices.Any(choice => Action(choice) == "select-target" && choice.Targets.SequenceEqual([recipient])));
        var owner = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Jiewei);
        Require(game.CardMovements.Count(move => move.CardId == cost && move.From == CardLocation.Hand(actor) &&
            move.To == CardLocation.DiscardPile) == 1, "The original Jiewei pays exactly once with Cao Ren's real hand card.");
        var sealedDestination = Cold(game, registry);

        Answer(game, choice => Action(choice) == "select-target" && choice.Targets.SequenceEqual([recipient]));
        Reach(game, prompt => prompt is { PlayerSeat: actor, Kind: DecisionKind.PlayCard } ||
            prompt is { PlayerSeat: actor, SkillPrompt.SkillId: Jiewei } && prompt.Choices.Any(choice => Action(choice) == "strategic-choice"));
        var chosenBone = P(game)?.Choices.SingleOrDefault(choice => Action(choice) == "strategic-choice" && choice.Cards.SequenceEqual([bone])) ??
            throw new InvalidOperationException("Stock Jiewei did not offer the non-equipment bone for the free represented Armor slot.");
        Require(chosenBone.Label.Contains("骨", StringComparison.Ordinal) && EveryVisibleChoiceIsMasked(game),
            "The eligible physical bone choice hides the printed Dodge from Cao Ren and the other seats.");
        var draft = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == owner.Id).StrategicDraft;
        Require(draft is { Op: SkillProgramEffectOp.MoveFieldEquipment, TargetSeat: recipient } && draft.Candidates.SequenceEqual([bone]),
            "The exact native draft retains the original field card and free destination.");
        game = Cold(game, registry);
        Require(P(game)!.Choices.Any(choice => choice.Id == chosenBone.Id && choice.Label == chosenBone.Label) &&
            EveryVisibleChoiceIsMasked(game), "Cold replay preserves the same choice and masks its label in every seat view.");
        AssertBoneViews(game, holder);
        Answer(game, choice => choice.Id == chosenBone.Id);
        Reach(game, prompt => prompt is { PlayerSeat: actor, Kind: DecisionKind.PlayCard });
        var movement = game.CardMovements.Single(move => move.Reason.Value == FieldMove);
        Require(movement.CardId == bone && movement.From == CardLocation.Equipment(holder) &&
            movement.To == CardLocation.Equipment(recipient) && game.CreateSnapshot(actor).Players[holder].Equipment.Count == 0,
            "The actual original bone transfers exactly once and reaches its corresponding free Armor slot.");
        AssertReturned(game);
        AssertBoneViews(Cold(game, registry), recipient);

        Answer(sealedDestination, choice => Action(choice) == "select-target" && choice.Targets.SequenceEqual([source]));
        Reach(sealedDestination, prompt => prompt is { PlayerSeat: actor, Kind: DecisionKind.PlayCard } ||
            prompt is { PlayerSeat: actor, SkillPrompt.SkillId: Jiewei } && prompt.Choices.Any(choice => Action(choice) == "strategic-choice"));
        Require(P(sealedDestination) is { PlayerSeat: actor, Kind: DecisionKind.PlayCard } &&
            !sealedDestination.CardMovements.Any(move => move.Reason.Value == FieldMove) &&
            sealedDestination.CardMovements.Count(move => move.CardId == cost && move.From == CardLocation.Hand(actor) &&
                move.To == CardLocation.DiscardPile) == 1,
            "The same cold paid Jiewei returns without a move when its chosen destination has a sealed Armor slot.");
        AssertReturned(sealedDestination);
        AssertBoneViews(Cold(sealedDestination, registry), holder);

        void AssertReturned(GameEngine state)
        {
            Require(Events<ProgramBindingResolvedEvent>(state).Count(fact => fact.FrameId == owner.Id && fact.SkillId == Jiewei &&
                    fact.BindingId == "face-up-relocation" && fact.Activated && fact.Completed) == 1 &&
                Events<ProgramSkillResolvedEvent>(state).Count(fact => fact.FrameId == driver.Id && fact.Completed) == 1,
                "The original Jiewei and its turnover ancestor each return once to the same actual Play.");
        }

        void AssertBoneViews(GameEngine state, int seat)
        {
            var known = state.CreateSnapshot(source).Players[seat].Equipment.Single();
            var hidden = state.CreateSnapshot(actor).Players[seat].Equipment.Single();
            var holderView = state.CreateSnapshot(seat).Players[seat].Equipment.Single();
            Require(known.Id == bone && known is { Kind: CardKind.Dodge, IsBone: true } &&
                hidden.Id == bone && holderView.Id == bone &&
                hidden is { Kind: CardSnapshot.UndisclosedKind, IsBone: true, OccupiedEquipmentSlot: EquipmentSlot.Armor } &&
                holderView is { Kind: CardSnapshot.UndisclosedKind, IsBone: true, OccupiedEquipmentSlot: EquipmentSlot.Armor },
                "The original Gujing source knows the face while Cao Ren and the actual holder see only represented Armor.");
        }
    }

    private static bool EveryVisibleChoiceIsMasked(GameEngine game) => Enumerable.Range(0, game.PlayerCount).All(seat =>
        game.CreateSnapshot(seat).PendingDecision?.Choices.All(choice => !choice.Label.Contains("闪", StringComparison.Ordinal)) != false);

    private static string? Action(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action");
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
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision,
                selection.PromptId));
            Reach(game, _ => true);
        }
        Settle(game);
        return (game, registry);
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-jiewei-bone", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(new TurnoverBuilder(builder), "happy:shen-wei-yan", CaoRen);
            var catalog = SkillProgramCatalog.Load($$"""
                {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[
                  {"id":"{{Turnover}}","revision":1,"activations":[
                    {"id":"flip-down-and-up","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,"targetKind":"anyLiving","usesPerTurn":1,
                     "effects":[{"op":"turnOver","target":"owner"},{"op":"turnOver","target":"owner"}]}]},
                  {"id":"{{SealArmor}}","revision":1,"triggers":[
                    {"id":"seal-armor","window":"gameStarting","subject":"owner","optional":false,
                     "effects":[{"op":"alterEquipmentSlots","target":"owner","equipmentSlots":["armor"],"amount":0}]}]}]}
                """, $$"""
                {"schemaVersion":{{SkillProgramCatalog.PresentationSchemaVersion}},"skills":{
                  "{{Turnover}}":{"name":"翻面","description":"先翻至背面，再翻至正面。"},
                  "{{SealArmor}}":{"name":"封甲","description":"游戏开始时封闭自己的防具栏。"} } }
                """);
            foreach (var (id, program) in catalog.Programs)
            {
                var presentation = catalog.Presentations[id];
                builder.AddSkill(new(id, presentation.Name, presentation.Description) { Program = program, ProgramPresentation = presentation });
            }
            builder.AddGeneral(new(BoneOwner, "骨径场景", "", Gujing, "shu", 4, [SealArmor]));
            builder.AddGeneral(new(Donor, "骨钉持有人", "", "standard:none", "qun", 4));
            builder.AddGeneral(new(Recipient, "解围移动目标", "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "解围骨钉测试牌堆", 1, 0, []) { PhysicalCards = Enumerable.Range(0, 32)
                .Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Club, index % 13 + 1)).ToArray() });
            builder.AddMode(new(Mode, "解围骨钉场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class TurnoverBuilder(IContentRegistryBuilder inner) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => inner.AddGeneral(general.Id == CaoRen
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Turnover] } : general);
        public void AddSkill(ContentSkillDefinition skill) => inner.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => inner.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => inner.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => inner.AddMode(mode);
    }
}
