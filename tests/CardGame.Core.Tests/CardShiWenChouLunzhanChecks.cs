using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardShiWenChouLunzhanChecks
{
    private const string General = "card:shi-wen-chou", Skill = "card:shi-lunzhan";
    private const string Driver = "fixture:shi-wen-chou-lunzhan-driver";
    private const string Mode = "identity:classic-card-shi-wen-chou-lunzhan", Deck = "fixture:shi-wen-chou-lunzhan-deck";
    private const int Owner = 0, First = 1;
    private static readonly int[] Opponents = [First, 2, 3];
    private static readonly string[] Generals =
        [General, "fixture:lunzhan-first", "fixture:lunzhan-second", "fixture:lunzhan-third"];

    public static void RepeatedTargetsAndLastHandFollowUpSurviveReplay()
    {
        var stock = Enumerable.Range(0, 48)
            .Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, index % 13 + 1)).ToArray();
        var (probe, _) = Start(stock);
        var arrows = Player(probe, Owner).Hand.Take(2).Select(card => card.Id).ToArray();
        var ownerSlash = Player(probe, Owner).Hand[2].Id;
        var opponentSlashes = Player(probe, First).Hand.Take(2).Select(card => card.Id).ToArray();
        foreach (var cardId in arrows)
            stock[cardId - 1] = new("standard:arrow_barrage", Suit.Spade, 1);
        foreach (var cardId in opponentSlashes)
            stock[cardId - 1] = new("standard:slash", Suit.Spade, 2);

        CheckDiscardBeforeDuel(stock, arrows);

        stock[ownerSlash - 1] = new("standard:slash", Suit.Club, 3);
        CheckLastHandDuringDuel(stock, arrows, ownerSlash, opponentSlashes[0]);
    }

    public static void PreviousPaidUseAcrossActualTurnsOffersLunzhan()
    {
        var stock = Enumerable.Range(0, 48)
            .Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, index % 13 + 1)).ToArray();
        var (probe, _) = Start(stock, interactiveDiscard: true);
        var arrows = Player(probe, Owner).Hand.Take(2).Select(card => card.Id).ToArray();
        foreach (var cardId in arrows)
            stock[cardId - 1] = new("standard:arrow_barrage", Suit.Spade, 1);

        var (game, registry) = Start(stock, interactiveDiscard: true);
        var firstTurn = game.CreateSnapshot(Owner).TurnNumber;
        UnlockPrintedHandCards(game);
        PlayArrows(game, arrows[0]);
        Reach(game, OwnerPlay);
        foreach (var nextSeat in Opponents.Append(Owner))
            EndPlayAndReachNext(game, nextSeat, arrows[1]);
        Require(game.CreateSnapshot(Owner).TurnNumber > firstTurn &&
            Facts<CardUseDeclaredEvent>(game).Count(fact => fact.SourceSeat == Owner) == 1,
            "The owner has reached a different actual turn without another card use.");

        game = Cold(game, registry);
        UnlockPrintedHandCards(game);
        PlayArrows(game, arrows[1]);
        Reach(game, IsOffer);
        Require(P(game)!.Choices.Any(choice => choice.Cards.Count > 0 && choice.Targets.SequenceEqual(Opponents)),
            "The first use of a new actual turn pairs with the owner's previous use from the earlier turn.");
        Answer(game, choice => choice.Cards.Count == 0);
        Reach(game, OwnerPlay);
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void EndPlayAndReachNext(GameEngine game, int nextSeat, int reserved)
    {
        var play = P(game)!;
        Accept(game, new EndPlayPhaseCommand(play.PlayerSeat, game.Revision, play.PromptId));
        Reach(game, prompt => prompt.Kind is DecisionKind.DiscardCards or DecisionKind.PlayCard);
        while (P(game) is { Kind: DecisionKind.DiscardCards } discard)
        {
            var cards = discard.ValidCardIds.Where(cardId => cardId != reserved).Take(discard.RequiredCardCount).ToArray();
            Require(cards.Length == discard.RequiredCardCount, "The reserved Arrow can be kept across the discard phase.");
            Accept(game, new DiscardCardsCommand(discard.PlayerSeat, cards, discard.PromptId, game.Revision));
            Reach(game, prompt => prompt.Kind is DecisionKind.DiscardCards or DecisionKind.PlayCard);
        }
        Require(P(game)?.PlayerSeat == nextSeat, "The next actual player has reached their Play phase.");
    }

    private static void CheckDiscardBeforeDuel(ContentDeckPhysicalCard[] stock, int[] arrows)
    {
        var (game, registry) = Start(stock);
        ReachLunzhanOffer(game, arrows);
        var before = Player(game, Owner);
        var expectedPayment = before.Hand.Select(card => card.Id).Order().ToArray();
        Require(expectedPayment.Length >= 2 && P(game)!.Choices.Count == 2,
            "A hand of duplicate Dodges offers one complete payment and one decline.");

        game = Cold(game, registry);
        var duel = AcceptPayment(game, expectedPayment, before);
        Require(Player(game, Owner).HandCount == 0, "The cost can empty the hand before the Duel starts.");
        var drawCount = Facts<CardsDrawnEvent>(game).Count(fact => fact.PlayerSeat == Owner);
        Answer(game, choice => choice.Cards.Count == 0);
        Reach(game, OwnerPlay);
        var result = Player(game, Owner);
        Require(result.Hp == before.Hp + 1 && result.HandLimit == before.HandLimit + 1 && result.HandCount == 0 &&
            Facts<CardsDrawnEvent>(game).Count(fact => fact.PlayerSeat == Owner) == drawCount &&
            Facts<DamageAppliedEvent>(game).Where(fact => fact.SourceCardUseResolutionId == duel.Id)
                .Select(fact => fact.TargetSeat).SequenceEqual(Opponents),
            "The pre-Duel payment does not count as losing the last hand card during Duel, so healing resets the limit.");
        AssertCompletedOnce(game, duel.Id);
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void CheckLastHandDuringDuel(ContentDeckPhysicalCard[] stock, int[] arrows,
        int ownerSlash, int opponentSlash)
    {
        var (game, registry) = Start(stock);
        ReachLunzhanOffer(game, arrows);
        var before = Player(game, Owner);
        var expectedPayment = before.Hand.Where(card => card.Kind == CardKind.Dodge).Select(card => card.Id).Order().ToArray();
        Require(expectedPayment.Length > 0 && P(game)!.Choices.Count == 3,
            "Two basic names offer their exact complete groups and one decline.");
        var duel = AcceptPayment(game, expectedPayment, before);
        Require(Player(game, Owner).Hand.Select(card => card.Id).SequenceEqual([ownerSlash]),
            "The complete Dodge payment leaves the unrelated Slash available to respond.");
        Answer(game, choice => choice.Cards.SequenceEqual([opponentSlash]));
        Reach(game, prompt => IsDuelResponse(prompt, Owner));
        game = Cold(game, registry);
        Answer(game, choice => choice.Cards.SequenceEqual([ownerSlash]));
        Reach(game, prompt => IsDuelResponse(prompt, First));
        var refilled = Player(game, Owner);
        Require(refilled.HandCount == refilled.HandLimit && refilled.HandLimit == before.HandLimit + Opponents.Length &&
            refilled.Hp == before.Hp && !Facts<CardUseFinishedEvent>(game).Any(fact => fact.ResolutionId == duel.Id),
            "Using the last hand Slash refills to the increased limit while the original Duel still has an active response.");
        game = Cold(game, registry);
        Answer(game, choice => choice.Cards.Count == 0);
        Reach(game, OwnerPlay);
        var result = Player(game, Owner);
        Require(result.HandLimit == refilled.HandLimit && result.HandCount == refilled.HandCount && result.Hp == before.Hp,
            "The last-hand branch keeps the increased limit and neither heals nor refills a second time.");
        AssertCompletedOnce(game, duel.Id);
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void ReachLunzhanOffer(GameEngine game, int[] arrows)
    {
        UnlockPrintedHandCards(game);
        PlayArrows(game, arrows[0]);
        Reach(game, OwnerPlay);
        PlayArrows(game, arrows[1]);
        Reach(game, IsOffer);
        Require(game.CreateSnapshot(Owner).PendingDecision is { IsPrivate: true } &&
            Opponents.All(seat => game.CreateSnapshot(seat).PendingDecision is null),
            "The repeated target offer is visible only to the owner who chooses a complete hand group.");
    }

    private static void UnlockPrintedHandCards(GameEngine game)
    {
        Accept(game, new UseProgramSkillCommand(Owner, Driver, "take-hit", [], [], game.Revision, P(game)!.PromptId));
        Reach(game, OwnerPlay);
    }

    private static void PlayArrows(GameEngine game, int cardId)
    {
        var action = game.GetLegalActions(Owner).Single(item => item.CardId == cardId &&
            item.Kind == LegalActionKind.ArrowBarrage && item.ConversionSource is null);
        Accept(game, new PlayCardCommand(Owner, cardId, action.TargetSeats, game.Revision, P(game)!.PromptId));
        foreach (var seat in Opponents)
        {
            Reach(game, prompt => prompt.Kind == DecisionKind.RespondDodge && prompt.PlayerSeat == seat &&
                prompt.IncomingCard == CardKind.ArrowBarrage);
            Answer(game, choice => choice.Cards.Count == 1);
        }
    }

    private static CardUseFrame AcceptPayment(GameEngine game, int[] expectedPayment, PlayerSnapshot before)
    {
        var choice = P(game)!.Choices.Single(item => item.Cards.Order().SequenceEqual(expectedPayment));
        Require(choice.Targets.SequenceEqual(Opponents), "The offer freezes every legal common target in native order.");
        var movementIndex = game.CardMovements.Count;
        Answer(game, item => item.Id == choice.Id);
        Reach(game, prompt => IsDuelResponse(prompt, First));
        var duel = game.ResolutionStack.OfType<CardUseFrame>().Single(frame =>
            frame is { CardId: 0, CardKind: CardKind.Duel, SourceSeat: Owner });
        var paid = game.CardMovements.Skip(movementIndex)
            .Where(move => move.From == CardLocation.Hand(Owner) && move.To == CardLocation.DiscardPile)
            .Select(move => move.CardId).Order();
        Require(paid.SequenceEqual(expectedPayment) && duel.TargetSeats.SequenceEqual(Opponents) &&
            Player(game, Owner).HandLimit == before.HandLimit + Opponents.Length,
            "The exact group is discarded before one native three-target Duel with the matching hand-limit increase.");
        return duel;
    }

    private static bool IsOffer(PendingDecision prompt) => prompt is
        { Kind: DecisionKind.ProgramTrigger, PlayerSeat: Owner, SkillPrompt.SkillId: Skill };
    private static bool IsDuelResponse(PendingDecision prompt, int seat) => prompt.Kind == DecisionKind.RespondSlash &&
        prompt.IncomingCard == CardKind.Duel && prompt.PlayerSeat == seat;
    private static bool OwnerPlay(PendingDecision prompt) => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner };
    private static PlayerSnapshot Player(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(eventRecord => eventRecord.Payload).OfType<T>();
    private static void AssertCompletedOnce(GameEngine game, long duelId) => Require(
        Facts<CardUseDeclaredEvent>(game).Count(fact => fact is { CardId: 0, CardKind: CardKind.Duel, SourceSeat: Owner }) == 1 &&
        Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == duelId) == 1,
        "Lunzhan's single native Duel completes once and does not offer Lunzhan again.");

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var checkpoint = game.CreateCheckpoint();
        AssertSame(game, GameReplay.Restore(checkpoint, registry));
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(checkpoint)), registry);
        AssertSame(game, restored);
        return restored;
    }

    private static void AssertSame(GameEngine game, GameEngine replay) => Require(
        game.CardMovements.SequenceEqual(replay.CardMovements) &&
        Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(replay.CreateSnapshot(seat))),
        "The exact movements and each seat's view survive restore and accepted-command replay.");

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock, bool interactiveDiscard = false)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = Owner,
            HumanSeats = [Owner, .. Opponents], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = interactiveDiscard, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, _ => true);
        }
        Reach(game, OwnerPlay);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-card-shi-wen-chou-lunzhan", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            const string rules = """
                {"schemaVersion":__RULES_SCHEMA__,"skills":[{"id":"fixture:shi-wen-chou-lunzhan-driver","revision":1,
                  "activations":[{"id":"take-hit","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,
                    "targetKind":"anyLiving","usesPerTurn":1,"effects":[{"op":"damage","target":"owner","amount":1}]}]}]}
                """;
            const string presentation = """
                {"schemaVersion":3,"skills":{"fixture:shi-wen-chou-lunzhan-driver":{"name":"轮战测试","description":"令技能拥有者受到伤害。"}}}
                """;
            var catalog = SkillProgramCatalog.Load(SkillProgramTestJson.CurrentSchema(rules), presentation);
            builder.AddSkill(new(Driver, "轮战测试", "令技能拥有者受到伤害。") { Program = catalog.Programs[Driver] });
            CharacterFixtureContent.Register(new AdditionalSkillsBuilder(builder), General);
            foreach (var id in Generals.Skip(1))
                builder.AddGeneral(new(id, id, "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "轮战回归牌堆", 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "轮战回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class AdditionalSkillsBuilder(IContentRegistryBuilder builder) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => builder.AddGeneral(general.Id == General
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Driver] }
            : general);
        public void AddSkill(ContentSkillDefinition skill) => builder.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => builder.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => builder.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => builder.AddMode(mode);
    }
}
