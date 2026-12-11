using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardJieMaZhongChecks
{
    private const string General = "card:jie-ma-zhong", Fuman = "card:jie-fuman", Activation = "discard-to-gift-slash";
    private const string Guhuo = "classic:guhuo";
    private const string Mode = "identity:classic-card-jie-ma-zhong", Deck = "fixture:jie-ma-zhong-deck";
    private const int Owner = 0, First = 1, Second = 2, Last = 3;
    private static readonly string[] Generals =
        [General, "fixture:jie-ma-zhong-first", "fixture:jie-ma-zhong-second", "fixture:jie-ma-zhong-last"];

    public static void FumanUsesExactDiscardEntitiesAndLimitsEachRecipient()
    {
        var standard = StandardContentRegistry.CreateWithClassicGenerals();
        Require(standard.Generals[General] is { BaseHp: 4, FactionId: "shu" } general &&
                general.SkillIds.SequenceEqual([Fuman]) && standard.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(General),
            "The Shu general with the distinct Fuman is selectable in the normal eight-player pool.");

        var (game, registry, paid) = Prepare("standard:slash", "standard:fire_slash");
        Gift(game, paid[0], First);
        var revision = game.Revision;
        var movementStart = game.CardMovements.Count;
        var duplicate = game.Submit(new UseProgramSkillCommand(Owner, Fuman, Activation, [paid[1]], [First], revision, P(game)!.PromptId));
        Require(!duplicate.Accepted && game.Revision == revision && game.CardMovements.Count == movementStart,
            "A second Fuman on the same recipient in this Play phase cannot discard the attempted material.");

        Gift(game, paid[1], Second, CardKind.FireSlash);
        game = Cold(game, registry);
        NextPlay(game, First);
        movementStart = game.CardMovements.Count;
        PlaySlash(game, First, paid[0], Owner);
        AssertDeparture(game, movementStart, First, paid[0], CardLocation.Processing, CardMoveReasons.Use);
        Require(Draws(game, movementStart, Owner) == 1 && Draws(game, movementStart, First) == 1 && Draws(game, movementStart, Second) == 0,
            "Using the gifted Slash draws one for its holder and one for Ma Zhong.");

        NextPlay(game, Second);
        EndPlay(game);
        Reach(game, prompt => prompt is { Kind: DecisionKind.DiscardCards, PlayerSeat: Second });
        var discard = P(game)!;
        Require(discard.RequiredCardCount == 1 && discard.ValidCardIds.Contains(paid[1]),
            "The holder can discard the exact gifted elemental Slash during the still-active next turn.");
        movementStart = game.CardMovements.Count;
        Accept(game, new DiscardCardsCommand(Second, [paid[1]], discard.PromptId, game.Revision));
        ReachPlay(game, Last);
        var departures = game.CardMovements.Skip(movementStart).Where(move => move.CardId == paid[1]).ToArray();
        Require(departures is [{ From: var from, To: var to }] && from == CardLocation.Hand(Second) && to == CardLocation.DiscardPile &&
                Draws(game, movementStart, Owner) == 0 && Draws(game, movementStart, Second) == 1,
            "Discarding the original gifted entity rewards only its recipient before that turn ends.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    public static void FumanCountsNativeDuelResponseAsPlayingTheGiftedSlash()
    {
        var (game, registry, paid) = Prepare("standard:slash", "standard:duel");
        Gift(game, paid[0], First);
        Play(game, Owner, paid[1], LegalActionKind.Duel, First);
        Reach(game, prompt => prompt is { Kind: DecisionKind.RespondSlash, PlayerSeat: First, IncomingCard: CardKind.Duel });
        game = Cold(game, registry);
        var movementStart = game.CardMovements.Count;
        Answer(game, choice => choice.Cards.SequenceEqual([paid[0]]));
        Reach(game, prompt => prompt is { Kind: DecisionKind.RespondSlash, PlayerSeat: Owner, IncomingCard: CardKind.Duel } ||
                              prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner });
        if (P(game)!.Kind == DecisionKind.RespondSlash)
        {
            Answer(game, choice => choice.Cards.Count == 0);
            ReachPlay(game, Owner);
        }

        AssertDeparture(game, movementStart, First, paid[0], CardLocation.Processing, CardMoveReasons.Respond);
        Require(Draws(game, movementStart, Owner) == 1 && Draws(game, movementStart, First) == 1,
            "The physical Slash response in Duel resolves exactly one draw for each participant.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    public static void FumanSelfGiftSurvivesIssuingTurnAndExpiresAfterRecipientsNextTurn()
    {
        var (game, registry, paid) = Prepare("standard:slash", "standard:dodge");
        Gift(game, paid[0], Owner);
        foreach (var seat in new[] { First, Second, Last, Owner })
            NextPlay(game, seat);
        game = Cold(game, registry);
        var movementStart = game.CardMovements.Count;
        PlaySlash(game, Owner, paid[0], First);
        Require(Draws(game, movementStart, Owner) == 2,
            "A self-gift remains live on the next own turn and both roles draw for its real use.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        (game, registry, paid) = Prepare("standard:slash", "standard:dodge");
        Gift(game, paid[0], First);
        foreach (var seat in new[] { First, Second, Last, Owner, First })
            NextPlay(game, seat);
        game = Cold(game, registry);
        movementStart = game.CardMovements.Count;
        PlaySlash(game, First, paid[0], Owner);
        AssertDeparture(game, movementStart, First, paid[0], CardLocation.Processing, CardMoveReasons.Use);
        Require(Draws(game, movementStart, Owner) == 0 && Draws(game, movementStart, First) == 0,
            "The same physical Slash stays usable after the recipient's next actual turn returned, with the Fuman rewards expired.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    public static void FumanDeclarationPaysDonorOnlyForAGenuineChallengedUse()
    {
        foreach (var truthful in new[] { true, false })
        {
            var (game, registry, paid) = Prepare("standard:slash", "standard:dodge", withGuhuo: true);
            Gift(game, paid[0], First);
            NextPlay(game, First);
            var kind = truthful ? CardKind.Slash : CardKind.FireSlash;
            var action = game.GetLegalActions(First).Single(item => item.CardId == paid[0] && item.Kind == LegalActionKind.Slash &&
                item.ConversionSource?.SkillId == Guhuo && item.PlayedCardKind == kind && item.TargetSeats.SequenceEqual([Owner]));
            var movementStart = game.CardMovements.Count;
            Accept(game, new PlayCardCommand(First, paid[0], action.TargetSeats, game.Revision, P(game)!.PromptId, kind)
                { ConversionSource = action.ConversionSource, AdditionalConversionSources = action.AdditionalConversionSources });
            Reach(game, prompt => prompt.Choices.Any(choice => choice.Parameters.ContainsKey("declaration-answer")));
            var declaration = game.ResolutionStack.OfType<CardDeclarationFrame>().Single();
            AssertDeparture(game, movementStart, First, paid[0], CardLocation.Processing, new("conversion.declaration.pay"));
            Require(declaration.Payment.Cost.CardId == paid[0] && declaration.Payment.DeclaredKind == kind &&
                    Draws(game, movementStart, First) == 1 && Draws(game, movementStart, Owner) == 0,
                "The received entity leaves Hand once before the challenge, rewarding only the recipient at that point.");

            game = Cold(game, registry);
            Answer(game, choice => choice.Parameters.GetValueOrDefault("declaration-answer") == "challenge");
            FinishSlash(game, First, Owner);
            var payloads = game.Events.Select(item => item.Payload).ToArray();
            var reveal = payloads.OfType<CardDeclarationRevealedEvent>().Single(item => item.DeclarationId == declaration.Id);
            Require(reveal.Card.Id == paid[0] && reveal.Succeeded == truthful &&
                    payloads.OfType<CardUseFinishedEvent>().Count(item => item.CardId == paid[0]) == (truthful ? 1 : 0),
                "A truthful declaration finishes its real use, while the disproved elemental declaration never becomes a use.");
            Require(game.CardMovements.Skip(movementStart).Count(move => move.CardId == paid[0] && move.From == CardLocation.Processing &&
                        move.To == CardLocation.DiscardPile && move.Reason.Value == "conversion.declaration.failed") == (truthful ? 0 : 1) &&
                    Draws(game, movementStart, First) == 1 && Draws(game, movementStart, Owner) == (truthful ? 1 : 0),
                "The gift gives its holder one draw in both branches, and Ma Zhong draws only for the actual successful use.");
            AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
        }
    }

    private static void Gift(GameEngine game, int paid, int target, CardKind kind = CardKind.Slash)
    {
        var movementStart = game.CardMovements.Count;
        Accept(game, new UseProgramSkillCommand(Owner, Fuman, Activation, [paid], [target], game.Revision, P(game)!.PromptId));
        ReachPlay(game, Owner);
        var movements = game.CardMovements.Skip(movementStart).Where(move => move.CardId == paid).ToArray();
        Require(movements.Length == 2 && movements[0].From == CardLocation.Hand(Owner) && movements[0].To == CardLocation.DiscardPile &&
                movements[1].From == CardLocation.DiscardPile && movements[1].To == CardLocation.Hand(target) && movements[1].CardKind == kind &&
                View(game, target).Hand.Any(card => card.Id == paid),
            "Fuman first pays a real discard and then transfers the only matching Slash from the discard pile by physical ID.");
    }

    private static void AssertDeparture(GameEngine game, int start, int holder, int card, CardLocation to, CardMoveReason reason)
    {
        var departures = game.CardMovements.Skip(start).Where(move => move.CardId == card && move.From == CardLocation.Hand(holder)).ToArray();
        Require(departures is [var departure] && departure.To == to && departure.Reason == reason,
            "The reward follows the single original physical departure and its actual action reason.");
    }

    private static int Draws(GameEngine game, int start, int seat) => game.CardMovements.Skip(start)
        .Count(move => move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(seat));

    private static void PlaySlash(GameEngine game, int holder, int card, int target)
    {
        Play(game, holder, card, LegalActionKind.Slash, target);
        FinishSlash(game, holder, target);
    }

    private static void FinishSlash(GameEngine game, int holder, int target)
    {
        Reach(game, prompt => prompt is { Kind: DecisionKind.RespondDodge } && prompt.PlayerSeat == target ||
                              prompt is { Kind: DecisionKind.PlayCard } && prompt.PlayerSeat == holder);
        if (P(game)!.Kind == DecisionKind.RespondDodge)
        {
            Answer(game, choice => choice.Cards.Count == 1);
            ReachPlay(game, holder);
        }
    }

    private static void Play(GameEngine game, int seat, int card, LegalActionKind kind, int target)
    {
        var action = game.GetLegalActions(seat).Single(item => item.CardId == card && item.Kind == kind &&
            item.TargetSeats.SequenceEqual([target]) && item.ConversionSource is null);
        Accept(game, new PlayCardCommand(seat, card, action.TargetSeats, game.Revision, P(game)!.PromptId));
    }

    private static void EndPlay(GameEngine game)
    {
        var play = P(game)!;
        Accept(game, new EndPlayPhaseCommand(play.PlayerSeat, game.Revision, play.PromptId));
    }

    private static void NextPlay(GameEngine game, int seat)
    {
        EndPlay(game);
        ReachPlay(game, seat);
    }

    private static void ReachPlay(GameEngine game, int seat)
    {
        for (var step = 0; step < 100; step++)
        {
            var pending = P(game);
            if (pending is { Kind: DecisionKind.PlayCard } play && play.PlayerSeat == seat)
                return;
            if (pending is { Kind: DecisionKind.DiscardCards } discard)
            {
                var slashes = View(game, discard.PlayerSeat).Hand.Where(card =>
                        card.Kind is CardKind.Slash or CardKind.FireSlash or CardKind.ThunderSlash or CardKind.ColdSlash)
                    .Select(card => card.Id).ToHashSet();
                var cards = discard.ValidCardIds.OrderBy(slashes.Contains).Take(discard.RequiredCardCount).ToArray();
                Accept(game, new DiscardCardsCommand(discard.PlayerSeat, cards, discard.PromptId, game.Revision));
                continue;
            }
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        }
        throw new InvalidOperationException("The Fuman fixture did not reach the requested Play phase: " + P(game)?.Prompt);
    }

    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, restored);
        return restored;
    }

    private static void AssertSame(GameEngine game, GameEngine replay) => Require(game.CardMovements.SequenceEqual(replay.CardMovements) &&
        Enumerable.Range(0, game.PlayerCount).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(replay.CreateSnapshot(seat))),
        "Cold restoration and accepted-command replay preserve physical movements and every seat's view.");

    private static (GameEngine Game, ContentRegistry Registry, int[] Paid) Prepare(string first, string second, bool withGuhuo = false)
    {
        var stock = Enumerable.Range(0, 48).Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, index % 13 + 1)).ToArray();
        var (probe, _) = Start(stock, withGuhuo);
        var paid = View(probe, Owner).Hand.Take(2).Select(card => card.Id).ToArray();
        stock[paid[0] - 1] = new(first, Suit.Spade, 7);
        stock[paid[1] - 1] = new(second, Suit.Club, 8);
        var (game, registry) = Start(stock, withGuhuo);
        return (game, registry, paid);
    }

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock, bool withGuhuo)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, withGuhuo));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 19, PlayerCount = 4, HumanSeat = Owner,
            HumanSeats = [Owner, First, Second, Last], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = true, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, _ => true);
        }
        ReachPlay(game, Owner);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, bool withGuhuo) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-jie-ma-zhong", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, withGuhuo ? [General, "classic:yu-ji"] : [General]);
            builder.AddGeneral(new(Generals[First], Generals[First], "", withGuhuo ? Guhuo : "standard:none", "qun", 5));
            builder.AddGeneral(new(Generals[Second], Generals[Second], "", "standard:none", "qun", 3));
            builder.AddGeneral(new(Generals[Last], Generals[Last], "", "standard:none", "qun", 5));
            builder.AddDeck(new(Deck, "抚蛮回归牌堆", 3, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "抚蛮回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
