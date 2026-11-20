using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class HappyQiaoShutuLiuliChecks
{
    private const string Qiao = "happy:shen-da-qiao-xiao-qiao", DaQiao = "classic:da-qiao";
    private const string Shutu = "happy:shutu", Liuli = "classic:liuli";
    private const string Driver = "fixture:shutu-liuli-damage", Watch = "fixture:shutu-liuli-watch";
    private const string CostReason = "skill-program.classic:liuli.SelectAndMoveOwnedCard";
    private const string Mode = "identity:shutu-liuli", Deck = "fixture:shutu-liuli-deck";
    private static readonly string[] Generals = [Qiao, DaQiao, "fixture:shutu-liuli-target", "fixture:shutu-liuli-peer"];

    internal static void PaidLiuliRedirectReturnsOriginalShutuSlashCold()
    {
        const int actor = 0, defender = 1, redirected = 2;
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 17, PlayerCount = 4, HumanSeat = actor, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral or DecisionKind.SelectFaction } setup)
        {
            if (setup.Kind == DecisionKind.SelectFaction)
                Answer(game, choice => choice.Parameters.GetValueOrDefault("faction-id") == "wu");
            else
                Accept(game, new SelectGeneralCommand(setup.PlayerSeat, Generals[setup.PlayerSeat], game.Revision, setup.PromptId));
        }

        Require(P(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: actor } &&
            game.CreateSnapshot(actor).Players[actor].HappyQiaoHealth is not null,
            "The registered dual-health general reaches its actual first Play phase.");
        var initial = game.CreateSnapshot(actor).Players;
        var health = initial[actor].HappyQiaoHealth!;
        var slash = initial[actor].Hand.First(card => card.Kind == CardKind.Slash).Id;
        var discard = game.CreateSnapshot(defender).Players[defender].Hand.First().Id;
        Accept(game, new UseProgramSkillCommand(actor, Driver, "damage", [], [actor], game.Revision, P(game)!.PromptId));
        Require(Next(game) is { PlayerSeat: actor } pool && pool.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "happy-qiao-health"),
            "The real damage asks which of the original two health pools will take it.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("pool") == nameof(HappyQiaoPool.XiaoQiao));
        Require(Next(game) is { PlayerSeat: actor, SkillPrompt.SkillId: Shutu } &&
            game.CreateSnapshot(actor).Players[actor].HappyQiaoHealth == (health with { XiaoQiaoHp = health.XiaoQiaoHp - 1 }),
            "Only actual damage to Xiao Qiao supplies the Shutu activation.");
        Activate(game);
        Require(Next(game) is { PlayerSeat: actor, SkillPrompt.SkillId: Shutu }, "Shutu publishes its real playable card and target choices.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == "use" && choice.Cards.SequenceEqual([slash]) && choice.Targets.SequenceEqual([defender]));
        Require(Next(game) is { PlayerSeat: defender, SkillPrompt.SkillId: Liuli }, "The original physical Slash offers classic Liuli to Da Qiao.");
        var issued = Facts<HappyQiaoUseIssuedEvent>(game).Single();
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == issued.UseId);
        var sut = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == issued.FrameId);
        Require(issued.Actor == actor && use.CardId == slash && use.TargetSeats.SequenceEqual([defender]) && use.Action?.ActionId == issued.ActionId &&
            sut is { SkillId: Shutu, OwnerSeat: actor, HappyQiao.Native: { } native } &&
            native.UseId == use.Id && native.ActionId == issued.ActionId && native.Targets.SequenceEqual([defender]) &&
            Facts<IssuedCardNoResponseEvent>(game).Count(fact => fact.Effect.CardActionId == issued.ActionId && fact.Effect.ParentFrameId == use.Id) == 1,
            "Shutu freezes the original selected target and the once-issued response policy on this physical card use.");

        Activate(game);
        Require(Next(game) is { PlayerSeat: defender, SkillPrompt.SkillId: Liuli } targetPrompt && targetPrompt.Choices.Any(choice => choice.Targets.SequenceEqual([redirected])),
            "Da Qiao can choose the adjacent third participant through the actual Liuli menu.");
        Answer(game, choice => choice.Targets.SequenceEqual([redirected]));
        Require(Next(game) is { PlayerSeat: defender, SkillPrompt.SkillId: Liuli }, "The same Liuli asks Da Qiao to pay its original physical discard.");
        Answer(game, choice => choice.Cards.SequenceEqual([discard]));
        var paid = Next(game);
        Require(paid is { PlayerSeat: defender, SkillPrompt.SkillId: Watch }, "The actual discard opens its child before Liuli can replace the target.");
        var liuli = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Liuli);
        var watch = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Watch);
        var child = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Id == watch.WindowContext!.ParentFrameId);
        Require(child.Batch.ParentFrameId == liuli.Id && child.Batch.Movements is [var cost] && cost.CardId == discard &&
            cost.From == CardLocation.Hand(defender) && cost.To == CardLocation.DiscardPile && cost.Reason.Value == CostReason &&
            !Facts<HappyQiaoUseReturnedEvent>(game).Any() && !Facts<DamageAppliedEvent>(game).Any(fact => fact.SourceCardUseResolutionId == use.Id),
            "The real Liuli cost is already paid on the original redirect frame before the original Slash returns or deals damage.");

        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(P(restored)?.PromptId == paid.PromptId && restored.CardMovements.SequenceEqual(game.CardMovements) &&
            restored.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == use.Id).TargetSeats.SequenceEqual([defender]) &&
            restored.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Id == child.Id).Batch.ParentFrameId == liuli.Id,
            "Cold replay keeps the original Slash, the paid redirect frame and the same pending discard child.");
        Answer(restored, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        Require(Next(restored) is { Kind: DecisionKind.PlayCard, PlayerSeat: actor }, "The redirected physical Slash settles and returns to the original actual Play phase.");

        var action = Facts<CardActionAcceptedEvent>(restored).Single(fact => fact.Action.ActionId == issued.ActionId).Action;
        Require(action is { Type: CardActionType.Use, ActorSeat: actor, ProviderSeat: actor, EffectiveKind: CardKind.Slash } &&
            action.TargetSeats.SequenceEqual([redirected]) && action.PhysicalCards is [{ } entity] &&
            entity.CardId == slash && entity.From == CardLocation.Hand(actor) &&
            Facts<DamageAppliedEvent>(restored).Single(fact => fact.SourceCardUseResolutionId == use.Id) is { SourceSeat: actor, TargetSeat: redirected, Amount: 1 } &&
            restored.CreateSnapshot(actor).Players[defender].Hp == initial[defender].Hp &&
            restored.CreateSnapshot(actor).Players[redirected].Hp == initial[redirected].Hp - 1,
            "The same accepted action keeps the original Slash entity and damages only its actual post-Liuli target.");
        Require(Facts<HappyQiaoUseReturnedEvent>(restored).SequenceEqual([new(issued.FrameId, issued.UseId, issued.ActionId)]) &&
            Facts<CardUseFinishedEvent>(restored).Count(fact => fact.ResolutionId == use.Id && fact.CardId == slash) == 1 &&
            Facts<ProgramBindingResolvedEvent>(restored).Count(fact => fact.FrameId == liuli.Id && fact.Activated && fact.Completed) == 1 &&
            restored.CardMovements.Count(move => move.CardId == discard && move.Reason.Value == CostReason) == 1 &&
            restored.CardMovements.Count(move => move.CardId == slash && move.From == CardLocation.Hand(actor) &&
                move.To == CardLocation.Processing && move.Reason == CardMoveReasons.Use) == 1,
            "Shutu gets exactly one typed return and the original Slash and Liuli discard each pay once.");
    }

    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }
    private static IEnumerable<T> Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>();

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-shutu-liuli", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var programs = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[
                  {"id":"{{Driver}}","revision":1,"activations":[{"id":"damage","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,
                    "targetKind":"anyLiving","usesPerTurn":1,"effects":[{"op":"damage","target":"selectedTarget","amount":1}]}]},
                  {"id":"{{Watch}}","revision":1,"triggers":[{"id":"paid-liuli","window":"cardsMoved","subject":"owner","sourceZones":["hand"],
                    "movementOccurrence":"perBatch","movementReasons":["{{CostReason}}"],"optional":false,"isSkillInvocation":false,
                    "effects":[{"op":"chooseOption","target":"owner","resultBind":"paid","options":[{"id":"continue"}]}]}]}
                ]}
                """, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object>
                    {
                        [Driver] = new { name = "Damage", description = "Cause actual damage to the selected participant" },
                        [Watch] = new { name = "Observe paid Liuli", description = "Pause after the original Liuli discard", optionLabels = new Dictionary<string, string> { ["continue"] = "Continue" } }
                    } }));
            foreach (var (id, program) in programs.Programs)
                builder.AddSkill(new(id, programs.Presentations[id].Name, programs.Presentations[id].Description)
                    { Program = program, ProgramPresentation = programs.Presentations[id] });
            CharacterFixtureContent.Register(new ExtraSkillBuilder(builder), Qiao, DaQiao);
            foreach (var peer in Generals.Skip(2))
                builder.AddGeneral(new(peer, "Fixed peer", "supporter", "standard:none", "wei", 6));
            builder.AddDeck(new(Deck, "Printed black Slash", InitialHandSize: 4, DrawPerTurn: 0, [])
            {
                PhysicalCards = Enumerable.Range(0, 32).Select(index => new ContentDeckPhysicalCard("standard:slash", Suit.Club, index % 13 + 1)).ToArray()
            });
            builder.AddMode(new(Mode, "Shutu and classic Liuli", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class ExtraSkillBuilder(IContentRegistryBuilder inner) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => inner.AddGeneral(general.Id switch
        {
            Qiao => general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Driver] },
            DaQiao => general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Watch] },
            _ => general
        });
        public void AddSkill(ContentSkillDefinition skill) => inner.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => inner.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => inner.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => inner.AddMode(mode);
    }
}
