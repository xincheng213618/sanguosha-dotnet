using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardOlJieZhuRanChecks
{
    private const string General = "card:ol-jie-zhu-ran", Skill = "card:ol-jie-danshou";
    private const string Discard = "discard-target-card", Obtain = "obtain-target-card";
    private const string Damage = "damage-target", Draw = "draw-two-each";
    private const string Relay = "ol-jie-danshou-relay", RelayTarget = "ol-jie-danshou-relay-target";
    private const string Mode = "identity:classic-card-ol-jie-zhu-ran", Deck = "fixture:ol-jie-zhu-ran-deck";
    private const int Owner = 0, First = 1, Deputy = 2, Last = 3;
    private static readonly string[] Options = [Discard, Obtain, Damage, Draw];
    private static readonly string[] Generals =
        [General, "fixture:ol-jie-zhu-ran-first", "fixture:ol-jie-zhu-ran-deputy", "fixture:ol-jie-zhu-ran-last"];

    public static void DanshouEachOptionResolvesBeforeItsOwnCost()
    {
        var standard = StandardContentRegistry.CreateWithClassicGenerals();
        Require(standard.Generals[General] is { FactionId: "wu" } general && general.SkillIds.Contains(Skill) &&
            standard.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(General),
            "The OL edition has its own active skill and classic draft entry.");
        var stock = Stock();
        var (probe, _) = Start(stock, 5);
        var weapon = View(probe, Owner).Hand[0].Id;
        stock[weapon - 1] = new("standard:crossbow", Suit.Club, 1);
        var (game, registry) = Start(stock, 5);
        var equip = game.GetLegalActions(Owner).Single(action => action.CardId == weapon && action.Kind == LegalActionKind.Equip);
        Accept(game, new PlayCardCommand(Owner, weapon, equip.TargetSeats, game.Revision, P(game)!.PromptId));
        Reach(game, OwnerPlay);
        AssertAvailable(game, Options);
        var firstHand = View(game, First).HandCount;
        var ownerHand = View(game, Owner).HandCount;
        var beforeDraw = game.CardMovements.Count;
        Choose(game, Draw, First);
        Reach(game, IsTailCost);
        Require(View(game, Owner).HandCount == ownerHand + 2 && View(game, First).HandCount == firstHand + 2 &&
            !OwnDiscards(game, beforeDraw).Any(),
            "Choosing option four first draws two cards for each seat before any fee is paid.");
        var drawFee = new[] { weapon }.Concat(View(game, Owner).Hand.Take(3).Select(card => card.Id)).ToArray();
        Answer(game, choice => HasAction(choice, "select-owned-cards") && choice.Cards.SequenceEqual([weapon]));
        Reach(game, IsTailCost);
        game = Cold(game, registry);
        PayTail(game, drawFee.Skip(1));
        Reach(game, OwnerPlay);
        Require(OwnDiscards(game, beforeDraw).Select(move => move.CardId).Order().SequenceEqual(drawFee.Order()) &&
            OwnDiscards(game, beforeDraw).Single(move => move.CardId == weapon).From == CardLocation.Equipment(Owner) &&
            View(game, Owner).HandCount == 3,
            "Option four costs four exact cards, including the equipped Crossbow, after the selection resumes.");
        AssertAvailable(game, [Discard, Obtain, Damage]);
        Reject(game, Draw, First);

        var targetHand = View(game, First).Hand.Select(card => card.Id).ToHashSet();
        var beforeObtain = game.CardMovements.Count;
        Choose(game, Obtain, First);
        Reach(game, IsForeignCard);
        Require(P(game)!.Choices.Where(IsForeignChoice).All(choice => choice.Cards.Count == 0),
            "The same opponent is still legal and their hidden Hand entities stay concealed.");
        game = Cold(game, registry);
        Answer(game, IsForeignChoice);
        Reach(game, IsTailCost);
        var obtained = game.CardMovements.Skip(beforeObtain)
            .Single(move => move.From == CardLocation.Hand(First) && move.To == CardLocation.Hand(Owner));
        Require(targetHand.Contains(obtained.CardId) && View(game, Owner).HandCount == 4 &&
            !OwnDiscards(game, beforeObtain).Any(), "Option two moves the actual selected opposing card before the fee.");
        var obtainFee = View(game, Owner).Hand.Take(2).Select(card => card.Id).ToArray();
        PayTail(game, obtainFee);
        Reach(game, OwnerPlay);
        Require(OwnDiscards(game, beforeObtain).Select(move => move.CardId).Order().SequenceEqual(obtainFee.Order()) &&
            View(game, Owner).HandCount == 2, "Option two has its fixed two-card fee regardless of invocation order.");
        AssertAvailable(game, [Discard, Damage]);
        Reject(game, Obtain, First);

        var beforeDiscard = game.CardMovements.Count;
        Choose(game, Discard, First);
        Reach(game, IsForeignCard);
        Answer(game, IsForeignChoice);
        Reach(game, IsTailCost);
        Require(game.CardMovements.Skip(beforeDiscard).Count(move => move.From == CardLocation.Hand(First) &&
            move.To == CardLocation.DiscardPile) == 1 && !OwnDiscards(game, beforeDiscard).Any(),
            "Option one discards the opposing card before its own payment.");
        var discardFee = View(game, Owner).Hand[0].Id;
        PayTail(game, [discardFee]);
        Reach(game, OwnerPlay);
        Require(OwnDiscards(game, beforeDiscard).Select(move => move.CardId).SequenceEqual([discardFee]) &&
            View(game, Owner).HandCount == 1, "Option one pays only one exact card when used third.");
        AssertAvailable(game, [Damage]);
        Reject(game, Discard, First);

        var lastCard = View(game, Owner).Hand.Single().Id;
        var eventStart = game.Events.Count;
        var beforeDamage = game.CardMovements.Count;
        Choose(game, Damage, First);
        Reach(game, prompt => IsTailCost(prompt) || IsRelay(prompt));
        if (IsTailCost(P(game)!))
            PayTail(game, [lastCard]);
        Reach(game, IsRelay);
        var damage = game.Events.Skip(eventStart).Single(item => item.Payload is DamageAppliedEvent
            { SourceSeat: Owner, TargetSeat: First, Amount: 1 });
        var finalDiscard = game.Events.Skip(eventStart).Single(item => item.Payload is CardMovedEvent move &&
            move.CardId == lastCard && move.From == CardLocation.Hand(Owner) && move.To == CardLocation.DiscardPile);
        Require(damage.Sequence < finalDiscard.Sequence &&
            OwnDiscards(game, beforeDamage).Select(move => move.CardId).SequenceEqual([lastCard]) &&
            View(game, Owner).HandCount == 0,
            "Option three applies damage first, then pays every remaining card when fewer than three can be paid.");
        Answer(game, choice => choice.Targets.Count == 0);
        Reach(game, OwnerPlay);
        AssertAvailable(game, []);
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    public static void LastHandRelaysOnlyOriginalEffectToOtherActor()
    {
        var (game, registry) = Start(Stock(), 1);
        var cost = View(game, Owner).Hand.Single().Id;
        var before = game.CreateSnapshot(Owner);
        var beforeUse = game.AcceptedCommands.OfType<UseProgramSkillCommand>().Count();
        Choose(game, Damage, First);
        Reach(game, prompt => IsTailCost(prompt) || IsRelay(prompt));
        if (IsTailCost(P(game)!))
            PayTail(game, [cost]);
        Reach(game, IsRelay);
        AssertPrivatePrompt(game, Owner);
        Require(View(game, Owner).HandCount == 0 &&
            Facts<DamageAppliedEvent>(game).Single() is { SourceSeat: Owner, TargetSeat: First, Amount: 1 },
            "The original damage settles before losing the last Hand card offers a relay.");
        game = Cold(game, registry);
        var movementCount = game.CardMovements.Count;
        Answer(game, choice => HasAction(choice, Relay) && choice.Targets.SequenceEqual([Deputy]));
        Reach(game, prompt => prompt.PlayerSeat == Deputy && prompt.Choices.Any(choice => HasAction(choice, RelayTarget)));
        AssertPrivatePrompt(game, Deputy);
        Require(P(game)!.Choices.Where(choice => HasAction(choice, RelayTarget))
            .All(choice => !choice.Targets.Contains(Deputy)), "The delegate selects one legal other role in their own prompt.");
        game = Cold(game, registry);
        Answer(game, choice => HasAction(choice, RelayTarget) && choice.Targets.SequenceEqual([Last]));
        Reach(game, OwnerPlay);
        var after = game.CreateSnapshot(Owner);
        var hits = Facts<DamageAppliedEvent>(game).ToArray();
        Require(hits is [{ SourceSeat: Owner, TargetSeat: First, Amount: 1 }, { SourceSeat: Deputy, TargetSeat: Last, Amount: 1 }] &&
            after.CurrentSeat == Owner && after.TurnNumber == before.TurnNumber && after.Phase == TurnPhase.Play &&
            game.CardMovements.Count == movementCount &&
            game.AcceptedCommands.OfType<UseProgramSkillCommand>().Count() == beforeUse + 1,
            "Relay repeats only the chosen damage effect once, using the delegate as source and returning to the original Play phase without another fee.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        var (drawGame, _) = Start(Stock(), 2);
        Choose(drawGame, Draw, First);
        Reach(drawGame, prompt => IsTailCost(prompt) || IsRelay(prompt));
        if (IsTailCost(P(drawGame)!))
            PayTail(drawGame, View(drawGame, Owner).Hand.Select(card => card.Id).ToArray());
        Reach(drawGame, IsRelay);
        Require(View(drawGame, Owner).HandCount == 0 && View(drawGame, First).HandCount == 4 &&
            OwnDiscards(drawGame, 0).Count() == 4, "The initial two cards plus both drawn cards pay option four and open one relay.");
        Answer(drawGame, choice => HasAction(choice, Relay) && choice.Targets.SequenceEqual([Deputy]));
        Reach(drawGame, prompt => prompt.PlayerSeat == Deputy && prompt.Choices.Any(choice => HasAction(choice, RelayTarget)));
        var drawCount = Facts<CardsDrawnEvent>(drawGame).Count();
        var drawMovements = drawGame.CardMovements.Count;
        Answer(drawGame, choice => HasAction(choice, RelayTarget) && choice.Targets.SequenceEqual([Last]));
        Reach(drawGame, prompt => IsRelay(prompt) || OwnerPlay(prompt));
        Require(OwnerPlay(P(drawGame)!) && View(drawGame, Owner).HandCount == 0 &&
            View(drawGame, Deputy).HandCount == 4 && View(drawGame, Last).HandCount == 4 &&
            Facts<CardsDrawnEvent>(drawGame).Skip(drawCount).OrderBy(fact => fact.PlayerSeat)
                .SequenceEqual([new(Deputy, 2), new(Last, 2)]) &&
            drawGame.CardMovements.Skip(drawMovements).All(move => move.To != CardLocation.DiscardPile),
            "Relayed option four draws two each for the delegate and their target without another fee or relay.");

        var (obtainGame, obtainRegistry) = Start(Stock(), 1);
        Choose(obtainGame, Obtain, First);
        Reach(obtainGame, IsForeignCard);
        Answer(obtainGame, IsForeignChoice);
        Reach(obtainGame, prompt => IsTailCost(prompt) || IsRelay(prompt));
        if (IsTailCost(P(obtainGame)!))
            PayTail(obtainGame, View(obtainGame, Owner).Hand.Select(card => card.Id).ToArray());
        Reach(obtainGame, IsRelay);
        Require(OwnDiscards(obtainGame, 0).Count() == 2 && View(obtainGame, Owner).HandCount == 0,
            "Obtaining the initial target's card supplies the two-card fee that opens the relay.");
        Answer(obtainGame, choice => HasAction(choice, Relay) && choice.Targets.SequenceEqual([Deputy]));
        Reach(obtainGame, prompt => prompt.PlayerSeat == Deputy && prompt.Choices.Any(choice => HasAction(choice, RelayTarget)));
        var lastCard = View(obtainGame, Last).Hand.Single().Id;
        Answer(obtainGame, choice => HasAction(choice, RelayTarget) && choice.Targets.SequenceEqual([Last]));
        Reach(obtainGame, prompt => prompt.PlayerSeat == Deputy && IsForeignCard(prompt));
        var borrowed = obtainGame.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.IsBorrowedActivation);
        AssertPrivatePrompt(obtainGame, Deputy);
        Require(borrowed is { OwnerSeat: Deputy, SkillId: Skill, ActivationId: Obtain } &&
            borrowed.SelectedTargetSeats.SequenceEqual([Last]) && P(obtainGame)!.Choices.Where(IsForeignChoice).All(choice => choice.Cards.Count == 0),
            "The real borrowed program awaits the delegate's private, opaque Hand selection.");
        obtainGame = Cold(obtainGame, obtainRegistry);
        Require(obtainGame.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.IsBorrowedActivation).Id == borrowed.Id,
            "Cold restore retains the in-flight borrowed activation at its native card choice.");
        var obtainMovements = obtainGame.CardMovements.Count;
        Answer(obtainGame, IsForeignChoice);
        Reach(obtainGame, OwnerPlay);
        Require(obtainGame.CardMovements.Skip(obtainMovements).ToArray() is [var gained] && gained.CardId == lastCard &&
            gained.From == CardLocation.Hand(Last) && gained.To == CardLocation.Hand(Deputy) &&
            View(obtainGame, Deputy).Hand.Any(card => card.Id == lastCard),
            "The resumed choice transfers only the target's exact entity to the delegate and pays no further discard.");

        var stock = Stock();
        var (equipmentProbe, _) = Start(stock, 1);
        var weapon = View(equipmentProbe, Owner).Hand.Single().Id;
        stock[weapon - 1] = new("standard:crossbow", Suit.Club, 1);
        var (emptyHand, _) = Start(stock, 1);
        var equip = emptyHand.GetLegalActions(Owner).Single(action => action.CardId == weapon && action.Kind == LegalActionKind.Equip);
        Accept(emptyHand, new PlayCardCommand(Owner, weapon, equip.TargetSeats, emptyHand.Revision, P(emptyHand)!.PromptId));
        Reach(emptyHand, OwnerPlay);
        Require(View(emptyHand, Owner) is { HandCount: 0 }, "The equipped card is the only remaining card before the activation.");
        Choose(emptyHand, Damage, First);
        Reach(emptyHand, prompt => IsTailCost(prompt) || IsRelay(prompt) || OwnerPlay(prompt));
        if (IsTailCost(P(emptyHand)!))
            PayTail(emptyHand, [weapon]);
        Reach(emptyHand, prompt => IsRelay(prompt) || OwnerPlay(prompt));
        Require(OwnerPlay(P(emptyHand)!) && View(emptyHand, Owner).Equipment.Count == 0 &&
            Facts<DamageAppliedEvent>(emptyHand).Single() is { SourceSeat: Owner, TargetSeat: First },
            "Paying with the sole equipment leaves an already empty hand unchanged, so it issues no relay.");
    }

    private static void AssertAvailable(GameEngine game, IReadOnlyList<string> expected)
    {
        var actions = game.GetLegalActions(Owner).Where(action => action.ProgramSkillId == Skill).ToArray();
        Require(actions.Select(action => action.ProgramActivationId).Order().SequenceEqual(expected.Order()) &&
            actions.All(action => action is { MinCardCount: 0, MaxCardCount: 0, MinTargetCount: 1, MaxTargetCount: 1 } &&
                action.SelectableTargetSeats.Contains(First) && !action.SelectableTargetSeats.Contains(Owner)),
            "The native menu retains only unused options, with no up-front cost and only other legal targets.");
    }

    private static void AssertPrivatePrompt(GameEngine game, int actor)
    {
        Require(game.CreateSnapshot(actor).PendingDecision is { IsPrivate: true } current && current.PlayerSeat == actor &&
            Enumerable.Range(0, game.PlayerCount).Where(seat => seat != actor)
                .All(seat => game.CreateSnapshot(seat).PendingDecision is null),
            "Only the current chooser sees the relay prompt at this stage.");
    }

    private static void Choose(GameEngine game, string activation, int target) => Accept(game, Command(game, activation, target));
    private static UseProgramSkillCommand Command(GameEngine game, string activation, int target) =>
        new(Owner, Skill, activation, [], [target], game.Revision, P(game)!.PromptId);

    private static void Reject(GameEngine game, string activation, int target)
    {
        var prompt = P(game)!.PromptId;
        Require(!game.Submit(Command(game, activation, target)).Accepted && P(game)?.PromptId == prompt,
            "A consumed option cannot be resubmitted while a different option is still available.");
    }

    private static void PayTail(GameEngine game, IEnumerable<int> required)
    {
        foreach (var id in required)
        {
            Reach(game, IsTailCost);
            Answer(game, choice => HasAction(choice, "select-owned-cards") && choice.Cards.SequenceEqual([id]));
        }
    }

    private static bool IsTailCost(PendingDecision prompt) => prompt.Choices.Any(choice => HasAction(choice, "select-owned-cards"));
    private static bool IsForeignCard(PendingDecision prompt) => prompt.Choices.Any(IsForeignChoice);
    private static bool IsForeignChoice(PromptChoice choice) => HasAction(choice, "select-and-move-owned-card");
    private static bool IsRelay(PendingDecision prompt) => prompt.PlayerSeat == Owner && prompt.Choices.Any(choice => HasAction(choice, Relay));
    private static bool HasAction(PromptChoice choice, string action) => choice.Parameters.GetValueOrDefault("program-action") == action;
    private static bool OwnerPlay(PendingDecision prompt) => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner };
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(record => record.Payload).OfType<T>();
    private static IEnumerable<CardMovementRecord> OwnDiscards(GameEngine game, int start) => game.CardMovements.Skip(start)
        .Where(move => move.From.OwnerSeat == Owner && move.To == CardLocation.DiscardPile);
    private static ContentDeckPhysicalCard[] Stock() => Enumerable.Range(0, 48)
        .Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, index % 13 + 1)).ToArray();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, restored);
        return restored;
    }

    private static void AssertSame(GameEngine game, GameEngine replay) => Require(game.CardMovements.SequenceEqual(replay.CardMovements) &&
        Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(replay.CreateSnapshot(seat))),
        "Checkpoint restore and command replay preserve exact movements and every seat's view.");

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock, int handSize)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, handSize));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = Owner,
            HumanSeats = [Owner, First, Deputy, Last], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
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

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, int handSize) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-jie-zhu-ran", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, General);
            foreach (var id in Generals.Skip(1))
                builder.AddGeneral(new(id, id, "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "界朱然回归牌堆", handSize, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "界朱然回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
