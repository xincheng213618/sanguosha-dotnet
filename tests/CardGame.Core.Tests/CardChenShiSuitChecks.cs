using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardChenShiSuitChecks
{
    private const string ChenShi = "card:chen-shi", Skill = "card:qingbei";
    private const string Mode = "identity:classic-card-chen-shi", Deck = "fixture:card-chen-shi-suits-deck";
    private const int Owner = 0, Attacker = 1;
    private static readonly string[] Generals = [ChenShi, "fixture:chen-shi-attacker", "fixture:chen-shi-neighbor", "fixture:chen-shi-peer"];

    public static void RoundSuitChoicesPreserveUseResponseAndResetCold()
    {
        var standard = StandardContentRegistry.CreateWithClassicGenerals();
        Require(standard.Generals[ChenShi] is { CharacterId: "character:chen-shi", SkillId: Skill } &&
            standard.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(ChenShi),
            "The embedded Chen Shi and his skill are available in the standard eight-player classic draft.");
        var draft = GameEngine.CreateStandard(new GameOptions { Seed = 31, ModeId = "identity:classic-8", PlayerCount = 8,
            HumanSeat = Owner, HumanRole = Role.Lord, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false }, standard);
        Accept(draft, new StartGameCommand());
        Accept(draft, new RequestGeneralRosterCommand(Owner, true, draft.Revision, P(draft)!.PromptId));
        Require(P(draft)!.ValidContentIds.Contains(ChenShi), "The public full roster offers Chen Shi.");
        Accept(draft, new SelectGeneralCommand(Owner, ChenShi, draft.Revision, P(draft)!.PromptId));
        Require(Facts<GeneralSelectedEvent>(draft).Any(item => item is { ActorSeat: Owner, GeneralId: ChenShi }),
            "The standard draft accepts the chosen general.");

        var stock = Enumerable.Range(0, 32).Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Club, index % 13 + 1)).ToArray();
        var initial = StartAtRoundChoice(stock).Game;
        var hand = initial.CreateSnapshot(Owner).Players[Owner].Hand;
        var blockedSlash = hand[0].Id;
        var responseSlash = hand[1].Id;
        var allowedEquipment = hand[2].Id;
        var allowedDodge = hand[3].Id;
        var opponentHand = initial.CreateSnapshot(Attacker).Players[Attacker].Hand;
        var duel = opponentHand[0].Id;
        var incomingSlash = opponentHand[1].Id;
        stock[blockedSlash - 1] = new("standard:slash", Suit.Club, 7);
        stock[responseSlash - 1] = new("standard:slash", Suit.Spade, 7);
        stock[allowedEquipment - 1] = new("standard:crossbow", Suit.Heart, 1);
        stock[allowedDodge - 1] = new("standard:dodge", Suit.Heart, 2);
        stock[duel - 1] = new("standard:duel", Suit.Diamond, 1);
        stock[incomingSlash - 1] = new("standard:slash", Suit.Diamond, 7);

        var (game, registry) = StartAtRoundChoice(stock);
        Require(Facts<RoundStartedEvent>(game).Single() is { RoundNumber: 1, ActorSeat: Owner } && !Facts<TurnStartedEvent>(game).Any() &&
            game.CreateSnapshot(Owner).PendingDecision is { IsPrivate: true } roundChoice &&
            roundChoice.Choices.Select(Option).ToHashSet(StringComparer.Ordinal).SetEquals(Enumerable.Range(0, 16).Select(mask => $"suits-{mask}")),
            "The actual first-round prelude gives its owner all sixteen suit sets, including the empty set, before Play begins.");
        game = Cold(game, registry);
        Answer(game, choice => Option(choice) == "suits-5");
        Reach(game, prompt => IsPlay(prompt, Owner));

        Require(!game.GetLegalActions(Owner).Any(action => action.Kind == LegalActionKind.Slash && action.CardId == blockedSlash) &&
            game.GetLegalActions(Owner).Any(action => action.Kind == LegalActionKind.Equip && action.CardId == allowedEquipment),
            "The selected Club restriction blocks the ordinary Slash while the unselected Heart equipment stays legal.");
        var revision = game.Revision;
        var movementCount = game.CardMovements.Count;
        var play = P(game)!;
        var rejected = game.Submit(new PlayCardCommand(Owner, blockedSlash, [Attacker], revision, play.PromptId));
        Require(!rejected.Accepted && game.Revision == revision && game.CardMovements.Count == movementCount && P(game)?.PromptId == play.PromptId,
            "Submitting a blocked-suit use through the public command leaves Play and its material untouched.");

        var expectedDraw = game.CreateCardZoneDiagnostics().Where(card => card.Location == CardLocation.DrawPile)
            .OrderByDescending(card => card.ZoneIndex).Take(2).Select(card => card.CardId).ToArray();
        Play(game, Owner, allowedEquipment, LegalActionKind.Equip, []);
        Reach(game, prompt => IsPlay(prompt, Owner));
        var reward = game.CardMovements.Skip(movementCount).Where(move => move.From == CardLocation.DrawPile).ToArray();
        Require(reward.Select(move => move.CardId).SequenceEqual(expectedDraw) && reward.All(move => move.To == CardLocation.Hand(Owner)) &&
            Facts<CardsDrawnEvent>(game).SequenceEqual([new(Owner, 2)]) &&
            game.CreateSnapshot(Owner).Players[Owner].Equipment.Any(card => card.Id == allowedEquipment && card.Kind == CardKind.Crossbow),
            "Completing a genuine unblocked suited hand use places its original equipment and draws the exact two top entities in one batch.");

        EndPlay(game, Owner);
        Reach(game, prompt => prompt is { Kind: DecisionKind.DiscardCards, PlayerSeat: Owner });
        var discard = P(game)!;
        Accept(game, new DiscardCardsCommand(Owner, expectedDraw.Take(discard.RequiredCardCount).ToArray(), discard.PromptId, game.Revision));
        Reach(game, prompt => IsPlay(prompt, Attacker));
        var hp = game.CreateSnapshot(Owner).Players[Owner].Hp;
        Play(game, Attacker, duel, LegalActionKind.Duel, [Owner]);
        Reach(game, prompt => prompt is { Kind: DecisionKind.RespondSlash, PlayerSeat: Owner });
        Require(P(game)!.Choices.Any(choice => choice.Cards.SequenceEqual([responseSlash])),
            "The selected Spade restriction leaves the physical Slash response to Duel available.");
        game = Cold(game, registry);
        Answer(game, choice => choice.Cards.SequenceEqual([responseSlash]));
        Reach(game, prompt => prompt is { Kind: DecisionKind.RespondSlash, PlayerSeat: Attacker });
        Answer(game, choice => choice.Cards.Count == 0);
        Reach(game, prompt => IsPlay(prompt, Attacker));
        Require(Facts<CardRespondedEvent>(game).Single(item => item.CardId == responseSlash) is { ResponderSeat: Owner, SourceSeat: Attacker } &&
            game.CreateSnapshot(Owner).Players[Owner].Hp == hp && Facts<CardsDrawnEvent>(game).SequenceEqual([new(Owner, 2)]),
            "The Duel response pays its selected suit once and earns no use reward.");

        Play(game, Attacker, incomingSlash, LegalActionKind.Slash, [Owner]);
        Reach(game, prompt => prompt is { Kind: DecisionKind.RespondDodge, PlayerSeat: Owner });
        Require(P(game)!.ValidCardIds.SequenceEqual([allowedDodge]),
            "Dodging Slash as a genuine use offers Heart and removes all barred Club Dodges.");
        Answer(game, choice => choice.Cards.SequenceEqual([allowedDodge]));
        Reach(game, prompt => IsPlay(prompt, Attacker));
        Require(Facts<CardRespondedEvent>(game).Single(item => item.CardId == allowedDodge) is { ResponderSeat: Owner, SourceSeat: Attacker } &&
            game.CreateSnapshot(Owner).Players[Owner].Hp == hp && Facts<CardsDrawnEvent>(game).SequenceEqual([new(Owner, 2), new(Owner, 2)]),
            "Dodging Slash with a suited hand card prevents damage and earns the use reward once.");

        for (var seat = Attacker; seat < game.PlayerCount - 1; seat++)
        {
            EndPlay(game, seat);
            var next = seat + 1;
            Reach(game, prompt => IsPlay(prompt, next));
        }
        EndPlay(game, game.PlayerCount - 1);
        Reach(game, IsSuitChoice);
        Require(Facts<RoundStartedEvent>(game).Select(item => item.RoundNumber).SequenceEqual([1, 2]),
            "The next selection appears only at the next actual round boundary.");
        game = Cold(game, registry);
        Answer(game, choice => Option(choice) == "suits-0");
        Reach(game, prompt => IsPlay(prompt, Owner));
        Play(game, Owner, blockedSlash, LegalActionKind.Slash, [Attacker]);
        Reach(game, prompt => prompt is { Kind: DecisionKind.RespondDodge, PlayerSeat: Attacker });
        Answer(game, choice => choice.Cards.Count == 1);
        Reach(game, prompt => IsPlay(prompt, Owner));
        Require(Facts<CardUseFinishedEvent>(game).Count(item => item.CardId == blockedSlash) == 1 &&
            Facts<CardsDrawnEvent>(game).SequenceEqual([new(Owner, 2), new(Owner, 2)]),
            "After the empty round choice, the previously blocked Slash completes and receives no stale prior-round bonus.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static bool IsSuitChoice(PendingDecision prompt) => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Skill } &&
        prompt.Choices.Any(choice => Option(choice) == "suits-0");
    private static bool IsPlay(PendingDecision prompt, int seat) => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat;
    private static string? Option(PromptChoice choice) => choice.Parameters.GetValueOrDefault("option-id");
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();
    private static void EndPlay(GameEngine game, int seat) => Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));

    private static void Play(GameEngine game, int seat, int card, LegalActionKind kind, IReadOnlyList<int> targets)
    {
        var action = game.GetLegalActions(seat).Single(item => item.Kind == kind && item.CardId == card &&
            item.ConversionSource is null && item.TargetSeats.SequenceEqual(targets));
        Accept(game, new PlayCardCommand(seat, card, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, restored);
        return restored;
    }

    private static void AssertSame(GameEngine game, GameEngine replayed)
    {
        Require(game.CardMovements.SequenceEqual(replayed.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(replayed.CreateSnapshot(seat))),
            "Replay retains exact material movements and every seat's view of the current round.");
    }

    private static (GameEngine Game, ContentRegistry Registry) StartAtRoundChoice(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = Owner,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = true, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } setup)
        {
            Accept(game, new SelectGeneralCommand(setup.PlayerSeat, Generals[setup.PlayerSeat], game.Revision, setup.PromptId));
            Reach(game, _ => true);
        }
        Reach(game, IsSuitChoice);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-card-chen-shi-suits", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, ChenShi);
            foreach (var id in Generals.Skip(1))
                builder.AddGeneral(new(id, id, "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "陈式花色测试牌堆", 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "陈式花色回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
