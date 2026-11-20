using System.Reflection;
using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlLiuQiWenjiDeliveryChecks
{
    private const string LiuQi = "ol:liu-qi", Wenji = "ol:wenji", WeiYan = "happy:shen-wei-yan", Gujing = "happy:gujing";
    private const string Watch = "fixture:wenji-redirect-observer", Gift = "skill-program.wenji.gift";
    private const string Mode = "identity:wenji-delivery", Deck = "fixture:wenji-delivery-deck";
    private const int BoneOwner = 0, Owner = 1, Donor = 2;
    private static readonly string[] Generals = ["fixture:wenji-bone-owner", LiuQi, "fixture:wenji-donor", "fixture:wenji-peer"];

    internal static void WenjiArmsSameNameOnlyAfterActualDeliveryCold()
    {
        var stock = Enumerable.Range(0, 24).Select(index => new ContentDeckPhysicalCard("standard:crossbow", Suit.Club, index % 13 + 1)).ToArray();
        var probe = Start(ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock)));
        var bone = View(probe, BoneOwner).Hand[0].Id;
        var slash = View(probe, Owner).Hand[0].Id;
        var weapon = View(probe, Donor).Hand[0].Id;
        var paymentSlash = View(probe, Donor).Hand[1].Id;
        var dodge = View(probe, Donor).Hand[2].Id;
        stock[slash - 1] = new("standard:slash", Suit.Spade, 7);
        stock[paymentSlash - 1] = new("standard:slash", Suit.Spade, 8);
        stock[dodge - 1] = new("standard:dodge", Suit.Heart, 2);
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = Start(registry);
        Require(Has(game, BoneOwner, bone, CardKind.Crossbow) && Has(game, Donor, weapon, CardKind.Crossbow) &&
            Has(game, Owner, slash, CardKind.Slash) && Has(game, Donor, paymentSlash, CardKind.Slash) && Has(game, Donor, dodge, CardKind.Dodge),
            "The fixed opening has separate real source, attack, gift and response entities.");
        var control = Cold(game, registry);

        Accept(game, new UseProgramSkillCommand(BoneOwner, Gujing, "bone-path", [], [Owner], game.Revision, P(game)!.PromptId));
        BoneChoice(game, $"card:{bone}");
        BoneChoice(game, "slot:Weapon");
        BoneChoice(game, $"abolish:{bone}");
        BoneChoice(game, "finish");
        Settle(game);
        var issue = Facts<HappyWeiYanGujingIssuedEvent>(game).Single();
        Require(Facts<HappyWeiYanGujingAbolishedEvent>(game).Single() is { Holder: Owner, Slot: EquipmentSlot.Weapon } removed &&
            removed.FrameId == issue.FrameId && View(game, Owner).EquipmentSlotCapacities?[EquipmentSlot.Weapon] == 0 &&
            game.CardMovements.Any(move => move.CardId == bone && move.Sequence == removed.After &&
                move.From == CardLocation.Equipment(Owner) && move.To == CardLocation.DiscardPile),
            "Real Gujing pays the bone and abolishes Liu Qi's exact weapon slot before his own actual Play.");

        var redirectedFrame = ReachGift(game, weapon);
        game = Cold(game, registry);
        AnswerGift(game, weapon);
        Reach(game, prompt => prompt.PlayerSeat == BoneOwner && prompt.SkillPrompt?.SkillId == Watch || IsOwnerPlay(prompt));
        var move = FactsForGift(game, weapon).Single();
        var window = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().SingleOrDefault(frame => frame.Batch.Id == move.BatchId);
        Require(P(game) is { PlayerSeat: BoneOwner, SkillPrompt.SkillId: Watch } && window?.Batch.ParentFrameId == redirectedFrame &&
            move.From == CardLocation.Hand(Donor) && move.To == CardLocation.Hand(BoneOwner) &&
            move.HappyWeiYanGainDestination is { Slot: EquipmentSlot.Weapon, RecipientSlotCapacity: 0 } plan &&
            plan.IssueFrameId == issue.FrameId && plan.RequestedTo == CardLocation.Hand(Owner) && plan.ActualTo == move.To &&
            Has(game, BoneOwner, weapon, CardKind.Crossbow) && !Has(game, Owner, weapon, CardKind.Crossbow) && !Has(game, Donor, weapon, CardKind.Crossbow),
            "The exact proposed Wenji weapon moves to the third seat and its real gain child still belongs to the original Wenji frame.");
        game = Cold(game, registry);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        Reach(game, IsOwnerPlay);
        Require(Facts<WenjiGiftPaidEvent>(game).All(fact => fact.FrameId != redirectedFrame) &&
            Facts<NativeCardsGivenEvent>(game).All(fact => fact.ProducerId != redirectedFrame || fact.Recipient != Owner) &&
            WenjiRelations(game, redirectedFrame).Length == 0 &&
            Facts<ProgramBindingResolvedEvent>(game).Count(fact => fact.FrameId == redirectedFrame && fact.Completed) == 1,
            "The redirected branch completes once without a paid receipt or unpaid same-name response restriction for Liu Qi.");
        ResolveSameNameSlash(game, slash, dodge, shouldForbid: false);

        var paidFrame = ReachGift(control, paymentSlash);
        control = Cold(control, registry);
        AnswerGift(control, paymentSlash);
        Reach(control, IsOwnerPlay);
        var paidMove = FactsForGift(control, paymentSlash).Single();
        Require(paidMove.From == CardLocation.Hand(Donor) && paidMove.To == CardLocation.Hand(Owner) &&
            Facts<WenjiGiftPaidEvent>(control).Single() is { Name: CardKind.Slash, RecipientSeat: Donor } receipt &&
            receipt.FrameId == paidFrame && receipt.CardId == paymentSlash && receipt.After == paidMove.Sequence &&
            WenjiRelations(control, paidFrame).Single().Spec.Match is { Kind: ResponseRelationMatchKind.ExactCardName, ExactNameKind: CardKind.Slash },
            "The successful official branch pays with a distinct physical Slash and arms that exact name for its actual receiver.");
        ResolveSameNameSlash(control, slash, dodge, shouldForbid: true);
    }

    private static long ReachGift(GameEngine game, int cardId)
    {
        Accept(game, new EndPlayPhaseCommand(BoneOwner, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Wenji } &&
            prompt.Choices.Any(choice => Action(choice) == "activate"));
        Answer(game, choice => Action(choice) == "activate");
        Reach(game, prompt => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Wenji } &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("step") == "recipient" && choice.Targets.SequenceEqual([Donor])));
        Answer(game, choice => choice.Parameters.GetValueOrDefault("step") == "recipient" && choice.Targets.SequenceEqual([Donor]));
        Reach(game, prompt => prompt is { PlayerSeat: Donor, SkillPrompt.SkillId: Wenji } &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("step") == "gift" && choice.Cards.SequenceEqual([cardId])));
        return game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Wenji).Id;
    }

    private static void AnswerGift(GameEngine game, int id) => Answer(game,
        choice => Action(choice) == "wenji" && choice.Parameters.GetValueOrDefault("step") == "gift" && choice.Cards.SequenceEqual([id]));

    private static void ResolveSameNameSlash(GameEngine game, int slash, int dodge, bool shouldForbid)
    {
        var hp = View(game, Donor).Hp;
        var turn = game.State.TurnNumber;
        Accept(game, new PlayCardCommand(Owner, slash, [Donor], game.Revision, P(game)!.PromptId, CardKind.Slash));
        Reach(game, prompt => prompt is { PlayerSeat: Donor, Kind: DecisionKind.RespondDodge } || IsOwnerPlay(prompt));
        if (shouldForbid)
        {
            if (P(game) is { Kind: DecisionKind.RespondDodge } denied)
            {
                Require(denied.Choices.All(choice => !choice.Cards.Contains(dodge)), "Paid same-name use suppresses the actual Dodge choice.");
                Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "take-damage");
            }
        }
        else
        {
            Require(P(game) is { PlayerSeat: Donor, Kind: DecisionKind.RespondDodge } ordinary &&
                ordinary.Choices.Any(choice => choice.Parameters.GetValueOrDefault("response") == "dodge" && choice.Cards.SequenceEqual([dodge])),
                "The original opponent can still pay its real Dodge after the redirected Wenji gift.");
            Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "dodge" && choice.Cards.SequenceEqual([dodge]));
        }
        Reach(game, IsOwnerPlay);
        var use = Facts<CardUseDeclaredEvent>(game).Single(fact => fact.CardId == slash);
        Require(use.SourceSeat == Owner && use.CardKind == CardKind.Slash &&
            Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == use.ResolutionId && fact.CardId == slash) == 1 &&
            View(game, Donor).Hp == hp - (shouldForbid ? 1 : 0) && Has(game, Donor, dodge, CardKind.Dodge) == shouldForbid &&
            game.CardMovements.Count(move => move.CardId == dodge && move.From == CardLocation.Hand(Donor) && move.To == CardLocation.Processing) == (shouldForbid ? 0 : 1) &&
            game.State.CurrentSeat == Owner && game.State.TurnNumber == turn,
            "The actual original Slash and eligible physical response each settle on the proper Play cursor.");
    }

    private static void BoneChoice(GameEngine game, string value)
    {
        Reach(game, prompt => prompt is { PlayerSeat: BoneOwner, SkillPrompt.SkillId: Gujing } &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option") == value));
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == value);
    }

    private static AppliedResponseRelation[] WenjiRelations(GameEngine game, long frameId)
    {
        var capabilities = (ProgramCapabilityRegistry)typeof(GameEngine)
            .GetProperty("ProgramCapabilities", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(game)!;
        return capabilities.Get<IAppliedResponseRelationStore>().Relations.Where(rule => rule.ProducerFrameId == frameId && rule.RelationId == Wenji).ToArray();
    }

    private static bool IsOwnerPlay(PendingDecision prompt) => prompt is { PlayerSeat: Owner, Kind: DecisionKind.PlayCard };
    private static string? Action(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action");
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static bool Has(GameEngine game, int seat, int id, CardKind kind) => View(game, seat).Hand.Any(card => card.Id == id && card.Kind == kind);
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>();
    private static IEnumerable<CardMovementRecord> FactsForGift(GameEngine game, int id) => game.CardMovements.Where(move => move.CardId == id && move.Reason.Value == Gift);

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(restored.Revision == game.Revision && restored.CardMovements.SequenceEqual(game.CardMovements) &&
            restored.ResolutionStack.Select(frame => frame.Id).SequenceEqual(game.ResolutionStack.Select(frame => frame.Id)) &&
            Enumerable.Range(0, game.PlayerCount).All(seat => SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold replay preserves the original gift frame, actual card locations and private decisions.");
        return restored;
    }

    private static GameEngine Start(ContentRegistry registry)
    {
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 17, PlayerCount = 4, ModeId = Mode, HumanSeat = BoneOwner,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, prompt => prompt.Kind is DecisionKind.SelectGeneral or DecisionKind.PlayCard);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, prompt => prompt.Kind is DecisionKind.SelectGeneral or DecisionKind.PlayCard);
        }
        return game;
    }

    private sealed class Fixture(IReadOnlyList<ContentDeckPhysicalCard> stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-wenji-delivery", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, LiuQi, WeiYan);
            var rules = $$$"""
                {"skills":[{"id":"{{{Watch}}}","revision":1,"triggers":[{"id":"observe-gift","window":"cardsGained","subject":"owner","destinationZones":["hand"],
                    "movementOccurrence":"perBatch","movementReasons":["{{{Gift}}}"],"optional":false,"isSkillInvocation":false,
                    "effects":[{"op":"chooseOption","target":"owner","resultBind":"seen","options":[{"id":"continue"}]}]}]}]}
                """;
            var catalog = SkillProgramCatalog.LoadCurrent(rules, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                skills = new Dictionary<string, object>
                {
                    [Watch] = new { name = "问计交付观察", description = "实际收到问计牌后暂停。", optionLabels = new Dictionary<string, string> { ["continue"] = "继续" } }
                } }));
            builder.AddSkill(new(Watch, catalog.Presentations[Watch].Name, catalog.Presentations[Watch].Description)
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            builder.AddGeneral(new(Generals[BoneOwner], "骨径持有者", "supporter", Gujing, "wei", 5, [Watch]));
            builder.AddGeneral(new(Generals[Donor], "交牌者", "supporter", "standard:none", "wei", 5));
            builder.AddGeneral(new(Generals[3], "同桌", "supporter", "standard:none", "wei", 5));
            builder.AddDeck(new(Deck, "问计实体赠牌和响应", 3, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "问计实际交付", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 }, Deck,
                GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
