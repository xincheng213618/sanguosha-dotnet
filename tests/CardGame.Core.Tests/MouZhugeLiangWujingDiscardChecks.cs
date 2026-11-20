using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class MouZhugeLiangWujingDiscardChecks
{
    private const string ZhugeLiang = "mou:zhuge-liang", Wujing = "mou:wujing";
    private const string Driver = "fixture:wujing-actionless-slash";
    private const string Mode = "identity:wujing-actionless-slash", Deck = "fixture:wujing-actionless-dodge-deck";
    private const int Owner = 0, Defender = 1;
    private static readonly string[] Generals = [ZhugeLiang, "fixture:wujing-defender", "fixture:wujing-peer-two", "fixture:wujing-peer-three"];

    internal static void DodgeUsedAgainstNativeSlashWithoutActionDoesNotGrantAllowanceCold()
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 17, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } setup)
            Accept(game, new SelectGeneralCommand(setup.PlayerSeat, Generals[setup.PlayerSeat], game.Revision, setup.PromptId));

        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Driver } && game.State.Phase == TurnPhase.Play,
            "The actual Play phase of Mou Zhuge Liang offers the original optional native Slash.");
        var control = Cold(game, content);
        var turn = game.State.TurnNumber;
        var dodge = game.CreateSnapshot(Defender).Players[Defender].Hand.First(card => card.Kind == CardKind.Dodge).Id;
        var initialHp = game.CreateSnapshot(Defender).Players[Defender].Hp;
        Activate(game);
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Driver }, "The registered native Slash asks for a real target.");
        Answer(game, choice => choice.Targets.SequenceEqual([Defender]));

        var prompt = Next(game);
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single();
        var window = game.ResolutionStack.OfType<ResponseWindowFrame>().Single();
        Require(prompt is { PlayerSeat: Defender, Kind: DecisionKind.RespondDodge } &&
            prompt.Choices.Any(choice => choice.Cards.SequenceEqual([dodge])) &&
            use is { SourceSeat: Owner, CardKind: CardKind.Slash, CardId: 0, Action: null, PhysicalCardIds.Count: 0 } &&
            use.TargetSeats.SequenceEqual([Defender]) && window.ParentFrameId == use.Id &&
            window is { SourceSeat: Owner, ResponderSeat: Defender, IncomingCard: CardKind.Slash, RequiredCardKind: CardKind.Dodge } &&
            Facts<CardUseDeclaredEvent>(game).Single() is { CardId: 0, CardKind: CardKind.Slash } declared && declared.ResolutionId == use.Id &&
            !Facts<MouWujingAllowanceGrantedEvent>(game).Any(),
            "The real zero-entity Slash has no action metadata and waits for the chosen target's own printed Dodge on its original response frame.");

        game = Cold(game, content);
        Require(Next(game).PromptId == prompt.PromptId, "Cold replay keeps the exact pending physical defense.");
        Answer(game, choice => choice.Cards.SequenceEqual([dodge]));
        var next = Next(game);
        var response = Facts<CardActionAcceptedEvent>(game).Single().Action;
        var finish = DodgeDiscard(game, dodge);
        Require(next is { PlayerSeat: Owner, Kind: DecisionKind.PlayCard } &&
            game.State is { CurrentSeat: Owner, Phase: TurnPhase.Play } && game.State.TurnNumber == turn &&
            game.ResolutionStack.All(frame => frame.Id != use.Id && frame.Id != window.Id) &&
            response is
            { ParentActionId: null, Type: CardActionType.Response, ActorSeat: Defender, ProviderSeat: Defender,
                ResponderSeat: Defender, RequesterSeat: null, OpponentSeat: Owner, EffectiveKind: CardKind.Dodge,
                PhysicalCards: [{ CardId: var material, From: var from }] } &&
            material == dodge && from == CardLocation.Hand(Defender) &&
            game.CreateSnapshot(Defender).Players[Defender].Hp == initialHp && !Facts<DamageAppliedEvent>(game).Any(),
            $"The self-provided physical Dodge stops the original Slash, its use and response frames close, and the original Play resumes. " +
            $"Next {next.PlayerSeat}/{next.Kind}, current {game.State.CurrentSeat}/{game.State.Phase}/turn {game.State.TurnNumber}, " +
            $"defender HP {game.CreateSnapshot(Defender).Players[Defender].Hp}/{initialHp}, frames [{string.Join(",", game.ResolutionStack.Select(frame => frame.Id))}].");
        var draws = game.CardMovements.Where(move => move.Reason.Value == "mou.wujing.draw").ToArray();
        Require(draws is [var draw] && draw.From == CardLocation.DrawPile && draw.To == CardLocation.Hand(Owner) && draw.Sequence > finish.Sequence,
            "The first actual non-hand discard still grants Wujing's separate physical Draw1.");
        var allowances = Facts<MouWujingAllowanceGrantedEvent>(game).ToArray();
        Require(allowances.Length == 0 && !HasAllowance(game),
            $"The Dodge used to stop the original Slash must not arm an unlimited next use. Discard batch {finish.BatchId}, allowance batches [{string.Join(",", allowances.Select(fact => fact.BatchId))}].");

        Skip(control);
        var play = Next(control);
        Require(play is { PlayerSeat: Owner, Kind: DecisionKind.PlayCard }, "The matched control skips the phase-start virtual Slash.");
        var arrows = control.CreateSnapshot(Owner).Players[Owner].Hand.Take(2).Select(card => card.Id).ToArray();
        Accept(control, new UseProgramSkillCommand(Owner, Driver, "arrows", arrows, [], control.Revision, play.PromptId));
        Require(Next(control) is { PlayerSeat: Defender, Kind: DecisionKind.RespondDodge, IncomingCard: CardKind.ArrowBarrage },
            "The same target can play the same Dodge against an actual Arrow Barrage instead.");
        Answer(control, choice => choice.Cards.SequenceEqual([dodge]));
        var continued = Next(control);
        for (var step = 0; step < 4 && continued.Kind == DecisionKind.RespondDodge; step++)
        {
            Answer(control, choice => choice.Cards.Count == 0);
            continued = Next(control);
        }
        var played = DodgeDiscard(control, dodge);
        Require(continued is { PlayerSeat: Owner, Kind: DecisionKind.PlayCard } &&
            Facts<CardUseFinishedEvent>(control).Single() is { CardKind: CardKind.ArrowBarrage } &&
            Facts<MouWujingAllowanceGrantedEvent>(control).Count(fact => fact.OwnerSeat == Owner && fact.BatchId == played.BatchId) == 1 &&
            HasAllowance(control),
            "The same printed card played against Arrow Barrage instead grants the live Wujing allowance on its own discard batch.");
    }

    private static CardMovementRecord DodgeDiscard(GameEngine game, int card)
    {
        var paid = game.CardMovements.Single(move => move.CardId == card && move.Reason == CardMoveReasons.Respond);
        var finish = game.CardMovements.Single(move => move.CardId == card && move.Reason == CardMoveReasons.ResponseFinished);
        Require(paid.From == CardLocation.Hand(Defender) && paid.To == CardLocation.Processing &&
            finish.From == CardLocation.Processing && finish.To == CardLocation.DiscardPile && finish.Sequence > paid.Sequence &&
            game.CreateCardZoneDiagnostics().Single(entity => entity.CardId == card).Location == CardLocation.DiscardPile &&
            Facts<CardRespondedEvent>(game).Count(fact => fact.CardId == card && fact.ResponderSeat == Defender &&
                fact.EffectiveCardKind == CardKind.Dodge) == 1,
            "The defender pays the same original printed Dodge through Processing and its true native discard once.");
        return finish;
    }

    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }
    private static IEnumerable<T> Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>();
    private static bool HasAllowance(GameEngine game) =>
        game.CreateSnapshot(Owner).Players[Owner].ActiveEffects?.Any(effect => effect.SkillId == Wujing) == true;

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(JsonSerializer.Serialize(restored.ResolutionStack) == JsonSerializer.Serialize(game.ResolutionStack) &&
            restored.CardMovements.SequenceEqual(game.CardMovements), "Cold replay retains the exact native frames and card movements.");
        return restored;
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-mou-zhuge-liang-wujing", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var catalog = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[{"id":"{{Driver}}","revision":1,
                  "viewAs":[{"id":"arrows","inputKinds":[],"inputSuits":[],"inputCount":2,"sameSuit":true,
                    "outputKind":"arrowBarrage","forPlay":true,"forResponse":false}],
                  "activations":[{"id":"arrows","minCards":2,"maxCards":2,"sourceZones":["hand"],"selectedCardsSameSuit":true,
                    "minTargets":0,"maxTargets":0,"targetKind":"anyLiving","usesPerTurn":null,
                    "effects":[{"op":"useSelectedCardsAs","target":"owner","sourceBind":"arrows","outputKind":"arrowBarrage"}]}],
                  "triggers":[{"id":"legacy-slash","window":"playPhaseStarting","subject":"owner","optional":true,
                    "effects":[{"op":"selectTarget","target":"owner","targetKind":"otherLiving"},
                      {"op":"useVirtualCard","target":"selectedTarget","outputKind":"slash",
                       "targetRestriction":"distanceUnlimitedAgainstTarget","useCardActionWindows":false}]}]}]}
                """, JsonSerializer.Serialize(new
                {
                    schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object>
                    {
                        [Driver] = new { name = "原生应答见证", description = "选择一名其他角色，视为对其使用杀。可将两张同花色牌当万箭齐发使用。" }
                    }
                }));
            var presentation = catalog.Presentations[Driver];
            builder.AddSkill(new(Driver, presentation.Name, presentation.Description)
                { Program = catalog.Programs[Driver], ProgramPresentation = presentation });
            CharacterFixtureContent.Register(new WithDriver(builder), ZhugeLiang);
            foreach (var id in Generals.Skip(1))
                builder.AddGeneral(new(id, "固定应答角色", "supporter", "standard:none", "wei", 5));
            builder.AddDeck(new(Deck, "实体红桃闪", InitialHandSize: 3, DrawPerTurn: 0, [])
            {
                PhysicalCards = Enumerable.Range(0, 24).Select(rank => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, rank % 13 + 1)).ToArray()
            });
            builder.AddMode(new(Mode, "武靖实际应答", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class WithDriver(IContentRegistryBuilder builder) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => builder.AddGeneral(general.Id == ZhugeLiang
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Driver] }
            : general);
        public void AddSkill(ContentSkillDefinition skill) => builder.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => builder.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => builder.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => builder.AddMode(mode);
    }
}
