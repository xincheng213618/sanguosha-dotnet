using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static partial class CardAnniversaryJieGuYongChecks
{
    private const string ShenxingGeneral = "card:anniversary-jie-gu-yong";
    private const string ShenxingSkill = "card:anniversary-jie-shenxing";
    private const string ShenxingMode = "identity:classic-fixture-jie-gu-yong-shenxing";
    private const string ShenxingDeck = "fixture:jie-gu-yong-shenxing-deck";
    private static readonly string[] ShenxingGenerals = [ShenxingGeneral, "standard:liu-bei", "standard:guan-yu", "standard:zhang-fei"];

    public static void ShenxingAndBingyiUseActualPhaseAndRevealedHandCold()
    {
        VerifyShenxing();
        VerifyBingyi();
    }

    private static void VerifyShenxing()
    {
        var stock = Enumerable.Range(0, 64).Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, index % 13 + 1)).ToArray();
        var (probe, _) = StartShenxing(stock);
        var crossbow = probe.CreateSnapshot(0).Players[0].Hand[0].Id;
        stock[crossbow - 1] = new("standard:crossbow", Suit.Club, 1);
        var (game, registry) = StartShenxing(stock);
        var originalTurn = game.State.TurnNumber;
        var freeAction = ShenxingAction(game);
        Require(freeAction.MinCardCount == 0 && freeAction.MaxCardCount == 0 && freeAction.SelectableCardIds.Count == 0,
            "The first Shenxing is offered with neither required nor selectable cards.");
        PayShenxing(game, 0);

        var equip = game.GetLegalActions(0).Single(action => action.Kind == LegalActionKind.Equip && action.CardId == crossbow);
        Accept(game, new PlayCardCommand(0, crossbow, equip.TargetSeats, game.Revision, P(game)!.PromptId, equip.PlayedCardKind));
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 });
        var invalid = game.Submit(new UseProgramSkillCommand(0, ShenxingSkill, ShenxingAction(game).ProgramActivationId!, [], [], game.Revision, P(game)!.PromptId));
        Require(!invalid.Accepted && ShenxingAction(game).MinCardCount == 1, "An incorrect payment leaves the second activation's exact cost intact.");
        PayShenxing(game, 1, ShenxingHandWithoutCrossbow(game, crossbow)[0]);

        var cold = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(ShenxingAction(cold).MinCardCount == 2, "The third activation's exact cost survives a cold restore.");
        game = cold;
        PayShenxing(game, 2, ShenxingHandWithoutCrossbow(game, crossbow)[0], crossbow);
        PayShenxing(game, 2, ShenxingHandWithoutCrossbow(game, crossbow).Take(2).ToArray());

        for (var index = 0; index < 50; index++)
        {
            Reach(game, _ => true);
            var pending = P(game)!;
            if (pending is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 } && game.State.TurnNumber > originalTurn)
                break;
            if (pending.Kind == DecisionKind.PlayCard)
                Accept(game, new EndPlayPhaseCommand(pending.PlayerSeat, game.Revision, pending.PromptId));
            else
                Skip(game);
        }
        Require(game.State.TurnNumber > originalTurn && ShenxingAction(game).MinCardCount == 0, "The next actual Play starts Shenxing's cost from zero.");
        var replay = GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry);
        Require(game.CardMovements.SequenceEqual(replay.CardMovements) && Enumerable.Range(0, 4).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(replay.CreateSnapshot(seat))),
            "Exact paid entities, draws, and four seat views reproduce from accepted commands.");

        var bingyi = registry.Skills[BingyiSkillId].Program!.Triggers.Single().Effects;
        var oneCard = new PlayerSkillContext(0, 3, 3, 1, TurnPhase.Discard, IsOwnTurn: true);
        var certain = ProgramCompositionAi.Estimate(bingyi, oneCard);
        var unknown = ProgramCompositionAi.Estimate(bingyi, oneCard with { HandCount = 2 });
        Require(certain.Hint.OwnerDraw == 1 && certain.Score > 0 && unknown.Hint.OwnerDraw == 0,
            "AI can infer the singleton reward without assuming that unknown multi-card hands match.");
    }

    private static int[] ShenxingHandWithoutCrossbow(GameEngine game, int crossbow) =>
        game.CreateSnapshot(0).Players[0].Hand.Where(card => card.Id != crossbow).Select(card => card.Id).ToArray();

    private static LegalAction ShenxingAction(GameEngine game) => game.GetLegalActions(0)
        .Single(action => action.Kind == LegalActionKind.UseProgramSkill && action.ProgramSkillId == ShenxingSkill);

    private static void PayShenxing(GameEngine game, int expectedCost, params int[] cards)
    {
        var action = ShenxingAction(game);
        Require(action.MinCardCount == expectedCost && action.MaxCardCount == expectedCost && cards.Length == expectedCost &&
            cards.All(action.SelectableCardIds.Contains), "The public active entry admits the exact phase-scaled payment.");
        var before = game.CardMovements.Count;
        Accept(game, new UseProgramSkillCommand(0, ShenxingSkill, action.ProgramActivationId!, cards, [], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 });
        var moves = game.CardMovements.Skip(before).ToArray();
        var paid = moves.Where(move => move.To == CardLocation.DiscardPile && move.From is { OwnerSeat: 0, Zone: CardZoneKind.Hand or CardZoneKind.Equipment }).ToArray();
        var draws = moves.Where(move => move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(0)).ToArray();
        Require(paid.Select(move => move.CardId).Order().SequenceEqual(cards.Order()) && draws.Length == 1 &&
            paid.All(move => move.Sequence < draws[0].Sequence), "Only the selected physical cards are discarded before Shenxing's one real draw.");
    }

    private static (GameEngine, ContentRegistry) StartShenxing(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new ShenxingFixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 31, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = ShenxingMode, UseInteractiveSetup = true, UseInteractiveDiscard = false,
            AdvanceAfterHumanCommands = false, MaxTurns = 8
        }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, ShenxingGenerals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, _ => true);
        }
        Require(P(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 }, "The fixture starts in the owner's actual Play phase.");
        return (game, registry);
    }

    private sealed class ShenxingFixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-jie-gu-yong-shenxing", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, ShenxingGeneral);
            builder.AddDeck(new(ShenxingDeck, "慎行测试牌堆", 8, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(ShenxingMode, "慎行测试", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, ShenxingDeck, GeneralCandidateCount: 4, GeneralPoolIds: ShenxingGenerals));
        }
    }
}
