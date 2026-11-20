using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class MobileShiLvYiShishiCounterspellChecks
{
    private const string Hero = "mobile:shi-lv-yi", Songyan = "mobile:shi-songyan";
    private const string Driver = "fixture:shishi-counterspell-driver", Watch = "fixture:shishi-paid-counterspell";
    private const string Mode = "identity:shishi-counterspell", Deck = "fixture:shishi-counterspell-deck";
    private const int Damager = 0, Owner = 1, Neutral = 2;
    private static readonly string[] Generals = ["fixture:shishi-damager", Hero, "fixture:shishi-neutral", "fixture:shishi-peer"];

    internal static void ShishiBlocksOnlyCounterspellAgainstTheOwnersDirectNodeCold()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 17, PlayerCount = 4, HumanSeat = Damager, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } setup)
            Accept(game, new SelectGeneralCommand(setup.PlayerSeat, Generals[setup.PlayerSeat], game.Revision, setup.PromptId));

        var play = Next(game);
        Require(play is { PlayerSeat: Damager, Kind: DecisionKind.PlayCard }, "The original damage source starts its first actual Play.");
        Accept(game, new UseProgramSkillCommand(Damager, Driver, "hit", [], [Owner], game.Revision, play.PromptId));
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Songyan } &&
            Facts<DamageAppliedEvent>(game).Single() is { SourceSeat: Damager, TargetSeat: Owner, Amount: 1, SourceLess: false } &&
            Facts<ShiLyShishiRecordedEvent>(game).Single() is { OwnerSeat: Owner, SourceSeat: Damager },
            "Real positive damage from seat 0 to Lü Yi records exactly that assailant for Shishi.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == "pass");
        Require(Next(game) is { PlayerSeat: Damager, Kind: DecisionKind.PlayCard }, "Lü Yi declines Songyan and the original actual Play resumes.");

        var duel = game.GetHumanLegalActions().First(action => action.Kind == LegalActionKind.Duel &&
            action.ConversionSource?.SkillId == Driver && action.TargetSeats.SequenceEqual([Owner]));
        var originalCard = duel.CardId!.Value;
        var retained = game.CreateSnapshot(Damager).Players[Damager].Hand.Single(card => card.Id != originalCard).Id;
        var first = game.CreateSnapshot(Owner).Players[Owner].Hand.First(card => card.Kind == CardKind.Nullification).Id;
        var second = game.CreateSnapshot(Neutral).Players[Neutral].Hand.First(card => card.Kind == CardKind.Nullification).Id;
        play = P(game)!;
        Accept(game, new PlayCardCommand(Damager, originalCard, duel.TargetSeats, game.Revision, play.PromptId, CardKind.Duel)
            { ConversionSource = duel.ConversionSource });
        Require(Next(game) is { PlayerSeat: Owner, Kind: DecisionKind.Nullification } original &&
            original.Choices.Any(choice => choice.Cards.SequenceEqual([first])) && CurrentChain(game).ChainDepth == 0,
            "Lü Yi can actually use his physical Nullification on the foreign Duel.");
        PayCounterspell(game, first);

        var watch = Next(game);
        var window = CurrentChain(game);
        var response = game.ResolutionStack.OfType<ProgramCardTriggerWindowFrame>().Last();
        Require(watch is { PlayerSeat: Owner, SkillPrompt.SkillId: Watch } && window is { ChainDepth: 1, SourceSeat: Damager } &&
            response.ParentFrameId == window.Id && window.ResponseRuleNode is { ChainDepth: 1, Action: { } firstAction } &&
            firstAction.ActionId == response.Action.ActionId && firstAction is { ActorSeat: Owner, EffectiveKind: CardKind.Nullification } &&
            firstAction.PhysicalCards is [{ CardId: var cost, From: var source }] && cost == first && source == CardLocation.Hand(Owner) &&
            Paid(game, Owner, first) && Zone(game, retained) == CardLocation.Hand(Damager) &&
            game.CreateSnapshot(Damager).Players[Damager].Hand.Single().Kind == CardKind.Nullification &&
            !Facts<CardUseDeclaredEvent>(game).Any(fact => fact.SourceSeat == Owner),
            "The exact paid counterspell node belongs to Lü Yi despite the foreign root actor, and the recorded assailant retains a real reply card.");

        var blocked = Cold(game, registry);
        ContinueWatcher(blocked);
        PassRemaining(blocked, prompt =>
        {
            if (prompt.PlayerSeat == Damager && CurrentChain(blocked).ChainDepth == 1)
                Require(!prompt.Choices.Any(choice => choice.Cards.SequenceEqual([retained])),
                    "Shishi must block the recorded assailant's real Nullification against Lü Yi's directly incoming counterspell at depth 1.");
        });
        Require(!Facts<NullificationRequestedEvent>(blocked).Any(fact => fact.WindowFrameId == window.Id &&
                fact.ResponderSeat == Damager && fact.ChainDepth == 1) && Zone(blocked, retained) == CardLocation.Hand(Damager) &&
            Facts<NullificationRespondedEvent>(blocked).Where(fact => fact.WindowFrameId == window.Id).ToArray() is
                [{ ResponderSeat: Owner, ChainDepth: 1 } used] && used.NullificationCardId == first,
            "The recorded actor gets no depth-1 prompt and only the original owner's real Nullification is paid.");
        AssertReturned(blocked, window, originalCard, depth: 1);

        var control = Cold(game, registry);
        ContinueWatcher(control);
        Require(Next(control) is { PlayerSeat: Neutral, Kind: DecisionKind.Nullification } && CurrentChain(control).ChainDepth == 1,
            "A player who never damaged Lü Yi can still answer the same original native counterspell.");
        PayCounterspell(control, second);
        var prompt = Next(control);
        while (prompt is { Kind: DecisionKind.Nullification } && prompt.PlayerSeat != Damager)
        {
            Pass(control);
            prompt = Next(control);
        }
        Require(prompt is { PlayerSeat: Damager, Kind: DecisionKind.Nullification } &&
            CurrentChain(control).ResponseRuleNode is { ChainDepth: 2, Action.ActorSeat: Neutral } &&
            prompt.Choices.Any(choice => choice.Cards.SequenceEqual([retained])),
            "The same recorded actor can counter the neutral player's directly incoming depth-2 node.");
        PayCounterspell(control, retained);
        PassRemaining(control);
        Require(Paid(control, Neutral, second) && Paid(control, Damager, retained) &&
            Facts<NullificationRespondedEvent>(control).Where(fact => fact.WindowFrameId == window.Id)
                .Select(fact => fact.NullificationCardId).SequenceEqual([first, second, retained]),
            "All three independent physical payments commit to their actual native counterspell nodes in order.");
        AssertReturned(control, window, originalCard, depth: 3);
    }

    private static void AssertReturned(GameEngine game, NullificationWindowFrame window, int originalCard, int depth) =>
        Require(P(game) is { PlayerSeat: Damager, Kind: DecisionKind.PlayCard } &&
            Facts<NullificationResolvedEvent>(game).Single(fact => fact.WindowFrameId == window.Id) is { EffectNullified: true } resolved &&
            resolved.ChainDepth == depth && Zone(game, originalCard) == CardLocation.DiscardPile &&
            Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == window.ParentFrameId && fact.CardId == originalCard) == 1,
            "The original foreign Duel returns once after the corresponding complete counterspell chain.");

    private static void PassRemaining(GameEngine game, Action<PendingDecision>? verify = null)
    {
        while (Next(game) is { Kind: DecisionKind.Nullification } prompt)
        {
            verify?.Invoke(prompt);
            Pass(game);
        }
    }

    private static NullificationWindowFrame CurrentChain(GameEngine game) => game.ResolutionStack.OfType<NullificationWindowFrame>().Single();
    private static CardLocation Zone(GameEngine game, int id) => game.CreateCardZoneDiagnostics().Single(card => card.CardId == id).Location;
    private static bool Paid(GameEngine game, int seat, int card) => game.CardMovements.Count(move => move.CardId == card &&
        move.From == CardLocation.Hand(seat) && move.To == CardLocation.Processing && move.Reason == CardMoveReasons.Nullification) == 1 &&
        game.CardMovements.Count(move => move.CardId == card && move.From == CardLocation.Processing &&
            move.To == CardLocation.DiscardPile && move.Reason == CardMoveReasons.NullificationFinished) == 1;
    private static void PayCounterspell(GameEngine game, int id) => Answer(game, choice =>
        choice.Parameters.GetValueOrDefault("response") == "nullification" && choice.Cards.SequenceEqual([id]));
    private static void Pass(GameEngine game) => Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "pass");
    private static void ContinueWatcher(GameEngine game) => Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) &&
            JsonSerializer.Serialize(restored.ResolutionStack) == JsonSerializer.Serialize(game.ResolutionStack) &&
            Enumerable.Range(0, 4).All(seat => SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold replay keeps the exact native counterspell node, paid entity and private choices.");
        return restored;
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-mobile-shi-lv-yi-shishi-counterspell", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var catalog = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[
                  {"id":"{{Driver}}","revision":1,"viewAs":[{"id":"duel","inputKinds":["nullification"],"inputSuits":[],
                    "outputKind":"duel","forPlay":true,"forResponse":false,"useOnly":true,"singleCardTrickUse":true}],
                   "activations":[{"id":"hit","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving",
                    "usesPerTurn":null,"effects":[{"op":"damage","target":"selectedTarget","amount":1}]}]},
                  {"id":"{{Watch}}","revision":1,"triggers":[{"id":"paid","window":"cardResponseAccepted","ownerRelation":"actor",
                    "cardKinds":["nullification"],"optional":false,"effects":[{"op":"chooseOption","target":"owner",
                     "resultBind":"paid","options":[{"id":"continue"}]}]}]}
                ]}
                """, JsonSerializer.Serialize(new
                {
                    schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object>
                    {
                        [Driver] = new { name = "原生伤害与决斗", description = "对其他角色造成一点实际伤害，或将实体牌当决斗使用。" },
                        [Watch] = new { name = "首张无懈", description = "支付无懈可击后暂停。", optionLabels = new Dictionary<string, string> { ["continue"] = "继续" } }
                    }
                }));
            foreach (var (id, program) in catalog.Programs)
            {
                var presentation = catalog.Presentations[id];
                builder.AddSkill(new(id, presentation.Name, presentation.Description) { Program = program, ProgramPresentation = presentation });
            }
            CharacterFixtureContent.Register(new WithWatcher(builder), Hero);
            builder.AddGeneral(new(Generals[Damager], "实际伤害来源", "supporter", Driver, "wei", 5));
            foreach (var peer in Generals.Skip(2))
                builder.AddGeneral(new(peer, "同桌", "supporter", "standard:none", "wei", 5));
            builder.AddDeck(new(Deck, "实体梅花无懈", InitialHandSize: 2, DrawPerTurn: 0, [])
            {
                PhysicalCards = Enumerable.Range(1, 8).Select(rank => new ContentDeckPhysicalCard("standard:nullification", Suit.Club, rank)).ToArray()
            });
            builder.AddMode(new(Mode, "势吕壹恃势无懈", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class WithWatcher(IContentRegistryBuilder builder) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => builder.AddGeneral(general.Id == Hero
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Watch] }
            : general);
        public void AddSkill(ContentSkillDefinition skill) => builder.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => builder.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => builder.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => builder.AddMode(mode);
    }
}
