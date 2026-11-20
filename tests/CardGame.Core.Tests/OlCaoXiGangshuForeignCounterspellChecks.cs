using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlCaoXiGangshuForeignCounterspellChecks
{
    private const string Haoshi = "mobile:shi-haoshi", Gangshu = "ol:gangshu";
    private const string Driver = "fixture:gangshu-foreign-counterspell-duel", Watch = "fixture:gangshu-paid-counterspell";
    private const string Mode = "identity:gangshu-foreign-counterspell", Deck = "fixture:gangshu-foreign-counterspell";
    private const int Provider = 0, CaoXi = 1, TrickUser = 2, FirstCounterspellActor = 3;
    private static readonly string[] Generals = ["mobile:shi-lu-su", "ol:cao-xi", "fixture:gangshu-trick-user", "fixture:gangshu-counterspell-peer"];

    internal static void GangshuExpiresWhenCaoXiCountersWithHaoshiForeignMaterialCold()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 17, PlayerCount = 4, HumanSeat = Provider, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } setup)
            Accept(game, new SelectGeneralCommand(setup.PlayerSeat, Generals[setup.PlayerSeat], game.Revision, setup.PromptId));

        EndPlay(game, Provider);
        Require(Next(game) is { PlayerSeat: Provider, SkillPrompt.SkillId: Haoshi }, "Lu Su reaches the original Haoshi offer in his actual Ending.");
        Activate(game);
        Require(Next(game) is { PlayerSeat: Provider, SkillPrompt.SkillId: Haoshi }, "Lu Su chooses the recipient of his real hand permission.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == "share" && choice.Targets.SequenceEqual([CaoXi]));
        Require(Next(game) is { PlayerSeat: CaoXi, Kind: DecisionKind.PlayCard }, "Cao Xi starts his actual Play with Haoshi already issued.");
        var haoshi = Facts<ShiLsHandGrantEvent>(game).Single();
        Require(haoshi is { Beneficiary: CaoXi, Source.OwnerSeat: Provider } &&
            !Facts<ShiLsHandGrantExpiredEvent>(game).Any(fact => fact.GrantId == haoshi.GrantId),
            "The real Haoshi grant belongs to Lu Su and authorizes Cao Xi to use his material.");

        var firstDuel = PlayOwnDuel(game, CaoXi, FirstCounterspellActor);
        PassCounterspells(game);
        Require(Next(game) is { PlayerSeat: CaoXi, SkillPrompt.SkillId: Gangshu }, "Cao Xi's completed real nonbasic use offers Gangshu.");
        Activate(game);
        Require(Next(game) is { PlayerSeat: CaoXi, SkillPrompt.SkillId: Gangshu }, "Only Cao Xi chooses the new Gangshu attribute.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("query") == "AttackRange");
        var grant = Facts<CaoXiGangshuIncreasedEvent>(game).Single();
        Require(Next(game) is { PlayerSeat: CaoXi, Kind: DecisionKind.PlayCard } &&
            grant is { Source.OwnerSeat: CaoXi, Query: SkillRuleQuery.AttackRange, BeforeValue: 1, AfterValue: 2 } &&
            game.GetAttackRange(CaoXi) == 2 && Facts<CardUseFinishedEvent>(game).Count(fact => fact.CardId == firstDuel) == 1,
            "The exact original real Gangshu grant belongs to Cao Xi and adds one to his live attack range.");

        EndPlay(game, CaoXi);
        var original = PlayOwnDuel(game, TrickUser, FirstCounterspellActor);
        var ownCard = game.CreateSnapshot(CaoXi).Players[CaoXi].Hand.Single().Id;
        var foreignCard = game.CreateSnapshot(CaoXi).Players[Provider].Hand.First(card => card.Kind == CardKind.Nullification).Id;
        var initialCard = game.CreateSnapshot(FirstCounterspellActor).Players[FirstCounterspellActor].Hand.First(card => card.Kind == CardKind.Nullification).Id;
        Require(Next(game) is { PlayerSeat: FirstCounterspellActor, Kind: DecisionKind.Nullification } && CurrentChain(game).ChainDepth == 0,
            "The second genuine foreign Duel asks another seat for the first native counterspell.");
        Counterspell(game, initialCard);
        Require(Next(game) is { PlayerSeat: Provider, Kind: DecisionKind.Nullification }, "Lu Su passes his own current opportunity.");
        Pass(game);
        var prompt = Next(game);
        var window = CurrentChain(game);
        Require(prompt is { PlayerSeat: CaoXi, Kind: DecisionKind.Nullification } &&
            window is { ChainDepth: 1, EffectNullified: true, ResponseRuleNode.Action.ActorSeat: FirstCounterspellActor } &&
            prompt.Choices.Any(choice => choice.Cards.SequenceEqual([ownCard])) &&
            prompt.Choices.Any(choice => choice.Cards.SequenceEqual([foreignCard])) &&
            Zone(game, ownCard) == CardLocation.Hand(CaoXi) && Zone(game, foreignCard) == CardLocation.Hand(Provider) &&
            !Facts<CaoXiGangshuUnitExpiredEvent>(game).Any(fact => fact.GrantFrameId == grant.FrameId),
            "Cao Xi has both physical candidates against the same first native counterspell, with his original increment still live.");

        var control = Cold(game, registry);
        var personal = PayAndPause(control, window, grant, ownCard, CaoXi);
        FinishOffset(control, window, grant, original, ownCard);
        Require(personal.ActorSeat == personal.ProviderSeat && Zone(control, foreignCard) == CardLocation.Hand(Provider),
            "The ordinary counterspell control uses Cao Xi's own card and retains Lu Su's card in its original hand.");

        game = Cold(game, registry);
        var borrowed = PayAndPause(game, window, grant, foreignCard, Provider);
        Require(Facts<ShiLsMaterialAuthorizedEvent>(game).Single(fact => fact.ActionId == borrowed.ActionId) is
            { Actor: CaoXi, CardId: var id, From: var from, GrantId: var grantId } &&
            id == foreignCard && from == CardLocation.Hand(Provider) && grantId == haoshi.GrantId,
            "The exact native response action uses a physical hand card under the original Haoshi grant.");
        game = Cold(game, registry);
        FinishOffset(game, window, grant, original, foreignCard);
        Require(Zone(game, ownCard) == CardLocation.Hand(CaoXi) && game.GetAttackRange(Provider) == 1,
            "Cao Xi personally offsets with Lu Su's original physical card, and the increment expires only for Cao Xi.");
    }

    private static CardActionContext PayAndPause(GameEngine game, NullificationWindowFrame original,
        CaoXiGangshuIncreasedEvent grant, int card, int provider)
    {
        Counterspell(game, card);
        var watch = Next(game);
        var current = CurrentChain(game);
        var action = current.ResponseRuleNode!.Action;
        Require(watch is { PlayerSeat: CaoXi, SkillPrompt.SkillId: Watch } && current.Id == original.Id &&
            current is { ChainDepth: 2, EffectNullified: true, NamedAmbushResponse: not null } &&
            action is { Type: CardActionType.Response, EffectiveKind: CardKind.Nullification, ActorSeat: CaoXi,
                ResponderSeat: CaoXi, RequesterSeat: null } && action.ProviderSeat == provider &&
            action.PhysicalCards is [{ CardId: var material, From: var source }] && material == card && source == CardLocation.Hand(provider) &&
            game.CardMovements.Count(move => move.CardId == card && move.From == source && move.To == CardLocation.Processing &&
                move.Reason == CardMoveReasons.Nullification) == 1 && Zone(game, card) == CardLocation.DiscardPile &&
            game.GetAttackRange(CaoXi) == 2 && !Facts<CaoXiGangshuUnitExpiredEvent>(game).Any(fact => fact.GrantFrameId == grant.FrameId),
            "The exact real payment is settled from its original holder before the accepted response applies its actual counterspell offset.");
        return action;
    }

    private static void FinishOffset(GameEngine game, NullificationWindowFrame window,
        CaoXiGangshuIncreasedEvent grant, int original, int card)
    {
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        Require(Next(game) is { PlayerSeat: CaoXi, SkillPrompt.SkillId: Gangshu } &&
            Facts<CaoXiGangshuUnitExpiredEvent>(game).Where(fact => fact.GrantFrameId == grant.FrameId).SequenceEqual(
                [new(grant.FrameId, CaoXi, "actual-nullification-offset", window.Id)]) && game.GetAttackRange(CaoXi) == 1 &&
            Facts<CaoXiGangshuActualOffsetEvent>(game).Count(fact => fact.NativeId == window.Id && fact.OwnerSeat == CaoXi && fact.Cursor == 2) == 1 &&
            Facts<NullificationRespondedEvent>(game).Count(fact => fact.WindowFrameId == window.Id && fact.ResponderSeat == CaoXi &&
                fact.NullificationCardId == card && fact.ChainDepth == 2 && !fact.EffectNullified) == 1,
            "The actual counter-Nullification restores the root effect and expires exactly Cao Xi's original Gangshu increment before the new use trigger.");
        Skip(game);
        PassCounterspells(game);
        Require(Next(game) is { PlayerSeat: TrickUser, Kind: DecisionKind.PlayCard } &&
            Facts<NullificationResolvedEvent>(game).Single(fact => fact.WindowFrameId == window.Id) is { EffectNullified: false, ChainDepth: 2 } &&
            Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == window.ParentFrameId && fact.CardId == original) == 1 &&
            game.CardMovements.Count(move => move.CardId == card && move.From == CardLocation.Processing &&
                move.To == CardLocation.DiscardPile && move.Reason == CardMoveReasons.NullificationFinished) == 1,
            "The original foreign Duel returns once and the paid response material retires exactly once.");
    }

    private static int PlayOwnDuel(GameEngine game, int actor, int target)
    {
        var play = Next(game);
        Require(play is { Kind: DecisionKind.PlayCard } && play.PlayerSeat == actor, "The requested actor is in their actual Play.");
        var material = game.CreateSnapshot(actor).Players[actor].Hand.First(card => card.Kind == CardKind.Nullification).Id;
        var action = game.GetLegalActions(actor).Single(pick => pick.CardId == material && pick.Kind == LegalActionKind.Duel &&
            pick.ConversionSource?.SkillId == Driver && pick.TargetSeats.SequenceEqual([target]));
        play = P(game)!;
        Accept(game, new PlayCardCommand(actor, material, action.TargetSeats, game.Revision, play.PromptId, CardKind.Duel)
            { ConversionSource = action.ConversionSource });
        return material;
    }

    private static void EndPlay(GameEngine game, int seat)
    {
        var play = Next(game);
        Require(play.Kind == DecisionKind.PlayCard && play.PlayerSeat == seat, "Only the original actual actor ends Play.");
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, play.PromptId));
    }

    private static void PassCounterspells(GameEngine game)
    {
        while (Next(game).Kind == DecisionKind.Nullification)
            Pass(game);
    }

    private static void Counterspell(GameEngine game, int card) => Answer(game, choice =>
        choice.Parameters.GetValueOrDefault("response") == "nullification" && choice.Cards.SequenceEqual([card]));
    private static void Pass(GameEngine game) => Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "pass");
    private static NullificationWindowFrame CurrentChain(GameEngine game) => game.ResolutionStack.OfType<NullificationWindowFrame>().Single();
    private static CardLocation Zone(GameEngine game, int id) => game.CreateCardZoneDiagnostics().Single(card => card.CardId == id).Location;
    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) &&
            JsonSerializer.Serialize(restored.ResolutionStack) == JsonSerializer.Serialize(game.ResolutionStack) &&
            Enumerable.Range(0, 4).All(seat => SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold replay preserves the exact native counterspell chain, actual material ownership and private choices.");
        return restored;
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-cao-xi-gangshu-foreign-counterspell", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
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
                        [Driver] = new { name = "实体决斗", description = "将一张手牌当决斗使用。" },
                        [Watch] = new { name = "已付无懈", description = "支付无懈可击后暂停。", optionLabels = new Dictionary<string, string> { ["continue"] = "继续" } }
                    }
                }));
            foreach (var (id, program) in catalog.Programs)
            {
                var presentation = catalog.Presentations[id];
                builder.AddSkill(new(id, presentation.Name, presentation.Description) { Program = program, ProgramPresentation = presentation });
            }
            CharacterFixtureContent.Register(new WithCounterspellFixture(builder), Generals[Provider], Generals[CaoXi]);
            builder.AddGeneral(new(Generals[TrickUser], "原锦囊使用者", "supporter", Driver, "wei", 5));
            builder.AddGeneral(new(Generals[FirstCounterspellActor], "首位无懈使用者", "supporter", "standard:none", "wei", 5));
            builder.AddDeck(new(Deck, "实体梅花无懈", InitialHandSize: 2, DrawPerTurn: 0, [])
            {
                PhysicalCards = Enumerable.Range(1, 8).Select(rank => new ContentDeckPhysicalCard("standard:nullification", Suit.Club, rank)).ToArray()
            });
            builder.AddMode(new(Mode, "曹羲刚述异席实体无懈", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class WithCounterspellFixture(IContentRegistryBuilder builder) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => builder.AddGeneral(general.Id == Generals[CaoXi]
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Driver, Watch] }
            : general);
        public void AddSkill(ContentSkillDefinition skill) => builder.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => builder.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => builder.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => builder.AddMode(mode);
    }
}
