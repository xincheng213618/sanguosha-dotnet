using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardShiYanLiangQuotaChecks
{
    private const string Skill = "card:shi-xiayong";
    private const string Mode = "identity:card-shi-yan-liang-quota";
    private const string Deck = "fixture:card-shi-yan-liang-quota-deck";
    private const int Owner = 0, FirstTarget = 1, FreshTarget = 3;
    private static readonly string[] Generals = ["fixture:xiayong-owner", "fixture:xiayong-first",
        "fixture:xiayong-peer", "fixture:xiayong-fresh"];

    public static void FreshTargetsPreserveNativeQuotaUntilPositiveDamage()
    {
        var cards = Enumerable.Range(0, 48)
            .Select(index => new ContentDeckPhysicalCard("standard:peach", Suit.Heart, index % 13 + 1)).ToArray();
        var (probe, _) = Start(cards);
        var hand = probe.CreateSnapshot(Owner).Players[Owner].Hand.Select(card => card.Id).ToArray();
        foreach (var slash in hand.Take(5))
            cards[slash - 1] = new("standard:slash", Suit.Club, 7);
        foreach (var alcohol in hand.Skip(5))
            cards[alcohol - 1] = new("standard:alcohol", Suit.Heart, 8);
        var dodge = probe.CreateSnapshot(FirstTarget).Players[FirstTarget].Hand[0].Id;
        cards[dodge - 1] = new("standard:dodge", Suit.Diamond, 2);

        var (game, registry) = Start(cards);
        Play(game, hand[5], LegalActionKind.Alcohol, []);
        Reach(game, prompt => IsPlay(prompt, Owner));
        Play(game, hand[0], LegalActionKind.Slash, [FirstTarget]);
        Reach(game, prompt => prompt is { Kind: DecisionKind.RespondDodge, PlayerSeat: FirstTarget });
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, restored);
        game = restored;
        Answer(game, choice => choice.Cards.SequenceEqual([dodge]));
        Reach(game, prompt => IsPlay(prompt, Owner));
        Require(!game.Events.Any(item => item.Payload is DamageAppliedEvent or CardUseDebitRecordedEvent),
            "The dodged Slash does not damage the target or debit the ordinary Slash quota.");

        Play(game, hand[6], LegalActionKind.Alcohol, []);
        Reach(game, prompt => IsPlay(prompt, Owner));
        Require(game.Events.Count(item => item.Payload is AlcoholAppliedEvent) == 2,
            "Normal Alcohol can be used again once its first effect was consumed and the implicit self target has not taken damage.");
        Play(game, hand[1], LegalActionKind.Slash, [FirstTarget]);
        Reach(game, prompt => IsPlay(prompt, Owner));
        Require(game.Events.Select(item => item.Payload).OfType<DamageAppliedEvent>().Single() is
                { SourceSeat: Owner, TargetSeat: FirstTarget, Amount: 2 } && DebitCount(game) == 0,
            "The accepted Slash to an undamaged target remains exempt when that use itself deals damage.");

        Play(game, hand[2], LegalActionKind.Slash, [FirstTarget]);
        Reach(game, prompt => IsPlay(prompt, Owner));
        Require(DebitCount(game) == 1, "The next Slash to that damaged target consumes the ordinary quota exactly once.");
        var remaining = game.GetLegalActions(Owner).Where(action => action.Kind == LegalActionKind.Slash && action.CardId == hand[3]).ToArray();
        Require(!remaining.Any(action => action.TargetSeats.SequenceEqual([FirstTarget])) &&
            remaining.Any(action => action.TargetSeats.SequenceEqual([FreshTarget])),
            "The spent ordinary quota blocks the damaged target without blocking another undamaged target in range.");
        Play(game, hand[3], LegalActionKind.Slash, [FreshTarget]);
        Reach(game, prompt => IsPlay(prompt, Owner));
        Require(DebitCount(game) == 1, "A different eligible target still does not debit the spent ordinary quota.");

        for (var seat = 0; seat < game.PlayerCount; seat++)
        {
            if (seat == FirstTarget)
            {
                var peach = game.GetLegalActions(seat).First(action => action.Kind == LegalActionKind.Peach &&
                    action.CardId is not null && action.ConversionSource is null);
                Accept(game, new PlayCardCommand(seat, peach.CardId!.Value, peach.TargetSeats, game.Revision,
                    P(game)!.PromptId, peach.PlayedCardKind));
                Reach(game, prompt => IsPlay(prompt, FirstTarget));
            }
            Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
            var next = (seat + 1) % game.PlayerCount;
            Reach(game, prompt => IsPlay(prompt, next));
        }
        Play(game, hand[4], LegalActionKind.Slash, [FirstTarget]);
        Reach(game, prompt => IsPlay(prompt, Owner));
        Require(DebitCount(game) == 1, "The next actual turn starts with an empty damage-recipient set.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static bool IsPlay(PendingDecision prompt, int seat) => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat;
    private static int DebitCount(GameEngine game) => game.Events.Count(item => item.Payload is CardUseDebitRecordedEvent);

    private static void Play(GameEngine game, int card, LegalActionKind kind, int[] targets)
    {
        var action = game.GetLegalActions(Owner).Single(item => item.Kind == kind && item.CardId == card && item.ConversionSource is null &&
            item.TargetSeats.SequenceEqual(targets));
        Accept(game, new PlayCardCommand(Owner, card, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
    }

    private static void AssertSame(GameEngine game, GameEngine restored) => Require(game.CardMovements.SequenceEqual(restored.CardMovements) &&
        Enumerable.Range(0, game.PlayerCount).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(restored.CreateSnapshot(seat))),
        "Replay preserves card payments, responses and every seat's view.");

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
        public PackageManifest Manifest { get; } = new("fixture-card-shi-yan-liang-quota", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, "card:shi-yan-liang");
            builder.AddGeneral(new(Generals[Owner], "测试武将", "", Skill, "qun", 4));
            foreach (var id in Generals.Skip(1))
                builder.AddGeneral(new(id, id, "", "standard:none", "qun", 6));
            builder.AddDeck(new(Deck, "狭勇次数回归牌堆", 7, 0, []) { PhysicalCards = cards });
            builder.AddMode(new(Mode, "狭勇次数回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
