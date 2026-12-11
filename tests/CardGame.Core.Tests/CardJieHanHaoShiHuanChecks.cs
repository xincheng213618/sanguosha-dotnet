using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardJieHanHaoShiHuanChecks
{
    private const string General = "card:jie-han-hao-shi-huan", Shenduan = "card:jie-shenduan", Yonglue = "card:jie-yonglue";
    private const string Driver = "fixture:jie-han-hao-discard";
    private const string Mode = "identity:classic-card-jie-han-hao", Deck = "fixture:jie-han-hao-deck";
    private const int Owner = 0, Neighbor = 1, Far = 2, Last = 3;
    private static readonly string[] Generals =
        [General, "fixture:jie-han-hao-neighbor", "fixture:jie-han-hao-far", "fixture:jie-han-hao-last"];
    private static readonly SkillProgramTriggerWindow[] PhaseOpenings =
    [
        SkillProgramTriggerWindow.TurnStartBeforeNormalFlow,
        SkillProgramTriggerWindow.JudgmentPhaseStarting,
        SkillProgramTriggerWindow.DrawPhaseStarting,
        SkillProgramTriggerWindow.PlayPhaseStarting,
        SkillProgramTriggerWindow.DiscardPhaseStarting,
        SkillProgramTriggerWindow.TurnEnding
    ];

    public static void ShenduanUsesBlackEquipmentButNotBlackTrickCold()
    {
        var standard = StandardContentRegistry.CreateWithClassicGenerals();
        Require(standard.Generals[General] is { BaseHp: 4, FactionId: "wei" } general &&
            general.SkillIds.SequenceEqual([Shenduan, Yonglue]) &&
            standard.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(General),
            "The Wei general's own Shenduan and Yonglue are selectable in the normal eight-player pool.");

        var stock = MakeDeck();
        var (probe, _) = Start(stock);
        var firstCards = View(probe, Owner).Hand.Take(2).Select(card => card.Id).ToArray();
        var (trick, equipment) = (firstCards[0], firstCards[1]);
        stock[trick - 1] = new("standard:duel", Suit.Spade, 7);
        stock[equipment - 1] = new("standard:crossbow", Suit.Club, 1);
        var (game, registry) = Start(stock);
        Equip(game, Owner, equipment);
        EndPlay(game, Owner);
        ReachPlay(game, Neighbor);

        PayDiscard(game, trick);
        Reach(game, _ => true);
        Require(P(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: Neighbor } &&
            Movement(game, trick, CardLocation.Hand(Owner), CardLocation.DiscardPile).CardKind == CardKind.Duel,
            "A real black ordinary trick is discarded and produces no Shenduan choice.");

        PayDiscard(game, equipment);
        Reach(game, prompt => Offers(prompt, Shenduan));
        var original = Movement(game, equipment, CardLocation.Equipment(Owner), CardLocation.DiscardPile);
        Require(original.CardKind == CardKind.Crossbow && game.GetCombatDistance(Owner, Far) > game.GetAttackRange(Owner) &&
            game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Any(frame => frame.Batch.Id == original.BatchId &&
                frame.Candidates.Any(candidate => candidate.SkillId == Shenduan)),
            "Shenduan is admitted for the real black equipment discard in its original movement window.");
        Activate(game);
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == Shenduan && prompt.Choices.Any(choice => choice.Targets.SequenceEqual([Far])));
        game = Cold(game, registry);
        Answer(game, choice => choice.Targets.SequenceEqual([Far]));
        ReachPlay(game, Neighbor);

        var use = Facts<CardUseDeclaredEvent>(game).Single(fact => fact.CardKind == CardKind.SupplyShortage);
        var paid = Movement(game, equipment, CardLocation.DiscardPile, CardLocation.Processing);
        var placed = Movement(game, equipment, CardLocation.Processing, CardLocation.Judgment(Far));
        Require(use is { SourceSeat: Owner } && use.CardId == equipment && paid.Reason == CardMoveReasons.Use &&
            original.Sequence < paid.Sequence && paid.Sequence < placed.Sequence &&
            Facts<TargetsConfirmedEvent>(game).Any(fact => fact.ResolutionId == use.ResolutionId && fact.TargetSeats.SequenceEqual([Far])) &&
            Facts<CardUseFinishedEvent>(game).Any(fact => fact.ResolutionId == use.ResolutionId && fact.CardId == equipment),
            "The original black equipment pays, resolves and enters a nonadjacent player's Judgment area as Supply Shortage.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    public static void YonglueUsesTheRangeAfterDiscardAtForeignPhaseStartCold()
    {
        var stock = MakeDeck();
        var (probe, _) = Start(stock);
        var horse = View(probe, Neighbor).Hand.First().Id;
        stock[horse - 1] = new("standard:defensive_horse", Suit.Heart, 5);
        var (game, registry) = Start(stock);

        EndPlay(game, Owner);
        ReachPlay(game, Neighbor);
        Equip(game, Neighbor, horse);
        foreach (var seat in new[] { Far, Last, Owner })
        {
            EndPlay(game, P(game)!.PlayerSeat);
            ReachPlay(game, seat);
        }

        EndPlay(game, Owner);
        ReachBoundary(game, prompt => Offers(prompt, Yonglue) && ForeignPhaseStart(game, Neighbor, SkillProgramTriggerWindow.DrawPhaseStarting));
        Require(game.GetCombatDistance(Owner, Neighbor) > game.GetAttackRange(Owner),
            "The equipped defensive horse keeps this normally adjacent character out of range as their Draw phase opens.");
        Activate(game);
        Reach(game, prompt => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Yonglue } &&
            prompt.Choices.Any(choice => IsPayment(choice, CardZoneKind.Equipment) && choice.Cards.SequenceEqual([horse])));
        game = Cold(game, registry);
        var start = game.CardMovements.Count;
        Answer(game, choice => IsPayment(choice, CardZoneKind.Equipment) && choice.Cards.SequenceEqual([horse]));
        ReachPlay(game, Neighbor);
        var discardedHorse = Movement(game, horse, CardLocation.Equipment(Neighbor), CardLocation.DiscardPile);
        var ownerDraw = Draws(game, start, Owner).Single();
        Require(game.GetCombatDistance(Owner, Neighbor) <= game.GetAttackRange(Owner) &&
            discardedHorse.Sequence < ownerDraw.Sequence && !Facts<CardUseDeclaredEvent>(game).Any(fact => fact is { SourceSeat: Owner, CardKind: CardKind.Slash }),
            "Yonglue evaluates actual attack range after removing the horse, then draws one with no Slash use.");

        EndPlay(game, Neighbor);
        ReachBoundary(game, prompt => Offers(prompt, Yonglue) && ForeignPhaseStart(game, Far, SkillProgramTriggerWindow.PlayPhaseStarting));
        Require(game.GetCombatDistance(Owner, Far) > game.GetAttackRange(Owner),
            "A different participant starts Play while outside the skill owner's normal attack range.");
        Activate(game);
        Reach(game, prompt => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Yonglue } &&
            prompt.Choices.Any(choice => IsPayment(choice, CardZoneKind.Hand)));
        var pending = P(game)!;
        Require(pending.Choices.Where(choice => IsPayment(choice, CardZoneKind.Hand)).All(choice => choice.Cards.Count == 0),
            "Choosing a foreign hand card hides the card identities.");
        var farHand = View(game, Far).Hand.Select(card => card.Id).ToHashSet();
        start = game.CardMovements.Count;
        Answer(game, choice => IsPayment(choice, CardZoneKind.Hand));
        Reach(game, prompt => prompt is { Kind: DecisionKind.RespondDodge, PlayerSeat: Far, IncomingCard: CardKind.Slash });
        var slash = Facts<CardUseDeclaredEvent>(game).Single(fact => fact is { SourceSeat: Owner, CardKind: CardKind.Slash });
        Require(slash.CardId == 0 && Facts<TargetsConfirmedEvent>(game)
            .Any(fact => fact.ResolutionId == slash.ResolutionId && fact.TargetSeats.SequenceEqual([Far])) &&
            game.CardMovements.Skip(start).Count(move => farHand.Contains(move.CardId) && move.From == CardLocation.Hand(Far) &&
                move.To == CardLocation.DiscardPile) == 1,
            "Once the real foreign hand card is discarded, the out-of-range branch uses a native, zero-entity Slash on that phase owner.");
        game = Cold(game, registry);
        Answer(game, choice => choice.Cards.Count == 1);
        ReachPlay(game, Far);
        Require(!Draws(game, start, Owner).Any() && Facts<CardUseFinishedEvent>(game).Any(fact => fact.ResolutionId == slash.ResolutionId),
            "The dodged virtual Slash finishes and returns to that exact Play phase without paying the draw branch.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    public static void YonglueOpensAllSixForeignPhases()
    {
        var (game, registry) = Start(MakeDeck(), initialHand: 4, drawPerTurn: 2);
        var firstMovement = game.CardMovements.Count;
        EndPlay(game, Owner);

        foreach (var phase in PhaseOpenings)
        {
            Reach(game, _ => true);
            Require(P(game) is { } opening && Offers(opening, Yonglue),
                $"Expected Yonglue at {phase} for seat {Neighbor}, found {P(game)?.Kind} for seat {P(game)?.PlayerSeat} " +
                $"with {View(game, Neighbor).HandCount} cards in the phase actor's hand.");
            Require(ForeignPhaseStart(game, Neighbor, phase), $"Yonglue opens once at the adjacent character's {phase} boundary.");
            var before = game.CardMovements.Count;
            Activate(game);
            Reach(game, prompt => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Yonglue } &&
                prompt.Choices.Any(choice => IsPayment(choice, CardZoneKind.Hand)));
            Answer(game, choice => IsPayment(choice, CardZoneKind.Hand));
            Reach(game, _ => true);
            var discarded = game.CardMovements.Skip(before).Single(move => move.From == CardLocation.Hand(Neighbor) &&
                move.To == CardLocation.DiscardPile);
            Require(discarded.Sequence < Draws(game, before, Owner).Single().Sequence,
                $"The adjacent character's {phase} invitation pays with one hand card and returns the in-range draw.");
            if (phase == SkillProgramTriggerWindow.PlayPhaseStarting)
            {
                ReachPlay(game, Neighbor);
                EndPlay(game, Neighbor);
            }
        }

        Require(game.CardMovements.Skip(firstMovement).Count(move => move.From == CardLocation.Hand(Neighbor) &&
            move.To == CardLocation.DiscardPile) == PhaseOpenings.Length && Draws(game, firstMovement, Owner).Count() == PhaseOpenings.Length &&
            !Facts<CardUseDeclaredEvent>(game).Any(),
            "The six paid foreign phase openings produce exactly one discard and one draw each.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    public static void YonglueLethalOpeningsFinishTheForeignTurn()
    {
        foreach (var phase in PhaseOpenings)
            AssertLethalOpeningReturns(phase);
    }

    private static void AssertLethalOpeningReturns(SkillProgramTriggerWindow phase)
    {
        var (game, registry) = Start(MakeDeck(), farHp: 1, drawPerTurn: 2);
        EndPlay(game, Owner);
        ReachPlay(game, Neighbor);
        EndPlay(game, Neighbor);
        if (phase is SkillProgramTriggerWindow.DiscardPhaseStarting or SkillProgramTriggerWindow.TurnEnding)
        {
            ReachPlay(game, Far);
            EndPlay(game, Far);
        }
        ReachBoundary(game, prompt => Offers(prompt, Yonglue) && ForeignPhaseStart(game, Far, phase));
        var beforeMovement = game.CardMovements.Count;
        var beforeEvents = game.Events.Count;
        Activate(game);
        Reach(game, prompt => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Yonglue } &&
            prompt.Choices.Any(choice => IsPayment(choice, CardZoneKind.Hand)));
        Answer(game, choice => IsPayment(choice, CardZoneKind.Hand));
        for (var step = 0; step < 16; step++)
        {
            Reach(game, _ => true);
            if (P(game) is not { Kind: DecisionKind.RespondDodge or DecisionKind.RescueDying }) break;
            Answer(game, choice => choice.Cards.Count == 0);
        }

        ReachPlay(game, Last);
        var resultingEvents = game.Events.Skip(beforeEvents).Select(entry => entry.Payload).ToArray();
        Require(!View(game, Far).IsAlive && game.State.Winner == Winner.None &&
            resultingEvents.OfType<PlayerDiedEvent>().Any(fact => fact is { VictimSeat: Far, KillerSeat: Owner }),
            $"Yonglue at {phase} kills the acting character and the next living turn begins.");
        Require(!Draws(game, beforeMovement, Far).Any() &&
            !resultingEvents.OfType<PhaseChangedEvent>().Any(fact => fact is { ActorSeat: Far, Phase: TurnPhase.Play }),
            $"No later Draw or Play starts for the dead actor after Yonglue at {phase}.");
        if (phase == SkillProgramTriggerWindow.DrawPhaseStarting)
            AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void PayDiscard(GameEngine game, int card)
    {
        Accept(game, new UseProgramSkillCommand(Neighbor, Driver, "discard", [], [Owner], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Driver } &&
            prompt.Choices.Any(choice => choice.Cards.SequenceEqual([card])));
        Answer(game, choice => choice.Cards.SequenceEqual([card]));
    }

    private static void Equip(GameEngine game, int seat, int card)
    {
        var action = game.GetLegalActions(seat).Single(item => item.CardId == card && item.Kind == LegalActionKind.Equip);
        Accept(game, new PlayCardCommand(seat, card, action.TargetSeats, game.Revision, P(game)!.PromptId));
        ReachPlay(game, seat);
        Require(View(game, seat).Equipment.Any(item => item.Id == card), "The actual equipment enters its selected owner's area.");
    }

    private static bool ForeignPhaseStart(GameEngine game, int seat, SkillProgramTriggerWindow window) =>
        game.State.CurrentSeat == seat && window switch
        {
            SkillProgramTriggerWindow.PlayPhaseStarting => game.ResolutionStack.OfType<PlayPhaseStartingBoundaryFrame>()
                .Any(frame => frame.OwnerSeat == seat),
            SkillProgramTriggerWindow.TurnEnding => game.ResolutionStack.OfType<TurnEndingBoundaryFrame>()
                .Any(frame => frame.OwnerSeat == seat),
            _ => game.ResolutionStack.OfType<ProgramLifecycleTriggerWindowFrame>()
                .Any(frame => frame.OwnerSeat == seat && frame.Window == window)
        };

    private static bool Offers(PendingDecision prompt, string skill) => prompt is { PlayerSeat: Owner } &&
        prompt.SkillPrompt?.SkillId == skill && prompt.Choices.Any(choice => Action(choice) == "activate");

    private static bool IsPayment(PromptChoice choice, CardZoneKind zone) => Action(choice) == "select-and-move-owned-card" &&
        choice.Parameters.GetValueOrDefault("source-zone") == zone.ToString();

    private static string? Action(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action");

    private static void EndPlay(GameEngine game, int seat) =>
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));

    private static void ReachPlay(GameEngine game, int seat) =>
        ReachBoundary(game, prompt => prompt is { Kind: DecisionKind.PlayCard } && prompt.PlayerSeat == seat);

    private static void ReachBoundary(GameEngine game, Func<PendingDecision, bool> settled)
    {
        for (var step = 0; step < 60; step++)
        {
            if (P(game) is not { } prompt)
            {
                Accept(game, new AdvanceOneStepCommand(game.Revision));
                continue;
            }
            if (settled(prompt)) return;
            Require(Offers(prompt, Yonglue), $"Unexpected {prompt.Kind}/{prompt.SkillPrompt?.SkillId} while advancing to the next phase boundary.");
            Skip(game);
        }
        throw new InvalidOperationException("Jie Han Hao Shi Huan's fixture did not reach its expected phase boundary.");
    }

    private static IEnumerable<CardMovementRecord> Draws(GameEngine game, int start, int seat) => game.CardMovements.Skip(start)
        .Where(move => move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(seat));

    private static CardMovementRecord Movement(GameEngine game, int card, CardLocation from, CardLocation to) =>
        game.CardMovements.Single(move => move.CardId == card && move.From == from && move.To == to);

    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];

    private static IEnumerable<T> Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, restored);
        return restored;
    }

    private static void AssertSame(GameEngine game, GameEngine replay) => Require(game.CardMovements.SequenceEqual(replay.CardMovements) &&
        Enumerable.Range(0, game.PlayerCount).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(replay.CreateSnapshot(seat))),
        "Cold restore and public command replay preserve the actual card movements and all four seat views.");

    private static ContentDeckPhysicalCard[] MakeDeck() => Enumerable.Range(0, 48)
        .Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, index % 13 + 1)).ToArray();

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock, int farHp = 5,
        int initialHand = 3, int drawPerTurn = 0)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, farHp, initialHand, drawPerTurn));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 29, PlayerCount = 4, HumanSeat = Owner,
            HumanSeats = [Owner, Neighbor, Far, Last], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, _ => true);
        }
        Require(P(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner },
            "The skill owner opens their own Play phase without foreign-phase prompts.");
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, int farHp, int initialHand, int drawPerTurn) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-jie-han-hao-shi-huan", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, General);
            var catalog = SkillProgramCatalog.LoadCurrent($$$"""
                {"skills":[{"id":"{{{Driver}}}","revision":1,"activations":[{"id":"discard","minCards":0,"maxCards":0,
                    "minTargets":1,"maxTargets":1,"targetKind":"otherLiving","usesPerTurn":null,
                    "effects":[{"op":"selectAndMoveOwnedCard","target":"owner","chooserRef":{"kind":"selectedTarget"},
                        "cardOwnerRef":{"kind":"selectedTarget"},"zones":["hand","equipment"],"count":1,"destination":"discardPile","awaitMovementTriggers":true}]}]}]}
                """, $$$"""
                {"schemaVersion":{{{SkillProgramCatalog.PresentationSchemaVersion}}},"skills":{
                    "{{{Driver}}}":{"name":"弃牌验证","description":"令目标弃置手牌或装备区中的一张牌。"}
                }}
                """);
            var presentation = catalog.Presentations[Driver];
            builder.AddSkill(new(Driver, presentation.Name, presentation.Description)
                { Program = catalog.Programs[Driver], ProgramPresentation = presentation });
            builder.AddGeneral(new(Generals[Neighbor], Generals[Neighbor], "", Driver, "qun", 5));
            builder.AddGeneral(new(Generals[Far], Generals[Far], "", "standard:none", "qun", farHp));
            builder.AddGeneral(new(Generals[Last], Generals[Last], "", "standard:none", "qun", 5));
            builder.AddDeck(new(Deck, "慎断与勇略回归牌堆", initialHand, drawPerTurn, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "界韩浩史涣回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
