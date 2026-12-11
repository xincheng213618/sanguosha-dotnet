using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class PeiqiBoneChecks
{
    private const string Gujing = "happy:gujing", Peiqi = "anniversary:peiqi", DuKui = "anniversary:du-kui";
    private const string BoneOwner = "fixture:peiqi-bone-gujing", Holder = "fixture:peiqi-bone-holder", Recipient = "fixture:peiqi-bone-recipient";
    private const string Range = "fixture:peiqi-bone-range", MovementReason = "anniversary.peiqi.move";
    private const string Mode = "identity:classic-peiqi-bone", Deck = "fixture:peiqi-bone-deck";
    private static readonly string[] Generals = [BoneOwner, DuKui, Holder, Recipient];

    public static void PeiqiMovesAndReoffersOtherOwnersBoneCold()
    {
        const int source = 0, actor = 1, holder = 2, recipient = 3;
        var (game, registry) = Start();
        var hand = game.CreateSnapshot(source).Players[source].Hand;
        var bone = hand[0].Id;
        var slash = hand[1].Id;
        var hp = game.CreateSnapshot(actor).Players[actor].Hp;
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
            "Real Gujing places a physical Slash as Armor, the only card on the field.");
        AssertBoneViews(game, holder);
        Require(Enumerable.Range(0, game.PlayerCount).All(from => Enumerable.Range(0, game.PlayerCount)
            .All(to => from == to || game.GetCombatDistance(from, to) <= game.GetAttackRange(from))),
            "All living players are in each other's actual attack range without any other field card.");

        var attack = game.GetLegalActions(source).Single(action => action.CardId == slash && action.TargetSeats.SequenceEqual([actor]));
        Accept(game, new PlayCardCommand(source, slash, attack.TargetSeats, game.Revision, P(game)!.PromptId, attack.PlayedCardKind));
        Reach(game, prompt => prompt is { PlayerSeat: actor, Kind: DecisionKind.RespondDodge } || AtPeiqiOrPlay(prompt));
        if (P(game) is { PlayerSeat: actor, Kind: DecisionKind.RespondDodge })
        {
            Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "take-damage");
            Reach(game, AtPeiqiOrPlay);
        }
        Require(Events<DamageAppliedEvent>(game).Single() is { SourceSeat: source, TargetSeat: actor, Amount: 1 } &&
            game.CreateSnapshot(actor).Players[actor].Hp == hp - 1,
            "The original real Slash damages stock Du Kui once.");
        Require(P(game) is { PlayerSeat: actor, SkillPrompt.SkillId: Peiqi } prompt &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate"),
            "Damage offers stock Peiqi when the sole field card is an Armor bone printed as Slash.");

        Answer(game, choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");
        Reach(game, prompt => prompt is { PlayerSeat: actor, SkillPrompt.SkillId: Peiqi } && prompt.Choices.Any(IsField));
        var producer = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Peiqi);
        var damage = game.ResolutionStack.OfType<DamageTriggerWindowFrame>().Single(frame => frame.Id == producer.DuKui!.ParentId);
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.CardId == slash && frame.CardKind == CardKind.Slash);
        Require(damage is { SourceSeat: source, TargetSeat: actor, TriggerWindow: SkillProgramTriggerWindow.AfterDamageApplied } &&
            producer.DuKui is { Stage: DuKuiStage.MoveChoice, Moves: 0 } &&
            Events<DuKuiStartedEvent>(game).Single() is { FrameId: var started, ParentId: var parent } &&
            started == producer.Id && parent == damage.Id,
            "The initial Peiqi movement menu belongs to the exact native damage window.");
        var firstChoice = FieldChoice(game, recipient);
        game = Cold(game, registry);
        Require(FieldChoice(game, recipient) == firstChoice, "Cold replay restores the initial masked movement choice.");
        Answer(game, choice => choice.Id == firstChoice);
        Reach(game, prompt => prompt is { PlayerSeat: actor, SkillPrompt.SkillId: Peiqi } &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("verb") == "finish"));

        var first = game.CardMovements.Single(move => move.Reason.Value == MovementReason);
        Require(first.CardId == bone && first.From == CardLocation.Equipment(holder) && first.To == CardLocation.Equipment(recipient) &&
            Events<DuKuiFieldMovedEvent>(game).Single() == new DuKuiFieldMovedEvent(producer.Id, 1, bone, first.From, first.To, first.Sequence),
            "Peiqi records the exact first physical bone delivery from one Armor slot to another.");
        AssertBoneViews(game, recipient);
        var secondChoice = FieldChoice(game, holder);
        game = Cold(game, registry);
        Require(FieldChoice(game, holder) == secondChoice &&
            game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == producer.Id).DuKui is
                { Stage: DuKuiStage.MoveChoice, Moves: 1 } receipt && receipt.MovementSequence == first.Sequence && receipt.To == first.To &&
            !Events<CardUseFinishedEvent>(game).Any(fact => fact.ResolutionId == use.Id),
            "The actual first delivery owns the cold repeat menu while the original Slash is still resolving.");
        Answer(game, choice => choice.Id == secondChoice);
        Settle(game);

        var deliveries = game.CardMovements.Where(move => move.Reason.Value == MovementReason).ToArray();
        Require(deliveries.Length == 2 && deliveries[0] == first && deliveries[1].CardId == bone &&
            deliveries[1].From == first.To && deliveries[1].To == first.From &&
            Events<DuKuiFieldMovedEvent>(game).Last() == new DuKuiFieldMovedEvent(producer.Id, 2, bone, first.To, first.From, deliveries[1].Sequence),
            "The second accepted choice moves the same physical bone back exactly once.");
        Require(Events<ProgramBindingResolvedEvent>(game).Count(fact => fact.FrameId == producer.Id && fact.SkillId == Peiqi &&
                fact.BindingId == "move-and-check-all-ranges" && fact.Activated && fact.Completed) == 1 &&
            Events<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == use.Id && fact.CardId == slash) == 1 &&
            Events<DamageAppliedEvent>(game).Count() == 1,
            "The same Peiqi binding and original Slash each complete once, returning to the original Play.");
        AssertBoneViews(Cold(game, registry), holder);

        static bool AtPeiqiOrPlay(PendingDecision prompt) => prompt is { PlayerSeat: actor, SkillPrompt.SkillId: Peiqi } or
            { PlayerSeat: source, Kind: DecisionKind.PlayCard };

        ChoiceId FieldChoice(GameEngine state, int destination)
        {
            var choices = P(state)!.Choices.Where(IsField).ToArray();
            Require(choices.Length > 0 && choices.All(choice => choice.Cards.SequenceEqual([bone]) &&
                choice.Label.Contains("骨", StringComparison.Ordinal) && !choice.Label.Contains("杀", StringComparison.Ordinal)) &&
                Enumerable.Range(0, state.PlayerCount).All(seat => state.CreateSnapshot(seat).PendingDecision?.Choices
                    .Where(IsField).All(choice => !choice.Label.Contains("杀", StringComparison.Ordinal)) != false),
                "Every visible Peiqi field choice refers to the physical bone and conceals its printed Slash name.");
            return choices.Single(choice => choice.Targets.SequenceEqual([destination])).Id;
        }

        void AssertBoneViews(GameEngine state, int seat)
        {
            var known = state.CreateSnapshot(source).Players[seat].Equipment.Single();
            Require(known.Id == bone && known is { Kind: CardKind.Slash, Suit: Suit.Club, IsBone: true } &&
                Enumerable.Range(1, state.PlayerCount - 1).All(viewer =>
                    state.CreateSnapshot(viewer).Players[seat].Equipment.Single() is
                        { Id: var id, Kind: CardSnapshot.UndisclosedKind, IsBone: true, OccupiedEquipmentSlot: EquipmentSlot.Armor } && id == bone),
                "The original Gujing owner knows the card face while all other seats see only the represented Armor bone.");
        }
    }

    private static bool IsField(PromptChoice choice) => choice.Parameters.GetValueOrDefault("verb") == "field";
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
        public PackageManifest Manifest { get; } = new("fixture-peiqi-bone", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(new RangeBuilder(builder), "happy:shen-wei-yan", DuKui);
            var catalog = SkillProgramCatalog.Load($$"""
                {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[{"id":"{{Range}}","revision":1,
                 "modifiers":[{"id":"mutual-ranges","query":"attackRange","operation":"add","value":4,"priority":0}]}]}
                """, $$"""
                {"schemaVersion":{{SkillProgramCatalog.PresentationSchemaVersion}},"skills":{
                 "{{Range}}":{"name":"配器场景距离","description":"所有场景角色的攻击范围增加四。"} } }
                """);
            builder.AddSkill(new(Range, "配器场景距离", "所有场景角色的攻击范围增加四。")
                { Program = catalog.Programs[Range], ProgramPresentation = catalog.Presentations[Range] });
            builder.AddGeneral(new(BoneOwner, "骨径场景", "", Gujing, "shu", 4, [Range]));
            builder.AddGeneral(new(Holder, "骨钉持有人", "", "standard:none", "qun", 4, [Range]));
            builder.AddGeneral(new(Recipient, "配器移动目标", "", "standard:none", "qun", 4, [Range]));
            builder.AddDeck(new(Deck, "配器骨钉测试牌堆", 2, 0, []) { PhysicalCards = Enumerable.Range(0, 32)
                .Select(index => new ContentDeckPhysicalCard("standard:slash", Suit.Club, index % 13 + 1)).ToArray() });
            builder.AddMode(new(Mode, "配器骨钉场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class RangeBuilder(IContentRegistryBuilder inner) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => inner.AddGeneral(general.Id == DuKui
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Range] } : general);
        public void AddSkill(ContentSkillDefinition skill) => inner.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => inner.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => inner.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => inner.AddMode(mode);
    }
}
