using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardChenTaiChecks
{
    private const string Hero = "card:chen-tai", Jiuxian = "card:jiuxian", Shenyong = "card:shenyong";
    private const string Mode = "identity:classic-chen-tai", Deck = "fixture:chen-tai-deck";
    private const int Owner = 0, DuelTarget = 1, InRange = 2, OutOfRange = 3;
    private static readonly string[] Generals = [Hero, "fixture:chen-tai-duel", "fixture:chen-tai-near", "fixture:chen-tai-far"];

    internal static void JiuxianRecastsAndUsesOriginalDuelBeforeShenyongCold()
    {
        var stock = Enumerable.Range(0, 64)
            .Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Diamond, index % 13 + 1)).ToArray();
        var probe = Start(ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock)));
        var ownerOpening = View(probe, Owner).Hand.Select(card => card.Id).ToArray();
        var responseSlash = View(probe, DuelTarget).Hand[0].Id;
        var (crossbow, slash, physicalDuel) = (ownerOpening[0], ownerOpening[1], ownerOpening[2]);
        stock[crossbow - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[slash - 1] = new("standard:slash", Suit.Spade, 7);
        stock[physicalDuel - 1] = new("standard:duel", Suit.Spade, 1);
        stock[responseSlash - 1] = new("standard:slash", Suit.Spade, 8);

        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = Start(content);
        Require(content.Generals[Hero] is { BaseHp: 4, FactionId: "wei" } definition &&
            definition.SkillIds.ToHashSet().SetEquals([Jiuxian, Shenyong]), "The 2023 Chen Tai starts with both registered skills.");
        var nearHp = View(game, InRange).Hp;
        var farHp = View(game, OutOfRange).Hp;

        Use(game, crossbow, []);
        Reach(game, IsOwnerPlay);
        Use(game, slash, [OutOfRange]);
        Reach(game, prompt => prompt is { Kind: DecisionKind.RespondDodge, PlayerSeat: OutOfRange });
        Answer(game, choice => choice.Cards.Count == 0);
        Reach(game, IsOwnerPlay);
        Use(game, physicalDuel, [InRange]);
        Reach(game, prompt => IsOwnerPlay(prompt) || prompt is { Kind: DecisionKind.RespondSlash, PlayerSeat: InRange });
        if (!IsOwnerPlay(P(game)))
        {
            Answer(game, choice => choice.Cards.Count == 0);
            Reach(game, IsOwnerPlay);
        }
        Require(View(game, InRange).Hp == nearHp - 1 && View(game, OutOfRange).Hp == farHp - 1 &&
            game.GetCombatDistance(DuelTarget, InRange) <= game.GetAttackRange(DuelTarget) &&
            game.GetCombatDistance(DuelTarget, OutOfRange) > game.GetAttackRange(DuelTarget),
            "Both peers are injured, and only the near peer lies within the Duel opponent's attack range.");

        var hand = View(game, Owner).Hand.Select(card => card.Id).ToArray();
        Require(hand.Length == 5, "The activation must use the real five-card hand after the physical equipment, Slash, and Duel.");
        var activation = game.GetLegalActions(Owner).Single(action => action.ProgramSkillId == Jiuxian).ProgramActivationId!;
        var movementMark = game.CardMovements.Count;
        var recast = hand.Take(3).ToArray();
        var (paidGame, originalDuel) = PayJiuxian(game, content, activation, recast);
        game = paidGame;

        var costs = game.CardMovements.Skip(movementMark).Where(move => move.Reason == CardMoveReasons.RecastDiscard).ToArray();
        var replacements = game.CardMovements.Skip(movementMark).Where(move => move.Reason == CardMoveReasons.RecastDraw).ToArray();
        Require(costs.Length == 3 && costs.Select(move => move.CardId).ToHashSet().SetEquals(recast) &&
            costs.All(move => move.From == CardLocation.Hand(Owner) && move.To == CardLocation.DiscardPile) &&
            replacements.Length == 3 && replacements.All(move => move.From == CardLocation.DrawPile &&
                move.To == CardLocation.Hand(Owner) && move.Sequence > costs.Max(cost => cost.Sequence)),
            "Exactly three chosen hand cards pay the native recast and three actual draw replacements settle before the Duel response.");
        Require(originalDuel.Action is { Type: CardActionType.Use, ActorSeat: Owner, EffectiveKind: CardKind.Duel, PhysicalCards.Count: 0 } action &&
            action.ConversionChain.Any(source => source.SkillId == Jiuxian && source.OwnerSeat == Owner),
            "Jiuxian creates an original virtual Duel owned by Chen Tai without reusing its already-discarded recast materials.");

        var reverse = Cold(game, content);
        Answer(reverse, choice => choice.Cards.SequenceEqual([responseSlash]));
        Reach(reverse, prompt => IsOwnerPlay(prompt) || IsJiuxian(prompt) ||
            prompt is { Kind: DecisionKind.RespondSlash, PlayerSeat: Owner });
        if (P(reverse) is { Kind: DecisionKind.RespondSlash, PlayerSeat: Owner })
        {
            Answer(reverse, choice => choice.Cards.Count == 0);
            Reach(reverse, prompt => IsOwnerPlay(prompt) || IsJiuxian(prompt));
        }
        Require(IsOwnerPlay(P(reverse)) && View(reverse, InRange).Hp == nearHp - 1 &&
            Facts<DamageAppliedEvent>(reverse).Single(fact => fact.SourceCardUseResolutionId == originalDuel.Id) is
                { SourceSeat: DuelTarget, TargetSeat: Owner, Amount: 1 } && !Facts<RecoveryAppliedEvent>(reverse).Any(),
            "When the opponent wins the same Duel, its reverse damage earns no Jiuxian recovery.");

        game = Cold(game, content);
        Answer(game, choice => choice.Cards.Count == 0);
        Reach(game, IsJiuxian);
        Require(Facts<DamageAppliedEvent>(game).Single(fact => fact.SourceCardUseResolutionId == originalDuel.Id) is
                { SourceSeat: Owner, TargetSeat: DuelTarget, Amount: 1 },
            "The recovery offer belongs to the original opponent taking Chen Tai's actual Duel damage.");
        Answer(game, choice => IsAction(choice, "activate"));
        Reach(game, prompt => IsJiuxian(prompt) && prompt!.Choices.Any(choice => choice.Targets.Count > 0));
        Require(P(game)!.Choices.SelectMany(choice => choice.Targets).Distinct().SequenceEqual([InRange]),
            "The recovery includes only the wounded in-range peer of the damage recipient.");
        game = Cold(game, content);
        Answer(game, choice => choice.Targets.SequenceEqual([InRange]));
        Reach(game, IsOwnerPlay);
        Require(Facts<RecoveryAppliedEvent>(game).Single() is { SourceSeat: Owner, TargetSeat: InRange, Amount: 1 } &&
            View(game, InRange).Hp == nearHp && View(game, OutOfRange).Hp == farHp - 1 &&
            Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == originalDuel.Id) == 1 &&
            !game.GetLegalActions(Owner).Any(action => action.ProgramSkillId == Jiuxian),
            "The single paid Jiuxian heals one point and cannot be used again in the same actual Play.");

        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt?.SkillPrompt?.SkillId == Shenyong);
        var ending = game.ResolutionStack.OfType<TurnEndingBoundaryFrame>().Single();
        Require(ending.OwnerSeat == Owner && ending.Facts.CurrentTurnUsedCardCategoryCount == 3,
            "Shenyong is offered on Chen Tai's actual Ending with three different accepted use categories.");
        var priorDraws = Facts<ProgramDrawCompletedEvent>(game).Count();
        game = Cold(game, content);
        Answer(game, choice => IsAction(choice, "activate"));
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: DuelTarget });
        Require(Facts<ProgramDrawCompletedEvent>(game).Skip(priorDraws).Single() is
                { RecipientSeat: Owner, RequestedCount: 3, ActualDrawCount: 3 },
            "Shenyong draws exactly the three categories once before the next actual Play.");
        _ = Cold(game, content);
    }

    private static (GameEngine Game, CardUseFrame Duel) PayJiuxian(GameEngine game, ContentRegistry content, string activation, int[] payment)
    {
        var revision = game.Revision;
        var movements = game.CardMovements.Count;
        var wrong = new UseProgramSkillCommand(Owner, Jiuxian, activation, payment.Take(2).ToArray(), [DuelTarget], revision, P(game)!.PromptId);
        Require(!game.Submit(wrong).Accepted && game.Revision == revision && game.CardMovements.Count == movements,
            "The public activation rejects a caller-supplied target and an incomplete payment before the private recast.");
        Accept(game, new UseProgramSkillCommand(Owner, Jiuxian, activation, [], [], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => IsJiuxian(prompt) && prompt!.Choices.Any(IsRecastPick));
        var selection = P(game)!;
        Require(selection.IsPrivate && selection.ValidCardIds.ToHashSet().SetEquals(View(game, Owner).Hand.Select(card => card.Id)) &&
            Enumerable.Range(1, 3).Select(seat => game.CreateSnapshot(seat))
                .All(view => view.PendingDecision is null && view.Players[Owner].Hand.Count == 0),
            "Only Chen Tai sees the private payment draft and it contains exactly his current hand.");

        foreach (var id in payment.Take(2))
            Answer(game, choice => IsRecastPick(choice) && choice.Cards.SequenceEqual([id]));
        Require(P(game)!.Choices.All(choice => !IsAction(choice, "finish-owned-cards")) && game.CardMovements.Count == movements,
            "Two cards cannot complete a five-card hand's exact rounded-up payment, and no card has moved from the private draft.");
        game = Cold(game, content);
        Answer(game, choice => IsRecastPick(choice) && choice.Cards.SequenceEqual([payment[2]]));
        Reach(game, prompt => IsJiuxian(prompt) && prompt!.Choices.Any(choice => IsAction(choice, "chen-tai-jiuxian-target")));
        Require(game.CardMovements.Skip(movements).Count(move => move.Reason == CardMoveReasons.RecastDraw) == 3,
            "All recast draws finish before the player can choose the actual Duel target.");
        Answer(game, choice => IsAction(choice, "chen-tai-jiuxian-target") && choice.Targets.SequenceEqual([DuelTarget]));
        Reach(game, prompt => prompt is { Kind: DecisionKind.RespondSlash, PlayerSeat: DuelTarget });
        return (game, game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.CardKind == CardKind.Duel));
    }

    private static bool IsAction(PromptChoice choice, string action) => choice.Parameters.GetValueOrDefault("program-action") == action;
    private static bool IsRecastPick(PromptChoice choice) => IsAction(choice, "select-owned-cards") &&
        choice.Parameters.GetValueOrDefault("result-bind") == "recast";

    private static void Use(GameEngine game, int cardId, int[] targets)
    {
        var action = game.GetLegalActions(Owner).Single(move => move.CardId == cardId && move.TargetSeats.SequenceEqual(targets));
        Accept(game, new PlayCardCommand(Owner, cardId, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
    }

    private static bool IsJiuxian(PendingDecision? prompt) => prompt is { PlayerSeat: Owner } && prompt.SkillPrompt?.SkillId == Jiuxian;
    private static bool IsOwnerPlay(PendingDecision? prompt) => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner };
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>();

    private static void Reach(GameEngine game, Func<PendingDecision?, bool> reached)
    {
        for (var step = 0; step < 100; step++)
        {
            var prompt = P(game);
            if (reached(prompt))
                return;
            Require(prompt is null, $"Unexpected Chen Tai fixture prompt {prompt?.Kind}/{prompt?.SkillPrompt?.SkillId}: {prompt?.Prompt}");
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        }
        throw new InvalidOperationException("Chen Tai did not reach the expected command boundary.");
    }

    private static GameEngine Start(ContentRegistry content)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 98, ModeId = Mode, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3],
            HumanRole = Role.Lord, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        Reach(game, prompt => IsOwnerPlay(prompt) || prompt is { Kind: DecisionKind.SelectGeneral });
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, prompt => IsOwnerPlay(prompt) || prompt is { Kind: DecisionKind.SelectGeneral });
        }
        return game;
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var checkpoint = GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint()));
        var replay = GameReplay.Restore(checkpoint, content);
        Require(replay.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(replay.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold accepted-command replay preserves the exact movements and all four projected seat views.");
        return replay;
    }

    private sealed class Fixture(IReadOnlyList<ContentDeckPhysicalCard> stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-card-chen-tai", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            foreach (var peer in Generals.Skip(1))
                builder.AddGeneral(new(peer, peer, "", "standard:none", "wei", 4));
            builder.AddDeck(new(Deck, "陈泰固定牌堆", InitialHandSize: 8, DrawPerTurn: 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "陈泰回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
