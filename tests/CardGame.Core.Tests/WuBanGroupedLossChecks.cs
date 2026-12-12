using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using static BoundaryLiDianChecks;

internal static class WuBanGroupedLossChecks
{
    private const string Hero = "card:wu-ban", Peer = "fixture:youzhan-provider", Deposit = "classic:kuangbi";

    internal static void Run()
    {
        // Kuangbi moves the provider's chosen hand and equipment cards together in one native batch.
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var provider = new ShanheCombatantDefinition(Peer)
        {
            StartingHand = [new(CardKind.Dodge, Suit.Heart, 2)],
            StartingEquipment = [new(CardKind.Crossbow, Suit.Club, 1)]
        };
        var setup = new ShanheBattleSetup(61, 1, "youzhan-grouped-loss", Hero, 4, 0, 0, 0, 0, [Deposit],
            [new(CardKind.Duel, Suit.Spade, 1)], [], [provider, new(Peer) { StartingHand = [] }, new(Peer) { StartingHand = [] }],
            [], new string('a', 64));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = 0, HumanRole = null,
            HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup,
            UseInteractiveSetup = false, ConfirmOpeningHand = false, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        Settle(game);
        var source = game.CreateSnapshot(1).Players[1];
        var hand = source.Hand.Single().Id;
        var gear = source.Equipment.Single().Id;
        var start = game.CardMovements.Count;
        Accept(game, new UseProgramSkillCommand(0, Deposit, "deferred-provider-pile", [], [1], game.Revision, P(game)!.PromptId));
        Reach(game, Selecting);
        Answer(game, choice => choice.Cards.SequenceEqual([hand]));
        Reach(game, Selecting);
        Require(game.CardMovements.Count == start, "The first selection alone is not a loss.");
        var copy = Cold(game, registry);
        Answer(copy, choice => choice.Cards.SequenceEqual([gear]));
        Settle(copy);

        var moves = copy.CardMovements.Skip(start).ToArray();
        var losses = moves.Where(move => move.To == new CardLocation(CardZoneKind.PublicDeferredPile, 0)).ToArray();
        var draw = moves.Single(move => move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(0));
        Require(losses.Length == 2 && losses[0].BatchId > 0 && losses[0].BatchId == losses[1].BatchId &&
            losses.Any(move => move.From == CardLocation.Hand(1) && move.CardId == hand) &&
            losses.Any(move => move.From == CardLocation.Equipment(1) && move.CardId == gear) &&
            losses.All(move => move.Sequence < draw.Sequence) && copy.CreateSnapshot(0).Players[0].HandCount == 2,
            "Two cards from one provider in one physical batch give Wu Ban a single draw.");

        var damage = Cold(copy, registry);
        var duel = damage.CreateSnapshot(0).Players[0].Hand.Single(card => card.Kind == CardKind.Duel);
        Accept(damage, new PlayCardCommand(0, duel.Id, [1], damage.Revision, P(damage)!.PromptId));
        Reach(damage, _ => true);
        if (P(damage) is { Kind: DecisionKind.RespondSlash, PlayerSeat: 1 })
            Answer(damage, choice => choice.Cards.Count == 0);
        Settle(damage);
        Require(damage.CreateSnapshot(1).Players[1].Hp == source.Hp - 2,
            "The grouped loss grants only one bonus damage to the next Duel.");

        start = copy.CardMovements.Count;
        var turn = copy.State.TurnNumber;
        Accept(copy, new EndPlayPhaseCommand(0, copy.Revision, P(copy)!.PromptId));
        for (var i = 0; i < 100 && copy.State.TurnNumber == turn; i++)
            Accept(copy, new AdvanceOneStepCommand(copy.Revision));
        Require(copy.State.TurnNumber > turn && copy.CreateSnapshot(1).Players[1].HandCount == 1 &&
            copy.CardMovements.Skip(start).Count(move => move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(1)) == 1,
            "Without damage the same two-card batch qualifies for one ending draw, with normal draws disabled.");
        foreach (var branch in new[] { copy, damage })
            AssertSame(branch, GameReplay.Replay(branch.CreateCheckpoint().Options, branch.AcceptedCommands, registry));
    }

    private static bool Selecting(PendingDecision prompt) => prompt is { PlayerSeat: 1, IsPrivate: true } &&
        prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "select-owned-cards");

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var copy = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, copy);
        return copy;
    }

    private static void AssertSame(GameEngine game, GameEngine copy) => Require(game.CardMovements.SequenceEqual(copy.CardMovements) &&
        Enumerable.Range(0, 4).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(copy.CreateSnapshot(seat))),
        "The shared loss and both outcomes survive recovery and replay in all four views.");

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-youzhan-grouped-loss", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero, "classic:sun-deng");
            builder.AddGeneral(new(Peer, "同批失牌者", "", "standard:none", "qun", 4));
            const string deck = "fixture:youzhan-grouped-loss-deck";
            builder.AddDeck(new(deck, "同批移牌", 0, 0, [])
                { PhysicalCards = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 20).ToArray() });
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "诱战同批失牌", 4, 4, new Dictionary<string, int>(), deck,
                GeneralPoolIds: [Hero, Peer], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 1, [ShanheBattleSetup.EnemyTeamId] = 3 }));
        }
    }
}
