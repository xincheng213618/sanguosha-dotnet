using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlSimaLangJunbingDeliveryChecks
{
    private const string Hero = "ol:sima-lang", Junbing = "ol:junbing", Gujing = "happy:gujing";
    private const string Watch = "fixture:junbing-gift-observer", Deck = "fixture:junbing-crossbows", Mode = "identity:junbing-native-delivery";
    private const string Reason = "skill-program.ol:junbing.OfferCurrentTurnHandExchange.";
    private const string Draw = Reason + "draw", Gift = Reason + "gift", Return = Reason + "return";
    private const int BoneOwner = 0, Participant = 1, Owner = 2;
    private static readonly string[] Generals = ["fixture:junbing-bone-owner", "fixture:junbing-participant", Hero, "fixture:junbing-peer"];

    internal static void JunbingReturnsOnlyTheHandActuallyDeliveredCold()
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = Start(content);
        var control = Cold(game, content);
        CheckExchange(game, content, AbolishReceivingWeapon(game));
        var drawnRank = CheckExchange(control, content, null);

        var mixedContent = ContentRegistry.Build(new StandardContentPackage(), new Fixture(drawnRank));
        var mixed = Start(mixedContent);
        CheckExchange(mixed, mixedContent, AbolishReceivingWeapon(mixed), CardKind.Dodge);
    }

    private static long AbolishReceivingWeapon(GameEngine game)
    {
        var bone = Player(game, BoneOwner).Hand.Single().Id;
        Accept(game, new UseProgramSkillCommand(BoneOwner, Gujing, "bone-path", [], [Owner], game.Revision, P(game)!.PromptId));
        BoneChoice(game, $"card:{bone}");
        BoneChoice(game, "slot:Weapon");
        BoneChoice(game, $"abolish:{bone}");
        BoneChoice(game, "finish");
        Settle(game);
        var issue = Facts<HappyWeiYanGujingIssuedEvent>(game).Single();
        Require(Facts<HappyWeiYanGujingAbolishedEvent>(game).Single() is { Holder: Owner, Slot: EquipmentSlot.Weapon } removed &&
            removed.FrameId == issue.FrameId && Player(game, Owner).EquipmentSlotCapacities?[EquipmentSlot.Weapon] == 0 &&
            game.CardMovements.Any(move => move.CardId == bone && move.Sequence == removed.After &&
                move.From == CardLocation.Equipment(Owner) && move.To == CardLocation.DiscardPile),
            "The genuine Gujing pays the physical bone to abolish only the actual Sima Lang's weapon slot.");
        return issue.FrameId;
    }

    private static int CheckExchange(GameEngine game, ContentRegistry content, long? redirectIssue, CardKind drawKind = CardKind.Crossbow)
    {
        var originalCard = Player(game, Participant).Hand.Single();
        var ownerCard = Player(game, Owner).Hand.Single();
        Require(Player(game, Owner).GeneralId == Hero && originalCard.Kind == CardKind.Crossbow,
            "The original foreign Ending actor holds exactly one physical Crossbow before Junbing.");
        Accept(game, new EndPlayPhaseCommand(BoneOwner, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => IsExchange(prompt, BoneOwner, "decline"));
        Choose(game, "decline");
        Reach(game, prompt => prompt is { PlayerSeat: Participant, Kind: DecisionKind.PlayCard });
        Accept(game, new EndPlayPhaseCommand(Participant, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => IsExchange(prompt, Participant, "accept"));

        var offer = Facts<CurrentTurnHandExchangeOfferedEvent>(game).Single(fact => fact.ParticipantSeat == Participant);
        var ending = game.ResolutionStack.OfType<TurnEndingBoundaryFrame>().Single();
        Require(offer.Source is { SkillId: Junbing, OwnerSeat: Owner, BindingId: "ending-foreign-hand-exchange" } &&
            ending.OwnerSeat == Participant && ending.Id == offer.ParentFrameId && ending.TurnNumber == offer.ActualTurnNumber &&
            game.CreateSnapshot(Participant).PendingDecision is { IsPrivate: true, PlayerSeat: Participant },
            "The exact foreign Ending boundary offers its own player the original private exchange permission.");
        Choose(game, "accept");
        Reach(game, IsGiftObserver);

        var frame = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(fact => fact.Id == offer.FrameId);
        var receipt = frame.CurrentTurnHandExchange;
        var draw = game.CardMovements.Single(move => move.Reason.Value == Draw);
        var gifts = game.CardMovements.Where(move => move.Reason.Value == Gift).ToArray();
        var child = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(fact => fact.Batch.Id == gifts.First().BatchId);
        var realGives = Facts<NativeCardsGivenEvent>(game).Where(fact => fact.ProducerId == offer.FrameId && fact.Giver == Participant).ToArray();
        Require(receipt is { Stage: CurrentTurnHandExchangeStage.GiftChildren, ParticipantSeat: Participant, ActualDrawCount: 1 } &&
            receipt.Source == offer.Source && receipt.ParentFrameId == ending.Id && receipt.ActualTurnNumber == ending.TurnNumber &&
            draw.CardKind == drawKind && draw.From == CardLocation.DrawPile && draw.To == CardLocation.Hand(Participant) &&
            gifts.Length == 2 && gifts.Select(move => move.CardId).Order().SequenceEqual(new[] { originalCard.Id, draw.CardId }.Order()) &&
            gifts.All(move => move.From == CardLocation.Hand(Participant) && move.Sequence > draw.Sequence) &&
            child.Batch.ParentFrameId == frame.Id && child.Batch.AwaitingProgramFrameId == frame.Id &&
            child.Batch.Movements.SequenceEqual(gifts),
            "The original Ending first draws a real card and then observes both physical hand entities in its own native gift child.");

        var delivered = gifts.Where(move => redirectIssue is null || move.CardKind != CardKind.Crossbow).ToArray();
        var redirected = gifts.Except(delivered).ToArray();
        Require(delivered.All(move => move.To == CardLocation.Hand(Owner) && move.HappyWeiYanGainDestination is null) &&
            redirected.All(move => move.To == CardLocation.Hand(BoneOwner) &&
                move.HappyWeiYanGainDestination is { Slot: EquipmentSlot.Weapon, RecipientSlotCapacity: 0 } plan &&
                plan.IssueFrameId == redirectIssue && plan.RequestedTo == CardLocation.Hand(Owner) && plan.ActualTo == move.To) &&
            Player(game, Owner).Hand.Select(card => card.Id).Order().SequenceEqual(delivered.Select(move => move.CardId).Append(ownerCard.Id).Order()),
            "The actual physical destinations retain the original request, and only cards delivered to Sima Lang join his hand.");
        if (delivered.Length == 0)
            Require(realGives.Length == 0, "A completely redirected original request records no native Give to Sima Lang.");
        else
        {
            Require(realGives is [{ Recipient: Owner, TurnOwner: Participant } give] && give.Count == delivered.Length &&
                give.Turn == ending.TurnNumber && give.CompletionSequence == gifts.Last().Sequence &&
                give.Receipt?.Movements.SequenceEqual(delivered) == true,
                "The single native Give covers only the original hand entities that physically reached Sima Lang.");
        }
        var drawnOwner = gifts.Single(move => move.CardId == draw.CardId).To.OwnerSeat!.Value;
        var drawnRank = Player(game, drawnOwner).Hand.Single(card => card.Id == draw.CardId).Rank;

        game = Cold(game, content);
        var observedSeats = new List<int>();
        var actualSeats = gifts.Select(move => move.To.OwnerSeat!.Value).Distinct().Order().ToArray();
        foreach (var _ in actualSeats)
        {
            Reach(game, IsGiftObserver);
            observedSeats.Add(P(game)!.PlayerSeat);
            Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        }
        Require(observedSeats.Order().SequenceEqual(actualSeats), "Each actual gift recipient observes the single native batch once before return.");
        if (delivered.Length > 0)
        {
            Reach(game, prompt => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Junbing } && prompt.RequiredCardCount == delivered.Length);
            var due = Facts<CurrentTurnHandExchangeReturnStartedEvent>(game).Single(fact => fact.FrameId == offer.FrameId);
            Require(due.FrozenGivenCount == delivered.Length && due.RequiredReturnCount == delivered.Length,
                "Only actual delivery creates an equal return obligation on the original exchange frame.");
            foreach (var gift in delivered)
                Answer(game, choice => choice.Cards.SequenceEqual([gift.CardId]));
        }

        for (var step = 0; step < 100 && !Ended(game, ending); step++)
        {
            Require(P(game) is null, "The original Ending must finish without an additional return-card request.");
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        }
        var returned = game.CardMovements.Where(move => move.Reason.Value == Return).ToArray();
        var settled = Facts<CurrentTurnHandExchangeResolvedEvent>(game).Single(fact => fact.FrameId == offer.FrameId);
        Require(Ended(game, ending) && settled.FrozenGivenCount == delivered.Length && settled.ReturnedCount == delivered.Length &&
            returned.Length == delivered.Length && Player(game, Owner).Hand.Select(card => card.Id).SequenceEqual([ownerCard.Id]),
            "The original Ending resumes once and any return is bounded by what Sima Lang actually received.");
        if (delivered.Length > 0)
            Require(returned.Select(move => move.CardId).SequenceEqual(delivered.Select(move => move.CardId)) &&
                returned.All(move => move.From == CardLocation.Hand(Owner) && move.To == CardLocation.Hand(Participant)),
                "The accepted return pays those exact chosen entities back to the original foreign Ending player.");
        return drawnRank;
    }

    private static bool Ended(GameEngine game, TurnEndingBoundaryFrame ending) => Facts<TurnEndedEvent>(game).Any(fact =>
        fact.TurnNumber == ending.TurnNumber && fact.ActorSeat == ending.OwnerSeat);
    private static bool IsExchange(PendingDecision prompt, int seat, string option) => prompt.PlayerSeat == seat &&
        prompt.SkillPrompt?.SkillId == Junbing && prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option") == option);
    private static bool IsGiftObserver(PendingDecision prompt) => prompt.SkillPrompt?.SkillId == Watch;
    private static void Choose(GameEngine game, string option) => Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option);

    private static void BoneChoice(GameEngine game, string value)
    {
        Reach(game, prompt => prompt is { PlayerSeat: BoneOwner, SkillPrompt.SkillId: Gujing } &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option") == value));
        Choose(game, value);
    }

    private static GameEngine Start(ContentRegistry content)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 17, PlayerCount = 4, HumanSeat = BoneOwner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } prompt)
        {
            Accept(game, new SelectGeneralCommand(prompt.PlayerSeat, Generals[prompt.PlayerSeat], game.Revision, prompt.PromptId));
            Reach(game, _ => true);
        }
        Settle(game);
        return game;
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) &&
            JsonSerializer.Serialize(restored.ResolutionStack) == JsonSerializer.Serialize(game.ResolutionStack) &&
            Enumerable.Range(0, game.PlayerCount).All(seat => SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold recovery preserves the original Ending, native gift conversion, observer and private views.");
        return restored;
    }

    private static PlayerSnapshot Player(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>();

    private sealed class Fixture(int? dodgeRank = null) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-sima-lang-junbing-delivery", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var catalog = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[{"id":"{{Watch}}","revision":1,"triggers":[{
                    "id":"observe-gift","window":"cardsGained","subject":"owner","destinationZones":["hand"],
                    "movementOccurrence":"perBatch","movementReasons":["{{Gift}}"],"optional":false,"isSkillInvocation":false,
                    "effects":[{"op":"chooseOption","target":"owner","resultBind":"seen","options":[{"id":"continue"}]}]}]}]}
                """, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object> { [Watch] = new { name = "郡兵交付观察", description = "收到郡兵牌后暂停。",
                        optionLabels = new Dictionary<string, string> { ["continue"] = "继续" } } } }));
            var shown = catalog.Presentations[Watch];
            builder.AddSkill(new(Watch, shown.Name, shown.Description) { Program = catalog.Programs[Watch], ProgramPresentation = shown });
            CharacterFixtureContent.Register(new SimaLangBuilder(builder), Hero, "happy:shen-wei-yan", "mou:huang-quan");
            builder.AddGeneral(new(Generals[BoneOwner], "骨径持有者", "supporter", Gujing, "wei", 5, [Watch]));
            builder.AddGeneral(new(Generals[Participant], "结束阶段角色", "supporter", "standard:none", "shu", 5));
            builder.AddGeneral(new(Generals[3], "同桌", "supporter", "standard:none", "wei", 5));
            builder.AddDeck(new(Deck, "固定实体牌", InitialHandSize: 1, DrawPerTurn: 0, [])
            {
                PhysicalCards = Enumerable.Range(2, 8).Select(rank => new ContentDeckPhysicalCard(
                    rank == dodgeRank ? "standard:dodge" : "standard:crossbow", Suit.Club, rank)).ToArray()
            });
            builder.AddMode(new(Mode, "郡兵实际受领", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class SimaLangBuilder(IContentRegistryBuilder inner) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => inner.AddGeneral(general.Id == Hero
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Watch] } : general);
        public void AddSkill(ContentSkillDefinition skill) => inner.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => inner.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => inner.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => inner.AddMode(mode);
    }
}
