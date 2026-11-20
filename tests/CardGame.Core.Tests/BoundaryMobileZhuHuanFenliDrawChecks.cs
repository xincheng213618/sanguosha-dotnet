using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class BoundaryMobileZhuHuanFenliDrawChecks
{
    private const string ZhuHuan = "boundary:zhu-huan-mobile", Fenli = "boundary:fenli-mobile";
    private const string Zenrun = "ol:zenrun", YaDan = "ol:ya-dan";
    private const string Mode = "identity:boundary-mobile-fenli-draw", Deck = "fixture:boundary-mobile-fenli-draw-deck";
    private const string SkipDraw = "skip-draw-most-hand", SkipPlay = "skip-play-most-hp";
    private const int Owner = 0;

    internal static void SkippedOwnedFenliDrawDoesNotEndAnActualDrawCold()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        Require(registry.ProgramDependencies.HasTriggerWindow(SkillProgramTriggerWindow.NativeDrawStarting) &&
            registry.ProgramDependencies.RequiresFact(ProgramTrackedFact.ActualPhaseEnd),
            "The real Zenrun and Qingya definitions enable owned Draw and typed phase endings in this fixture.");
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, ModeId = Mode,
            HumanSeat = Owner, HumanRole = Role.Lord, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, prompt => prompt.Kind == DecisionKind.SelectGeneral);
        Accept(game, new SelectGeneralCommand(Owner, ZhuHuan, game.Revision, P(game)!.PromptId));
        Reach(game, IsFenliOffer);

        var prompt = P(game)!;
        var turn = game.State.TurnNumber;
        var draw = game.ResolutionStack.OfType<DrawPhaseObligationFrame>().Single();
        var start = game.ResolutionStack.OfType<ProgramLifecycleTriggerWindowFrame>().Single();
        var phase = draw.DiscardRecoveryPhase ?? throw new InvalidOperationException("The owned Draw has no phase token.");
        var hand = game.CreateSnapshot(Owner).Players[Owner].Hand.Select(card => card.Id).ToArray();
        Require(turn == 1 && hand.Length == 4 && game.CreateSnapshot(Owner).Players.All(player => player.HandCount == hand.Length) &&
            draw is { OwnerSeat: Owner, IsExtra: false, Skipped: false, Stage: DrawPhaseObligationStage.Drawing } &&
            start is { OwnerSeat: Owner, Window: SkillProgramTriggerWindow.DrawPhaseStarting } &&
            start.Candidates[start.CandidateIndex] is { SkillId: Fenli, BindingId: SkipDraw, OwnerSeat: Owner } &&
            draw.ActiveWindowFrameId == start.Id && start.ResumeDrawPhaseObligationFrameId == draw.Id &&
            phase is { Kind: ActualDiscardRecoveryPhaseKind.Draw, ActorSeat: Owner, ActualTurnOwnerSeat: Owner } &&
            phase.TurnNumber == turn && Facts<ActualDiscardRecoveryPhaseStartedEvent>(game).Count(fact => fact.Phase == phase) == 1 &&
            Facts<ActualPhaseEndedEvent>(game).Any(fact => fact.Phase.TurnNumber == turn &&
                fact.Phase is { Kind: ActualDiscardRecoveryPhaseKind.Judgment, ActorSeat: Owner }) &&
            !game.ResolutionStack.OfType<NativeDrawAttemptFrame>().Any(),
            "Zhu Huan ties for the largest hand and receives the real Fenli offer on the original owned Draw before any attempt.");

        game = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(P(game)?.PromptId == prompt.PromptId && game.ResolutionStack.OfType<DrawPhaseObligationFrame>().Single() == draw &&
            game.ResolutionStack.OfType<ProgramLifecycleTriggerWindowFrame>().Single().Id == start.Id &&
            game.CreateSnapshot(Owner).Players[Owner].Hand.Select(card => card.Id).SequenceEqual(hand),
            "Cold restore preserves the original Draw token, owned producer, optional prompt and cards in hand.");
        Activate(game);

        Reach(game, next => IsFenliOffer(next) || next is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner });
        Require(IsFenliOffer(P(game)!), "The fixture must exercise the independent after-Draw offer to skip Play.");
        var playOffer = game.ResolutionStack.OfType<ProgramLifecycleTriggerWindowFrame>().Single();
        Require(playOffer.Window == SkillProgramTriggerWindow.AfterNormalDraw &&
            playOffer.Candidates[playOffer.CandidateIndex].BindingId == SkipPlay,
            "The later Fenli offer is the independent opportunity to skip Play.");
        var playPromptId = P(game)!.PromptId;
        game = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(P(game)?.PromptId == playPromptId && game.ResolutionStack.OfType<ProgramLifecycleTriggerWindowFrame>().Single().Id == playOffer.Id &&
            Facts<DrawPhaseSkippedEvent>(game).Count(fact => fact.FrameId == draw.Id) == 1,
            "Cold restore after the paid skip returns through the same after-Draw Play offer.");
        Skip(game);
        Reach(game, next => next is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner });

        var skipped = Facts<ActualPhaseSkippedEvent>(game).Single(fact => fact.Kind == ActualDiscardRecoveryPhaseKind.Draw);
        var substitution = Facts<ProgramTurnPhaseSubstitutedEvent>(game).Single();
        var drawComplete = Facts<ActualDrawPhaseCompletedEvent>(game).Single();
        Require(skipped == new ActualPhaseSkippedEvent(turn, Owner, Owner, ActualDiscardRecoveryPhaseKind.Draw, null, 0, false) &&
            substitution is { OwnerSeat: Owner, SkillId: Fenli, BindingId: SkipDraw,
                Window: SkillProgramTriggerWindow.DrawPhaseStarting, SkippedPhase: SkillProgramTurnPhase.Draw } &&
            substitution.ActualTurnNumber == turn &&
            Facts<DrawPhaseSkippedEvent>(game).Single() == new DrawPhaseSkippedEvent(draw.Id, Owner, turn, false) &&
            drawComplete == new ActualDrawPhaseCompletedEvent(draw.Id, Owner, turn, false, true, 0) &&
            game.CardMovements.All(move => move.Reason != CardMoveReasons.Draw) &&
            game.CreateSnapshot(Owner).Players[Owner].Hand.Select(card => card.Id).SequenceEqual(hand) &&
            game.State.TurnNumber == turn && game.State.CurrentSeat == Owner && game.State.Phase == TurnPhase.Play,
            "The accepted Fenli skips its original owned Draw once, moves zero draw cards and reaches the same turn's Play.");

        var falseEnding = Facts<ActualPhaseEndingEvent>(game).Where(fact => fact.Phase == phase).ToArray();
        var falseEnded = Facts<ActualPhaseEndedEvent>(game).Where(fact => fact.Phase == phase).ToArray();
        Require(falseEnding.Length == 0 && falseEnded.Length == 0,
            $"Fenli's skipped Draw token {phase.Token} must not open or finish an actual phase-ending boundary. Observed {falseEnding.Length} opening and {falseEnded.Length} completion events.");
    }

    private static bool IsFenliOffer(PendingDecision prompt) => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Fenli } &&
        prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");

    private static T[] Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-boundary-mobile-fenli-draw", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, ZhuHuan, YaDan);
            var sunHong = CharacterFixtureContent.EmbeddedProgramBundle("ol-sun-hong");
            var zenrun = sunHong.Presentations[Zenrun];
            builder.AddSkill(new(Zenrun, zenrun.Name, zenrun.Description)
                { Program = sunHong.Programs[Zenrun], ProgramPresentation = zenrun });
            var peers = Enumerable.Range(1, 3).Select(seat => $"fixture:fenli-peer-{seat}").ToArray();
            foreach (var peer in peers)
                builder.AddGeneral(new(peer, "同桌", "supporter", "standard:none", "wei", 4));
            builder.AddDeck(new(Deck, "奋励固定闪牌堆", 4, 2, [new("standard:dodge", 48)]));
            builder.AddMode(new(Mode, "奋励跳过原摸牌阶段", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                Deck, GeneralCandidateCount: 4, GeneralPoolIds: [ZhuHuan, .. peers]));
        }
    }
}
