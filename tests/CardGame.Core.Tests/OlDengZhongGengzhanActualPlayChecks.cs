using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlDengZhongGengzhanActualPlayChecks
{
    private const string Hero = "ol:deng-zhong", Gengzhan = "ol:gengzhan";
    private const string ZhangShiPing = "ol:zhang-shi-ping", Hongji = "ol:hongji";
    private const string Mode = "identity:gengzhan-actual-play", Deck = "fixture:gengzhan-actual-play-deck";
    private const int Target = 0, Issuer = 1, Actor = 3;
    private static readonly string[] Generals = ["fixture:gengzhan-peer-0", ZhangShiPing, "fixture:gengzhan-peer-2", Hero];

    internal static void GengzhanQuotaEndsWithTheFirstActualPlayCold()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Club, 2), 64).ToArray();
        var probe = Start(ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock)));
        var cards = Player(probe, Actor).Hand.Select(card => card.Id).ToArray();
        Require(cards.Length == 4, "The deterministic stock has four original entities for Deng Zhong's two actual Play phases.");
        for (var index = 0; index < cards.Length; index++)
            stock[cards[index] - 1] = new("standard:slash", Suit.Heart, 5 + index);

        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = Start(content);
        ReachHongjiForDengZhong(game);
        var turn = game.State.TurnNumber;
        var tallies = Facts<PlayerMarkerChangedEvent>(game).Where(fact => fact is
            { PlayerSeat: Actor, SkillOwnerSeat: Actor, Marker: PlayerMarkerKind.GengZhan, Delta: 1 }).ToArray();
        Require(Player(game, Actor).GeneralId == Hero && Facts<TurnEndedEvent>(game).Select(fact => fact.ActorSeat).SequenceEqual([0, 1, 2]) &&
            tallies.Select(fact => fact.Count).SequenceEqual([1, 2, 3]) && !Facts<CardUseDeclaredEvent>(game).Any(),
            "Three real foreign Ending phases with no Slash each issue one genuine Gengzhan tally before Deng Zhong's turn.");
        Activate(game);
        Reach(game, prompt => IsHongji(prompt) && prompt.Choices.Any(choice =>
            choice.Parameters.GetValueOrDefault("branch") == "play" && choice.Targets.SequenceEqual([Actor])));
        Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == "play" && choice.Targets.SequenceEqual([Actor]));
        Reach(game, IsActorPlay);

        var promise = Facts<ZhangShiPingHongjiGrantedEvent>(game).Single();
        var original = PlayPhases(game, turn).Single();
        var release = Facts<ProgramBindingStartedEvent>(game).Single(fact => fact is
            { SkillId: Gengzhan, BindingId: "gengzhan-release", OwnerSeat: Actor, Window: SkillProgramTriggerWindow.PlayPhaseStarting });
        var quota = Facts<TurnRuleModifierGrantedEvent>(game).Single(fact => fact.Modifier.Source.SkillId == Gengzhan).Modifier;
        Require(promise is { RecipientSeat: Actor, Phase: TurnPhase.Play, Source.OwnerSeat: Issuer } && promise.ActualTurn == turn &&
            quota is { Source.OwnerSeat: Actor, Query: SkillRuleQuery.SlashLimit, Operation: SkillRuleOperation.Add, Amount: 3 } && quota.ParentFrameId == release.FrameId &&
            Facts<PlayerMarkerChangedEvent>(game).Count(fact => fact.ResolutionId == release.FrameId && fact.Marker == PlayerMarkerKind.GengZhan && fact.Count == 0) == 1 &&
            !Facts<ProgramPhaseScheduledEvent>(game).Any(fact => fact.SkillId == Hongji),
            "The original actual Play consumes all three counted tallies and issues one native Slash allowance before Hongji's inserted phase.");

        PlaySlash(game, cards[0]);
        PlaySlash(game, cards[1]);
        Require(PlayPhases(game, turn).SequenceEqual([original]), "Both real first-phase Slashes use the same actual Play, including the Gengzhan addition.");
        EndPlay(game);
        Reach(game, IsActorPlay);
        var consumed = Facts<ZhangShiPingHongjiConsumedEvent>(game).Single();
        var phases = PlayPhases(game, turn);
        Require(game.State.TurnNumber == turn && phases is [var first, var extra] && first == original && extra.Token != first.Token &&
            consumed.PromiseFrameId == promise.FrameId &&
            Facts<ProgramPhaseScheduledEvent>(game).Single(fact => fact is { SkillId: Hongji, Phase: TurnPhase.Play, Started: true }).FrameId == consumed.FrameId &&
            Facts<ProgramBindingStartedEvent>(game).Count(fact => fact.SkillId == Gengzhan && fact.BindingId == release.BindingId) == 1,
            "The existing Hongji promise begins a different actual Play in the same turn, with no second Gengzhan tally release.");

        game = Cold(game, content);
        PlaySlash(game, cards[2]);
        game = Cold(game, content);
        var revision = game.Revision;
        var offered = NativeSlash(game, cards[3]) is not null;
        var rejected = game.Submit(new PlayCardCommand(Actor, cards[3], [Target], revision, P(game)!.PromptId));
        Require(!offered && !rejected.Accepted && game.Revision == revision && Player(game, Actor).Hand.Any(card => card.Id == cards[3]),
            $"Gengzhan's original Play allowance must not leak into Hongji's actual Play. Offered fourth Slash: {offered}; accepted: {rejected.Accepted}.");

        Require(Facts<CardUseDeclaredEvent>(game).Where(fact => fact.SourceSeat == Actor && fact.CardKind == CardKind.Slash)
                .Select(fact => fact.CardId).SequenceEqual(cards.Take(3)) &&
            game.CardMovements.Where(move => move.From == CardLocation.Hand(Actor) && move.To == CardLocation.Processing && move.Reason == CardMoveReasons.Use)
                .Select(move => move.CardId).SequenceEqual(cards.Take(3)),
            "Exactly the two permitted original-phase Slashes and one normal extra-phase Slash commit through the native physical use pipeline.");
        EndPlay(game);
        for (var step = 0; step < 100 && !Facts<ZhangShiPingHongjiReturnedEvent>(game).Any(); step++)
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        Require(Facts<ZhangShiPingHongjiReturnedEvent>(game).Single() == new ZhangShiPingHongjiReturnedEvent(promise.FrameId, consumed.FrameId, turn, Actor, TurnPhase.Play) &&
            Facts<ActualDiscardRecoveryPhaseRestoredEvent>(game).Count(fact => fact.ProducerFrameId == consumed.FrameId && fact.Phase == original) == 1,
            "Hongji restores the original phase exactly once after the independent Play finishes.");
    }

    private static void PlaySlash(GameEngine game, int card)
    {
        var action = NativeSlash(game, card) ?? throw new InvalidOperationException($"The real physical Slash {card} must be available in this actual Play.");
        Accept(game, new PlayCardCommand(Actor, card, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
        Reach(game, prompt => prompt is { PlayerSeat: Target, Kind: DecisionKind.RespondDodge });
        Answer(game, choice => choice.Cards.Count == 1);
        Reach(game, IsActorPlay);
        var use = Facts<CardUseDeclaredEvent>(game).Single(fact => fact.CardId == card && fact.SourceSeat == Actor);
        Require(Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == use.ResolutionId) == 1,
            "The original physical Slash finishes once after the target pays a real Dodge.");
    }

    private static LegalAction? NativeSlash(GameEngine game, int id) => game.GetLegalActions(Actor).SingleOrDefault(action =>
        action.Kind == LegalActionKind.Slash && action.CardId == id && action.ConversionSource is null && action.TargetSeats.SequenceEqual([Target]));

    private static void ReachHongjiForDengZhong(GameEngine game)
    {
        for (var step = 0; step < 10; step++)
        {
            Reach(game, prompt => prompt.Kind == DecisionKind.PlayCard || IsHongjiOffer(prompt));
            var prompt = P(game)!;
            if (game.State.CurrentSeat == Actor)
            {
                Require(IsHongjiOffer(prompt), "Deng Zhong's genuine Preparation must offer the later actual Hongji Play.");
                return;
            }
            if (IsHongjiOffer(prompt))
                Skip(game);
            else
                EndPlay(game);
        }
        throw new InvalidOperationException("The requested Deng Zhong turn did not reach its native Hongji offer.");
    }

    private static bool IsActorPlay(PendingDecision prompt) => prompt is { PlayerSeat: Actor, Kind: DecisionKind.PlayCard };
    private static bool IsHongji(PendingDecision prompt) => prompt is { PlayerSeat: Issuer, SkillPrompt.SkillId: Hongji };
    private static bool IsHongjiOffer(PendingDecision prompt) => IsHongji(prompt) &&
        prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");
    private static PlayerSnapshot Player(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>();
    private static ActualDiscardRecoveryPhaseKey[] PlayPhases(GameEngine game, int turn) =>
        Facts<ActualDiscardRecoveryPhaseStartedEvent>(game).Select(fact => fact.Phase).Where(phase =>
            phase is { ActorSeat: Actor, ActualTurnOwnerSeat: Actor, Kind: ActualDiscardRecoveryPhaseKind.Play } && phase.TurnNumber == turn).ToArray();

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
            "Cold recovery preserves the original Gengzhan allowance, exact Hongji phase and accepted card uses.");
        return restored;
    }

    private static GameEngine Start(ContentRegistry content)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 47, PlayerCount = 4, HumanSeat = Target, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode,
            UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        Reach(game, prompt => prompt.Kind is DecisionKind.SelectGeneral or DecisionKind.PlayCard || IsHongjiOffer(prompt));
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, prompt => prompt.Kind is DecisionKind.SelectGeneral or DecisionKind.PlayCard || IsHongjiOffer(prompt));
        }
        return game;
    }

    private sealed class Fixture(IReadOnlyList<ContentDeckPhysicalCard> stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-gengzhan-actual-play", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero, ZhangShiPing, "classic:cao-zhen");
            builder.AddGeneral(new(Generals[0], "同桌", "supporter", "standard:none", "wei", 4));
            builder.AddGeneral(new(Generals[2], "同桌", "supporter", "standard:none", "wei", 4));
            builder.AddDeck(new(Deck, "更战实体牌", 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "更战实际出牌阶段", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
