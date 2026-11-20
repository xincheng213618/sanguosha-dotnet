using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlHuangChengYanJiezhenChecks
{
    private const string OwnerGeneral = "ol:huang-cheng-yan", HongjiGeneral = "ol:zhang-shi-ping";
    private const string FirstGeneral = "classic:liu-bei", SecondGeneral = "classic:hua-tuo";
    private const string WatchGeneral = "classic:deng-ai", Tuntian = "classic:tuntian";
    private const string Jiezhen = "ol:jiezhen", Zecai = "ol:zecai", Hongji = "ol:hongji", Bazhen = "classic:bazhen";
    private const string FirstSkill = "classic:rende", SecondSkill = "classic:qingnang";
    private const string Mode = "identity:classic-jiezhen-two-plays", Deck = "fixture:jiezhen-two-plays-deck";
    private const string TakeReason = "skill-program.ol:jiezhen.jiezhen-take";
    private const int Owner = 0, Issuer = 1, First = 3, Second = 2;

    internal static void TwoActualPlaysRestoreBothConversionsNextTurnCold()
    {
        VerifyTwoRestorations(watchFirstTake: false);
        VerifyTwoRestorations(watchFirstTake: true);
    }

    private static void VerifyTwoRestorations(bool watchFirstTake)
    {
        string[] generals = [OwnerGeneral, HongjiGeneral, SecondGeneral, watchFirstTake ? WatchGeneral : FirstGeneral];
        var firstSkill = watchFirstTake ? Tuntian : FirstSkill;
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture(generals));
        var game = Start(content, generals);
        Reach(game, IsHongjiOffer);
        var turn = game.State.TurnNumber;
        Require(game.State.CurrentSeat == Owner && View(game, Owner).HandCount ==
            game.CreateSnapshot(Owner).Players.Where(player => player.IsAlive).Max(player => player.HandCount),
            "Real Hongji qualifies at Huang Chengyan's actual Preparation on the tied maximum opening hand.");
        Activate(game);
        Reach(game, prompt => prompt is { PlayerSeat: Issuer, SkillPrompt.SkillId: Hongji } && prompt.Choices.Any(IsPlayPromise));
        Answer(game, IsPlayPromise);
        Reach(game, IsJiezhenOffer);
        var ordinary = OwnerPlayPhases(game, turn).Single();
        var promise = Facts<ZhangShiPingHongjiGrantedEvent>(game).Single();
        Require(promise is { RecipientSeat: Owner, Source.OwnerSeat: Issuer, Phase: TurnPhase.Play } && promise.ActualTurn == turn &&
            Facts<ProgramPhaseScheduledEvent>(game).All(fact => fact.SkillId != Hongji),
            "The actual Preparation promise has not started the extra Play before the first conversion.");

        var first = Convert(game, First);
        Require(first.ReplacedSkillIds.Contains(firstSkill) && Converted(game, First, firstSkill) && HasSkill(game, Second, SecondSkill),
            "The original ordinary Play changes only the first target's replaceable skill into the real Bazhen grant.");
        EndPlay(game);
        Reach(game, IsJiezhenOffer);
        var consumed = Facts<ZhangShiPingHongjiConsumedEvent>(game).Single();
        var schedule = Facts<ProgramPhaseScheduledEvent>(game).Single(fact => fact is { SkillId: Hongji, Phase: TurnPhase.Play, Started: true });
        Require(OwnerPlayPhases(game, turn) is [var original, var extra] && original == ordinary && extra.Token > ordinary.Token &&
            consumed.PromiseFrameId == promise.FrameId && schedule.FrameId == consumed.FrameId && Facts<ZhangShiPingHongjiReturnedEvent>(game).Length == 0,
            "Hongji enters a second real Play on a distinct actual phase key in the same turn.");

        var second = Convert(game, Second);
        var firstHand = HandIds(game, First);
        var secondHand = HandIds(game, Second);
        Require(first.FrameId != second.FrameId && second.ReplacedSkillIds.Contains(SecondSkill) && Converted(game, First, firstSkill) &&
            Converted(game, Second, SecondSkill) && Facts<ProgramJiezhenConvertedEvent>(game).Select(fact => fact.TargetSeat).SequenceEqual([First, Second]) &&
            Facts<ProgramJiezhenRestoredEvent>(game).Length == 0 && Facts<JudgmentResolvedEvent>(game).Length == 0,
            "The extra Play converts Hua Tuo separately, and both original conversions remain live without a Bagua judgment.");

        game = Cold(game, content);
        Require(Converted(game, First, firstSkill) && Converted(game, Second, SecondSkill),
            "Cold replay retains both pending conversions and their two different original targets.");
        EndPlay(game);
        if (watchFirstTake)
        {
            ReachNextOwnerPlay(game, turn, stopAtFirstLoss: true);
            Require(IsTuntianOffer(P(game)!),
                $"The first restored Deng Ai must see the real Tuntian loss child before Play. Observed {P(game)?.Kind}/{P(game)?.SkillPrompt?.SkillId}.");
            var promptId = P(game)!.PromptId;
            var firstRestore = Facts<ProgramJiezhenRestoredEvent>(game).Single();
            Require(firstRestore.TargetSeat == First && firstHand.Contains(firstRestore.TakenCardId) &&
                HasSkill(game, First, Tuntian) && Converted(game, Second, SecondSkill) && HandIds(game, Owner).Contains(firstRestore.TakenCardId),
                "The first target's restored Tuntian observes the real hand loss after its take and before the second conversion restores.");
            var loss = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(window =>
                window.Batch.ParentFrameId == firstRestore.FrameId && window.Batch.Movements.Any(move =>
                    move.CardId == firstRestore.TakenCardId && move.From == CardLocation.Hand(First) && move.Reason.Value == TakeReason));
            game = Cold(game, content);
            Require(P(game)?.PromptId == promptId && Converted(game, Second, SecondSkill) &&
                game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Any(window => window.Id == loss.Id && window.Batch.ParentFrameId == firstRestore.FrameId),
                "Cold replay resumes the same original loss child while the second restoration remains pending.");
            Skip(game);
        }
        ReachNextOwnerPlay(game, turn);

        var restored = Facts<ProgramJiezhenRestoredEvent>(game);
        var nextTurn = Facts<TurnStartedEvent>(game).Single(fact => fact.ActorSeat == Owner && fact.TurnNumber > turn);
        Require(restored.Select(fact => fact.TargetSeat).SequenceEqual([First, Second]) && HasSkill(game, First, firstSkill) &&
            HasSkill(game, Second, SecondSkill) && !HasSkill(game, First, Bazhen) && !HasSkill(game, Second, Bazhen),
            "Both original Jiezhen conversions must restore once at the same next actual turn start. " +
            $"Observed restored seats [{string.Join(", ", restored.Select(fact => fact.TargetSeat))}].");

        Require(restored[0].FrameId == restored[1].FrameId && restored.All(fact => fact is { SkillId: Jiezhen, BindingId: "jiezhen-restore-turn", OwnerSeat: Owner }) &&
            restored[0].RestoredSkillIds.SequenceEqual(first.ReplacedSkillIds) && restored[1].RestoredSkillIds.SequenceEqual(second.ReplacedSkillIds) &&
            firstHand.Contains(restored[0].TakenCardId) && secondHand.Contains(restored[1].TakenCardId) &&
            Facts<ProgramBindingResolvedEvent>(game).Count(fact => fact.FrameId == restored[0].FrameId && fact is
                { SkillId: Jiezhen, BindingId: "jiezhen-restore-turn", Window: SkillProgramTriggerWindow.TurnStartBeforeNormalFlow, Completed: true }) == 1,
            "One original turn-start trigger restores the two original skill sets and takes one original card from each target.");
        var gains = game.CardMovements.Where(move => move.Reason.Value == TakeReason).ToArray();
        Require(gains is [var firstPaid, var firstDelivered, var secondPaid, var secondDelivered] && gains.All(move => move.TurnNumber == nextTurn.TurnNumber) &&
            firstPaid.CardId == restored[0].TakenCardId && firstPaid.From == CardLocation.Hand(First) && firstPaid.To == CardLocation.Processing &&
            firstDelivered.CardId == firstPaid.CardId && firstDelivered.From == CardLocation.Processing && firstDelivered.To == CardLocation.Hand(Owner) &&
            secondPaid.CardId == restored[1].TakenCardId && secondPaid.From == CardLocation.Hand(Second) && secondPaid.To == CardLocation.Processing &&
            secondDelivered.CardId == secondPaid.CardId && secondDelivered.From == CardLocation.Processing && secondDelivered.To == CardLocation.Hand(Owner) &&
            firstDelivered.Sequence < secondPaid.Sequence && Facts<JudgmentResolvedEvent>(game).Length == 0,
            "The first original restoration delivers its physical card before the second pays, with no judgment resolving either conversion.");
    }

    private static ProgramJiezhenConvertedEvent Convert(GameEngine game, int target)
    {
        Activate(game);
        Reach(game, prompt => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Jiezhen } && prompt.Choices.Any(choice => Action(choice) == "select-target"));
        Answer(game, choice => Action(choice) == "select-target" && choice.Targets.SequenceEqual([target]));
        Reach(game, prompt => prompt is { PlayerSeat: Owner, Kind: DecisionKind.PlayCard });
        return Facts<ProgramJiezhenConvertedEvent>(game).Single(fact => fact.TargetSeat == target);
    }

    private static void ReachNextOwnerPlay(GameEngine game, int originalTurn, bool stopAtFirstLoss = false)
    {
        for (var step = 0; step < 16; step++)
        {
            Reach(game, prompt => prompt.Kind == DecisionKind.PlayCard || IsHongjiOffer(prompt) || IsJiezhenOffer(prompt) ||
                prompt.SkillPrompt?.SkillId == Zecai || stopAtFirstLoss && IsTuntianOffer(prompt));
            var prompt = P(game)!;
            if (stopAtFirstLoss && IsTuntianOffer(prompt))
                return;
            if (game.State.CurrentSeat == Owner && game.State.TurnNumber > originalTurn && (IsJiezhenOffer(prompt) || prompt.Kind == DecisionKind.PlayCard))
                return;
            if (prompt.Kind == DecisionKind.PlayCard)
                EndPlay(game);
            else if (prompt.SkillPrompt?.SkillId == Zecai)
                Answer(game, choice => Action(choice) == "zecai-decline");
            else
                Skip(game);
        }
        throw new InvalidOperationException("The fixed game did not reach Huang Chengyan's next actual Play after the two original conversions.");
    }

    private static bool IsHongjiOffer(PendingDecision prompt) => prompt is { PlayerSeat: Issuer, SkillPrompt.SkillId: Hongji } &&
        prompt.Choices.Any(choice => Action(choice) == "activate");
    private static bool IsJiezhenOffer(PendingDecision prompt) => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Jiezhen } &&
        prompt.Choices.Any(choice => Action(choice) == "activate");
    private static bool IsTuntianOffer(PendingDecision prompt) => prompt is { PlayerSeat: First, SkillPrompt.SkillId: Tuntian } &&
        prompt.Choices.Any(choice => Action(choice) == "activate");
    private static bool IsPlayPromise(PromptChoice choice) => choice.Parameters.GetValueOrDefault("branch") == "play" && choice.Targets.SequenceEqual([Owner]);
    private static string? Action(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action");
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static bool HasSkill(GameEngine game, int seat, string skill) => View(game, seat).Skills?.Any(item => item.ContentId == skill) == true;
    private static bool Converted(GameEngine game, int seat, string skill) => HasSkill(game, seat, Bazhen) && !HasSkill(game, seat, skill);
    private static int[] HandIds(GameEngine game, int seat) => View(game, seat).Hand.Select(card => card.Id).ToArray();
    private static ActualDiscardRecoveryPhaseKey[] OwnerPlayPhases(GameEngine game, int turn) =>
        Facts<ActualDiscardRecoveryPhaseStartedEvent>(game).Select(fact => fact.Phase).Where(phase =>
            phase is { ActorSeat: Owner, ActualTurnOwnerSeat: Owner, Kind: ActualDiscardRecoveryPhaseKind.Play } && phase.TurnNumber == turn).ToArray();
    private static T[] Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();

    private static void EndPlay(GameEngine game)
    {
        var prompt = P(game)!;
        Accept(game, new EndPlayPhaseCommand(prompt.PlayerSeat, game.Revision, prompt.PromptId));
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold replay preserves the original Hongji phase schedule, both changed skill sets and every player view.");
        return restored;
    }

    private static GameEngine Start(ContentRegistry content, IReadOnlyList<string> generals)
    {
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 47, PlayerCount = 4, ModeId = Mode,
            HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, content);
        Accept(game, new StartGameCommand());
        Reach(game, prompt => prompt.Kind == DecisionKind.SelectGeneral || IsHongjiOffer(prompt));
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, prompt => prompt.Kind == DecisionKind.SelectGeneral || IsHongjiOffer(prompt));
        }
        return game;
    }

    private sealed class Fixture(IReadOnlyList<string> generals) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-huang-cheng-yan-jiezhen", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, [.. generals, "classic:wolong-zhuge-liang", "classic:huang-yueying"]);
            builder.AddDeck(new(Deck, "固定解阵实体牌", 4, 0, [])
            {
                PhysicalCards = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Club, 2), 48).ToArray()
            });
            builder.AddMode(new(Mode, "解阵两次实际出牌阶段", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                Deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }
}
