using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using static BoundaryLiDianChecks;

internal static class MobileKanpoEquipmentAiChecks
{
    private const string Hero = "boundary:wolong-zhuge-liang-mobile", Kanpo = "boundary:kanpo-mobile";
    private const string Actor = "fixture:mobile-kanpo-actor", Peer = "fixture:mobile-kanpo-peer", Deck = "fixture:mobile-kanpo-deck";

    internal static void AiPaysPublishedBlackEquipmentCounterspellOnCurrentPolicyCold()
    {
        Run(AiDecisionPolicy.WushuangRefinementVersion, usesEquipment: false);
        Run(AiDecisionPolicy.CurrentVersion, usesEquipment: true);
    }

    private static void Run(int policy, bool usesEquipment)
    {
        const int actor = 0;
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var peer = new ShanheCombatantDefinition(Peer) { StartingHand = [] };
        var enemy = new ShanheCombatantDefinition(Hero)
        {
            StartingHand = [], StartingEquipment = [new(CardKind.Crossbow, Suit.Club, 3)]
        };
        var setup = new ShanheBattleSetup(7, 1, "mobile-kanpo-black-equipment", Actor, 4, 0, 0, 0, 0, [],
            [new(CardKind.Dismantlement, Suit.Heart, 12)], [], [enemy, peer], [peer], new string('c', 64));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = actor, HumanRole = null,
            HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup,
            UseInteractiveSetup = false, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 4,
            AiPolicyVersion = policy
        }, content);
        Accept(game, new StartGameCommand());
        Reach(game, p => p is { Kind: DecisionKind.PlayCard, PlayerSeat: actor });
        var defender = game.CreateSnapshot(actor).Players.Single(p => p.GeneralId == Hero).Seat;
        var enemyView = game.CreateSnapshot(defender).Players[defender];
        var weapon = enemyView.Equipment.Single();
        Require(defender != actor && enemyView.HandCount == 0 && weapon is { Kind: CardKind.Crossbow, Suit: Suit.Club },
            "The actual AI recipient starts with one visible black equipped weapon and no alternative Hand material.");

        var trick = game.CreateSnapshot(actor).Players[actor].Hand.Single(c => c.Kind == CardKind.Dismantlement);
        var move = game.GetHumanLegalActions().First(a => a.Kind == LegalActionKind.Dismantlement &&
            a.CardId == trick.Id && a.TargetSeats.SequenceEqual([defender]));
        Accept(game, new PlayCardCommand(actor, trick.Id, move.TargetSeats, game.Revision, P(game)!.PromptId,
            move.PlayedCardKind, move.TargetCardId));
        Reach(game, p => p.Kind == DecisionKind.Nullification && p.PlayerSeat == defender);

        var pending = game.ResolutionStack.OfType<NullificationWindowFrame>().Single();
        var prompt = game.CreateSnapshot(defender).PendingDecision!;
        var choice = prompt.Choices.Single(c => c.Cards.SequenceEqual([weapon.Id]));
        Require(pending.SourceSeat == actor && pending.EffectCardId == trick.Id && pending.TargetSeats.SequenceEqual([defender]) &&
            pending.ChainDepth == 0 && prompt.ValidCardIds.SequenceEqual([weapon.Id]) &&
            choice.Parameters.GetValueOrDefault("response") == "nullification" &&
            choice.Parameters.GetValueOrDefault("conversion-skill-id") == Kanpo &&
            choice.Parameters.GetValueOrDefault("conversion-binding-id") == "black-he-as-nullification" &&
            choice.Parameters.GetValueOrDefault("conversion-owner-seat") == defender.ToString(System.Globalization.CultureInfo.InvariantCulture) &&
            game.CreateSnapshot(actor).PendingDecision is null,
            "The real native counterspell window privately publishes exactly the mobile Kanpo equipment response.");
        Cold();

        var thoughtBefore = game.AiThoughts.Count;
        Accept(game, new AdvanceOneStepCommand(game.Revision));
        var thought = game.AiThoughts.Skip(thoughtBefore).Single(t => t.ActorSeat == defender &&
            t.Candidates.Any(c => c.Action.Kind == LegalActionKind.SkipNullification));
        var paid = Facts<CardActionAcceptedEvent>().Select(e => e.Action).SingleOrDefault(a =>
            a.Type == CardActionType.Response && a.ActorSeat == defender && a.EffectiveKind == CardKind.Nullification);
        if (!usesEquipment)
        {
            Require(paid is null && thought.Candidates.All(c => c.Action.Kind == LegalActionKind.SkipNullification),
                "The recorded version 13 AI still passes with the same published equipment-only response.");
            Cold();
            return;
        }

        var candidate = thought.Candidates.SingleOrDefault(c => c.Action.Kind == LegalActionKind.Nullification && c.Action.CardId == weapon.Id);
        var pass = thought.Candidates.Single(c => c.Action.Kind == LegalActionKind.SkipNullification);
        Require(candidate is not null && candidate.Score > pass.Score && paid is not null,
            $"Current AI policy {policy} must choose the same published self-defense equipment as its legal counterspell. Scored {string.Join(", ", thought.Candidates.Select(c => $"{c.Action.Kind}/{c.Action.CardId}={c.Score}"))}.");
        Reach(game, p => p is { Kind: DecisionKind.PlayCard, PlayerSeat: actor });
        var cost = paid!.PhysicalCards.Single();
        var source = paid.ConversionChain.Single();
        Require(cost.CardId == weapon.Id && cost.From == CardLocation.Equipment(defender) && cost.CardKind == CardKind.Crossbow &&
            source.SkillId == Kanpo && source.OwnerSeat == defender && source.BindingId == "black-he-as-nullification" &&
            source.SkillInstanceId == choice.Parameters.GetValueOrDefault("conversion-instance-id") &&
            Facts<NullificationRespondedEvent>().Count(e => e.WindowFrameId == pending.Id && e.ResolutionId == pending.ParentFrameId &&
                e.ResponderSeat == defender && e.NullificationCardId == weapon.Id && e.ChainDepth == 1 && e.EffectNullified) == 1 &&
            Facts<NullificationResolvedEvent>().Any(e => e.WindowFrameId == pending.Id && e.EffectNullified) &&
            Facts<CardUseFinishedEvent>().Count(e => e.ResolutionId == pending.ParentFrameId && e.CardId == trick.Id) == 1 &&
            game.CardMovements.Count(m => m.CardId == weapon.Id && m.From == cost.From && m.To == CardLocation.Processing &&
                m.Reason == CardMoveReasons.Nullification) == 1 &&
            game.CardMovements.Count(m => m.CardId == weapon.Id && m.From == CardLocation.Processing &&
                m.To == CardLocation.DiscardPile && m.Reason == CardMoveReasons.NullificationFinished) == 1,
            "A single native payment spends the original equipment and cancels the same physical trick once.");
        Cold();

        IEnumerable<T> Facts<T>() => game.Events.Select(e => e.Payload).OfType<T>();

        void Cold()
        {
            var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
            Require(restored.CardMovements.SequenceEqual(game.CardMovements) &&
                Enumerable.Range(0, game.PlayerCount).All(seat => SnapshotJson.Serialize(restored.CreateSnapshot(seat)) ==
                    SnapshotJson.Serialize(game.CreateSnapshot(seat))),
                "Cold replay preserves every seat's view and the actual response movement under its recorded AI policy.");
            game = restored;
        }
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-mobile-kanpo-equipment-ai", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero, "classic:wolong-zhuge-liang");
            builder.AddGeneral(new(Actor, "固定锦囊使用者", "supporter", "standard:none", "wei", 4));
            builder.AddGeneral(new(Peer, "固定同桌", "supporter", "standard:none", "qun", 6));
            builder.AddDeck(new(Deck, "看破固定无黑牌堆", 0, 2, [])
                { PhysicalCards = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 6), 24).ToArray() });
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "移动界看破实体装备响应", 4, 4, new Dictionary<string, int>(), Deck,
                GeneralPoolIds: [Actor, Hero, Peer], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 2, [ShanheBattleSetup.EnemyTeamId] = 2 }));
        }
    }
}
