using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static partial class CardAnniversaryJieGuYongChecks
{
    private const int BingyiOwnerSeat = 0;
    private const string BingyiSkillId = "card:anniversary-jie-bingyi";
    private const string BingyiGeneralId = "card:anniversary-jie-gu-yong";
    private const string BingyiDeckId = "fixture:anniversary-jie-bingyi-deck";
    private const string BingyiModeId = "identity:classic-fixture-anniversary-jie-bingyi";
    private static readonly string[] BingyiGenerals = [BingyiGeneralId, "fixture:bingyi-peer-1",
        "fixture:bingyi-peer-2", "fixture:bingyi-peer-3", "fixture:bingyi-peer-4"];

    private static void VerifyBingyi()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 5), 64).ToArray();
        var (probe, _) = StartBingyi(stock);
        var owner = probe.CreateSnapshot(BingyiOwnerSeat).Players[BingyiOwnerSeat];
        var kept = owner.Hand.Take(owner.HandLimit ?? owner.Hp).Select(card => card.Id).ToArray();
        Require(kept.Length >= 2 && kept.Length < BingyiGenerals.Length && owner.Hand.Count > kept.Length,
            "The fixture must preserve a multi-card hand smaller than the live table after native discard.");

        var (sameColorAndRank, registry, sameStart) = OpenBingyi(stock, kept);
        var menu = BingyiNextPrompt(sameColorAndRank);
        var eligible = menu.Choices.Where(choice => BingyiAction(choice) == "select-targets").ToArray();
        var fullGroup = Enumerable.Range(0, kept.Length).ToArray();
        Require(menu.SkillPrompt?.SkillId == BingyiSkillId && eligible.Length > 0 &&
            eligible.Min(choice => choice.Targets.Count) == 0 && eligible.Max(choice => choice.Targets.Count) == kept.Length &&
            eligible.Any(choice => choice.Targets.Order().SequenceEqual(fullGroup)),
            "The revealed hand freezes a zero-through-card-count target range that includes Gu Yong.");

        var zeroRecipients = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(sameColorAndRank.CreateCheckpoint())), registry);
        AssertBingyiEquivalent(sameColorAndRank, zeroRecipients);
        ChooseBingyiRecipients(zeroRecipients, []);
        Require(BingyiDrawSeats(zeroRecipients, sameStart).SequenceEqual([BingyiOwnerSeat]),
            "Same color and same rank grant the owner one extra draw even after selecting no recipients.");

        ChooseBingyiRecipients(sameColorAndRank, fullGroup);
        var settledDraws = BingyiDrawSeats(sameColorAndRank, sameStart);
        Require(settledDraws.Length == fullGroup.Length + 1 && settledDraws[^1] == BingyiOwnerSeat &&
            settledDraws.SkipLast(1).Order().SequenceEqual(fullGroup),
            "Each chosen seat draws once, with one additional draw for Gu Yong after their group draw resolves.");
        AssertBingyiEquivalent(sameColorAndRank, GameReplay.Replay(sameColorAndRank.CreateCheckpoint().Options,
            sameColorAndRank.AcceptedCommands, registry));

        var sameColorStock = stock.ToArray();
        sameColorStock[kept[0] - 1] = new("standard:dodge", Suit.Diamond, 6);
        var (sameColor, _, sameColorStart) = OpenBingyi(sameColorStock, kept);
        ChooseBingyiRecipients(sameColor, [BingyiOwnerSeat, 2]);
        Require(BingyiDrawSeats(sameColor, sameColorStart).Order().SequenceEqual([BingyiOwnerSeat, 2]),
            "A same-color hand with different ranks gives the selected recipients their draws without an additional owner draw.");

        var mixedColorStock = stock.ToArray();
        mixedColorStock[kept[0] - 1] = new("standard:dodge", Suit.Spade, 5);
        var (mixedColor, _, mixedStart) = OpenBingyi(mixedColorStock, kept);
        Require(BingyiNextPrompt(mixedColor) is { Kind: DecisionKind.PlayCard, PlayerSeat: not BingyiOwnerSeat } &&
            BingyiDrawSeats(mixedColor, mixedStart).Length == 0,
            "A same-rank hand with mixed colors reveals all cards and returns without selecting recipients or drawing.");
    }

    private static (GameEngine Game, ContentRegistry Registry, int MovementStart) OpenBingyi(
        ContentDeckPhysicalCard[] stock, IReadOnlyList<int> kept)
    {
        var (game, registry) = StartBingyi(stock);
        Accept(game, new EndPlayPhaseCommand(BingyiOwnerSeat, game.Revision, BingyiNextPrompt(game).PromptId));
        var discard = BingyiNextPrompt(game);
        var discarded = discard.ValidCardIds.Where(id => !kept.Contains(id)).ToArray();
        Require(discard is { Kind: DecisionKind.DiscardCards, PlayerSeat: BingyiOwnerSeat } &&
            discarded.Length == discard.RequiredCardCount, "The normal discard prompt accepts exactly the selected complement.");
        Accept(game, new DiscardCardsCommand(BingyiOwnerSeat, discarded, discard.PromptId, game.Revision));

        var offer = BingyiNextPrompt(game);
        Require(offer.SkillPrompt?.SkillId == BingyiSkillId && offer.PlayerSeat == BingyiOwnerSeat,
            "Gu Yong receives the optional Bingyi trigger at the start of Ending.");
        var movementStart = game.CardMovements.Count;
        ChooseBingyi(game, choice => BingyiAction(choice) == "activate");
        BingyiNextPrompt(game);
        var reveal = game.Events.Select(item => item.Payload).OfType<ProgramCardsRevealedEvent>()
            .Single(item => item.SkillId == BingyiSkillId);
        var currentHand = game.CreateSnapshot(BingyiOwnerSeat).Players[BingyiOwnerSeat].Hand.Select(card => card.Id).ToHashSet();
        Require(reveal.OwnerSeat == BingyiOwnerSeat && reveal.Bind == "shown-hand" &&
            reveal.Cards.Select(card => card.Id).Order().SequenceEqual(kept.Order()) &&
            kept.All(currentHand.Contains),
            "The public reveal contains every original hand entity after discard and leaves them in the owner's hand.");
        return (game, registry, movementStart);
    }

    private static (GameEngine Game, ContentRegistry Registry) StartBingyi(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new BingyiFixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 31, PlayerCount = BingyiGenerals.Length, HumanSeat = BingyiOwnerSeat,
            HumanSeats = Enumerable.Range(0, BingyiGenerals.Length).ToArray(), HumanRole = Role.Lord,
            ModeId = BingyiModeId, UseInteractiveSetup = true, UseInteractiveDiscard = true,
            AdvanceAfterHumanCommands = false, MaxTurns = 5
        }, registry);
        Accept(game, new StartGameCommand());
        while (BingyiNextPrompt(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, BingyiGenerals[selection.PlayerSeat],
                game.Revision, selection.PromptId));
        Require(BingyiNextPrompt(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: BingyiOwnerSeat },
            "The fixture enters the first normal Play phase with the registered Anniversary Gu Yong.");
        return (game, registry);
    }

    private static PendingDecision BingyiNextPrompt(GameEngine game)
    {
        for (var step = 0; step < 100; step++)
        {
            var prompt = game.PendingDecision ?? Enumerable.Range(0, BingyiGenerals.Length)
                .Select(seat => game.CreateSnapshot(seat).PendingDecision).FirstOrDefault(item => item is not null);
            if (prompt is not null) return prompt;
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        }
        throw new InvalidOperationException("The Bingyi fixture did not reach its next native prompt.");
    }

    private static string? BingyiAction(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action");

    private static void ChooseBingyi(GameEngine game, Func<PromptChoice, bool> choose)
    {
        var prompt = BingyiNextPrompt(game);
        Accept(game, new AnswerPromptCommand(prompt.PlayerSeat, prompt.PromptId, prompt.Choices.Single(choose).Id, game.Revision));
    }

    private static void ChooseBingyiRecipients(GameEngine game, IReadOnlyList<int> seats)
    {
        ChooseBingyi(game, choice => BingyiAction(choice) == "select-targets" && choice.Targets.Order().SequenceEqual(seats));
        Require(BingyiNextPrompt(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: not BingyiOwnerSeat },
            "Bingyi finishes its native draws before the next turn offers Play.");
    }

    private static int[] BingyiDrawSeats(GameEngine game, int start) => game.CardMovements.Skip(start)
        .Where(move => move.Reason.Value == $"skill-program.{BingyiSkillId}.Draw" && move.From == CardLocation.DrawPile &&
            move.To.Zone == CardZoneKind.Hand).Select(move => move.To.OwnerSeat!.Value).ToArray();

    private static void AssertBingyiEquivalent(GameEngine game, GameEngine restored) => Require(
        game.CardMovements.SequenceEqual(restored.CardMovements) && Enumerable.Range(0, BingyiGenerals.Length).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(restored.CreateSnapshot(seat))),
        "Restoring and replaying Bingyi preserve exact physical movements and every seat's observable view.");

    private sealed class BingyiFixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-jie-bingyi", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, BingyiGeneralId);
            foreach (var peer in BingyiGenerals.Skip(1))
                builder.AddGeneral(new(peer, peer, "", "standard:none", "wu", 4));
            builder.AddDeck(new(BingyiDeckId, "秉壹测试牌堆", 8, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(BingyiModeId, "秉壹测试", BingyiGenerals.Length, BingyiGenerals.Length,
                new Dictionary<string, int>
                {
                    [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2,
                    [nameof(Role.Renegade)] = 1
                }, BingyiDeckId, GeneralCandidateCount: BingyiGenerals.Length, GeneralPoolIds: BingyiGenerals));
        }
    }
}
