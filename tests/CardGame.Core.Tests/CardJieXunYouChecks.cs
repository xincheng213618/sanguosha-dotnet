using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardJieXunYouChecks
{
    private const string General = "card:jie-xun-you", Qice = "card:jie-qice", Zhiyu = "card:jie-zhiyu";
    private const string Activation = "all-hand-as-ordinary-trick";
    private const string Trigger = "draw-reveal-and-punish-source";
    private const string Mode = "identity:classic-card-jie-xun-you", Deck = "fixture:jie-xun-you-deck";
    private const int Owner = 0, First = 1, Second = 2, Last = 3;
    private static readonly string[] Generals =
        [General, "fixture:jie-xun-you-first", "fixture:jie-xun-you-second", "fixture:jie-xun-you-last"];

    public static void ZhiyuColorControlsRecoveryAndPaidQiceAllowance()
    {
        var standard = StandardContentRegistry.CreateWithClassicGenerals();
        Require(standard.Generals[General] is { BaseHp: 3, FactionId: "wei" } general &&
            general.SkillIds.SequenceEqual([Qice, Zhiyu]) &&
            standard.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(General),
            "The distinct Wei edition exposes both skills in the real classic draft.");
        var stock = Stock();
        var (probe, _) = Start(stock, 3);
        var sourceHand = View(probe, First).Hand.Select(card => card.Id).ToArray();
        var draw = probe.CreateCardZoneDiagnostics().Where(card => card.Location == CardLocation.DrawPile)
            .OrderByDescending(card => card.ZoneIndex).Take(3).Select(card => card.CardId).ToArray();
        var slash = sourceHand[0];
        var discarded = sourceHand[1];
        stock[slash - 1] = new("standard:slash", Suit.Spade, 7);
        stock[discarded - 1] = new("standard:dodge", Suit.Club, 8);
        stock[draw[0] - 1] = new("standard:duel", Suit.Heart, 1);

        foreach (var sameColor in new[] { true, false })
        {
            var branchStock = stock.ToArray();
            branchStock[draw[2] - 1] = new("standard:dodge", sameColor ? Suit.Heart : Suit.Spade, 3);
            var (game, registry) = Start(branchStock, 3);
            QiceDrawTwo(game, rejectPartial: true);
            Require(!CanQice(game) && View(game, Owner).Hand.Select(card => card.Id).Order().SequenceEqual(draw.Take(2).Order()),
                "Paid Qice draws its native two cards and exhausts the base Play-phase allowance.");

            Play(game, Owner, draw[0], LegalActionKind.Duel, First);
            Reach(game, prompt => prompt is { Kind: DecisionKind.RespondSlash, PlayerSeat: First, IncomingCard: CardKind.Duel });
            Answer(game, choice => choice.Cards.SequenceEqual([slash]));
            Reach(game, IsZhiyu);
            Require(Facts<DamageAppliedEvent>(game).Single() is { SourceSeat: First, TargetSeat: Owner, Amount: 1 },
                "The native Duel makes the responding player the damage source during the owner's turn.");
            Activate(game);
            Reach(game, IsSourceDiscard);
            Require(game.CreateSnapshot(First).PendingDecision is { IsPrivate: true } &&
                game.CreateSnapshot(Owner).PendingDecision is null &&
                RevealedByZhiyu(game).Order().SequenceEqual(draw.Skip(1).Order()),
                "Zhiyu reveals the post-draw hand before the damage source privately chooses their discard.");

            game = Cold(game, registry);
            var beforePayment = game.CardMovements.Count;
            Answer(game, choice => choice.Cards.SequenceEqual([discarded]));
            Reach(game, OwnerPlay);
            var actual = game.CardMovements.Skip(beforePayment).Where(move => move.CardId == discarded).ToArray();
            Require(actual.Length == (sameColor ? 2 : 1) && actual[0].From == CardLocation.Hand(First) &&
                actual[0].To == CardLocation.DiscardPile &&
                (!sameColor || actual[1].From == CardLocation.DiscardPile && actual[1].To == CardLocation.Hand(Owner)) &&
                CanQice(game) == sameColor,
                "Both colors require the physical discard. Only the same-color reveal recovers that entity and increases Qice.");
            if (sameColor)
            {
                Require(View(game, Owner).Hand.Any(card => card.Id == discarded), "The later black gain does not undo the frozen red reveal.");
                QiceDrawTwo(game);
                Require(!CanQice(game) && View(game, Owner).HandCount == 2,
                    "The one additional activation still spends all current Hand entities and cannot be used a third time.");
            }
            AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
        }
    }

    public static void OffTurnSameColorWithoutSourceCardsPersistsThroughNextOwnTurn()
    {
        var stock = Stock();
        var (probe, _) = Start(stock, 1);
        var slash = View(probe, First).Hand.Single().Id;
        stock[slash - 1] = new("standard:slash", Suit.Spade, 7);
        var (game, registry) = Start(stock, 1);
        ReachNextPlay(game, First);
        Play(game, First, slash, LegalActionKind.Slash, Owner);
        Reach(game, prompt => prompt is { Kind: DecisionKind.RespondDodge, PlayerSeat: Owner, IncomingCard: CardKind.Slash });
        Answer(game, choice => choice.Parameters.GetValueOrDefault("response") is "pass" or "take-damage");
        Reach(game, IsZhiyu);
        Require(View(game, First).HandCount == 0 && game.CreateSnapshot(Owner).CurrentSeat == First,
            "The damage source has paid its only physical card on its own actual turn.");
        var before = game.CardMovements.Count;
        Activate(game);
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: First });
        Require(View(game, Owner).HandCount == 2 && RevealedByZhiyu(game).Order()
                .SequenceEqual(View(game, Owner).Hand.Select(card => card.Id).Order()) &&
            !game.CardMovements.Skip(before).Any(move => move.From == CardLocation.Hand(First) && move.To == CardLocation.DiscardPile),
            "A source with no Hand card skips the impossible discard and gain while the actual draw and reveal still settle.");

        foreach (var next in new[] { Second, Last, Owner })
            ReachNextPlay(game, next);
        game = Cold(game, registry);
        QiceDrawTwo(game);
        Require(CanQice(game), "An off-turn same-color allowance survives intervening actual turns through the next own Play phase.");
        QiceDrawTwo(game);
        Require(!CanQice(game), "The accumulated allowance grants exactly one paid use.");

        foreach (var next in new[] { First, Second, Last, Owner })
            ReachNextPlay(game, next);
        QiceDrawTwo(game);
        Require(!CanQice(game) && View(game, Owner).HandCount == 2,
            "After the owner ends that actual turn, the following Play phase returns to the base one use.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void QiceDrawTwo(GameEngine game, bool rejectPartial = false)
    {
        var materials = View(game, Owner).Hand.Select(card => card.Id).Order().ToArray();
        var action = game.GetLegalActions(Owner).Single(IsQice);
        Require(materials.Length > 0 && action.SelectableCardIds.Order().SequenceEqual(materials),
            "Qice's current published cost is the complete original hand.");
        var start = game.CardMovements.Count;
        var prompt = P(game)!.PromptId;
        if (rejectPartial)
            Require(!game.Submit(new UseProgramSkillCommand(Owner, Qice, Activation, materials.Skip(1).ToArray(),
                [], game.Revision, prompt)).Accepted && game.CardMovements.Count == start && P(game)?.PromptId == prompt,
                "Submitting only some of the Hand cannot spend materials or the activation.");
        Accept(game, new UseProgramSkillCommand(Owner, Qice, Activation, materials, [], game.Revision, prompt));
        Reach(game, decision => decision.Choices.Any(choice =>
            choice.Parameters.GetValueOrDefault("program-action") == "use-all-hand-as-ordinary-trick"));
        Require(game.CardMovements.Count == start && View(game, Owner).Hand.Select(card => card.Id).Order().SequenceEqual(materials),
            "Selecting the ordinary-trick name keeps the original material unpaid until the actual use.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("card-kind") == nameof(CardKind.DrawTwo));
        Reach(game, OwnerPlay);
        var converted = Facts<ProgramViewAsConvertedEvent>(game).Last(fact => fact.SkillId == Qice);
        Require(converted is { OwnerSeat: Owner, OutputKind: CardKind.DrawTwo, IsUse: true } &&
            converted.PhysicalCardIds.Order().SequenceEqual(materials) && game.CardMovements.Skip(start)
                .Where(move => move.From == CardLocation.Hand(Owner) && move.To == CardLocation.Processing)
                .Select(move => move.CardId).Order().SequenceEqual(materials),
            "The accepted ordinary-trick use pays every exact original Hand entity into Processing once.");
    }

    private static void Play(GameEngine game, int actor, int card, LegalActionKind kind, int target)
    {
        var action = game.GetLegalActions(actor).Single(item => item.CardId == card && item.Kind == kind &&
            item.TargetSeats.SequenceEqual([target]) && item.ConversionSource is null);
        Accept(game, new PlayCardCommand(actor, card, action.TargetSeats, game.Revision, P(game)!.PromptId));
    }

    private static void ReachNextPlay(GameEngine game, int next)
    {
        var play = P(game)!;
        Accept(game, new EndPlayPhaseCommand(play.PlayerSeat, game.Revision, play.PromptId));
        Reach(game, prompt => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == next);
    }

    private static bool CanQice(GameEngine game) => game.GetLegalActions(Owner).Any(IsQice);
    private static bool IsQice(LegalAction action) => action.ProgramSkillId == Qice && action.ProgramActivationId == Activation;
    private static bool IsZhiyu(PendingDecision prompt) => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Zhiyu } &&
        prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");
    private static bool IsSourceDiscard(PendingDecision prompt) => prompt.PlayerSeat == First &&
        prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "select-and-move-owned-card");
    private static bool OwnerPlay(PendingDecision prompt) => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner };
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static IEnumerable<int> RevealedByZhiyu(GameEngine game) => Facts<ProgramCardsRevealedEvent>(game)
        .Single(fact => fact.SkillId == Zhiyu && fact.BindingId == Trigger).Cards.Select(card => card.Id);
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(record => record.Payload).OfType<T>();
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
        "Checkpoint restore and accepted-command replay keep all views and exact movements.");

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock, int handSize)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, handSize));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = Owner,
            HumanSeats = [Owner, First, Second, Last], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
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
        public PackageManifest Manifest { get; } = new("fixture-jie-xun-you", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, General);
            foreach (var id in Generals.Skip(1))
                builder.AddGeneral(new(id, id, "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "界荀攸回归牌堆", handSize, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "界荀攸回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
