using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class MouDongChengBaojiaRedirectedGainChecks
{
    private const string WeiYan = "happy:shen-wei-yan", DongCheng = "mou:dong-cheng";
    private const string Gujing = "happy:gujing", Baojia = "mou:baojia", Wusheng = "classic:wusheng";
    private const string Watch = "fixture:baojia-redirected-gain", Claim = "skill-program.mou:baojia.claim";
    private const string Mode = "identity:baojia-redirected-gain", Deck = "fixture:baojia-redirected-gain-deck";
    private static readonly string[] Generals = [WeiYan, DongCheng, "fixture:baojia-link-target", "fixture:baojia-peer"];

    internal static void PaidProtectionDeliversOriginalArmorToGujingCold()
    {
        const int actor = 0, protector = 1, linkedSeat = 2;
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = Start(content);
        var opening = Next(game);
        Require(opening.PlayerSeat == protector && opening.Choices.Any(choice => choice.Parameters.GetValueOrDefault("branch") == "link"),
            "Dong Cheng starts with a real Baojia link choice.");
        Answer(game, choice => choice.Targets.SequenceEqual([linkedSeat]));
        Require(Facts<MouDcLinkedEvent>(game).Single() is { Source.OwnerSeat: protector, Other: linkedSeat },
            "Baojia's opening link is issued on the real skill instance.");

        Settle(game);
        var bone = game.CreateSnapshot(actor).Players[actor].Hand.First().Id;
        Accept(game, new UseProgramSkillCommand(actor, Gujing, "bone-path", [], [protector], game.Revision, P(game)!.PromptId));
        ChooseGujing(game, "card:" + bone);
        ChooseGujing(game, "slot:Armor");
        ChooseGujing(game, "abolish:" + bone);
        ChooseGujing(game, "finish");
        Settle(game);
        var issue = Facts<HappyWeiYanGujingIssuedEvent>(game).Single();
        var abolition = Facts<HappyWeiYanGujingAbolishedEvent>(game).Single();
        var before = game.CreateSnapshot(protector).Players[protector];
        Require(issue.Source.OwnerSeat == actor && abolition is { Holder: protector, Slot: EquipmentSlot.Armor } &&
            before.EquipmentSlotCapacities!.GetValueOrDefault(EquipmentSlot.Armor, 1) == 0 &&
            before.EquipmentSlotCapacities.GetValueOrDefault(EquipmentSlot.Weapon, 1) > 0 &&
            game.CardMovements.Any(move => move.CardId == bone && move.From == CardLocation.Equipment(protector) &&
                move.To == CardLocation.DiscardPile && move.Sequence == abolition.After),
            "The real paid Gujing bone abolishes Dong Cheng's Armor slot and leaves a Weapon slot available to Baojia.");

        var armor = game.CreateSnapshot(actor).Players[actor].Hand.First(card => card.Id != bone &&
            card is { Kind: CardKind.BaguaFormation, Suit: Suit.Heart });
        var slash = game.GetLegalActions(actor).Single(action => action.CardId == armor.Id && action.Kind == LegalActionKind.Slash &&
            action.TargetSeats.SequenceEqual([protector]) && action.ConversionSource?.SkillId == Wusheng);
        var play = P(game)!;
        Accept(game, new PlayCardCommand(actor, armor.Id, slash.TargetSeats, game.Revision, play.PromptId, slash.PlayedCardKind)
        {
            ConversionSource = slash.ConversionSource,
            AdditionalConversionSources = slash.AdditionalConversionSources
        });
        var offered = Next(game);
        Require(offered is { PlayerSeat: protector, SkillPrompt.SkillId: Baojia }, "Baojia is offered for the real first damage from the Wusheng Slash.");
        Activate(game);
        var slotPrompt = Next(game);
        var protection = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Baojia);
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.CardId == armor.Id);
        Require(protection.MouDongCheng is { Stage: MouDongChengStage.Slot, Occurrence: { First: true, Target: protector } occurrence } &&
            occurrence.UseId == use.Id && occurrence.CardId == armor.Id && use.Action?.EffectiveKind == CardKind.Slash &&
            slotPrompt.PlayerSeat == protector && slotPrompt.Choices.Any(IsWeaponChoice),
            "The pending slot cost is on the exact positive damage occurrence of the real armor-funded Slash.");

        game = Cold(game, content);
        Require(P(game)?.PromptId == slotPrompt.PromptId, "Cold replay keeps the original protection payment choice.");
        Answer(game, IsWeaponChoice);
        var gainPrompt = Next(game);
        Require(gainPrompt is { PlayerSeat: actor, SkillPrompt.SkillId: Watch }, "Wei Yan waits inside the real gain after Gujing redirects Baojia's payment.");

        var paid = Facts<MouDcSlotPaidEvent>(game).Single();
        var used = game.CardMovements.Single(move => move.CardId == armor.Id && move.Reason == CardMoveReasons.Use);
        var finished = game.CardMovements.Single(move => move.CardId == armor.Id && move.Reason == CardMoveReasons.UseFinished);
        var gain = game.CardMovements.Single(move => move.CardId == armor.Id && move.Reason.Value == Claim);
        var claimFrame = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.TriggerId == "claim-finished" && frame.SkillId == Baojia);
        var completedUse = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == use.Id);
        var gainWindow = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Batch.Id == gain.BatchId);
        var state = game.CreateSnapshot(protector).Players[protector];
        Require(paid is { Slot: EquipmentSlot.Weapon, Target: protector } && paid.FrameId == protection.Id && paid.UseId == use.Id &&
            Facts<ProgramDamagePreventedEvent>(game).Single(entry => entry.FrameId == paid.BeforeWindowId) is { TargetSeat: protector, Amount: 1 } &&
            state.Hp == before.Hp && state.EquipmentSlotCapacities!.GetValueOrDefault(EquipmentSlot.Weapon, 1) == 0 &&
            !Facts<DamageAppliedEvent>(game).Any(entry => entry.SourceCardUseResolutionId == use.Id),
            "Dong Cheng pays the live Weapon slot once and prevents the original positive damage before requesting the card.");
        Require(used.From == CardLocation.Hand(actor) && used.To == CardLocation.Processing &&
            finished.From == used.To && finished.To == CardLocation.DiscardPile &&
            gain.From == finished.To && gain.To == CardLocation.Hand(actor) && used.Sequence < finished.Sequence && finished.Sequence < gain.Sequence &&
            gain.HappyWeiYanGainDestination is { } replacement && replacement.RequestedTo == CardLocation.Hand(protector) &&
            replacement.ActualTo == gain.To && replacement.IssueFrameId == issue.FrameId &&
            claimFrame.MouDongCheng is { Stage: MouDongChengStage.ClaimChildren, Actual: 0 } claim && claim.UseId == use.Id &&
            gainWindow.Batch.ParentFrameId == claimFrame.Id && gainWindow.Batch.AwaitingProgramFrameId == claimFrame.Id,
            "Baojia requests the finished physical armor for Dong Cheng, while Gujing delivers it to Wei Yan on the original paid claim frame.");
        Require(completedUse.Step == ResolutionFrameStep.Completed &&
            completedUse.MouDongChengClaims is [{ Settled: true } settled] && settled.ProtectionFrameId == protection.Id &&
            completedUse.MaterialClaims is [{ Kind: NativeMaterialClaimKind.Delivery, RecipientSeat: actor } delivery] &&
            delivery.CardId == armor.Id && delivery.MovementSequence == gain.Sequence,
            "The original completed Slash owns one actual native delivery and no retirement of the armor.");
        var deliveries = completedUse.MaterialClaims.ToArray();

        game = Cold(game, content);
        Require(P(game)?.PromptId == gainPrompt.PromptId &&
            game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == use.Id).MaterialClaims.SequenceEqual(deliveries),
            "Cold replay preserves the original recipient's child and exact native delivery.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        Settle(game);
        Require(Facts<MouDcClaimSettledEvent>(game).Count(entry => entry.FrameId == claimFrame.Id && entry.UseId == use.Id && entry.Count == 1) == 1 &&
            Facts<MouDcCompletedEvent>(game).Count(entry => entry.FrameId == claimFrame.Id) == 1 &&
            Facts<CardUseFinishedEvent>(game).Count(entry => entry.ResolutionId == use.Id) == 1 &&
            game.CardMovements.Last(move => move.CardId == armor.Id) == gain &&
            game.CreateCardZoneDiagnostics().Single(card => card.CardId == armor.Id).Location == gain.To,
            "The paid claim and original Slash finish once and leave the same armor in the actual recipient's hand.");
    }

    private static bool IsWeaponChoice(PromptChoice choice) => choice.Parameters.GetValueOrDefault("slot") == nameof(EquipmentSlot.Weapon);
    private static IEnumerable<T> Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>();
    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }

    private static void ChooseGujing(GameEngine game, string option)
    {
        Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: Gujing }, $"Expected Gujing's original choice for {option}.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option);
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements), "Cold replay preserves the physical card history at the active prompt.");
        return restored;
    }

    private static GameEngine Start(ContentRegistry content)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 17, PlayerCount = 4, ModeId = Mode, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral or DecisionKind.SelectFaction } selection)
        {
            if (selection.Kind == DecisionKind.SelectFaction)
                Answer(game, choice => choice.Parameters.GetValueOrDefault("faction-id") == "shu");
            else
                Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        }
        return game;
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-mou-baojia-redirected-gain", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var catalog = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[{"id":"{{Watch}}","revision":1,"triggers":[{
                    "id":"wait-for-baojia-material","window":"cardsGained","subject":"owner","destinationZones":["hand"],
                    "movementOccurrence":"perBatch","movementReasons":["{{Claim}}"],"optional":false,"isSkillInvocation":false,
                    "effects":[{"op":"chooseOption","target":"owner","resultBind":"seen","options":[{"id":"continue"}]}]}]}]}
                """, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object> { [Watch] = new { name = "观察保驾", description = "获得保驾牌后暂停。",
                        optionLabels = new Dictionary<string, string> { ["continue"] = "继续" } } } }));
            builder.AddSkill(new(Watch, catalog.Presentations[Watch].Name, catalog.Presentations[Watch].Description)
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            CharacterFixtureContent.Register(new WeiYanBuilder(builder), WeiYan, DongCheng, "classic:guan-yu");
            foreach (var peer in Generals.Skip(2))
                builder.AddGeneral(new(peer, "同桌", "supporter", "standard:none", "wei", 6));
            builder.AddDeck(new(Deck, "固定红桃八卦阵", InitialHandSize: 5, DrawPerTurn: 0, [])
            {
                PhysicalCards = Enumerable.Range(0, 32).Select(index => new ContentDeckPhysicalCard("standard:bagua", Suit.Heart, index % 13 + 1)).ToArray()
            });
            builder.AddMode(new(Mode, "保驾原牌移交", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class WeiYanBuilder(IContentRegistryBuilder inner) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => inner.AddGeneral(general.Id == WeiYan
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Wusheng, Watch] } : general);
        public void AddSkill(ContentSkillDefinition skill) => inner.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => inner.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => inner.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => inner.AddMode(mode);
    }
}
