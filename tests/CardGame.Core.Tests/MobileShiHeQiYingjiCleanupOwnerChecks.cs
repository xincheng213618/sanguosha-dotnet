using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class MobileShiHeQiYingjiCleanupOwnerChecks
{
    private const string Hero = "mobile:shi-he-qi", Qizhou = "mobile:shi-qizhou", Watch = "fixture:yingji-first-mark-discard";
    private const string Mode = "identity:classic-qizhou-cleanup-owner", Deck = "fixture:qizhou-cleanup-owner-deck";
    private const string Cleanup = "skill.mobile-shi-he-qi.yingji-cleanup";
    private const int Owner = 0, FirstIssuer = 1, SecondIssuer = 2, SecondHolder = 3;
    private static readonly string[] Generals = ["fixture:qizhou-cleanup-turn-owner", Hero, "fixture:qizhou-cleanup-second-issuer", "fixture:qizhou-cleanup-holder"];

    internal static void EarlierEndingChildRemovingFirstMarkDoesNotCancelGlobalCleanupCold()
    {
        var stock = Enumerable.Range(0, 24).Select(index => new ContentDeckPhysicalCard("standard:crossbow", Suit.Club, index % 13 + 1)).ToArray();
        var probe = Start(ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock)));
        var hand = Player(probe, Owner).Hand;
        var firstDelayed = hand[0].Id;
        var secondDelayed = hand[1].Id;
        var firstMarked = hand[2].Id;
        var secondMarked = Player(probe, SecondHolder).Hand[0].Id;
        stock[firstDelayed - 1] = new("standard:indulgence", Suit.Heart, 6);
        stock[secondDelayed - 1] = new("standard:indulgence", Suit.Club, 6);
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = Start(content);
        var turn = game.State.TurnNumber;

        PlaceAndMark(firstDelayed, FirstIssuer, Owner, firstMarked);
        PlaceAndMark(secondDelayed, SecondIssuer, SecondHolder, secondMarked);
        var marks = Facts<ShiHqYingjiMarkedEvent>(game);
        Require(marks is [{ Source.OwnerSeat: FirstIssuer, Holder: Owner, CardId: var first },
                { Source.OwnerSeat: SecondIssuer, Holder: SecondHolder, CardId: var second }] && first == firstMarked && second == secondMarked &&
            Player(game, Owner).Hand.Any(card => card.Id == firstMarked && card.SkillMarkLabel == "应机") &&
            Player(game, SecondHolder).Hand.Any(card => card.Id == secondMarked && card.SkillMarkLabel == "应机"),
            "Two genuine delayed-trick entries let separate original Qizhou owners mark two different physical hands in the same turn.");

        var play = Next(game);
        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, play.PromptId));
        var watcher = Next(game);
        var ending = game.ResolutionStack.OfType<DeferredTurnEndFrame>().Single();
        var candidate = ending.AfterTurnEnded!.Items.Single(item => item.Candidate is { SkillId: Qizhou, BindingId: "global-yingji-cleanup" }).Candidate!;
        Require(watcher is { PlayerSeat: Owner, SkillPrompt.SkillId: Watch } && ending.OwnerSeat == Owner && ending.TurnNumber == turn &&
            candidate.OwnerSeat == FirstIssuer && candidate.SkillInstanceId == marks[0].Source.SkillInstanceId &&
            Facts<TurnEndedEvent>(game).Count(fact => fact.TurnNumber == turn && fact.ActorSeat == Owner) == 1,
            "The actual after-turn boundary already admitted one global cleanup from its original earliest mark, behind the older child.");

        var beforeWatcher = game.CreateCheckpoint();
        var control = Cold(beforeWatcher, content);
        Skip(control);
        ReachNextActualTurn(control, ending);
        var all = Cleaned(control);
        Require(all.Select(move => move.CardId).Order().SequenceEqual(new[] { firstMarked, secondMarked }.Order()) &&
            all.All(move => move.TurnNumber == turn) && all.Select(move => move.BatchId).Distinct().Count() == 1 &&
            Facts<ShiHqCleanupIssuedEvent>(control).Single() is { Count: 2 },
            "The same original boundary clears both still-held marks through a single native cleanup when the earlier child is declined.");

        game = Cold(beforeWatcher, content);
        Activate(game);
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Watch }, "The original earlier child exposes its physical hand discard.");
        Answer(game, choice => choice.Cards.SequenceEqual([firstMarked]));
        var paidPause = Next(game);
        var parent = game.ResolutionStack.OfType<DeferredTurnEndFrame>().Single();
        var paid = game.CardMovements.Single(move => move.CardId == firstMarked && move.From == CardLocation.Hand(Owner) && move.To == CardLocation.DiscardPile);
        Require(paidPause is { PlayerSeat: Owner, SkillPrompt.SkillId: Watch } && parent.Id == ending.Id &&
            parent.AfterTurnEnded!.Items.Any(item => item.Candidate == candidate) && paid.Reason.Value != Cleanup &&
            Player(game, SecondHolder).Hand.Any(card => card.Id == secondMarked && card.SkillMarkLabel == "应机") && Cleaned(game).Length == 0,
            "The earlier child has paid exactly the first mark out of Hand, while the other source's mark still belongs to the original pending cleanup.");
        game = Cold(game.CreateCheckpoint(), content);
        Require(P(game)?.PromptId == paidPause.PromptId && game.ResolutionStack.OfType<DeferredTurnEndFrame>().Single().Id == ending.Id,
            "Cold restores the paid earlier child together with the same original turn-end cursor.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        ReachNextActualTurn(game, ending);

        var remaining = Cleaned(game);
        Require(remaining is [{ CardId: var remainingId, From: { Zone: CardZoneKind.Hand, OwnerSeat: SecondHolder }, To.Zone: CardZoneKind.DiscardPile }] &&
            remainingId == secondMarked && remaining[0].TurnNumber == turn && remaining[0].Sequence > paid.Sequence &&
            Facts<ShiHqCleanupIssuedEvent>(game).SingleOrDefault() is { Count: 1, TurnOwner: Owner } issued && issued.Turn == turn &&
            Facts<ShiHqYingjiClearedEvent>(game).Count(fact => fact.CardId == secondMarked && fact.FrameId == issued.FrameId) == 1 &&
            Facts<NativeLogicalDiscardInvocationRecordedEvent>(game).All(fact => fact.ParentFrameId != issued.FrameId),
            $"Actual turn {turn} must clear the other issuer's held mark {secondMarked} once after the first physical departure. " +
            $"Cleanup ids [{string.Join(", ", remaining.Select(move => move.CardId))}], second card still held {Player(game, SecondHolder).Hand.Any(card => card.Id == secondMarked)}.");

        void PlaceAndMark(int delayed, int issuer, int holder, int material)
        {
            var placement = Next(game);
            var action = game.GetLegalActions(Owner).Single(choice => choice.Kind == LegalActionKind.Indulgence &&
                choice.CardId == delayed && choice.TargetSeats.SequenceEqual([issuer]));
            Accept(game, new PlayCardCommand(Owner, delayed, action.TargetSeats, game.Revision, placement.PromptId, action.PlayedCardKind));
            Require(Next(game) is { SkillPrompt.SkillId: Qizhou } offer && offer.PlayerSeat == issuer &&
                game.CardMovements.Any(move => move.CardId == delayed && move.To == CardLocation.Judgment(issuer)),
                "The physical delayed trick enters the actual Qizhou owner's Judgment and opens their independent original mark.");
            Activate(game);
            Require(Next(game) is { SkillPrompt.SkillId: Qizhou } targets && targets.PlayerSeat == issuer, "The original source chooses the hand holder.");
            Answer(game, choice => choice.Targets.SequenceEqual([holder]));
            var cards = Next(game);
            var receipt = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.ShiHeQi is { Stage: ShiHqStage.Card }).ShiHeQi!;
            var slot = receipt.Materials.ToList().FindIndex(candidate => candidate.CardId == material);
            Require(cards is { SkillPrompt.SkillId: Qizhou } && cards.PlayerSeat == issuer && slot >= 0 &&
                cards.Choices.All(choice => choice.Cards.Count == 0), "The exact actual foreign material is offered as an opaque hand slot.");
            Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == "card" && choice.Parameters.GetValueOrDefault("slot") == slot.ToString());
            Require(Next(game) is { PlayerSeat: Owner, Kind: DecisionKind.PlayCard }, "The native delayed action and marked child return to the same actual Play.");
        }
    }

    private static GameEngine Start(ContentRegistry content)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 17, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } setup)
            Accept(game, new SelectGeneralCommand(setup.PlayerSeat, Generals[setup.PlayerSeat], game.Revision, setup.PromptId));
        Require(P(game) is { PlayerSeat: Owner, Kind: DecisionKind.PlayCard }, "The original owner reaches the first actual Play.");
        return game;
    }

    private static void ReachNextActualTurn(GameEngine game, DeferredTurnEndFrame ending)
    {
        for (var i = 0; i < 30; i++)
        {
            var events = game.Events.Select(entry => entry.Payload).ToList();
            var nextTurn = events.FindIndex(fact => fact is TurnStartedEvent { ActorSeat: FirstIssuer } start && start.TurnNumber == ending.TurnNumber + 1);
            if (nextTurn >= 0 && game.ResolutionStack.All(frame => frame.Id != ending.Id))
            {
                Require(events.FindLastIndex(fact => fact is ShiHqCleanupIssuedEvent { TurnOwner: Owner } cleanup && cleanup.Turn == ending.TurnNumber) < nextTurn,
                    "A cleanup for the original turn must be issued before the next actual turn begins.");
                return;
            }
            var result = game.Submit(new AdvanceOneStepCommand(game.Revision));
            if (!result.Accepted)
                throw new InvalidOperationException($"{Diagnostic()} {result.Error?.Message}");
        }
        throw new InvalidOperationException(Diagnostic());

        string Diagnostic()
        {
            var prompt = P(game);
            return $"The next actual turn did not start after ending frame {ending.Id} retired. Observed turn {game.State.TurnNumber}, " +
                $"phase {game.State.Phase}, prompt {prompt?.Kind}/{prompt?.PlayerSeat}/{prompt?.SkillPrompt?.SkillId}, " +
                $"cleanup ids [{string.Join(", ", Cleaned(game).Select(move => move.CardId))}], " +
                $"stack [{string.Join(", ", game.ResolutionStack.Select(frame => $"{frame.Id}/{frame.Kind}"))}].";
        }
    }

    private static PlayerSnapshot Player(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static CardMovementRecord[] Cleaned(GameEngine game) => game.CardMovements.Where(move => move.Reason.Value == Cleanup).ToArray();
    private static T[] Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();
    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }
    private static GameEngine Cold(GameCheckpoint checkpoint, ContentRegistry content) =>
        GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(checkpoint)), content);

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-mobile-shi-he-qi-cleanup-owner", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var catalog = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[{"id":"{{Watch}}","revision":1,"triggers":[{"id":"earlier-discard","window":"afterTurnEnded","subject":"owner",
                    "turnOwnerScope":"own","priority":1000,"optional":true,"effects":[
                      {"op":"selectAndMoveOwnedCard","target":"owner","chooserRef":{"kind":"owner"},"cardOwnerRef":{"kind":"owner"},
                       "zones":["hand"],"count":1,"destination":"discardPile","awaitMovementTriggers":true},
                      {"op":"chooseOption","target":"owner","resultBind":"paid","options":[{"id":"continue"}]}]}]}]}
                """, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object> { [Watch] = new { name = "先弃原实体", description = "在本回合结束后弃置一张自己的手牌。",
                        optionLabels = new Dictionary<string, string> { ["continue"] = "继续" } } } }));
            builder.AddSkill(new(Watch, catalog.Presentations[Watch].Name, catalog.Presentations[Watch].Description)
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            CharacterFixtureContent.Register(builder, Hero);
            builder.AddGeneral(new(Generals[Owner], "实际结束角色", "supporter", Watch, "wei", 6));
            builder.AddGeneral(new(Generals[SecondIssuer], "第二绮胄来源", "supporter", Qizhou, "shu", 6));
            builder.AddGeneral(new(Generals[SecondHolder], "原牌持有人", "supporter", "standard:none", "qun", 6));
            builder.AddDeck(new(Deck, "固定入判和手牌", InitialHandSize: 3, DrawPerTurn: 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "绮胄应机原结束", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
