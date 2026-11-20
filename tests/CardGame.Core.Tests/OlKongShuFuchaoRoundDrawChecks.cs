using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlKongShuFuchaoRoundDrawChecks
{
    private const string Hero = "ol:kong-shu", Fuchao = "ol:fuchao", Watcher = "fixture:fuchao-native-draw";
    private const string Mode = "identity:classic-fuchao-round-draw", Deck = "fixture:fuchao-round-deck";
    private const string DrawReason = "skill-program.kong-shu.fuchao.draw", DiscardReason = "skill-program.kong-shu.fuchao.discard";
    private const int Owner = 0, Unchains = 1, Discards = 2, LastActor = 3;
    private static readonly string[] Generals = [Hero, "fixture:fuchao-unchains", "fixture:fuchao-discards", "fixture:fuchao-closer"];

    internal static void FrozenDrawQueueAndLiveDiscardCountAfterNativeChildCold()
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = Start(content);
        var chain = game.CreateSnapshot(Owner).Players[Owner].Hand[0].Id;
        var action = game.GetLegalActions(Owner).First(candidate => candidate.CardId == chain &&
            candidate.Kind == LegalActionKind.IronChain && candidate.TargetSeats.SequenceEqual([Unchains, Discards]));
        Accept(game, new PlayCardCommand(Owner, chain, action.TargetSeats, game.Revision, P(game)!.PromptId, CardKind.IronChain));
        Reach(game, prompt => IsPlay(prompt, Owner));
        Require(Chained(game).SequenceEqual([Unchains, Discards]) &&
            Facts<CardUseFinishedEvent>(game).Count(fact => fact.CardId == chain && fact.CardKind == CardKind.IronChain) == 1,
            "The original physical Iron Chain settles once and leaves exactly the two foreign seats chained.");

        for (var seat = Owner; seat <= LastActor; seat++)
        {
            Reach(game, prompt => IsPlay(prompt, seat));
            Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
        }
        Reach(game, prompt => IsBeforeDraw(prompt) || IsDiscard(prompt));
        var round = Facts<RoundEndingStartedEvent>(game).Single(fact => fact.RoundNumber == 1);
        var started = Facts<KongShuStartedEvent>(game).Single(fact => fact.Source.SkillId == Fuchao);
        var frozen = Facts<KongShuDrawRecipientFrozenEvent>(game).Where(fact => fact.FrameId == started.FrameId).ToArray();
        Require(round.ActorSeat == LastActor && started.ActualTurn == round.ActualTurnNumber && started.TurnOwner == LastActor &&
            frozen.Select(fact => fact.RecipientSeat).SequenceEqual([Owner, Unchains, Discards]),
            "The true first RoundEnding freezes one owner share and both original chained recipients in table order.");
        Require(IsBeforeDraw(P(game)!),
            $"Fuchao must open the frozen foreign recipient's native Draw1 window before moving its card. " +
            $"Observed draw recipients [{string.Join(",", Draws(game).Select(move => move.To.OwnerSeat))}], next prompt '{P(game)!.Prompt}'.");

        var attempt = game.ResolutionStack.OfType<NativeDrawAttemptFrame>().Single();
        var parent = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == started.FrameId);
        Require(attempt.Context.ParentFrameId == parent.Id && attempt.Context.RecipientSeat == Unchains &&
            attempt.Context.RequestedCount == 1 && attempt.Context.Reason.Value == DrawReason &&
            attempt.Context.ActualTurnNumber == round.ActualTurnNumber && attempt.Context.ActualTurnOwnerSeat == LastActor &&
            attempt.Context.ActualPhase is null && attempt.Return.Kind == NativeDrawAttemptReturnKind.ProgramOperation &&
            parent.KongShu?.DrawRecipients.SequenceEqual([Owner, Unchains, Discards]) == true &&
            Draws(game).Select(move => move.To).SequenceEqual([CardLocation.Hand(Owner)]) &&
            !Facts<KongShuDiscardRecipientFrozenEvent>(game).Any(fact => fact.FrameId == parent.Id),
            "The genuine native prompt belongs to the unpaid second Draw1 within the original round program. Only the owner has drawn, and X is still unset.");

        var promptId = P(game)!.PromptId;
        var movements = game.CardMovements.ToArray();
        game = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(P(game)?.PromptId == promptId && P(game)?.PlayerSeat == Unchains && game.CardMovements.SequenceEqual(movements) &&
            game.ResolutionStack.OfType<NativeDrawAttemptFrame>().Single().Context == attempt.Context,
            "Cold restore keeps the original foreign Draw1 and its exact before-draw prompt without another payment.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        Reach(game, IsDiscard);

        var draws = Draws(game);
        var discard = Facts<KongShuDiscardRecipientFrozenEvent>(game).Single(fact => fact.FrameId == parent.Id);
        var receipt = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == parent.Id).KongShu!;
        Require(Facts<NativeDrawAttemptDecidedEvent>(game).Count(fact => fact.AttemptFrameId == attempt.Id &&
                fact.ParentFrameId == parent.Id && fact.RecipientSeat == Unchains && fact.RequestedCount == 1 && !fact.Replaced) == 1 &&
            draws.Select(move => move.To).SequenceEqual([CardLocation.Hand(Owner), CardLocation.Hand(Unchains), CardLocation.Hand(Discards)]) &&
            draws.Select(move => move.CardId).Distinct().Count() == 3 && Chained(game).SequenceEqual([Discards]) &&
            discard.RecipientSeat == Discards && discard.X == 1 && receipt.DiscardCount == 1 && P(game)?.PlayerSeat == Discards,
            "The unchained recipient still draws its frozen share. Once all three physical draws finish, only the remaining chained seat owes the new X of one.");

        var paid = draws[^1].CardId;
        Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == "pick" && choice.Cards.SequenceEqual([paid]));
        Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == "discard");
        Reach(game, prompt => IsPlay(prompt, Owner));

        var payment = Facts<NativeLogicalDiscardInvocationRecordedEvent>(game).Single(fact => fact.ParentFrameId == parent.Id);
        Require(payment.ExecutorSeat == Discards && payment.ActualCount == 1 && payment.HandCount == 1 &&
            game.CardMovements.Count(move => move.CardId == paid && move.From == CardLocation.Hand(Discards) &&
                move.To == CardLocation.DiscardPile && move.Reason.Value == DiscardReason) == 1 &&
            Facts<KongShuCompletedEvent>(game).Count(fact => fact.FrameId == parent.Id && fact.Applied) == 1 &&
            Facts<RoundEndedEvent>(game).Count(fact => fact.BoundaryFrameId == round.BoundaryFrameId) == 1 &&
            Facts<RoundStartedEvent>(game).Select(fact => fact.RoundNumber).SequenceEqual([1, 2]),
            "The only actual discard settles its chosen entity and returns the original Fuchao and round boundary once.");
    }

    private static bool IsPlay(PendingDecision prompt, int seat) => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat;
    private static bool IsBeforeDraw(PendingDecision prompt) => prompt is { PlayerSeat: Unchains, SkillPrompt.SkillId: Watcher } &&
        prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
    private static bool IsDiscard(PendingDecision prompt) =>
        prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "kong-shu");
    private static T[] Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();
    private static int[] Chained(GameEngine game) => game.CreateSnapshot(Owner).Players.Where(player => player.IsChained).Select(player => player.Seat).ToArray();
    private static CardMovementRecord[] Draws(GameEngine game) => game.CardMovements.Where(move =>
        move.Reason.Value == DrawReason && move.From == CardLocation.DrawPile).ToArray();

    private static GameEngine Start(ContentRegistry content)
    {
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 47, PlayerCount = 4, ModeId = Mode, HumanSeat = Owner,
            HumanSeats = [Owner, Unchains, Discards, LastActor], HumanRole = Role.Lord, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, content);
        Accept(game, new StartGameCommand());
        Reach(game, prompt => prompt.Kind is DecisionKind.SelectGeneral or DecisionKind.PlayCard);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, prompt => prompt.Kind is DecisionKind.SelectGeneral or DecisionKind.PlayCard);
        }
        Require(IsPlay(P(game)!, Owner), "Kong Shu owns the first actual Play.");
        return game;
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-kong-shu-fuchao-round-draw", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            var trigger = new
            {
                id = "before-draw", window = "nativeDrawStarting", subject = "owner", optional = false, isSkillInvocation = false,
                usageScope = "game", usageLimit = 1,
                effects = new object[]
                {
                    new { op = "chooseOption", target = "owner", resultBind = "chosen", options = new[] { new { id = "continue" } } },
                    new { op = "setChainedState", target = "owner", chained = false }
                }
            };
            var rules = new { schemaVersion = SkillProgramCatalog.RulesSchemaVersion,
                skills = new[] { new { id = Watcher, revision = 1, triggers = new[] { trigger } } } };
            var labels = new Dictionary<string, object> { [Watcher] = new { name = "覆巢原生摸牌观察", description = "在实际摸牌前解除连环。",
                optionLabels = new Dictionary<string, string> { ["continue"] = "解除连环并继续摸牌" } } };
            var catalog = SkillProgramCatalog.Load(JsonSerializer.Serialize(rules), JsonSerializer.Serialize(new
                { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion, skills = labels }));
            builder.AddSkill(new(Watcher, catalog.Presentations[Watcher].Name, catalog.Presentations[Watcher].Description)
                { Program = catalog.Programs[Watcher], ProgramPresentation = catalog.Presentations[Watcher] });
            builder.AddGeneral(new(Generals[Unchains], "先解除连环", "supporter", Watcher, "wei", 4));
            builder.AddGeneral(new(Generals[Discards], "仍连环", "supporter", "standard:none", "wei", 4));
            builder.AddGeneral(new(Generals[LastActor], "轮末座位", "supporter", "standard:none", "wei", 4));
            builder.AddDeck(new(Deck, "固定覆巢实体牌", 2, 0, []) { PhysicalCards = Enumerable.Repeat(
                new ContentDeckPhysicalCard("standard:iron_chain", Suit.Club, 8), 40).ToArray() });
            builder.AddMode(new(Mode, "覆巢真实轮末", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
