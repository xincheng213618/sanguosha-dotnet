using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.EngineOwners;
using static BoundaryLiDianChecks;

internal static class ClassicFunanRedirectedGainChecks
{
    private const string WeiYan = "happy:shen-wei-yan", XueZong = "classic:xue-zong", Funan = "classic:funan";
    private const string Gujing = "happy:gujing", Wusheng = "classic:wusheng", Watch = "fixture:funan-redirected-gain";
    private const string Exchange = "skill-program.response-entity-exchange";
    private const string Mode = "identity:funan-redirected-gain", Deck = "fixture:funan-redirected-gain-deck";
    private static readonly string[] Generals = [WeiYan, XueZong, "fixture:funan-responder", "fixture:funan-peer"];

    internal static void GujingRedirectDoesNotRestrictDodgeSeatCold()
    {
        const int recipient = 0, owner = 1, responder = 2;
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 17, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral or DecisionKind.SelectFaction } setup)
        {
            if (setup.Kind == DecisionKind.SelectFaction)
                Answer(game, choice => choice.Parameters.GetValueOrDefault("faction-id") == "shu");
            else
                Accept(game, new SelectGeneralCommand(setup.PlayerSeat, Generals[setup.PlayerSeat], game.Revision, setup.PromptId));
        }

        var play = Play(game, recipient);
        var bone = game.CreateSnapshot(recipient).Players[recipient].Hand.First().Id;
        Accept(game, new UseProgramSkillCommand(recipient, Gujing, "bone-path", [], [responder], game.Revision, play.PromptId));
        foreach (var option in new[] { "card:" + bone, "slot:Armor", "abolish:" + bone, "finish" })
        {
            Require(Next(game) is { PlayerSeat: recipient, SkillPrompt.SkillId: Gujing }, $"Expected Gujing choice {option}.");
            Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option);
        }
        var gujing = Facts<HappyWeiYanGujingIssuedEvent>(game).Single();
        var abolished = Facts<HappyWeiYanGujingAbolishedEvent>(game).Single();
        Require(abolished is { Holder: responder, Slot: EquipmentSlot.Armor } && gujing.Source.OwnerSeat == recipient &&
            game.CardMovements.Any(move => move.CardId == bone && move.From == CardLocation.Equipment(responder) &&
                move.To == CardLocation.DiscardPile && move.Sequence == abolished.After),
            "Actual Gujing pays its bone to abolish the later Dodge responder's Armor slot.");

        play = Play(game, recipient);
        Accept(game, new EndPlayPhaseCommand(recipient, game.Revision, play.PromptId));
        if (Next(game) is { PlayerSeat: recipient, SkillPrompt.SkillId: "happy:ezhi" })
            Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == "skip");
        play = Play(game, owner);
        var ownerHand = game.CreateSnapshot(owner).Players[owner].Hand;
        var responderHand = game.CreateSnapshot(responder).Players[responder].Hand;
        Require(ownerHand.Any(card => card.Kind == CardKind.BaguaFormation) && responderHand.Any(card => card.Kind == CardKind.Dodge),
            $"Fixed hands must contain Xue Zong's red Armor and the responder's real Dodge. Actual [{string.Join(", ", ownerHand.Select(card => card.Kind))}] and [{string.Join(", ", responderHand.Select(card => card.Kind))}].");
        var armor = ownerHand.First(card => card.Kind == CardKind.BaguaFormation);
        var dodge = responderHand.First(card => card.Kind == CardKind.Dodge);
        var slash = game.GetLegalActions(owner).Single(action => action.CardId == armor.Id && action.Kind == LegalActionKind.Slash &&
            action.TargetSeats.SequenceEqual([responder]) && action.ConversionSource?.SkillId == Wusheng);
        Accept(game, new PlayCardCommand(owner, armor.Id, slash.TargetSeats, game.Revision, play.PromptId, slash.PlayedCardKind)
        {
            ConversionSource = slash.ConversionSource, AdditionalConversionSources = slash.AdditionalConversionSources
        });
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: responder }, "The converted Armor opens a real native Dodge decision.");
        Answer(game, choice => choice.Cards.SequenceEqual([dodge.Id]));
        Require(Next(game) is { SkillPrompt.SkillId: Funan, PlayerSeat: owner }, "The real accepted physical Dodge offers classic Funan to Xue Zong.");
        var response = Facts<CardActionAcceptedEvent>(game).Select(fact => fact.Action).Single(action =>
            action is { Type: CardActionType.Response, ActorSeat: responder, EffectiveKind: CardKind.Dodge });
        Require(response.PhysicalCards is [{ CardKind: CardKind.Dodge } cost] && cost.CardId == dodge.Id &&
            cost.From == CardLocation.Hand(responder) && response.ConversionChain.Count == 0,
            "The Dodge actor actually pays the original printed hand entity.");
        Activate(game);

        var gainPrompt = Next(game);
        Require(gainPrompt is { PlayerSeat: recipient, SkillPrompt.SkillId: Watch }, "The actual Gujing beneficiary waits in the original exchange's gain child.");
        var root = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Funan);
        var watcher = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Watch);
        var child = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Id == watcher.WindowContext!.ParentFrameId);
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Action?.ActionId == response.ParentActionId);
        var gain = game.CardMovements.Single(move => move.CardId == armor.Id && move.Reason.Value == Exchange);
        Require(gain.From == CardLocation.Processing && gain.To == CardLocation.Hand(recipient) &&
            gain.HappyWeiYanGainDestination is { } redirect && redirect.RequestedTo == CardLocation.Hand(responder) &&
            redirect.ActualTo == gain.To && redirect.IssueFrameId == gujing.FrameId &&
            child.Batch.ParentFrameId == root.Id && child.Batch.Movements.SequenceEqual([gain]) &&
            root.ResponseEntityExchange is { Stage: 1 } exchange && exchange.RecipientSeat == responder &&
            exchange.OriginalCardIds.SequenceEqual([armor.Id]) && exchange.ResponseCardIds.SequenceEqual([dodge.Id]),
            "Funan requested the original Armor for the Dodge responder and the actual Gujing redirect belongs to this paid exchange.");
        Require(use.MaterialClaims.Any(claim => claim.CardId == armor.Id && claim.Kind == NativeMaterialClaimKind.Delivery &&
            claim.RecipientSeat == recipient && claim.MovementSequence == gain.Sequence) &&
            !game.CardMovements.Any(move => move.CardId == dodge.Id && move.Reason.Value == Exchange),
            "The original Slash relinquishes its armor to the actual receiving seat before the exact Dodge leg starts.");

        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(P(restored)?.PromptId == gainPrompt.PromptId && restored.CardMovements.SequenceEqual(game.CardMovements) &&
            restored.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == use.Id).MaterialClaims.SequenceEqual(use.MaterialClaims),
            "Cold replay retains the original movement, live gain choice and actual native material claim.");
        Answer(restored, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        Play(restored, owner);
        var claimedDodge = Facts<ProgramResponseEntityClaimedEvent>(restored).Single(fact => fact.ClaimedActionId == response.ActionId);
        Require(!claimedDodge.Restricted && claimedDodge.RecipientSeat == owner && claimedDodge.CardIds.SequenceEqual([dodge.Id]) &&
            restored.CardMovements.Where(move => move.CardId == dodge.Id && move.Reason.Value == Exchange).ToArray() is [var receipt] &&
            receipt.From == CardLocation.Processing && receipt.To == CardLocation.Hand(owner) && receipt.Sequence > gain.Sequence &&
            Facts<CardUseFinishedEvent>(restored).Count(fact => fact.ResolutionId == use.Id) == 1 &&
            !Facts<DamageAppliedEvent>(restored).Any(fact => fact.SourceCardUseResolutionId == use.Id) &&
            restored.CardMovements.Last(move => move.CardId == armor.Id) == gain,
            "The original physical Dodge is acquired once and finishes the same Slash without moving the redirected Armor again.");
        Require(!(restored.CreateSnapshot(responder).TurnProhibitedPhysicalCards ?? []).Any(restriction =>
                restriction.RecipientSeat == responder && restriction.CardIds.Contains(armor.Id)) &&
            !restored.GetRuntimeModule<CoreGameEngineResponseEntityExchangeRuntime>().IsResponseEntityRestricted(responder, armor.Id),
            "A Dodge responder who never received the original Armor has no visible or enforced Funan restriction for it.");
    }

    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }

    private static PendingDecision Play(GameEngine game, int seat)
    {
        var prompt = Next(game);
        Require(prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat, $"Expected seat {seat} to reach its actual Play phase.");
        return prompt;
    }

    private static IEnumerable<T> Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>();

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-classic-funan-redirected-gain", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var catalog = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[{"id":"{{Watch}}","revision":1,"triggers":[{"id":"wait-for-funan-gain","window":"cardsGained",
                  "subject":"owner","destinationZones":["hand"],"movementOccurrence":"perBatch","movementReasons":["{{Exchange}}"],
                  "optional":false,"isSkillInvocation":false,"effects":[{"op":"chooseOption","target":"owner","resultBind":"seen","options":[{"id":"continue"}]}]}]}]}
                """, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object> { [Watch] = new { name = "Observe redirected gain", description = "Pause after the actual Funan gain",
                        optionLabels = new Dictionary<string, string> { ["continue"] = "Continue" } } } }));
            builder.AddSkill(new(Watch, catalog.Presentations[Watch].Name, catalog.Presentations[Watch].Description)
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            CharacterFixtureContent.Register(new ExtraSkillBuilder(builder), WeiYan, XueZong, "classic:guan-yu");
            foreach (var id in Generals.Skip(2)) builder.AddGeneral(new(id, "Fixed peer", "supporter", "standard:none", "wei", 6));
            builder.AddDeck(new(Deck, "Red Armor and Dodge", InitialHandSize: 12, DrawPerTurn: 0, [])
            {
                PhysicalCards = Enumerable.Range(0, 64).Select(index => new ContentDeckPhysicalCard(
                    index % 2 == 0 ? "standard:bagua" : "standard:dodge", Suit.Heart, index % 13 + 1)).ToArray()
            });
            builder.AddMode(new(Mode, "Funan redirected acquisition", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class ExtraSkillBuilder(IContentRegistryBuilder inner) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => inner.AddGeneral(general.Id switch
        {
            WeiYan => general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Watch] },
            XueZong => general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Wusheng] },
            _ => general
        });
        public void AddSkill(ContentSkillDefinition skill) => inner.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => inner.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => inner.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => inner.AddMode(mode);
    }
}
