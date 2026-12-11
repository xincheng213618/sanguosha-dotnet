using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardJieZhongHuiAuthorityChecks
{
    private const string General = "card:jie-zhong-hui";
    private const string Skill = "card:jie-quanji";
    private const string Mode = "identity:classic-card-jie-authority";
    private const string Deck = "fixture:card-jie-authority-deck";
    private const int Owner = 0, Duelist = 1;
    private static readonly string[] Generals = [General, "fixture:jie-authority-duelist",
        "fixture:jie-authority-peer-a", "fixture:jie-authority-peer-b"];

    public static void ForeignTurnActorAndTiedOwnerPlaceExactAuthority()
    {
        var stock = Enumerable.Range(0, 32).Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Club, index % 13 + 1)).ToArray();
        var (probe, _) = Start(stock);
        var ownerHand = probe.CreateSnapshot(Owner).Players[Owner].Hand;
        var duelistHand = probe.CreateSnapshot(Duelist).Players[Duelist].Hand;
        var replySlash = ownerHand[0].Id;
        var ownContribution = ownerHand[1].Id;
        var duel = duelistHand[0].Id;
        var foreignContribution = duelistHand[1].Id;
        stock[replySlash - 1] = new("standard:slash", Suit.Diamond, 7);
        stock[duel - 1] = new("standard:duel", Suit.Spade, 1);

        var (game, registry) = Start(stock);
        var originalLimit = game.CreateSnapshot(Owner).Players[Owner].HandLimit;
        Require(originalLimit is > 0, "The displayed original hand limit was captured on the owner's actual turn.");
        EndPlay(game, Owner);
        Reach(game, prompt => IsPlay(prompt, Duelist));
        var top = game.CreateCardZoneDiagnostics().Where(card => card.Location == CardLocation.DrawPile)
            .MaxBy(card => card.ZoneIndex)!.CardId;
        Play(game, Duelist, duel, LegalActionKind.Duel, [Owner]);
        Reach(game, prompt => prompt is { Kind: DecisionKind.RespondSlash, PlayerSeat: Owner });
        Answer(game, choice => choice.Cards.SequenceEqual([replySlash]));
        Reach(game, prompt => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Skill });
        Require(Facts<DamageAppliedEvent>(game).Single() is { SourceSeat: Owner, TargetSeat: Duelist, Amount: 1 } &&
            Facts<TurnStartedEvent>(game).Last().ActorSeat == Duelist,
            "The completed Duel damage belongs to the skill owner on the other participant's actual turn.");
        Activate(game);
        Reach(game, prompt => IsContribution(prompt, Duelist));
        var foreignChoice = game.CreateSnapshot(Duelist).PendingDecision!;
        Require(foreignChoice.IsPrivate && foreignChoice.Choices.Any(choice => choice.Cards.SequenceEqual([foreignContribution])) &&
            game.CreateSnapshot(Owner).PendingDecision is null && game.CreateSnapshot(2).PendingDecision is null &&
            game.CardMovements.Any(move => move.CardId == top && move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(Owner)),
            "The native draw settles first, then only the actual turn actor can read and select their own hand entities.");
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, restored);
        game = restored;

        Answer(game, choice => choice.Cards.SequenceEqual([foreignContribution]));
        Reach(game, prompt => IsContribution(prompt, Owner));
        Require(game.CreateSnapshot(2).Players[Owner].AuthorityCards!.Select(card => card.Id).SequenceEqual([foreignContribution]) &&
            P(game)!.Choices.Any(choice => choice.Cards.SequenceEqual([ownContribution])),
            "The first exact contribution is already public when the tied-largest owner chooses a second contribution.");
        Answer(game, choice => choice.Cards.SequenceEqual([ownContribution]));
        Reach(game, prompt => IsPlay(prompt, Duelist));
        Require(Facts<CardsDrawnEvent>(game).SequenceEqual([new(Owner, 1)]) &&
            game.CreateSnapshot(3).Players[Owner].AuthorityCards!.Select(card => card.Id).ToHashSet()
                .SetEquals([foreignContribution, ownContribution]) &&
            Facts<ProgramBindingResolvedEvent>(game).Count(item => item.SkillId == Skill && item.Completed) == 1,
            "One damage point awards one draw and moves the two original hand entities once.");

        for (var seat = Duelist; seat < game.PlayerCount; seat++)
        {
            EndPlay(game, seat);
            var next = (seat + 1) % game.PlayerCount;
            Reach(game, prompt => IsPlay(prompt, next));
        }
        Require(game.CreateSnapshot(Owner).Players[Owner].HandLimit == originalLimit + 2,
            "Each public authority entity adds one to the current hand limit.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    public static void IncomingDamageOffersEachPointSeparately()
    {
        var stock = Enumerable.Range(0, 32).Select(index => new ContentDeckPhysicalCard("standard:peach", Suit.Club, index % 13 + 1)).ToArray();
        var (probe, _) = Start(stock);
        var attackingHand = probe.CreateSnapshot(Duelist).Players[Duelist].Hand;
        var alcohol = attackingHand[0].Id;
        var slash = attackingHand[1].Id;
        var foreignContribution = attackingHand[2].Id;
        stock[alcohol - 1] = new("standard:alcohol", Suit.Heart, 8);
        stock[slash - 1] = new("standard:slash", Suit.Club, 7);

        var (game, registry) = Start(stock);
        EndPlay(game, Owner);
        Reach(game, prompt => IsPlay(prompt, Duelist));
        Play(game, Duelist, alcohol, LegalActionKind.Alcohol, []);
        Reach(game, prompt => IsPlay(prompt, Duelist));
        Play(game, Duelist, slash, LegalActionKind.Slash, [Owner]);
        Reach(game, IsAuthorityActivation);
        var firstOffer = P(game)!.PromptId;
        Require(Facts<DamageAppliedEvent>(game).Single() is { SourceSeat: Duelist, TargetSeat: Owner, Amount: 2 },
            "An ordinary alcoholic Slash produces one two-point damage occurrence.");
        Skip(game);
        Reach(game, IsAuthorityActivation);
        Require(P(game)!.PromptId != firstOffer && !Facts<CardsDrawnEvent>(game).Any(),
            "Declining the first point still leaves a separate offer for the second point.");
        Activate(game);
        Reach(game, prompt => IsContribution(prompt, Duelist));
        Answer(game, choice => choice.Cards.SequenceEqual([foreignContribution]));
        Reach(game, prompt => IsContribution(prompt, Owner));
        var ownContribution = P(game)!.Choices.First(choice => choice.Cards.Count == 1).Cards.Single();
        Answer(game, choice => choice.Cards.SequenceEqual([ownContribution]));
        Reach(game, prompt => IsPlay(prompt, Duelist));
        Require(Facts<CardsDrawnEvent>(game).SequenceEqual([new(Owner, 1)]) &&
            game.CreateSnapshot(2).Players[Owner].AuthorityCards!.Select(card => card.Id).ToHashSet()
                .SetEquals([foreignContribution, ownContribution]),
            "Accepting the second point draws once and settles its placements on the original incoming damage.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static bool IsAuthorityActivation(PendingDecision prompt) => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Skill } &&
        prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");

    private static bool IsPlay(PendingDecision prompt, int seat) => prompt is { Kind: DecisionKind.PlayCard } && prompt.PlayerSeat == seat;
    private static bool IsContribution(PendingDecision prompt, int seat) => prompt is { SkillPrompt.SkillId: Skill } && prompt.PlayerSeat == seat &&
        prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "select-and-move-owned-card");
    private static void EndPlay(GameEngine game, int seat) => Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private static void Play(GameEngine game, int seat, int card, LegalActionKind kind, int[] targets)
    {
        var action = game.GetLegalActions(seat).Single(item => item.Kind == kind && item.CardId == card &&
            item.ConversionSource is null && item.TargetSeats.SequenceEqual(targets));
        Accept(game, new PlayCardCommand(seat, card, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
    }

    private static void AssertSame(GameEngine game, GameEngine replayed) => Require(game.CardMovements.SequenceEqual(replayed.CardMovements) &&
        Enumerable.Range(0, game.PlayerCount).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(replayed.CreateSnapshot(seat))),
        "Replay preserves exact card movement, pending selection privacy and every seat's view.");

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] cards)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(cards));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = Owner,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, _ => true);
        }
        Reach(game, prompt => IsPlay(prompt, Owner));
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] cards) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-card-jie-authority", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, General);
            foreach (var id in Generals.Skip(1))
                builder.AddGeneral(new(id, id, "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "权计回归牌堆", 3, 0, []) { PhysicalCards = cards });
            builder.AddMode(new(Mode, "权计回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
