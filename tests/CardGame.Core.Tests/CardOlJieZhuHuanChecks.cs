using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardOlJieZhuHuanChecks
{
    private const string General = "card:ol-jie-zhu-huan";
    private const string Fenli = "card:ol-jie-fenli";
    private const string Pingkou = "card:ol-jie-pingkou";
    private const string Prevention = "fixture:ol-jie-zhu-huan-prevention";
    private const string SkipJudgment = "fixture:ol-jie-zhu-huan-skip-judgment";
    private const string InsertPlay = "fixture:ol-jie-zhu-huan-insert-play";
    private const string Mode = "identity:fixture-ol-jie-zhu-huan";
    private const string Deck = "fixture:ol-jie-zhu-huan-deck";
    private const int Owner = 0, Plain = 1, Protected = 2, Unchosen = 3;

    private static readonly string[] Generals =
        [General, "fixture:ol-jie-zhu-huan-plain", "fixture:ol-jie-zhu-huan-protected", "fixture:ol-jie-zhu-huan-unchosen"];

    public static void FenliSkipsEmptyEquipmentTieAndPingkouResolvesChosenTargets()
    {
        var registryWithPool = StandardContentRegistry.CreateWithClassicGenerals();
        Require(registryWithPool.Generals[General] is { BaseHp: 4, FactionId: "wu" } general &&
            general.SkillIds.SequenceEqual([Fenli, Pingkou]) &&
            registryWithPool.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(General),
            "The distinct OL four-HP general is selectable in the eight-player identity pool.");

        var (game, registry) = Start(Stock());
        var turn = game.State.TurnNumber;
        var hand = Hand(game, Owner);
        Require(game.CreateSnapshot(Owner).Players.All(player => player.HandCount == hand.Length),
            "All seats have the same hand count before Draw.");
        AnswerFenli(game, apply: true);
        AnswerFenli(game, apply: false);
        EndPlay(game, Owner);

        Require(IsOffer(WaitForPrompt(game), Fenli) &&
            game.CreateSnapshot(Owner).Players.All(player => player.Equipment.Count == 0),
            "Every living seat has an empty equipment area as the Discard phase approaches.");
        game = Cold(game, registry);
        AnswerFenli(game, apply: true);
        var offer = WaitForPrompt(game);
        Require(IsOffer(offer, Pingkou) &&
            Skipped(game, turn).SequenceEqual([ActualDiscardRecoveryPhaseKind.Draw, ActualDiscardRecoveryPhaseKind.Discard]) &&
            !Facts<TurnEndedEvent>(game).Any(item => item.TurnNumber == turn && item.ActorSeat == Owner) &&
            Hand(game, Owner).SequenceEqual(hand),
            "The zero-equipment tie permits Fenli, and Pingkou sees the two actual skips without a Draw or a forced discard.");

        var beforeDamage = game.Events.Count;
        var beforeMovement = game.CardMovements.Count;
        var oldPlainHp = game.CreateSnapshot(Owner).Players[Plain].Hp;
        var oldProtectedHp = game.CreateSnapshot(Owner).Players[Protected].Hp;
        Activate(game);
        SelectTargets(game, maximum: 2, Protected, Plain);

        var reward = WaitForPrompt(game);
        var facts = game.Events.Skip(beforeDamage).Select(item => item.Payload).ToArray();
        var resolvedSeats = facts.Select(item => item switch
        {
            DamageAppliedEvent { SourceSeat: Owner } applied => (int?)applied.TargetSeat,
            ProgramDamagePreventedEvent { SkillId: Prevention, SourceSeat: Owner } stopped => stopped.TargetSeat,
            _ => null
        }).Where(seat => seat.HasValue);
        Require(reward.PlayerSeat == Owner && reward.SkillPrompt?.SkillId == Pingkou &&
            resolvedSeats.SequenceEqual([Plain, Protected]) &&
            facts.OfType<DamageAppliedEvent>().ToArray() is [{ SourceSeat: Owner, TargetSeat: Plain, Amount: 1 }] &&
            facts.OfType<ProgramDamagePreventedEvent>().Any(item => item.SkillId == Prevention && item.TargetSeat == Protected) &&
            game.CreateSnapshot(Owner).Players[Plain].Hp == oldPlainHp - 1 &&
            game.CreateSnapshot(Owner).Players[Protected].Hp == oldProtectedHp &&
            !OwnerDraws(game, beforeMovement).Any(),
            "Pingkou settles one request per chosen seat in table order, respects prevention and offers one reward after the damage finishes.");

        game = Cold(game, registry);
        DeclineReward(game);
        Require(WaitForPrompt(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: Plain } &&
            !OwnerDraws(game, beforeMovement).Any(),
            "Declining the reward creates no draws or repeated phase and the next participant can play.");
        Cold(game, registry);
    }

    public static void PingkouCanExecuteDrawSkippedBySupplyShortage()
    {
        var stock = Stock();
        var (probe, _) = Start(stock);
        var supply = Hand(probe, Plain)[0];
        stock[supply - 1] = new("standard:supply_shortage", Suit.Heart, 9);

        var (game, registry) = Start(stock);
        AnswerFenli(game, apply: false);
        AnswerFenli(game, apply: false);
        EndPlay(game, Owner);
        AnswerFenli(game, apply: false);

        var peerPlay = WaitForPrompt(game);
        Require(peerPlay is { Kind: DecisionKind.PlayCard, PlayerSeat: Plain },
            "The adjacent participant reaches Play with the physical delayed trick.");
        var action = game.GetLegalActions(Plain).Single(item => item.CardId == supply &&
            item.Kind == LegalActionKind.SupplyShortage && item.TargetSeats.SequenceEqual([Owner]));
        Accept(game, new PlayCardCommand(Plain, supply, action.TargetSeats, game.Revision, peerPlay.PromptId));
        foreach (var seat in new[] { Plain, Protected, Unchosen })
            EndPlay(game, seat);

        var resumed = WaitForPrompt(game);
        var turn = game.State.TurnNumber;
        Require(IsOffer(resumed, Fenli) && turn > 1 &&
            Skipped(game, turn).SequenceEqual([ActualDiscardRecoveryPhaseKind.Draw]) &&
            Facts<DelayedCardResolvedEvent>(game).Any(item => item.CardId == supply && item.TargetSeat == Owner &&
                item.CardKind == CardKind.SupplyShortage && item.SkippedDrawPhase),
            "The non-Club judgment records a real Draw skip before the independent Fenli Play offer.");
        AnswerFenli(game, apply: false);
        EndPlay(game, Owner);
        AnswerFenli(game, apply: true);
        Require(IsOffer(WaitForPrompt(game), Pingkou) &&
            Skipped(game, turn).SequenceEqual([ActualDiscardRecoveryPhaseKind.Draw, ActualDiscardRecoveryPhaseKind.Discard]),
            "Pingkou counts both the delayed trick's skip and Fenli's empty-equipment skip.");

        Activate(game);
        SelectTargets(game, maximum: 2, Plain);
        var beforeReward = game.CardMovements.Count;
        ChooseRepeatedPhase(game, "Draw", "Draw", "Discard");
        var following = WaitForPrompt(game);
        if (IsOffer(following, Fenli))
        {
            Skip(game);
            following = WaitForPrompt(game);
        }
        Require(following is { Kind: DecisionKind.PlayCard, PlayerSeat: Plain } &&
            OwnerDraws(game, beforeReward).Count() == 4 &&
            Facts<ActualDiscardRecoveryPhaseStartedEvent>(game).Any(item => item.Phase.TurnNumber == turn &&
                item.Phase is { Kind: ActualDiscardRecoveryPhaseKind.Draw, ActorSeat: Owner }) &&
            Facts<TurnEndedEvent>(game).Count(item => item.TurnNumber == turn && item.ActorSeat == Owner) == 1 &&
            Skipped(game, turn).SequenceEqual([ActualDiscardRecoveryPhaseKind.Draw, ActualDiscardRecoveryPhaseKind.Discard]),
            "The accepted reward draws two cards and executes one genuine Draw phase for two more without rewriting either prior skip.");
        Cold(game, registry);
    }

    public static void PingkouReturnsFromAnInteractiveRepeatedPlayPhase()
    {
        var (game, registry) = Start(Stock());
        var turn = game.State.TurnNumber;
        AnswerFenli(game, apply: false);
        AnswerFenli(game, apply: true);
        AnswerFenli(game, apply: false);
        StartPingkouAfterSkip(game, turn, ActualDiscardRecoveryPhaseKind.Play);

        var before = game.CardMovements.Count;
        ChooseRepeatedPhase(game, "Play", "Play");
        var play = WaitForPrompt(game);
        if (IsOffer(play, Fenli))
        {
            Skip(game);
            play = WaitForPrompt(game);
        }
        Require(play is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner } &&
            game.State.TurnNumber == turn && Starts(game, turn, ActualDiscardRecoveryPhaseKind.Play) == 1 &&
            !Facts<TurnEndedEvent>(game).Any(item => item.TurnNumber == turn && item.ActorSeat == Owner),
            "The owner gets an actual Play prompt before the interrupted Ending finishes.");
        game = Cold(game, registry);
        EndPlay(game, Owner);
        AssertSingleEndingReturn(game, turn, before);
        Require(Starts(game, turn, ActualDiscardRecoveryPhaseKind.Discard) == 1,
            "Finishing the repeated Play must not start a second Discard.");
        Cold(game, registry);
    }

    public static void PingkouReturnsFromAnInteractiveRepeatedDiscardPhase()
    {
        var (game, registry) = Start(Stock(), interactiveDiscard: true);
        var turn = game.State.TurnNumber;
        AnswerFenli(game, apply: false);
        AnswerFenli(game, apply: false);
        EndPlay(game, Owner);
        AnswerFenli(game, apply: true);
        StartPingkouAfterSkip(game, turn, ActualDiscardRecoveryPhaseKind.Discard);

        var before = game.CardMovements.Count;
        ChooseRepeatedPhase(game, "Discard", "Discard");
        var discard = WaitForPrompt(game);
        if (IsOffer(discard, Fenli))
        {
            Skip(game);
            discard = WaitForPrompt(game);
        }
        Require(discard is { Kind: DecisionKind.DiscardCards, PlayerSeat: Owner, RequiredCardCount: > 0 } &&
            game.State.TurnNumber == turn && !Facts<TurnEndedEvent>(game).Any(item => item.TurnNumber == turn && item.ActorSeat == Owner),
            "The owner must finish the actual repeated hand-limit payment before the original Ending completes.");
        var paid = discard.ValidCardIds.Take(discard.RequiredCardCount).ToArray();
        game = Cold(game, registry);
        Accept(game, new DiscardCardsCommand(Owner, paid, WaitForPrompt(game).PromptId, game.Revision));
        AssertSingleEndingReturn(game, turn, before);
        Require(game.CardMovements.Skip(before).Where(move => move.From == CardLocation.Hand(Owner) &&
                move.To == CardLocation.DiscardPile && move.Reason == CardMoveReasons.HandLimitDiscard)
            .Select(move => move.CardId).ToHashSet().SetEquals(paid),
            "The repeated Discard moves exactly the chosen physical cards through the native hand-limit payment.");
        Cold(game, registry);
    }

    public static void NestedPlayReturnsToPingkouAndOriginalEnding()
    {
        var (game, registry) = Start(Stock(), insertPlay: true);
        var turn = game.State.TurnNumber;
        AnswerFenli(game, apply: false);
        AnswerFenli(game, apply: true);
        AnswerFenli(game, apply: false);
        StartPingkouAfterSkip(game, turn, ActualDiscardRecoveryPhaseKind.Play);

        var before = game.CardMovements.Count;
        ChooseRepeatedPhase(game, "Play", "Play");
        var repeated = WaitForPrompt(game);
        Require(repeated is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner } &&
            Starts(game, turn, ActualDiscardRecoveryPhaseKind.Play) == 1,
            "The interrupted Ending first opens Pingkou's own interactive repeated Play.");
        EndPlay(game, Owner);

        var selection = WaitForPrompt(game);
        Require(selection is { PlayerSeat: Owner, SkillPrompt.SkillId: InsertPlay } &&
            selection.Choices.Any(choice => choice.Targets.SequenceEqual([Owner])),
            "Closing the repeated Play reaches the real Play-ending trigger that inserts another Play.");
        Answer(game, choice => choice.Targets.SequenceEqual([Owner]));
        var nested = WaitForPrompt(game);
        Require(nested is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner } && nested.PromptId != repeated.PromptId &&
            game.State.TurnNumber == turn && Starts(game, turn, ActualDiscardRecoveryPhaseKind.Play) == 2 &&
            Facts<ProgramPhaseScheduledEvent>(game).Count(item => item.SkillId == InsertPlay && item.Started) == 1 &&
            !Facts<TurnEndedEvent>(game).Any(item => item.TurnNumber == turn && item.ActorSeat == Owner),
            "The inserted child is a distinct interactive Play while the original Ending stays suspended.");

        game = Cold(game, registry);
        EndPlay(game, Owner);
        AssertSingleEndingReturn(game, turn, before);
        var schedule = Facts<ProgramPhaseScheduledEvent>(game).Where(item => item.SkillId == InsertPlay).ToArray();
        Require(schedule is [{ Started: true, Phase: TurnPhase.Play }, { Started: false, Phase: TurnPhase.Play }] &&
            schedule[0].FrameId == schedule[1].FrameId && Starts(game, turn, ActualDiscardRecoveryPhaseKind.Play) == 2 &&
            Starts(game, turn, ActualDiscardRecoveryPhaseKind.Discard) == 1,
            "The exact nested schedule opens and returns once, then Pingkou returns without starting another Discard.");
        Cold(game, registry);
    }

    public static void PingkouReturnsFromARepeatedJudgmentPhase()
    {
        var (game, registry) = Start(Stock(), skipJudgment: true);
        var turn = game.State.TurnNumber;
        Require(IsOffer(WaitForPrompt(game), SkipJudgment),
            "The auxiliary Preparation skill offers a native Judgment skip.");
        Activate(game);
        AnswerFenli(game, apply: false);
        AnswerFenli(game, apply: false);
        EndPlay(game, Owner);
        AnswerFenli(game, apply: false);
        StartPingkouAfterSkip(game, turn, ActualDiscardRecoveryPhaseKind.Judgment);
        Require(Starts(game, turn, ActualDiscardRecoveryPhaseKind.Judgment) == 0,
            "Judgment has no actual entry before Pingkou repeats the skipped phase.");

        var before = game.CardMovements.Count;
        ChooseRepeatedPhase(game, "Judgment", "Judgment");
        AssertSingleEndingReturn(game, turn, before);
        Require(Starts(game, turn, ActualDiscardRecoveryPhaseKind.Judgment) == 1 &&
            Starts(game, turn, ActualDiscardRecoveryPhaseKind.Draw) == 1,
            "The repeated Judgment runs once and does not advance into a second normal Draw phase.");
        Cold(game, registry);
    }

    private static void StartPingkouAfterSkip(GameEngine game, int turn, ActualDiscardRecoveryPhaseKind skipped)
    {
        Require(IsOffer(WaitForPrompt(game), Pingkou) && Skipped(game, turn).SequenceEqual([skipped]),
            $"Pingkou sees {skipped} as this turn's sole actual skip.");
        Activate(game);
        SelectTargets(game, maximum: 1, Plain);
    }

    private static int Starts(GameEngine game, int turn, ActualDiscardRecoveryPhaseKind kind) =>
        Facts<ActualDiscardRecoveryPhaseStartedEvent>(game).Count(item => item.Phase.TurnNumber == turn &&
            item.Phase.ActorSeat == Owner && item.Phase.Kind == kind);

    private static void AssertSingleEndingReturn(GameEngine game, int turn, int beforeReward)
    {
        Require(WaitForPrompt(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: Plain } &&
            OwnerDraws(game, beforeReward).Count() == 2 &&
            Starts(game, turn, ActualDiscardRecoveryPhaseKind.Ending) == 1 &&
            Facts<TurnEndedEvent>(game).Count(item => item.TurnNumber == turn && item.ActorSeat == Owner) == 1,
            "The exact two-card reward and original Ending each complete once before the next participant's Play.");
    }

    private static void AnswerFenli(GameEngine game, bool apply)
    {
        var prompt = WaitForPrompt(game);
        Require(IsOffer(prompt, Fenli), $"Expected Fenli, got {prompt.Prompt}.");
        if (apply) Activate(game);
        else Skip(game);
    }

    private static void SelectTargets(GameEngine game, int maximum, params int[] seats)
    {
        for (var index = 0; index < seats.Length; index++)
        {
            var prompt = WaitForPrompt(game);
            var candidates = prompt.Choices.Where(choice => IsBranch(choice, "target")).ToArray();
            Require(prompt.PlayerSeat == Owner && prompt.SkillPrompt?.SkillId == Pingkou && candidates.Length > 0 &&
                candidates.All(choice => choice.Targets is [var seat] && seat != Owner &&
                    !seats.Take(index).Contains(seat)),
                "Pingkou only offers living other participants who have not already been selected.");
            Answer(game, choice => IsBranch(choice, "target") && choice.Targets.SequenceEqual([seats[index]]));
        }
        var remaining = WaitForPrompt(game);
        if (remaining.Choices.Any(choice => IsBranch(choice, "finish")))
        {
            Require(seats.Length < maximum || !remaining.Choices.Any(choice => IsBranch(choice, "target")),
                "The actual skipped-phase count caps the number of selectable participants.");
            Answer(game, choice => IsBranch(choice, "finish"));
        }
    }

    private static void DeclineReward(GameEngine game)
    {
        var prompt = WaitForPrompt(game);
        Require(prompt.SkillPrompt?.SkillId == Pingkou, $"Expected Pingkou's reward choice, got {prompt.Prompt}.");
        Answer(game, choice => IsBranch(choice, "decline"));
    }

    private static void ChooseRepeatedPhase(GameEngine game, string chosen, params string[] expected)
    {
        var prompt = WaitForPrompt(game);
        Require(prompt.SkillPrompt?.SkillId == Pingkou, $"Expected Pingkou's reward choice, got {prompt.Prompt}.");
        Require(prompt.Choices.Where(choice => IsBranch(choice, "repeat"))
            .Select(choice => choice.Parameters.GetValueOrDefault("phase")).ToHashSet().SetEquals(expected),
            "The phase choices are exactly the actual phases skipped earlier in this turn.");
        Answer(game, choice => IsBranch(choice, "repeat") && choice.Parameters.GetValueOrDefault("phase") == chosen);
    }

    private static bool IsBranch(PromptChoice choice, string branch) =>
        Action(choice) == "ol-jie-pingkou" && choice.Parameters.GetValueOrDefault("branch") == branch;

    private static bool IsOffer(PendingDecision prompt, string skill) =>
        prompt.PlayerSeat == Owner && prompt.SkillPrompt?.SkillId == skill &&
        prompt.Choices.Any(choice => Action(choice) == "activate");

    private static string? Action(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action");

    private static void EndPlay(GameEngine game, int seat)
    {
        var prompt = WaitForPrompt(game);
        Require(prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat,
            $"Expected a Play prompt for seat {seat}, got {prompt.Prompt} for {prompt.PlayerSeat}.");
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, prompt.PromptId));
    }

    private static PendingDecision WaitForPrompt(GameEngine game)
    {
        for (var step = 0; step < 100 && P(game) is null; step++)
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        return P(game) ?? throw new InvalidOperationException("The OL Zhu Huan fixture did not reach a prompt.");
    }

    private static int[] Hand(GameEngine game, int seat) =>
        game.CreateSnapshot(seat).Players[seat].Hand.Select(card => card.Id).ToArray();

    private static IEnumerable<ActualDiscardRecoveryPhaseKind> Skipped(GameEngine game, int turn) =>
        Facts<ActualPhaseSkippedEvent>(game).Where(item =>
            item.TurnNumber == turn && item.ActualTurnOwnerSeat == Owner && item.ActorSeat == Owner).Select(item => item.Kind);

    private static IEnumerable<CardMovementRecord> OwnerDraws(GameEngine game, int before) =>
        game.CardMovements.Skip(before).Where(move =>
            move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(Owner));

    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(game.CardMovements.SequenceEqual(restored.CardMovements) &&
            Enumerable.Range(0, game.PlayerCount).All(seat =>
                SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(restored.CreateSnapshot(seat))),
            "Cold command replay preserves the actual movements and every viewer's state.");
        return restored;
    }

    private static ContentDeckPhysicalCard[] Stock() => Enumerable.Range(0, 64)
        .Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, index % 13 + 1)).ToArray();

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock,
        bool interactiveDiscard = false, bool skipJudgment = false, bool insertPlay = false)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, skipJudgment, insertPlay));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 37, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3],
            HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = interactiveDiscard,
            AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (WaitForPrompt(game) is { Kind: DecisionKind.SelectGeneral } select)
            Accept(game, new SelectGeneralCommand(select.PlayerSeat, Generals[select.PlayerSeat], game.Revision, select.PromptId));
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, bool skipJudgment, bool insertPlay) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-jie-zhu-huan", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var ownerSkills = new[] { skipJudgment ? SkipJudgment : null, insertPlay ? InsertPlay : null }
                .OfType<string>().ToArray();
            CharacterFixtureContent.Register(ownerSkills.Length > 0 ? new OwnerSkillBuilder(builder, ownerSkills) : builder, General);
            var catalog = SkillProgramCatalog.LoadCurrent(
                """
                {"skills":[{"id":"fixture:ol-jie-zhu-huan-prevention","revision":1,"triggers":[
                  {"id":"prevent","window":"beforeDamageApplied","subject":"damageTarget","optional":false,
                   "effects":[{"op":"preventCurrentDamage","target":"owner"}]}]},
                  {"id":"fixture:ol-jie-zhu-huan-skip-judgment","revision":1,"triggers":[
                  {"id":"skip","window":"turnStartBeforeNormalFlow","subject":"owner","optional":true,
                   "effects":[{"op":"skipTurnPhases","target":"owner","phases":["judgment"]}]}]},
                  {"id":"fixture:ol-jie-zhu-huan-insert-play","revision":1,"triggers":[
                  {"id":"insert","window":"playEnding","subject":"owner","optional":false,"usageScope":"game","usageLimit":1,
                   "effects":[{"op":"selectTarget","target":"owner","targetKind":"currentTurnPlayer"},
                              {"op":"insertPhase","target":"selectedTarget","phase":"play","phaseContinuation":"beforeNormalPreparation"}]}]}]}
                """,
                """
                {"schemaVersion":3,"skills":{
                  "fixture:ol-jie-zhu-huan-prevention":{"name":"阻止伤害","description":"防止受到的伤害。"},
                  "fixture:ol-jie-zhu-huan-skip-judgment":{"name":"暂缓判定","description":"准备阶段可以跳过判定阶段。"},
                  "fixture:ol-jie-zhu-huan-insert-play":{"name":"补充出牌","description":"令当前回合角色执行另一个出牌阶段。"}}}
                """);
            foreach (var id in ownerSkills.Prepend(Prevention))
            {
                var presentation = catalog.Presentations[id];
                builder.AddSkill(new(id, presentation.Name, presentation.Description)
                    { Program = catalog.Programs[id], ProgramPresentation = presentation });
            }
            foreach (var seat in new[] { Plain, Protected, Unchosen })
                builder.AddGeneral(new(Generals[seat], Generals[seat], "", seat == Protected ? Prevention : "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "奋励与平寇回归牌堆", 4, 2, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "OL 界朱桓回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class OwnerSkillBuilder(IContentRegistryBuilder inner, IReadOnlyList<string> skillIds) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition definition) => inner.AddGeneral(definition.Id == General
            ? definition with { AdditionalSkillIds = [..definition.AdditionalSkillIds ?? [], ..skillIds] } : definition);
        public void AddSkill(ContentSkillDefinition definition) => inner.AddSkill(definition);
        public void AddCard(ContentCardDefinition definition) => inner.AddCard(definition);
        public void AddDeck(ContentDeckRecipe definition) => inner.AddDeck(definition);
        public void AddMode(ContentModeDefinition definition) => inner.AddMode(definition);
    }
}
