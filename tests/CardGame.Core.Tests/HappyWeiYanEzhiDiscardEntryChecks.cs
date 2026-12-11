using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class HappyWeiYanEzhiDiscardEntryChecks
{
    private const string Ezhi = "happy:ezhi", Gujing = "happy:gujing";
    private const string Watch = "fixture:ezhi-reentry", Mode = "identity:ezhi-entry", Deck = "fixture:ezhi-entry-deck";
    private const string SilverLionMode = "identity:classic-ezhi-lion-bone", WoundHolder = "wound-bone-holder";
    private const string DiscardBone = "skill-program.happy:gujing.discard";
    private const string Rediscard = "skill-program.fixture:ezhi-reentry.SelectAndMoveOwnedCard";
    private static readonly string[] Generals = ["fixture:ezhi-owner", "fixture:ezhi-holder", "fixture:ezhi-peer-a", "fixture:ezhi-peer-b"];

    internal static void GujingSilverLionBoneDoesNotHealOnDepartureCold()
    {
        const int holder = 1;
        var registry = ContentRegistry.Build(new StandardContentPackage(), new StandardActiveSkillExpansionPackage(includeJijiu: true),
            new StandardRescueSkillExpansionPackage(), new StandardClassicGeneralPackage(), new Fixture(withEzhi: false, silverLionBone: true));
        var game = Start(registry, SilverLionMode);
        var lion = game.CreateSnapshot(0).Players[0].Hand.Single(card => card.Kind == CardKind.SilverLion).Id;
        var initialHp = game.CreateSnapshot(holder).Players[holder].Hp;
        Accept(game, new UseProgramSkillCommand(0, Watch, WoundHolder, [], [holder], game.Revision, Next(game).PromptId));
        Settle(game);
        var wounded = game.CreateSnapshot(holder).Players[holder];
        Require(wounded.Hp == initialHp - 1 && wounded.Hp < wounded.MaxHp, "The original holder is genuinely wounded by a public health change.");

        Accept(game, new UseProgramSkillCommand(0, Gujing, "bone-path", [], [holder], game.Revision, P(game)!.PromptId));
        GujingChoice(game, $"card:{lion}");
        GujingChoice(game, "slot:Armor");
        GujingChoice(game, $"abolish:{lion}");
        Require(Zone(game, lion) == CardLocation.Equipment(holder) &&
            game.CreateSnapshot(0).Players[holder].Equipment.Single() is
                { IsBone: true, Kind: CardKind.SilverLion, OccupiedEquipmentSlot: EquipmentSlot.Armor } represented &&
            represented.Id == lion && Next(game).SkillPrompt?.SkillId == Gujing,
            "The physical Silver Lion occupies Armor only as Gujing's original bone before removal.");
        game = Cold(game, registry);
        GujingChoice(game, "finish");
        Settle(game);
        var departure = game.CardMovements.Single(move => move.CardId == lion && move.Reason.Value == DiscardBone);
        Require(departure.From == CardLocation.Equipment(holder) && departure.To == CardLocation.DiscardPile &&
            Facts<HappyWeiYanGujingAbolishedEvent>(game).Single() is { Holder: holder, Slot: EquipmentSlot.Armor } abolition &&
            abolition.After == departure.Sequence &&
            game.CreateSnapshot(holder).Players[holder].EquipmentSlotCapacities?.GetValueOrDefault(EquipmentSlot.Armor) == 0,
            "The selected cold bone really leaves Equipment once and its original slot is abolished.");
        Require(game.CreateSnapshot(holder).Players[holder].Hp == wounded.Hp &&
            !Facts<SilverLionRemovedRecoveryEvent>(game).Any(fact => fact.PlayerSeat == holder) &&
            !Facts<RecoveryAppliedEvent>(game).Any(fact => fact.TargetSeat == holder),
            "The former holder's missing HP stays unchanged when the represented Silver Lion leaves as a bone.");
        _ = Cold(game, registry);
    }

    internal static void GujingBoneOccupiesChosenSlotWithoutPrintedEffectsCold()
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture(withEzhi: false));
        var game = Start(content);
        var play = Next(game);
        var bone = game.CreateSnapshot(0).Players[0].Hand.Single();
        var weapon = game.CreateSnapshot(1).Players[1].Hand.Single();
        Require(play is { PlayerSeat: 0, Kind: DecisionKind.PlayCard } && bone.Kind == CardKind.QinggangSword &&
            weapon.Kind == CardKind.QinggangSword && weapon.Id != bone.Id && game.GetAttackRange(1) == 1,
            "The two participants hold distinct genuine range-two weapons before Gujing places one as a bone.");

        Accept(game, new UseProgramSkillCommand(0, Gujing, "bone-path", [], [1], game.Revision, play.PromptId));
        GujingChoice(game, "card:" + bone.Id);
        GujingChoice(game, "slot:Armor");
        Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: Gujing },
            "The native Gujing choice resumes after the bone's real placement.");
        var placement = Facts<HappyWeiYanBonePlacedEvent>(game).Single();
        Require(placement is { Holder: 1, Slot: EquipmentSlot.Armor } && game.CardMovements.Any(move =>
                move.Sequence == placement.After && move.CardId == bone.Id && move.CardKind == CardKind.QinggangSword &&
                move.From == CardLocation.Hand(0) && move.To == CardLocation.Equipment(1)),
            "The original Qinggang Sword physically enters equipment in the chosen armor slot.");

        game = Cold(game, content);
        Require(Zone(game, bone.Id) == CardLocation.Equipment(1) && game.GetAttackRange(1) == 1 &&
            game.CreateSnapshot(0).Players[1].Equipment.Single() is
                { IsBone: true, Kind: CardKind.QinggangSword, OccupiedEquipmentSlot: EquipmentSlot.Armor } sourceView && sourceView.Id == bone.Id &&
            game.CreateSnapshot(1).Players[1].Equipment.Single() is
                { IsBone: true, Kind: CardSnapshot.UndisclosedKind, OccupiedEquipmentSlot: EquipmentSlot.Armor } holderView && holderView.Id == bone.Id,
            "Cold recovery preserves the armor-slot occupation and concealed printed face, and the bone supplies no printed weapon range.");

        GujingChoice(game, "finish");
        play = Next(game);
        Require(play is { PlayerSeat: 0, Kind: DecisionKind.PlayCard }, "The original Play resumes with the bone still in place.");
        Accept(game, new EndPlayPhaseCommand(0, game.Revision, play.PromptId));
        if (Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: Watch })
            Skip(game);
        play = Next(game);
        Require(play is { PlayerSeat: 1, Kind: DecisionKind.PlayCard }, "The bone holder reaches an actual Play phase.");
        var equip = game.GetLegalActions(1).Single(action => action.Kind == LegalActionKind.Equip && action.CardId == weapon.Id);
        Accept(game, new PlayCardCommand(1, weapon.Id, equip.TargetSeats, game.Revision, play.PromptId, equip.PlayedCardKind));
        var afterEquip = Next(game);
        Require(afterEquip is { PlayerSeat: 1, Kind: DecisionKind.PlayCard },
            "Native equipment returns to the holder's Play phase. Actual prompt " + JsonSerializer.Serialize(afterEquip));

        var changed = Facts<EquipmentChangedEvent>(game).SingleOrDefault(e => e.CardId == weapon.Id);
        var movements = game.CardMovements.Where(move => move.CardId == weapon.Id || move.CardId == bone.Id).ToArray();
        Require(changed is { PlayerSeat: 1, Slot: EquipmentSlot.Weapon, ReplacedCardId: null } &&
            movements.Count(move => move.CardId == weapon.Id && move.From == CardLocation.Hand(1) &&
                move.To == CardLocation.Processing && move.Reason == CardMoveReasons.EquipmentUse) == 1 &&
            movements.Count(move => move.CardId == weapon.Id && move.From == CardLocation.Processing &&
                move.To == CardLocation.Equipment(1) && move.Reason == CardMoveReasons.EquipmentEnter) == 1,
            "The holder pays and installs the genuine weapon in the free weapon slot. Actual " + JsonSerializer.Serialize(new { changed, movements }));
        Require(Zone(game, weapon.Id) == CardLocation.Equipment(1) && Zone(game, bone.Id) == CardLocation.Equipment(1) &&
            !movements.Any(move => move.CardId == bone.Id && move.Sequence > placement.After),
            "The original armor-slot bone remains equipped alongside the ordinary weapon. Actual moves " + JsonSerializer.Serialize(movements));
        var range = game.GetAttackRange(1);
        Require(range == 2, "The ordinary weapon supplies range two. Actual range " + range +
            " and equipment " + JsonSerializer.Serialize(game.CreateSnapshot(0).Players[1].Equipment));
    }

    internal static void EzhiUsesOnlyTheOriginalDiscardedBoneCold()
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = Start(content);
        var play = Next(game);
        var bone = game.CreateSnapshot(0).Players[0].Hand.Single().Id;
        Require(play is { PlayerSeat: 0, Kind: DecisionKind.PlayCard } && game.CreateSnapshot(0) is { DrawPileCount: 0, DiscardPileCount: 0 },
            "The actual Gujing owner has an original physical card to place and the four opening hands exhaust the draw pile.");
        Accept(game, new UseProgramSkillCommand(0, Gujing, "bone-path", [], [1], game.Revision, play.PromptId));
        GujingChoice(game, "card:" + bone);
        GujingChoice(game, "slot:Weapon");
        Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: Gujing } &&
            game.CreateSnapshot(0).Players[1].Equipment.Any(card => card.Id == bone) && game.GetAttackRange(1) == 1,
            "The Qinggang Sword occupies a weapon slot as a bone without granting its printed range of two.");
        GujingChoice(game, "abolish:" + bone);
        GujingChoice(game, "finish");

        var placed = game.CardMovements.Single(move => move.CardId == bone && move.From == CardLocation.Hand(0) && move.To == CardLocation.Equipment(1));
        var discarded = game.CardMovements.Single(move => move.CardId == bone && move.Reason.Value == DiscardBone);
        play = Next(game);
        Require(play is { PlayerSeat: 0, Kind: DecisionKind.PlayCard } && placed.CardKind == CardKind.QinggangSword &&
            discarded.From == placed.To && discarded.To == CardLocation.DiscardPile && discarded.Sequence > placed.Sequence &&
            Zone(game, bone) == CardLocation.DiscardPile &&
            Facts<HappyWeiYanBonePlacedEvent>(game).Single() is { Holder: 1, Slot: EquipmentSlot.Weapon } placement && placement.After == placed.Sequence &&
            Facts<HappyWeiYanGujingAbolishedEvent>(game).Single() is { Holder: 1, Slot: EquipmentSlot.Weapon } abolition && abolition.After == discarded.Sequence,
            "The real limited skill first places the weapon as a bone and physically discards it before abolishing the other player's slot.");
        Accept(game, new EndPlayPhaseCommand(0, game.Revision, play.PromptId));
        var earlier = Next(game);
        var ended = game.ResolutionStack.OfType<DeferredTurnEndFrame>().Single();
        Require(earlier is { PlayerSeat: 0, SkillPrompt.SkillId: Watch } && ended.TurnNumber == discarded.TurnNumber &&
            Facts<TurnEndedEvent>(game).Any(fact => fact.ActorSeat == 0 && fact.TurnNumber == ended.TurnNumber),
            "The earlier public choice is in the actual end of the same turn that discarded the bone.");

        var control = Cold(game, content);
        Skip(control);
        var offered = Next(control);
        Require(offered is { PlayerSeat: 0, SkillPrompt.SkillId: Ezhi } && offered.Choices.Any(choice => Uses(choice, bone)) &&
            control.ResolutionStack.OfType<DeferredTurnEndFrame>().Single().Id == ended.Id,
            "The untouched original discarded bone is offered for a genuine equipment use at the original actual turn end.");
        Answer(control, choice => Uses(choice, bone));
        Require(Next(control) is { PlayerSeat: 1, Kind: DecisionKind.PlayCard } &&
            Facts<HappyWeiYanBoneUseIssuedEvent>(control).Single() is { Ordinal: 0 } issue && issue.CardId == bone && issue.DiscardSequence == discarded.Sequence &&
            Facts<HappyWeiYanBoneUseReturnedEvent>(control).Single().UseId == issue.UseId &&
            Facts<CardUseFinishedEvent>(control).Single(fact => fact.ResolutionId == issue.UseId) is { CardKind: CardKind.QinggangSword } use && use.CardId == bone &&
            Zone(control, bone) == CardLocation.Equipment(0) && control.GetAttackRange(0) == 2,
            "Ezhi uses and equips the same sword once, now granting its printed range of two.");

        Activate(game);
        var rethrow = Next(game);
        var pickup = game.CardMovements.Where(move => move.CardId == bone && move.Sequence > discarded.Sequence).ToArray();
        Require(rethrow is { PlayerSeat: 0, SkillPrompt.SkillId: Watch } && rethrow.Choices.Any(choice => choice.Cards.SequenceEqual([bone])) &&
            game.ResolutionStack.OfType<DeferredTurnEndFrame>().Single().Id == ended.Id &&
            pickup is [var reshuffled, var drawn] && reshuffled.Reason == CardMoveReasons.Reshuffle &&
            reshuffled.From == CardLocation.DiscardPile && reshuffled.To == CardLocation.DrawPile && drawn.From == CardLocation.DrawPile && drawn.To == CardLocation.Hand(0),
            "The earlier actual turn-end effect physically shuffles and draws the bone before asking for a real hand discard.");
        game = Cold(game, content);
        Answer(game, choice => choice.Cards.SequenceEqual([bone]));
        var fresh = game.CardMovements.Last(move => move.CardId == bone && move.To == CardLocation.DiscardPile);
        Require(fresh.From == CardLocation.Hand(0) && fresh.Sequence > pickup[^1].Sequence && fresh.TurnNumber == discarded.TurnNumber &&
            fresh.BatchId != discarded.BatchId && fresh.Reason.Value == Rediscard && Zone(game, bone) == CardLocation.DiscardPile,
            "The same physical weapon now has a separate, current ordinary hand discard entry in the original turn.");

        var next = Next(game);
        if (next is { PlayerSeat: 0, SkillPrompt.SkillId: Ezhi } && next.Choices.Any(choice => Uses(choice, bone)))
            Answer(game, choice => Uses(choice, bone));
        Require(Next(game) is { PlayerSeat: 1, Kind: DecisionKind.PlayCard } && next.SkillPrompt?.SkillId != Ezhi &&
            !Facts<HappyWeiYanBoneUseIssuedEvent>(game).Any() && Zone(game, bone) == CardLocation.DiscardPile,
            "The original discarded-bone permission cannot use the same weapon from its later ordinary hand discard.");
    }

    private static bool Uses(PromptChoice choice, int bone) =>
        choice.Parameters.GetValueOrDefault("option")?.StartsWith("use:", StringComparison.Ordinal) == true && choice.Cards.SequenceEqual([bone]);

    private static void GujingChoice(GameEngine game, string option)
    {
        var prompt = Next(game);
        Require(prompt is { PlayerSeat: 0, SkillPrompt.SkillId: Gujing } && prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option") == option),
            $"The actual Gujing choice is offered for {option}.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option);
    }

    private static GameEngine Start(ContentRegistry content, string mode = Mode)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 17, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        return game;
    }

    private static CardLocation Zone(GameEngine game, int id) => game.CreateCardZoneDiagnostics().Single(fact => fact.CardId == id).Location;
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>();
    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) &&
            JsonSerializer.Serialize(restored.ResolutionStack) == JsonSerializer.Serialize(game.ResolutionStack) &&
            Enumerable.Range(0, game.PlayerCount).All(seat => SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold restoration preserves the original actual turn end, movement entries and every seat's prompt.");
        return restored;
    }

    private sealed class Fixture(bool withEzhi = true, bool silverLionBone = false) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-happy-wei-yan-ezhi-entry", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            if (!silverLionBone)
                CharacterFixtureContent.Register(builder, "happy:shen-wei-yan");
            var wound = silverLionBone ? $$"""
                ,"activations":[{"id":"{{WoundHolder}}","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving","usesPerTurn":1,
                  "effects":[{"op":"loseHp","target":"selectedTarget","amount":1}]}]
                """ : "";
            var rules = $$"""
                {"skills":[{"id":"{{Watch}}","revision":1{{wound}},"triggers":[{"id":"draw-and-discard","window":"afterTurnEnded",
                  "subject":"owner","priority":1000,"optional":true,"effects":[
                  {"op":"draw","target":"owner","amount":1,"awaitMovementTriggers":true},
                  {"op":"selectAndMoveOwnedCard","target":"owner","chooserRef":{"kind":"owner"},"cardOwnerRef":{"kind":"owner"},
                   "zones":["hand"],"count":1,"destination":"discardPile","awaitMovementTriggers":true}]}]}]}
                """;
            var presentation = JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                skills = new Dictionary<string, object> { [Watch] = new { name = "摸牌后弃置", description = "实际回合结束时，可以摸一张牌并弃置一张手牌。" } } });
            var catalog = SkillProgramCatalog.LoadCurrent(rules, presentation);
            builder.AddSkill(new(Watch, catalog.Presentations[Watch].Name, catalog.Presentations[Watch].Description)
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            // Ezhi's compulsory discard would remove the bone before ordinary equipment placement.
            builder.AddGeneral(new(Generals[0], withEzhi ? "恶峙与骨径" : "骨径", "supporter", withEzhi ? Ezhi : Gujing,
                "shu", 6, withEzhi ? [Gujing, Watch] : [Watch]));
            foreach (var general in Generals.Skip(1))
                builder.AddGeneral(new(general, "同桌", "supporter", "standard:none", "wei", 5));
            var card = silverLionBone ? "classic:silver-lion" : "standard:qinggang_sword";
            builder.AddDeck(new(Deck, silverLionBone ? "四张真实白银狮子" : "四张真实青釭剑", InitialHandSize: 1, DrawPerTurn: 0, [])
            {
                PhysicalCards = Enumerable.Range(2, 4).Select(rank => new ContentDeckPhysicalCard(card, Suit.Club, rank)).ToArray()
            });
            builder.AddMode(new(silverLionBone ? SilverLionMode : Mode, "欢乐恶峙原弃骨", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
