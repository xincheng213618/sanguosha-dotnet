using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlXunxianNativeCounterspellChecks
{
    private const string Haoshi = "mobile:shi-haoshi", Guanchao = "ol:guanchao", Xunxian = "ol:xunxian";
    private const string Driver = "fixture:xunxian-counterspell-duel", Watch = "fixture:xunxian-counterspell-paid";
    private const string Mode = "identity:xunxian-counterspell-entry", Deck = "fixture:xunxian-counterspell-deck";
    private const string Gain = "skill-program.ol:xunxian.xunxian-gift";
    private const int LuSu = 0, YanJun = 1, TrickUser = 2, FirstCounterspellActor = 3;
    private static readonly string[] Generals = ["mobile:shi-lu-su", "ol:yan-jun", "fixture:xunxian-trick-user", "fixture:xunxian-counterspell-peer"];

    internal static void PrintedCounterspellGivesItsExactOwnOrHaoshiMaterialCold()
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 17, PlayerCount = 4, HumanSeat = LuSu, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } setup)
            Accept(game, new SelectGeneralCommand(setup.PlayerSeat, Generals[setup.PlayerSeat], game.Revision, setup.PromptId));

        EndPlay(game, LuSu);
        Require(Next(game) is { PlayerSeat: LuSu, SkillPrompt.SkillId: Haoshi }, "Lu Su opens the real Haoshi in his Ending.");
        Activate(game);
        Require(Next(game) is { PlayerSeat: LuSu, SkillPrompt.SkillId: Haoshi }, "Lu Su chooses the beneficiary of his actual hand permission.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == "share" && choice.Targets.SequenceEqual([YanJun]));
        var grant = Facts<ShiLsHandGrantEvent>(game).Single();
        Require(grant is { Beneficiary: YanJun, Source.OwnerSeat: LuSu }, "The hand grant separates Lu Su as provider from Yan Jun as beneficiary.");
        if (Next(game) is { PlayerSeat: YanJun, SkillPrompt.SkillId: Guanchao })
            Skip(game);
        EndPlay(game, YanJun);

        var play = Next(game);
        Require(play is { PlayerSeat: TrickUser, Kind: DecisionKind.PlayCard }, "The next actual player can launch the original native Duel.");
        var rootMaterial = HandCounterspell(game, TrickUser);
        var root = game.GetLegalActions(TrickUser).Single(action => action.CardId == rootMaterial && action.Kind == LegalActionKind.Duel &&
            action.ConversionSource?.SkillId == Driver && action.TargetSeats.SequenceEqual([FirstCounterspellActor]));
        Accept(game, new PlayCardCommand(TrickUser, rootMaterial, root.TargetSeats, game.Revision, play.PromptId, CardKind.Duel)
        { ConversionSource = root.ConversionSource });

        var first = HandCounterspell(game, FirstCounterspellActor);
        var ownCard = HandCounterspell(game, YanJun);
        var foreignCard = game.CreateSnapshot(YanJun).Players[LuSu].Hand.First(card => card.Kind == CardKind.Nullification).Id;
        Require(Next(game) is { PlayerSeat: FirstCounterspellActor, Kind: DecisionKind.Nullification } &&
            Chain(game) is { ChainDepth: 0, EffectNullified: false }, "The original Duel opens a genuine first counterspell.");
        Counterspell(game, first);
        Require(Next(game) is { PlayerSeat: LuSu, Kind: DecisionKind.Nullification }, "Lu Su passes his personal response opportunity.");
        Pass(game);
        var prompt = Next(game);
        var window = Chain(game);
        Require(prompt is { PlayerSeat: YanJun, Kind: DecisionKind.Nullification } &&
            window is { ChainDepth: 1, EffectNullified: true, ResponseRuleNode.Action.ActorSeat: FirstCounterspellActor } &&
            prompt.Choices.Any(choice => choice.Cards.SequenceEqual([ownCard])) &&
            prompt.Choices.Any(choice => choice.Cards.SequenceEqual([foreignCard])) &&
            Zone(game, ownCard) == CardLocation.Hand(YanJun) && Zone(game, foreignCard) == CardLocation.Hand(LuSu),
            "Yan Jun may answer the same first counterspell with his own physical card or one still in Lu Su's hand.");

        VerifyGift(Cold(game, content), content, window, grant.GrantId, first, (foreignCard, LuSu), (ownCard, YanJun), rootMaterial);
        VerifyGift(Cold(game, content), content, window, grant.GrantId, first, (ownCard, YanJun), (foreignCard, LuSu), rootMaterial);
    }

    private static void VerifyGift(GameEngine game, ContentRegistry content, NullificationWindowFrame original, long grantId,
        int first, (int Card, int Provider) materialChoice, (int Card, int Holder) unused, int rootMaterial)
    {
        var (card, provider) = materialChoice;
        Counterspell(game, card);
        var watch = Next(game);
        var chain = Chain(game);
        var action = chain.ResponseRuleNode!.Action;
        var paid = game.CardMovements.Single(move => move.CardId == card && move.Reason == CardMoveReasons.Nullification);
        var discard = game.CardMovements.Single(move => move.CardId == card && move.Reason == CardMoveReasons.NullificationFinished);
        Require(watch is { PlayerSeat: YanJun, SkillPrompt.SkillId: Watch } && chain.Id == original.Id &&
            chain is { ChainDepth: 2, EffectNullified: true, NamedAmbushResponse.ActionId: var pending } && pending == action.ActionId &&
            action is { Type: CardActionType.Response, EffectiveKind: CardKind.Nullification, ActorSeat: YanJun,
                ResponderSeat: YanJun, RequesterSeat: null, ConversionChain.Count: 0 } && action.ProviderSeat == provider &&
            action.PhysicalCards is [{ CardId: var material, From: var source, CardKind: CardKind.Nullification }] &&
            material == card && source == CardLocation.Hand(provider) && paid.From == source && paid.To == CardLocation.Processing &&
            discard.From == CardLocation.Processing && discard.To == CardLocation.DiscardPile && discard.Sequence > paid.Sequence &&
            Zone(game, card) == CardLocation.DiscardPile &&
            Facts<CardActionAcceptedEvent>(game).Count(fact => fact.Action.ActionId == action.ActionId) == 1,
            "The actual accepted second counterspell belongs to Yan Jun, has its own native depth, and retires the selected printed entity.");
        if (provider == LuSu)
            Require(Facts<ShiLsMaterialAuthorizedEvent>(game).Single(fact => fact.ActionId == action.ActionId) is { Actor: YanJun } materialGrant &&
                materialGrant.GrantId == grantId && materialGrant.CardId == card && materialGrant.From == CardLocation.Hand(LuSu),
                "The borrowed entity was truly paid through the exact original Haoshi permission.");

        game = Cold(game, content);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        var next = PassNativeReplies(game);
        var offsets = Facts<NullificationRespondedEvent>(game).Where(fact => fact.WindowFrameId == original.Id).ToArray();
        Require(offsets is [{ ChainDepth: 1, EffectNullified: true } initial, { ChainDepth: 2, EffectNullified: false } offset] &&
            initial.ResponderSeat == FirstCounterspellActor && initial.NullificationCardId == first &&
            offset.ResponderSeat == YanJun && offset.NullificationCardId == card,
            "Both actual native responses offset on the original window, with Yan Jun's paid counterspell restoring the Duel.");

        var settled = Facts<SettledActionCardDiscardEvent>(game).Where(fact => fact.BatchId == discard.BatchId &&
            fact.MovementSequence == discard.Sequence && fact.CardId == card).ToArray();
        var players = game.CreateSnapshot(YanJun).Players;
        var owner = players.Single(player => player.Seat == YanJun);
        var eligible = players.Where(player => player.IsAlive && player.Seat != YanJun &&
            (player.Hp > owner.Hp || player.HandCount > owner.HandCount)).Select(player => player.Seat).ToArray();
        var location = Zone(game, card);
        var moves = game.CardMovements.Where(move => move.CardId == card && move.Sequence >= discard.Sequence).ToArray();
        var diagnostics = $"Provider {provider}, prompt {next.PlayerSeat}/{next.Kind}/{next.SkillPrompt?.SkillId}, zone {location}, " +
            $"eligible [{string.Join(",", eligible)}], players [{string.Join(", ", players.Select(player => $"{player.Seat}:HP{player.Hp}/hand{player.HandCount}/alive{player.IsAlive}"))}], " +
            $"entity since discard [{string.Join(", ", moves.Select(move => $"{move.Sequence}:{move.Reason.Value}:{move.To}"))}].";
        Require(location == CardLocation.DiscardPile && moves.SequenceEqual([discard]) && eligible.Length > 0,
            $"The original paid discard must survive and have an eligible recipient. {diagnostics}");
        Require(next is { PlayerSeat: YanJun, SkillPrompt.SkillId: Xunxian },
            $"Yan Jun's paid printed counterspell must offer Xunxian. Settled actors [{string.Join(",", settled.Select(fact => fact.ActorSeat))}]. {diagnostics}");
        var discardWindow = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Batch.Id == discard.BatchId);
        Require(settled is [{ ActorSeat: YanJun }] && discardWindow.Batch.ParentFrameId == original.Id &&
            discardWindow.Batch.Movements.SequenceEqual([discard]),
            "The original native window owns the settled entry, attributed to the actual actor with either material provider.");
        Activate(game);
        var giftPrompt = Next(game);
        var recipient = eligible.FirstOrDefault(seat => seat != LuSu, eligible[0]);
        Require(giftPrompt is { PlayerSeat: YanJun, SkillPrompt.SkillId: Xunxian } &&
            giftPrompt.Choices.SelectMany(choice => choice.Targets).SequenceEqual(eligible),
            "Yan Jun chooses from the actual eligible recipients of the original entity.");
        game = Cold(game, content);
        Require(Next(game).PromptId == giftPrompt.PromptId, "Cold replay retains the same choice on the same settled physical card.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("program-action") == "xunxian-gift" && choice.Targets.SequenceEqual([recipient]));
        Require(PassNativeReplies(game) is { PlayerSeat: TrickUser, Kind: DecisionKind.PlayCard } &&
            Facts<NullificationResolvedEvent>(game).Single(fact => fact.WindowFrameId == original.Id) is { ChainDepth: 2, EffectNullified: false } &&
            Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == original.ParentFrameId && fact.CardId == rootMaterial) == 1 &&
            Facts<ProgramXunxianGiftEvent>(game).Single() is { OwnerSeat: YanJun } gift &&
            gift.RecipientSeat == recipient && gift.CardId == card && gift.DiscardMovementSequence == discard.Sequence &&
            Facts<SkillUsageConsumedEvent>(game).Count(fact => fact.SkillId == Xunxian && fact.SkillOwnerSeat == YanJun && fact.Scope == SkillUsageScope.Turn) == 1 &&
            game.CardMovements.Single(move => move.Reason.Value == Gain) is { CardId: var gifted, From: var from, To: var to } &&
            gifted == card && from == CardLocation.DiscardPile && to == CardLocation.Hand(recipient) &&
            Zone(game, card) == CardLocation.Hand(recipient) && Zone(game, unused.Card) == CardLocation.Hand(unused.Holder),
            "One Xunxian use gives only the exact original discard entry, and the native Duel and untouched alternative material remain correct.");
    }

    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }
    private static NullificationWindowFrame Chain(GameEngine game) => game.ResolutionStack.OfType<NullificationWindowFrame>().Single();
    private static CardLocation Zone(GameEngine game, int card) => game.CreateCardZoneDiagnostics().Single(entity => entity.CardId == card).Location;
    private static int HandCounterspell(GameEngine game, int seat) =>
        game.CreateSnapshot(seat).Players[seat].Hand.First(card => card.Kind == CardKind.Nullification).Id;
    private static IEnumerable<T> Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>();
    private static void Counterspell(GameEngine game, int card) => Answer(game, choice =>
        choice.Parameters.GetValueOrDefault("response") == "nullification" && choice.Cards.SequenceEqual([card]));
    private static void Pass(GameEngine game) => Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "pass");

    private static PendingDecision PassNativeReplies(GameEngine game)
    {
        var next = Next(game);
        for (var step = 0; step < 12 && (next.Kind is DecisionKind.Nullification or DecisionKind.RespondSlash); step++)
        {
            if (next.Kind == DecisionKind.Nullification)
                Pass(game);
            else
                Answer(game, choice => choice.Cards.Count == 0);
            next = Next(game);
        }
        return next;
    }

    private static void EndPlay(GameEngine game, int seat)
    {
        var play = Next(game);
        Require(play.Kind == DecisionKind.PlayCard && play.PlayerSeat == seat, "The requested actual actor is still in Play.");
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, play.PromptId));
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) &&
            JsonSerializer.Serialize(restored.ResolutionStack) == JsonSerializer.Serialize(game.ResolutionStack) &&
            Enumerable.Range(0, 4).All(seat => SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold replay preserves the response, original movement and four seat-scoped prompts.");
        return restored;
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-xunxian-counterspell", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            const string driverText = "将一张手牌当决斗使用。";
            const string watchText = "支付无懈可击后暂停。";
            var catalog = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[
                  {"id":"{{Driver}}","revision":1,"viewAs":[{"id":"duel","inputKinds":["nullification"],"inputSuits":[],
                    "outputKind":"duel","forPlay":true,"forResponse":false,"useOnly":true,"singleCardTrickUse":true}]},
                  {"id":"{{Watch}}","revision":1,"triggers":[{"id":"paid","window":"cardResponseAccepted","ownerRelation":"actor",
                    "cardKinds":["nullification"],"optional":false,"effects":[{"op":"chooseOption","target":"owner",
                     "resultBind":"paid","options":[{"id":"continue"}]}]}]}
                ]}
                """, JsonSerializer.Serialize(new
                {
                    schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object>
                    {
                        [Driver] = new { name = "实体决斗", description = driverText },
                        [Watch] = new { name = "已付无懈", description = watchText, optionLabels = new Dictionary<string, string> { ["continue"] = "继续" } }
                    }
                }));
            foreach (var (id, program) in catalog.Programs)
            {
                var presentation = catalog.Presentations[id];
                builder.AddSkill(new(id, presentation.Name, presentation.Description) { Program = program, ProgramPresentation = presentation });
            }
            CharacterFixtureContent.Register(new WatchYanJun(builder), Generals[LuSu], Generals[YanJun]);
            builder.AddGeneral(new(Generals[TrickUser], "原锦囊使用者", "supporter", Driver, "wei", 5));
            builder.AddGeneral(new(Generals[FirstCounterspellActor], "首位无懈使用者", "supporter", "standard:none", "wei", 6));
            builder.AddDeck(new(Deck, "实体梅花无懈", InitialHandSize: 2, DrawPerTurn: 0, [])
            {
                PhysicalCards = Enumerable.Range(1, 8).Select(rank => new ContentDeckPhysicalCard("standard:nullification", Suit.Club, rank)).ToArray()
            });
            builder.AddMode(new(Mode, "逊贤原无懈入堆", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class WatchYanJun(IContentRegistryBuilder builder) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => builder.AddGeneral(general.Id == Generals[YanJun]
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Watch] }
            : general);
        public void AddSkill(ContentSkillDefinition skill) => builder.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => builder.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => builder.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => builder.AddMode(mode);
    }
}
