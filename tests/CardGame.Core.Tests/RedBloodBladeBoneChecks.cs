using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class RedBloodBladeBoneChecks
{
    private const string Gujing = "happy:gujing", Shenyu = "ol:shenyu", HuangZhong = "ol:shen-huang-zhong";
    private const string Huaren = "ol:huaren";
    private const string BoneOwner = "fixture:blade-bone-gujing", Holder = "fixture:blade-bone-holder", Peer = "fixture:blade-bone-peer";
    private const string Range = "fixture:blade-bone-range", Spear = "classic:zhangba-serpent-spear";
    private const string Mode = "identity:classic-blade-bone", Deck = "fixture:blade-bone-deck";
    private const int SourceSeat = 0, HolderSeat = 1, HuangSeat = 2;
    private static readonly string[] Generals = [BoneOwner, Holder, HuangZhong, Peer];

    public static void ShenyuCopiesEffectiveWeaponOnlyWhenReplacingCold()
    {
        var stock = PeachStock();
        var opening = Start(Registry(stock));
        var sourceCard = Hand(opening, SourceSeat)[0].Id;
        var dodge = Hand(opening, HolderSeat)[0].Id;
        var equippedCard = Hand(opening, HolderSeat)[1].Id;
        stock[dodge - 1] = new("standard:dodge", Suit.Club, 2);
        Exercise(ReplaceMaterial(stock, sourceCard), sourceCard, isBone: true);
        Exercise(ReplaceMaterial(stock, equippedCard), equippedCard, isBone: false);

        void Exercise(ContentDeckPhysicalCard[] cards, int replaced, bool isBone)
        {
            var registry = Registry(cards);
            var game = Start(registry);
            if (isBone)
                PlaceSpearBone(game, replaced);
            EndPlay(game, SourceSeat);
            Reach(game, prompt => prompt is { PlayerSeat: HolderSeat, Kind: DecisionKind.PlayCard });
            if (!isBone)
            {
                var equip = game.GetLegalActions(HolderSeat).Single(action => action.CardId == replaced && action.Kind == LegalActionKind.Equip);
                Accept(game, new PlayCardCommand(HolderSeat, replaced, equip.TargetSeats, game.Revision, P(game)!.PromptId, equip.PlayedCardKind));
                Reach(game, prompt => prompt is { PlayerSeat: HolderSeat, Kind: DecisionKind.PlayCard });
            }
            Require(game.GetLegalActions(HolderSeat).Any(IsSpear) == !isBone,
                "Before replacement, genuine Zhangba offers its native two-card Slash while the represented bone has no printed effect.");

            EndPlay(game, HolderSeat);
            Reach(game, AtHuangOpening);
            if (P(game)?.SkillPrompt?.SkillId == Huaren)
            {
                Skip(game);
                Reach(game, prompt => prompt is { PlayerSeat: HuangSeat, SkillPrompt.SkillId: Shenyu });
            }
            Activate(game);
            Reach(game, prompt => prompt.PlayerSeat == HuangSeat && prompt.Choices.Any(choice => choice.Targets.SequenceEqual([HolderSeat])));
            Answer(game, choice => choice.Targets.SequenceEqual([HolderSeat]));
            Reach(game, prompt => prompt is { PlayerSeat: HolderSeat, Kind: DecisionKind.RespondDodge });
            var use = Facts<CardUseDeclaredEvent>(game).Single(fact => fact.CardKind == CardKind.Slash);
            var shenyu = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Shenyu);
            Require(use.SourceSeat == HuangSeat && game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == use.ResolutionId)
                .TargetSeats.SequenceEqual([HolderSeat]), "Stock Shenyu owns one actual virtual Slash against the original weapon holder.");
            game = Cold(game, registry);
            Answer(game, choice => choice.Cards.SequenceEqual([dodge]));
            Reach(game, prompt => prompt is { PlayerSeat: HuangSeat, Kind: DecisionKind.PlayCard });

            var arrival = game.CardMovements.Single(move => move.CardKind == CardKind.RedBloodBlade && move.To == CardLocation.Equipment(HolderSeat));
            var departure = game.CardMovements.Single(move => move.CardId == replaced && move.Reason == CardMoveReasons.EquipmentReplace);
            Require(departure.From == CardLocation.Equipment(HolderSeat) && departure.To == CardLocation.DiscardPile &&
                departure.Sequence < arrival.Sequence && arrival.Reason == CardMoveReasons.EquipmentEnter &&
                game.CreateSnapshot(HolderSeat).Players[HolderSeat].Equipment is [{ Id: var blade, Kind: CardKind.RedBloodBlade }] && blade == arrival.CardId &&
                Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == use.ResolutionId) == 1 &&
                Facts<ProgramBindingResolvedEvent>(game).Count(fact => fact.FrameId == shenyu.Id && fact.Completed) == 1 &&
                !Facts<DamageAppliedEvent>(game).Any(),
                "The cold Dodge returns once, then Shenyu installs the same actual Red Blood Blade over the original occupied Weapon slot.");

            foreach (var seat in new[] { HuangSeat, 3, SourceSeat })
            {
                Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard } && prompt.PlayerSeat == seat);
                EndPlay(game, seat);
            }
            Reach(game, prompt => prompt is { PlayerSeat: HolderSeat, Kind: DecisionKind.PlayCard });
            game = Cold(game, registry);
            var materials = Hand(game, HolderSeat).Take(2).Select(card => card.Id).ToArray();
            Require(materials.Length == 2 && game.GetCombatDistance(HolderSeat, HuangSeat) <= game.GetAttackRange(HolderSeat),
                "The blade holder's next actual Play still has two physical materials and a reachable Slash target.");
            var copied = game.GetLegalActions(HolderSeat).SingleOrDefault(IsSpear);
            Require((copied is not null) == !isBone,
                "A Red Blood Blade copies Zhangba from a real equipped weapon only, even when the replaced Weapon bone has the same printed kind.");
            var command = new UseEquipmentEffectCommand(HolderSeat, CardKind.ZhangbaSerpentSpear, materials, [HuangSeat], game.Revision, P(game)!.PromptId);
            if (isBone)
            {
                var before = SnapshotJson.Serialize(game.CreateSnapshot(HolderSeat));
                var accepted = game.AcceptedCommands.Count;
                var movements = game.CardMovements.Count;
                var rejected = game.Submit(command);
                Require(!rejected.Accepted && rejected.Error?.Code == CommandErrorCode.IllegalAction &&
                    game.AcceptedCommands.Count == accepted && game.CardMovements.Count == movements &&
                    SnapshotJson.Serialize(game.CreateSnapshot(HolderSeat)) == before,
                    "A forced copied spear activation is rejected without changing either hand material or the pending Play.");
            }
            else
            {
                Accept(game, command);
                Require(Facts<CardUseDeclaredEvent>(game).Count(fact => fact.SourceSeat == HolderSeat && fact.CardKind == CardKind.Slash) == 1,
                    "A real copied Zhangba effect successfully declares a native Slash with the two original hand materials.");
            }
        }
    }

    public static void HuarenInheritsOnlyActualWeaponsCold()
    {
        var stock = PeachStock();
        var opening = Start(Registry(stock));
        var bone = Hand(opening, SourceSeat)[0].Id;
        var weapon = Hand(opening, SourceSeat)[1].Id;
        var handWeapon = Hand(opening, HuangSeat)[0].Id;
        stock = ReplaceMaterial(stock, bone);

        var boneOnlyRegistry = Registry(stock);
        var boneOnly = Start(boneOnlyRegistry);
        PlaceSpearBone(boneOnly, bone);
        AdvanceToHuang(boneOnly);
        Require(P(boneOnly) is { SkillPrompt.SkillId: Shenyu } &&
            !boneOnly.ResolutionStack.OfType<ProgramSkillFrame>().Any(frame => frame.SkillId == Huaren) &&
            boneOnly.CreateCardZoneDiagnostics().Single(card => card.CardId == bone).Location == CardLocation.Equipment(HolderSeat),
            "Preparation offers no stock Huaren when its only apparent weapon is a printed spear occupying a slot as a bone.");
        _ = Cold(boneOnly, boneOnlyRegistry);

        var mixed = ReplaceMaterial(stock, weapon);
        mixed[handWeapon - 1] = new("standard:crossbow", Suit.Club, 1);
        var registry = Registry(mixed);
        var game = Start(registry);
        PlaceSpearBone(game, bone);
        var equip = game.GetLegalActions(SourceSeat).Single(action => action.CardId == weapon && action.Kind == LegalActionKind.Equip);
        Accept(game, new PlayCardCommand(SourceSeat, weapon, equip.TargetSeats, game.Revision, P(game)!.PromptId, equip.PlayedCardKind));
        Settle(game);
        AdvanceToHuang(game);
        Require(P(game) is { SkillPrompt.SkillId: Huaren }, "Actual preparation offers Huaren with the real field and hand weapons present.");
        Activate(game);
        Reach(game, prompt => prompt is { PlayerSeat: HuangSeat, SkillPrompt.SkillId: Huaren } &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "advanced-lifecycle"));
        var frame = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(item => item.SkillId == Huaren);
        Require(P(game)!.Choices.SelectMany(choice => choice.Cards).ToHashSet().SetEquals([weapon, handWeapon]) &&
            P(game)!.Choices.Count == 2, "The original weapon menu offers the two genuine printed weapons and excludes the identically printed bone.");

        game = Cold(game, registry);
        var before = Enumerable.Range(0, game.PlayerCount).Select(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat))).ToArray();
        var commands = game.AcceptedCommands.Count;
        var movements = game.CardMovements.ToArray();
        var forced = game.Submit(new AnswerPromptCommand(HuangSeat, P(game)!.PromptId,
            new ChoiceId($"advanced.{frame.Id}.select.{bone}"), game.Revision));
        Require(!forced.Accepted && forced.Error?.Code == CommandErrorCode.InvalidChoice && game.AcceptedCommands.Count == commands &&
            game.CardMovements.SequenceEqual(movements) && Enumerable.Range(0, game.PlayerCount)
                .Select(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat))).SequenceEqual(before),
            "Forcing the concealed bone leaves the original cold Huaren prompt, command journal and card movements unchanged.");

        var handBefore = Hand(game, HuangSeat).Count;
        Answer(game, choice => choice.Cards.SequenceEqual([weapon]));
        Reach(game, prompt => prompt is { PlayerSeat: HuangSeat, SkillPrompt.SkillId: Shenyu } or
            { PlayerSeat: HuangSeat, Kind: DecisionKind.PlayCard });
        if (P(game)?.SkillPrompt?.SkillId == Shenyu)
        {
            Skip(game);
            Reach(game, prompt => prompt is { PlayerSeat: HuangSeat, Kind: DecisionKind.PlayCard });
        }
        var removal = game.CardMovements.Single(move => move.CardId == weapon && move.From == CardLocation.Equipment(SourceSeat) &&
            move.To == CardLocation.OutsideGame && move.Reason.Value == "equipment.permanent-removal");
        Require(game.CardMovements.Count(move => move.Sequence > removal.Sequence && move.From == CardLocation.DrawPile &&
                move.To == CardLocation.Hand(HuangSeat) && move.Reason == CardMoveReasons.Draw) == 3 && Hand(game, HuangSeat).Count == handBefore + 3 &&
            game.CreateCardZoneDiagnostics().Single(card => card.CardId == bone).Location == CardLocation.Equipment(HolderSeat) &&
            Facts<ProgramBindingResolvedEvent>(game).Count(fact => fact.FrameId == frame.Id && fact.SkillId == Huaren &&
                fact.BindingId == "permanently-inherit-weapon" && fact.Activated && fact.Completed) == 1,
            "Huaren permanently removes the genuine field spear, draws its printed three range and leaves the bone in place.");
        game = Cold(game, registry);
        var spear = game.GetLegalActions(HuangSeat).Single(IsSpear);
        var group = spear.SelectableCardGroupTargets!.First(candidate => candidate.TargetSeat == HolderSeat);
        Require(game.CreateSnapshot(HuangSeat).Players[HuangSeat].Equipment.Count == 0 &&
            game.CreateCardZoneDiagnostics().Single(card => card.CardId == weapon).Location == CardLocation.OutsideGame,
            "The inherited spear is available in actual Play while its physical weapon is permanently outside.");
        Accept(game, new UseEquipmentEffectCommand(HuangSeat, CardKind.ZhangbaSerpentSpear, group.CardIds, [HolderSeat], game.Revision, P(game)!.PromptId));
        Require(Facts<CardUseDeclaredEvent>(game).Count(fact => fact.SourceSeat == HuangSeat && fact.CardKind == CardKind.Slash) == 1,
            "The inherited genuine Zhangba effect declares a native Slash with two real materials.");
    }

    private static void PlaceSpearBone(GameEngine game, int bone)
    {
        Require(Hand(game, SourceSeat).Any(card => card.Id == bone && card.Kind == CardKind.ZhangbaSerpentSpear),
            "The deterministic Gujing payer has the genuine printed Zhangba card.");
        Accept(game, new UseProgramSkillCommand(SourceSeat, Gujing, "bone-path", [], [HolderSeat], game.Revision, P(game)!.PromptId));
        foreach (var option in new[] { $"card:{bone}", "slot:Weapon", "finish" })
        {
            Reach(game, prompt => prompt.SkillPrompt?.SkillId == Gujing &&
                prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option") == option));
            Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option);
        }
        Settle(game);
        Require(game.CreateSnapshot(SourceSeat).Players[HolderSeat].Equipment is
                [{ Id: var boneId, IsBone: true, Kind: CardKind.ZhangbaSerpentSpear, OccupiedEquipmentSlot: EquipmentSlot.Weapon }] && boneId == bone &&
            game.CreateSnapshot(HuangSeat).Players[HolderSeat].Equipment is [{ Kind: CardSnapshot.UndisclosedKind }],
            "Stock Gujing puts the printed spear face down as the holder's sole Weapon bone.");
    }

    private static void AdvanceToHuang(GameEngine game)
    {
        EndPlay(game, SourceSeat);
        Reach(game, prompt => prompt is { PlayerSeat: HolderSeat, Kind: DecisionKind.PlayCard });
        EndPlay(game, HolderSeat);
        Reach(game, AtHuangOpening);
    }

    private static bool AtHuangOpening(PendingDecision prompt) => prompt.PlayerSeat == HuangSeat && prompt.SkillPrompt?.SkillId is Huaren or Shenyu;

    private static ContentDeckPhysicalCard[] PeachStock() => Enumerable.Range(0, 32)
        .Select(index => new ContentDeckPhysicalCard("standard:peach", Suit.Club, index % 13 + 1)).ToArray();

    private static ContentDeckPhysicalCard[] ReplaceMaterial(ContentDeckPhysicalCard[] stock, int cardId)
    {
        var cards = stock.ToArray();
        cards[cardId - 1] = new(Spear, Suit.Spade, 12);
        return cards;
    }

    private static bool IsSpear(LegalAction action) => action.Kind == LegalActionKind.UseEquipmentEffect && action.EquipmentKind == CardKind.ZhangbaSerpentSpear;
    private static IReadOnlyList<CardSnapshot> Hand(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat].Hand;
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();
    private static void EndPlay(GameEngine game, int seat) => Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(Enumerable.Range(0, game.PlayerCount).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) ==
            SnapshotJson.Serialize(restored.CreateSnapshot(seat))), "Every original seat view survives cold command replay.");
        return restored;
    }

    private static ContentRegistry Registry(ContentDeckPhysicalCard[] stock) => ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));

    private static GameEngine Start(ContentRegistry registry)
    {
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 17, PlayerCount = 4, HumanSeat = SourceSeat,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 8 }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral or DecisionKind.SelectFaction } selection)
        {
            if (selection.Kind == DecisionKind.SelectFaction)
                Answer(game, choice => choice.Parameters.GetValueOrDefault("faction-id") == "shu");
            else
                Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, _ => true);
        }
        Settle(game);
        return game;
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-blade-bone", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, "happy:shen-wei-yan", HuangZhong);
            var equipment = EquipmentCatalog.Get(CardKind.ZhangbaSerpentSpear);
            builder.AddCard(new(Spear, equipment.DisplayName, "装备牌", equipment.Description, CardKind.ZhangbaSerpentSpear));
            var catalog = SkillProgramCatalog.Load($$"""
                {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[{"id":"{{Range}}","revision":1,
                 "modifiers":[{"id":"blade-range","query":"attackRange","operation":"add","value":2,"priority":0}]}]}
                """, $$"""
                {"schemaVersion":{{SkillProgramCatalog.PresentationSchemaVersion}},"skills":{
                 "{{Range}}":{"name":"赤血刃场景距离","description":"持刀角色的攻击范围增加二。"} } }
                """);
            builder.AddSkill(new(Range, "赤血刃场景距离", "持刀角色的攻击范围增加二。")
                { Program = catalog.Programs[Range], ProgramPresentation = catalog.Presentations[Range] });
            builder.AddGeneral(new(BoneOwner, "骨径场景", "", Gujing, "shu", 4));
            builder.AddGeneral(new(Holder, "赤血刃持有人", "", Range, "qun", 4));
            builder.AddGeneral(new(Peer, "其他角色", "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "赤血刃骨钉测试牌堆", 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "赤血刃骨钉场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
