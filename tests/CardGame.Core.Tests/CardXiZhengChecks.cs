using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardXiZhengChecks
{
    private const string Hero = "card:xi-zheng", Danyi = "card:danyi", Wencan = "card:wencan";
    private const string Mode = "identity:classic-card-xi-zheng", Deck = "fixture:card-xi-zheng-deck";
    private const int Owner = 0, First = 1, Far = 2, Last = 3;
    private static readonly int[] OtherSeats = [First, Far, Last];
    private static readonly string[] Generals = [Hero, "fixture:xi-zheng-first", "fixture:xi-zheng-far", "fixture:xi-zheng-last"];

    internal static void DanyiUsesOnlyImmediateActualUseTargetsCold()
    {
        var stock = CreateStock();
        var (probe, _) = Start(stock);
        var opening = Player(probe, Owner).Hand.Select(card => card.Id).ToArray();
        var (firstArrow, secondArrow, duel, counterspell, responseSlash) = (opening[0], opening[1], opening[2], opening[3], opening[4]);
        var (opposingDuel, nextOpposingDuel) = (Player(probe, First).Hand[0].Id, Player(probe, First).Hand[1].Id);
        Put(stock, firstArrow, "standard:arrow_barrage");
        Put(stock, secondArrow, "standard:arrow_barrage");
        Put(stock, duel, "standard:duel");
        Put(stock, counterspell, "standard:nullification", Suit.Club);
        Put(stock, responseSlash, "standard:slash");
        Put(stock, opposingDuel, "standard:duel", Suit.Club);
        Put(stock, nextOpposingDuel, "standard:duel", Suit.Club);

        var (game, registry) = Start(stock);
        Require(registry.Generals[Hero] is { BaseHp: 3, FactionId: "shu" } definition &&
            definition.SkillIds.ToHashSet().SetEquals([Danyi, Wencan]),
            "The roster loads the three-HP Shu edition with both skills.");
        var firstTurn = game.State.TurnNumber;

        Use(game, Owner, firstArrow);
        ResolveArrows(game);

        var fullOverlap = Cold(game, registry);
        Use(fullOverlap, Owner, secondArrow);
        fullOverlap = TakeDanyi(fullOverlap, registry, secondArrow, 3);
        ResolveArrows(fullOverlap);
        _ = Cold(fullOverlap, registry);

        EndAndReachNext(game, First);
        Use(game, First, opposingDuel, [Owner]);
        ReachPrompt(game, prompt => prompt is { Kind: DecisionKind.RespondSlash, PlayerSeat: Owner });
        Answer(game, choice => choice.Cards.SequenceEqual([responseSlash]));
        ResolveRemainingDuel(game, First);
        Require(Facts<CardActionAcceptedEvent>(game).Any(eventData => eventData.Action is
            { Type: CardActionType.Response, EffectiveKind: CardKind.Slash, ActorSeat: Owner } action &&
            action.PhysicalCards.Any(cost => cost.CardId == responseSlash)),
            "The owner genuinely plays the Slash in the opponent's Duel between his two uses.");
        EndAndReachNext(game, Far);
        EndAndReachNext(game, Last);
        EndAndReachNext(game, Owner);
        Require(game.State.TurnNumber > firstTurn && Facts<CardUseDeclaredEvent>(game).Count(eventData => eventData.SourceSeat == Owner) == 1,
            "The previous actual use by this actor is still the first-turn Arrow Barrage.");

        game = Cold(game, registry);
        Use(game, Owner, duel, [First]);
        game = TakeDanyi(game, registry, duel, 1);
        ResolveRemainingDuel(game, Owner);

        EndAndReachNext(game, First);
        Use(game, First, nextOpposingDuel, [Far]);
        ReachPrompt(game, prompt => prompt is { Kind: DecisionKind.Nullification, PlayerSeat: Owner });
        Answer(game, choice => choice.Cards.SequenceEqual([counterspell]));
        ReachPrompt(game, prompt => IsPlay(prompt, First));
        Require(Facts<ActualCardActionRecordedEvent>(game).Any(eventData => eventData is
            {
                IsSelfNativeResponseUse: true,
                Action: { ActorSeat: Owner, EffectiveKind: CardKind.Nullification, EffectiveDesignatedTargetSeats.Count: 0 } use
            } && use.PhysicalCards.Any(cost => cost.CardId == counterspell)),
            "The genuine native Nullification is an intervening use by Xi Zheng with no designated character target.");
        EndAndReachNext(game, Far);
        EndAndReachNext(game, Last);
        EndAndReachNext(game, Owner);
        var drawsBefore = Facts<ProgramDrawCompletedEvent>(game).Count();
        game = Cold(game, registry);
        Use(game, Owner, secondArrow);
        ResolveArrows(game);
        Require(Facts<ProgramDrawCompletedEvent>(game).Count() == drawsBefore,
            "An intervening targetless use prevents Danyi from skipping back to an older overlapping Duel.");
        _ = Cold(game, registry);
    }

    internal static void WencanSettlesEachTargetAndExpiresWithOriginalTurnCold()
    {
        var stock = CreateStock();
        var (probe, _) = Start(stock);
        var own = Player(probe, Owner).Hand.Select(card => card.Id).ToArray();
        var first = Player(probe, First).Hand.Select(card => card.Id).ToArray();
        var (ordinarySlash, grantedSlash, reserveSlash, snatch) = (own[0], own[1], own[2], own[3]);
        var (firstHeart, otherHeart, firstSpade) = (first[0], first[1], first[2]);
        foreach (var id in new[] { ordinarySlash, grantedSlash, reserveSlash })
            Put(stock, id, "standard:slash");
        Put(stock, snatch, "standard:snatch", Suit.Club);
        Put(stock, firstSpade, "standard:dodge");

        var (game, registry) = Start(stock);
        Require(Player(game, Owner).Hp == Player(game, First).Hp &&
            Player(game, First).Hp == Player(game, Last).Hp && Player(game, Far).Hp != Player(game, First).Hp &&
            game.GetCombatDistance(Owner, Far) > game.GetAttackRange(Owner),
            "The fixture has an equal-HP pair, one target sharing Xi Zheng's HP, and one far target at a different HP.");
        Use(game, Owner, ordinarySlash, [Last]);
        ReachPrompt(game, prompt => prompt is { Kind: DecisionKind.RespondDodge, PlayerSeat: Last });
        Answer(game, choice => choice.Cards.Count == 1);
        ReachPrompt(game, prompt => IsPlay(prompt, Owner));
        Require(!CanUse(game, grantedSlash, First) && !CanUse(game, grantedSlash, Far) && !CanUse(game, snatch, Far),
            "The ordinary Slash has used the quota and Snatch cannot reach the far seat.");

        var revision = game.Revision;
        var turn = game.State.TurnNumber;
        Require(SlashDebits(game, turn) == 1, "The ordinary Slash has recorded exactly one quota debit.");
        var current = P(game)!;
        var invalid = game.Submit(new UseProgramSkillCommand(Owner, Wencan, "wencan", [], [First, Last], revision, current.PromptId));
        Require(!invalid.Accepted && game.Revision == revision && P(game)?.PromptId == current.PromptId,
            "The public activation rejects two targets with equal HP without spending the skill.");

        Accept(game, new UseProgramSkillCommand(Owner, Wencan, "wencan", [], [Far, First], game.Revision, P(game)!.PromptId));
        ReachPrompt(game, prompt => IsWencan(prompt, First, "discard") && IsWencan(prompt, First, "grant"));
        Answer(game, choice => IsWencanChoice(choice, "discard"));
        ReachPrompt(game, prompt => IsWencan(prompt, First, "card"));
        var movementIndex = game.CardMovements.Count;
        Answer(game, choice => IsWencanChoice(choice, "card") && choice.Cards.SequenceEqual([firstHeart]));
        ReachPrompt(game, prompt => IsWencan(prompt, First, "card"));
        Require(P(game)!.Choices.Any(choice => choice.Cards.SequenceEqual([firstSpade])) &&
            P(game)!.Choices.All(choice => !choice.Cards.Contains(otherHeart)) &&
            game.CardMovements.Count == movementIndex &&
            game.CreateSnapshot(Far).PendingDecision is null,
            "The private draft forbids the second matching suit and moves neither selected card before both choices.");
        game = Cold(game, registry);
        Answer(game, choice => IsWencanChoice(choice, "card") && choice.Cards.SequenceEqual([firstSpade]));
        ReachPrompt(game, prompt => IsWencan(prompt, Far, "grant"));
        var costs = game.CardMovements.Skip(movementIndex).Where(move =>
            move.From == CardLocation.Hand(First) && move.To == CardLocation.DiscardPile).ToArray();
        Require(costs.Length == 2 && costs.Select(move => move.CardId).ToHashSet().SetEquals([firstHeart, firstSpade]) &&
            costs.Select(move => move.BatchId).Distinct().Count() == 1 &&
            costs.All(move => move.Reason.Value == "skill-program.card:wencan.discard") &&
            !P(game)!.Choices.Any(choice => IsWencanChoice(choice, "discard")) &&
            !Facts<DirectedTurnCardPolicyGrantedEvent>(game).Any(eventData => eventData.Policy.Source.SkillId == Wencan),
            "The first target pays the exact two-card native discard before the next target, who holds only Hearts, can grant.");

        game = Cold(game, registry);
        Answer(game, choice => IsWencanChoice(choice, "grant"));
        ReachPrompt(game, prompt => IsPlay(prompt, Owner));
        var policy = Facts<DirectedTurnCardPolicyGrantedEvent>(game).Single(eventData => eventData.Policy.Source.SkillId == Wencan).Policy;
        const DirectedTurnCardPolicyEffect effects = DirectedTurnCardPolicyEffect.IgnoreDistance | DirectedTurnCardPolicyEffect.BypassUseLimit;
        Require(policy is { ActorSeat: Owner, TargetSeat: Far, TurnSeat: Owner, CardKinds.Count: 0 } &&
            policy.TurnNumber == turn && policy.Effects.HasFlag(effects) &&
            CanUse(game, grantedSlash, Far) && CanUse(game, snatch, Far) &&
            !CanUse(game, grantedSlash, First) && !CanUse(game, grantedSlash, Last) &&
            game.GetLegalActions(Owner).All(action => action.ProgramSkillId != Wencan),
            "Only the granting target is reachable by far Snatch and by Slash after the ordinary quota, and Wencan is spent for this Play.");

        game = Cold(game, registry);
        Use(game, Owner, grantedSlash, [Far]);
        ReachPrompt(game, prompt => prompt is { Kind: DecisionKind.RespondDodge, PlayerSeat: Far });
        Answer(game, choice => choice.Cards.Count == 1);
        ReachPrompt(game, prompt => IsPlay(prompt, Owner));
        var directedUse = Facts<CardUseDeclaredEvent>(game).Single(eventData => eventData.CardId == grantedSlash);
        Require(Facts<CardUseFinishedEvent>(game).Count(eventData => eventData.ResolutionId == directedUse.ResolutionId) == 1 &&
            CanUse(game, reserveSlash, Far) && !CanUse(game, reserveSlash, First) && !CanUse(game, reserveSlash, Last),
            "The directed Slash completes and the next Slash still qualifies only against the original granting target.");

        foreach (var next in OtherSeats.Append(Owner))
            EndAndReachNext(game, next);
        Require(game.State.TurnNumber > turn && Facts<TurnEndedEvent>(game).Any(eventData =>
                eventData.TurnNumber == turn && eventData.ActorSeat == Owner) &&
            CanUse(game, reserveSlash, First) && !CanUse(game, reserveSlash, Far) && !CanUse(game, snatch, Far) &&
            game.GetLegalActions(Owner).Any(action => action.ProgramSkillId == Wencan),
            "After the original turn ends, distance and Slash quota return to normal and the next actual Play can activate Wencan again.");
        _ = Cold(game, registry);
    }

    private static GameEngine TakeDanyi(GameEngine original, ContentRegistry registry, int cardId, int count)
    {
        ReachPrompt(original, IsDanyi);
        var current = original.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.CardId == cardId);
        var window = original.ResolutionStack.OfType<ProgramCardTriggerWindowFrame>().Single(frame => frame.ParentFrameId == current.Id);
        Require(current.Action?.ActionId == window.Action.ActionId &&
            !Facts<CardUseFinishedEvent>(original).Any(eventData => eventData.ResolutionId == current.Id),
            "Danyi opens while the matching native use is still resolving its designated targets.");
        var drawMark = Facts<ProgramDrawCompletedEvent>(original).Count();
        var restored = Cold(original, registry);
        Answer(restored, choice => IsAction(choice, "skip"));
        ReachPrompt(restored, prompt => prompt is { Kind: DecisionKind.RespondSlash or DecisionKind.RespondDodge } || IsPlay(prompt, Owner));
        Require(Facts<ProgramDrawCompletedEvent>(restored).Count() == drawMark,
            "Declining the restored Danyi offer skips the reward.");

        restored = Cold(original, registry);
        Answer(restored, choice => IsAction(choice, "activate"));
        ReachPrompt(restored, prompt => prompt is { Kind: DecisionKind.RespondSlash or DecisionKind.RespondDodge } || IsPlay(prompt, Owner));
        Require(Facts<ProgramDrawCompletedEvent>(restored).Skip(drawMark).Single() is
            { RecipientSeat: Owner, RequestedCount: var asked, ActualDrawCount: var drawn } &&
            asked == count && drawn == count,
            $"The optional Draw settles exactly {count} cards before the use's response.");
        return restored;
    }

    private static void ResolveArrows(GameEngine game)
    {
        foreach (var seat in OtherSeats)
        {
            ReachPrompt(game, prompt => IsDanyi(prompt) || prompt is { Kind: DecisionKind.RespondDodge, IncomingCard: CardKind.ArrowBarrage });
            Require(!IsDanyi(P(game)), "The Arrow Barrage should have no unmatched Danyi offer.");
            Require(P(game)?.PlayerSeat == seat, "Arrow Barrage resolves in target order.");
            Answer(game, choice => choice.Cards.Count == 1);
        }
        ReachPrompt(game, prompt => IsPlay(prompt, Owner));
    }

    private static void ResolveRemainingDuel(GameEngine game, int player)
    {
        while (true)
        {
            ReachPrompt(game, prompt => IsPlay(prompt, player) || prompt is { Kind: DecisionKind.RespondSlash, IncomingCard: CardKind.Duel });
            if (IsPlay(P(game), player))
                return;
            Answer(game, choice => choice.Cards.Count == 0);
        }
    }

    private static bool IsWencan(PendingDecision? prompt, int player, string branch) =>
        prompt?.PlayerSeat == player && prompt.SkillPrompt?.SkillId == Wencan &&
        prompt.Choices.Any(choice => IsWencanChoice(choice, branch));

    private static bool IsWencanChoice(PromptChoice choice, string branch) =>
        IsAction(choice, "xi-zheng-wencan") && choice.Parameters.GetValueOrDefault("branch") == branch;

    private static bool IsDanyi(PendingDecision? prompt) => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Danyi };
    private static bool IsPlay(PendingDecision? prompt, int player) => prompt?.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == player;
    private static bool IsAction(PromptChoice choice, string action) => choice.Parameters.GetValueOrDefault("program-action") == action;
    private static bool CanUse(GameEngine game, int cardId, int target) => game.GetLegalActions(Owner)
        .Any(action => action.CardId == cardId && action.TargetSeats.SequenceEqual([target]));
    private static int SlashDebits(GameEngine game, int turn) => Facts<CardUseDebitRecordedEvent>(game)
        .Count(eventData => eventData.Debit is { ActorSeat: Owner, Query: SkillRuleQuery.SlashLimit } debit && debit.TurnNumber == turn);

    private static void Use(GameEngine game, int player, int cardId, int[]? targets = null)
    {
        var play = P(game)!;
        Require(IsPlay(play, player), "The original play actor must own the card use.");
        var action = game.GetLegalActions(player).Single(move => move.CardId == cardId &&
            (targets is null || move.TargetSeats.SequenceEqual(targets)));
        Accept(game, new PlayCardCommand(player, cardId, action.TargetSeats, game.Revision, play.PromptId, action.PlayedCardKind));
    }

    private static void EndAndReachNext(GameEngine game, int next)
    {
        var play = P(game)!;
        Accept(game, new EndPlayPhaseCommand(play.PlayerSeat, game.Revision, play.PromptId));
        while (true)
        {
            ReachPrompt(game, prompt => IsPlay(prompt, next) || prompt is { Kind: DecisionKind.DiscardCards });
            if (P(game) is not { Kind: DecisionKind.DiscardCards } discard)
                return;
            var cards = discard.ValidCardIds.OrderBy(id => Player(game, discard.PlayerSeat).Hand
                .Single(card => card.Id == id).Kind != CardKind.Dodge).Take(discard.RequiredCardCount).ToArray();
            Accept(game, new DiscardCardsCommand(discard.PlayerSeat, cards, discard.PromptId, game.Revision));
        }
    }

    private static void ReachPrompt(GameEngine game, Func<PendingDecision?, bool> expected)
    {
        for (var step = 0; step < 100; step++)
        {
            var prompt = P(game);
            if (expected(prompt))
                return;
            if (prompt is { Kind: DecisionKind.Nullification })
            {
                Answer(game, choice => choice.Cards.Count == 0);
                continue;
            }
            Require(prompt is null, $"Unexpected Xi Zheng fixture prompt {prompt?.Kind}/{prompt?.SkillPrompt?.SkillId}: {prompt?.Prompt}");
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        }
        throw new InvalidOperationException("Xi Zheng did not reach the expected command boundary.");
    }

    private static PlayerSnapshot Player(GameEngine game, int player) => game.CreateSnapshot(player).Players[player];
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>();
    private static ContentDeckPhysicalCard[] CreateStock() => Enumerable.Range(0, 64)
        .Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, index % 13 + 1)).ToArray();
    private static void Put(ContentDeckPhysicalCard[] stock, int id, string kind, Suit suit = Suit.Spade) => stock[id - 1] = new(kind, suit, 7);

    private static GameEngine Cold(GameEngine original, ContentRegistry registry)
    {
        var saved = GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(original.CreateCheckpoint()));
        var restored = GameReplay.Restore(saved, registry);
        Require(restored.CardMovements.SequenceEqual(original.CardMovements) && Enumerable.Range(0, original.PlayerCount).All(seat =>
                SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(original.CreateSnapshot(seat))),
            "Cold accepted-command replay preserves movement and every seat's projected view.");
        return restored;
    }

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 98, ModeId = Mode, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3],
            HumanRole = Role.Lord, UseInteractiveSetup = true, UseInteractiveDiscard = true, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        ReachPrompt(game, prompt => IsPlay(prompt, Owner) || prompt is { Kind: DecisionKind.SelectGeneral });
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            ReachPrompt(game, prompt => IsPlay(prompt, Owner) || prompt is { Kind: DecisionKind.SelectGeneral });
        }
        return (game, registry);
    }

    private sealed class Fixture(IReadOnlyList<ContentDeckPhysicalCard> stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-card-xi-zheng", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            foreach (var seat in OtherSeats)
            {
                var id = Generals[seat];
                builder.AddGeneral(new(id, id, "", "standard:none", "shu", seat == Far ? 3 : 4));
            }
            builder.AddDeck(new(Deck, "郤正固定牌堆", InitialHandSize: 5, DrawPerTurn: 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "郤正回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
