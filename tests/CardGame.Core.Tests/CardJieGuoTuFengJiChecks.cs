using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardJieGuoTuFengJiChecks
{
    private const string General = "card:jie-guo-tu-feng-ji", Jigong = "card:jie-jigong", Shifei = "card:jie-shifei";
    private const string Mode = "identity:classic-card-jie-guo-tu-feng-ji", Deck = "fixture:jie-guo-tu-feng-ji-deck";
    private const string ExtraPlay = "fixture:jigong-extra-play";
    private const string PanJun = "ol:pan-jun", Guanwei = "ol:guanwei";
    private const int Owner = 0, Target = 1;
    private static readonly string[] Generals = [General, "fixture:jigong-first", "fixture:jigong-second", "fixture:jigong-third"];
    private static readonly string[] DrawOptions = ["draw-one", "draw-two", "draw-three"];

    public static void JigongUsesPhaseDamageForItsLimitAndRecovery()
    {
        var standard = StandardContentRegistry.CreateWithClassicGenerals();
        Require(standard.Generals[General] is { FactionId: "qun", BaseHp: 3 } general &&
            general.SkillIds.SequenceEqual([Jigong, Shifei]) &&
            standard.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(General),
            "The independently registered Qun edition exposes both skills in the classic identity draft.");

        CheckJigong(deckSize: 40, requested: 1, expectedDraws: 1, recovers: true);
        CheckJigong(deckSize: 40, requested: 2, expectedDraws: 2, recovers: false);
    }

    public static void JigongCountsCardsActuallyDrawnWithAnExhaustedDeck() =>
        CheckJigong(deckSize: 13, requested: 3, expectedDraws: 1, recovers: true);

    public static void JigongKeepsItsDamageScopedToTheIssuingPlay()
    {
        var stock = Stock(40);
        var (probe, _) = Start(stock, insertPlay: true);
        var slash = View(probe).Hand[0].Id;
        stock[slash - 1] = new("standard:slash", Suit.Spade, 7);
        var (game, registry) = Start(stock, insertPlay: true);
        var turn = game.State.TurnNumber;
        var hp = View(game).Hp;
        var firstOffer = P(game)!.PromptId;
        ChooseDrawAmount(game, amount: 1);
        Settle(game);
        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, P(game)!.PromptId));
        Reach(game, IsJigongOffer);
        Require(game.State.TurnNumber == turn && P(game)!.PromptId != firstOffer &&
            Facts<ProgramPhaseScheduledEvent>(game).Count(item => item.SkillId == ExtraPlay && item.Started) == 1 &&
            OwnRecoveries(game) == 0,
            "The inserted zero-damage Play has ended, and the same turn now offers Jigong in its regular Play.");
        Skip(game);
        Settle(game);
        HitTarget(game, slash);
        Require(Facts<DamageAppliedEvent>(game).ToArray() is [{ SourceSeat: Owner, TargetSeat: Target, Amount: 1 }] &&
            View(game).HandLimit == 0 && View(game).Hp == hp,
            "A Slash from the regular Play cannot supply damage to the limit issued during the inserted Play.");
        game = Cold(game, registry);
        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { Kind: DecisionKind.DiscardCards, PlayerSeat: Owner });
        Require(OwnRecoveries(game) == 0 && View(game).Hp == hp && P(game)!.RequiredCardCount == View(game).HandCount,
            "Ending the later Play leaves the earlier draw threshold settled and enforces its zero-card limit.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    public static void JigongRecoversAfterTheForeignPhaseSponsorDies()
    {
        const int firstVictim = 3;
        var stock = Stock(40);
        var (probe, _) = Start(stock, useGuanwei: true);
        var cards = View(probe).Hand;
        var drawTwo = cards[0].Id;
        var firstSlash = cards[1].Id;
        var secondSlash = cards[2].Id;
        stock[drawTwo - 1] = new("standard:draw_two", Suit.Heart, 7);
        stock[firstSlash - 1] = new("standard:slash", Suit.Heart, 8);
        stock[secondSlash - 1] = new("standard:slash", Suit.Heart, 9);

        var (game, registry) = Start(stock, useGuanwei: true);
        var hp = View(game).Hp;
        ChooseDrawAmount(game, amount: 1);
        Settle(game);
        Play(game, Owner, null, drawTwo, LegalActionKind.DrawTwo);
        Settle(game);
        HitTarget(game, firstSlash, firstVictim);
        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == Guanwei && prompt.PlayerSeat == Target);
        Activate(game);
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == Guanwei && prompt.Choices.Any(choice =>
            Action(choice) is "select-target" or "select-and-move-owned-card"));
        if (P(game)!.Choices.Any(choice => Action(choice) == "select-target"))
        {
            Answer(game, choice => Action(choice) == "select-target" && choice.Targets.SequenceEqual([Owner]));
            Reach(game, prompt => prompt.Choices.Any(choice => Action(choice) == "select-and-move-owned-card"));
        }
        Answer(game, choice => Action(choice) == "select-and-move-owned-card");
        Reach(game, IsJigongOffer);
        Require(OwnRecoveries(game) == 0 && View(game).Hp == hp &&
            Facts<ProgramPhaseScheduledEvent>(game).Count(fact => fact.SkillId == Guanwei && fact.Started) == 1,
            "The real foreign Guanwei opens another Play before the qualifying original Jigong settles.");
        Skip(game);
        Settle(game);
        Play(game, Owner, Target, secondSlash, LegalActionKind.Slash);
        Reach(game, prompt => prompt is { Kind: DecisionKind.RespondDodge, PlayerSeat: Target });
        Answer(game, IsPass);
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.RescueDying })
        {
            Answer(game, IsPass);
            Reach(game, _ => true);
        }
        Settle(game);
        Require(Facts<PlayerDiedEvent>(game).ToArray() is [{ VictimSeat: Target, KillerSeat: Owner }] &&
            OwnRecoveries(game) == 0 && View(game).Hp == hp,
            "The sponsoring Pan Jun dies in the inserted Play while the turn owner's original recovery is pending.");
        game = Cold(game, registry);
        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { Kind: DecisionKind.DiscardCards, PlayerSeat: Owner });
        var endedPlays = Facts<ActualPhaseEndedEvent>(game)
            .Where(fact => fact.Phase is { Kind: ActualDiscardRecoveryPhaseKind.Play, ActorSeat: Owner }).ToArray();
        Require(endedPlays.Length == 2 && endedPlays[0].Phase.Token != endedPlays[1].Phase.Token &&
            OwnRecoveries(game) == 1 && View(game).Hp == hp + 1 && View(game).HandLimit == 1,
            "The original Play now closes exactly once and pays Jigong for its own damage.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    public static void ShifeiDiscardsAHiddenHandCardWhileLeavingJudgmentIntact()
    {
        const int tiedLeader = 2;
        var stock = Stock(40);
        var (probe, _) = Start(stock);
        var indulgence = View(probe).Hand[0].Id;
        var slash = probe.CreateSnapshot(Target).Players[Target].Hand[0].Id;
        stock[indulgence - 1] = new("standard:indulgence", Suit.Club, 6);
        stock[slash - 1] = new("standard:slash", Suit.Spade, 7);

        var (game, registry) = Start(stock);
        var hp = View(game).Hp;
        Skip(game);
        Settle(game);
        Play(game, Owner, tiedLeader, indulgence, LegalActionKind.Indulgence);
        Settle(game);
        Require(game.CreateSnapshot(Owner).Players[tiedLeader].Judgment.Single().Id == indulgence,
            "A native delayed trick leaves the tied hand leader with a real, public judgment card.");
        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Target });
        Play(game, Target, Owner, slash, LegalActionKind.Slash);
        Reach(game, prompt => prompt is { Kind: DecisionKind.RespondDodge, PlayerSeat: Owner });
        var before = game.CardMovements.Count;
        Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "program-dodge" &&
            choice.Parameters.GetValueOrDefault("skill") == Shifei);
        Reach(game, prompt => IsShifeiStage(prompt, "response-targets"));
        Require(P(game)!.Choices.SelectMany(choice => choice.Targets).Order().SequenceEqual([1, 2, 3]) &&
            game.CardMovements.Skip(before).Single(move => move.To == CardLocation.Hand(Target)).From == CardLocation.DrawPile,
            "After the turn actor actually draws, Shifei permits selecting each tied maximum hand owner.");
        Answer(game, choice => choice.Targets.SequenceEqual([tiedLeader]));
        Reach(game, prompt => IsShifeiStage(prompt, "response-card"));
        Require(P(game)!.Choices.Count == 3 && P(game)!.Choices.All(choice =>
            choice.Cards.Count == 0 && choice.Parameters.GetValueOrDefault("source-zone") == "Hand"),
            "The public judgment card is excluded while the eligible hidden hand slots remain selectable.");
        game = Cold(game, registry);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("slot") == "0");
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Target });
        Require(game.CardMovements.Skip(before).Single(move => move.To == CardLocation.DiscardPile &&
            move.From == CardLocation.Hand(tiedLeader)).CardId != indulgence &&
            game.CreateSnapshot(Owner).Players[tiedLeader].Judgment.Single().Id == indulgence &&
            Facts<CardRespondedEvent>(game).ToArray() is
                [{ CardId: -1, ResponderSeat: Owner, SourceSeat: Target, EffectiveCardKind: CardKind.Dodge }] &&
            View(game).Hp == hp && !Facts<DamageAppliedEvent>(game).Any(),
            "Only the chosen hidden hand slot pays the actual virtual Dodge.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void CheckJigong(int deckSize, int requested, int expectedDraws, bool recovers)
    {
        var stock = Stock(deckSize);
        var (probe, _) = Start(stock);
        var slash = View(probe).Hand[0].Id;
        stock[slash - 1] = new("standard:slash", Suit.Spade, 7);

        var (game, registry) = Start(stock);
        var hp = View(game).Hp;
        Require(hp < View(game).MaxHp, "The selected general starts wounded, so recovery can be observed.");
        var movementStart = game.CardMovements.Count;
        ReachJigongDrawChoice(game);
        Require(P(game)!.Choices.Select(DrawOption).Order().SequenceEqual(DrawOptions.Order()),
            "An accepted Jigong offers exactly the three positive draw amounts.");
        game = Cold(game, registry);
        Answer(game, choice => DrawOption(choice) == DrawOptions[requested - 1]);
        Settle(game);
        var draws = game.CardMovements.Skip(movementStart).Count(move =>
            move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(Owner));
        Require(draws == expectedDraws && View(game).HandLimit == 0 && View(game).Hp == hp,
            "Jigong observes real draws and sets the current limit to zero before any damage.");

        HitTarget(game, slash);
        Require(Facts<DamageAppliedEvent>(game).ToArray() is [{ SourceSeat: Owner, TargetSeat: Target, Amount: 1 }] &&
            View(game).Hp == hp && View(game).HandLimit == 1,
            "An actual damage point sets the hand limit and leaves recovery pending until Play ends.");
        game = Cold(game, registry);

        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { Kind: DecisionKind.DiscardCards, PlayerSeat: Owner });
        var discard = P(game)!;
        Require(View(game).Hp == hp + (recovers ? 1 : 0) && OwnRecoveries(game) == (recovers ? 1 : 0) &&
            View(game).HandLimit == 1 && discard.RequiredCardCount == View(game).HandCount - 1,
            "The actual Play end applies the draw threshold once and the native discard still uses that phase's damage.");
        Accept(game, new DiscardCardsCommand(Owner, discard.ValidCardIds.Take(discard.RequiredCardCount).ToArray(),
            discard.PromptId, game.Revision));
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Target });
        Require(View(game).HandCount == 1 && View(game).HandLimit is null && OwnRecoveries(game) == (recovers ? 1 : 0),
            "The damage-based limit survives the discard and expires with its turn.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void ChooseDrawAmount(GameEngine game, int amount)
    {
        ReachJigongDrawChoice(game);
        Answer(game, choice => DrawOption(choice) == DrawOptions[amount - 1]);
    }

    private static void ReachJigongDrawChoice(GameEngine game)
    {
        Activate(game);
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == Jigong &&
            prompt.Choices.Any(choice => DrawOptions.Contains(DrawOption(choice))));
    }

    private static void HitTarget(GameEngine game, int slash, int target = Target)
    {
        Play(game, Owner, target, slash, LegalActionKind.Slash);
        Reach(game, prompt => prompt.Kind == DecisionKind.RespondDodge && prompt.PlayerSeat == target);
        Answer(game, IsPass);
        Settle(game);
    }

    private static bool IsPass(PromptChoice choice) =>
        choice.Parameters.GetValueOrDefault("response") is "pass" or "take-damage" or "let-die";

    private static string? Action(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action");

    private static void Play(GameEngine game, int actor, int? target, int cardId, LegalActionKind kind)
    {
        var action = game.GetLegalActions(actor).Single(legal =>
            legal.Kind == kind && legal.CardId == cardId && legal.TargetSeat == target);
        Accept(game, new PlayCardCommand(actor, cardId, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
    }

    private static bool IsShifeiStage(PendingDecision prompt, string stage) => prompt.SkillPrompt?.SkillId == Shifei &&
        prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("stage") == stage);

    private static bool IsJigongOffer(PendingDecision prompt) => prompt.SkillPrompt?.SkillId == Jigong &&
        prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");

    private static ContentDeckPhysicalCard[] Stock(int deckSize) => Enumerable.Range(0, deckSize)
        .Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, index % 13 + 1)).ToArray();

    private static string DrawOption(PromptChoice choice) => choice.Parameters.GetValueOrDefault("option-id", "");
    private static PlayerSnapshot View(GameEngine game) => game.CreateSnapshot(Owner).Players[Owner];
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(record => record.Payload).OfType<T>();
    private static int OwnRecoveries(GameEngine game) => Facts<RecoveryAppliedEvent>(game)
        .Count(fact => fact is { SourceSeat: Owner, TargetSeat: Owner, Amount: 1 });

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, restored);
        return restored;
    }

    private static void AssertSame(GameEngine game, GameEngine replay) => Require(game.CardMovements.SequenceEqual(replay.CardMovements) &&
        Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(replay.CreateSnapshot(seat))),
        "Save and replay retain the movement order, current hand limit, and each seat's private view.");

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock,
        bool insertPlay = false, bool useGuanwei = false)
    {
        var generals = Generals.ToArray();
        if (useGuanwei)
            generals[Target] = PanJun;
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, generals, insertPlay));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 31, PlayerCount = 4, HumanSeat = Owner,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = true, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, _ => true);
        }
        Reach(game, IsJigongOffer);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, string[] generals, bool insertPlay) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-card-jie-guo-tu-feng-ji", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(new FixtureGeneralBuilder(builder, insertPlay),
                generals.Where(id => id is General or PanJun).ToArray());
            if (insertPlay)
            {
                var catalog = SkillProgramCatalog.LoadCurrent(
                    """
                    {"skills":[{"id":"fixture:jigong-extra-play","revision":1,"triggers":[
                      {"id":"insert","window":"turnStartBeforeNormalFlow","subject":"owner","optional":false,"usageScope":"game","usageLimit":1,
                       "effects":[{"op":"insertPhase","target":"owner","phase":"play","phaseContinuation":"beforeNormalPreparation"}]}]}]}
                    """,
                    """
                    {"schemaVersion":3,"skills":{"fixture:jigong-extra-play":{"name":"试验出牌","description":"执行额外的出牌阶段。"}}}
                    """);
                var presentation = catalog.Presentations[ExtraPlay];
                builder.AddSkill(new(ExtraPlay, presentation.Name, presentation.Description)
                    { Program = catalog.Programs[ExtraPlay], ProgramPresentation = presentation });
            }
            foreach (var id in generals.Where(id => id is not (General or PanJun)))
                builder.AddGeneral(new(id, id, "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "急攻测试牌堆", 3, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "急攻测试场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }

    private sealed class FixtureGeneralBuilder(IContentRegistryBuilder builder, bool insertPlay) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => builder.AddGeneral(general.Id == General
            ? general with
            {
                InitialHp = 2,
                AdditionalSkillIds = insertPlay ? [.. general.AdditionalSkillIds ?? [], ExtraPlay] : general.AdditionalSkillIds
            }
            : general.Id == PanJun ? general with { InitialHp = 1 } : general);
        public void AddSkill(ContentSkillDefinition skill) => builder.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => builder.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => builder.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => builder.AddMode(mode);
    }
}
