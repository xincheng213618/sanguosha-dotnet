using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using static BoundaryLiDianChecks;

internal static class OlRuiJiQingliangSuitChecks
{
    private const string Hero = "ol:rui-ji", Qingliang = "ol:qingliang", Hongyan = "classic:hongyan";
    private const string Peer = "fixture:qingliang-suit-peer", Deck = "fixture:qingliang-suit-deck";
    private const string Payment = "skill-program.ol:qingliang.qingliang-discard";
    private const int Attacker = 0, Owner = 3;

    internal static void QingliangDiscardsTheWholeEffectiveSuitCold()
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        Check(content, withHongyan: true);
        Check(content, withHongyan: false);
    }

    private static void Check(ContentRegistry content, bool withHongyan)
    {
        var game = Start(content, withHongyan);
        var owner = Player(game);
        var heart = owner.Hand.Single(card => card is { Suit: Suit.Heart, Rank: 4 }).Id;
        var spade = owner.Hand.Single(card => card is { Suit: Suit.Spade, Rank: 5 }).Id;
        var club = owner.Hand.Single(card => card is { Suit: Suit.Club, Rank: 6 }).Id;
        Require(owner is { GeneralId: Hero, HandCount: 3 } && owner.Skills?.Any(skill => skill.Id == Hongyan) == withHongyan,
            "The real Rui Ji starts with three original hand entities and the requested registered Hongyan binding.");
        var slash = game.GetLegalActions(Attacker).Single(action => action.Kind == LegalActionKind.Slash && action.TargetSeats.SequenceEqual([Owner]));
        Accept(game, new PlayCardCommand(Attacker, slash.CardId!.Value, slash.TargetSeats, game.Revision, P(game)!.PromptId, slash.PlayedCardKind));
        Reach(game, prompt => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Qingliang } &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate"));
        Activate(game);
        Reach(game, prompt => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Qingliang } &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("choice") == "discard"));

        var use = Facts<CardUseDeclaredEvent>(game).Single();
        var reveal = Facts<ProgramCardsRevealedEvent>(game).Single(fact => fact.SkillId == Qingliang);
        Require(use is { SourceSeat: Attacker, CardKind: CardKind.Slash } && use.CardId == slash.CardId &&
            reveal.OwnerSeat == Owner && reveal.Cards.Select(card => card.Id).Order().SequenceEqual(new[] { heart, spade, club }.Order()) &&
            Facts<TargetsConfirmedEvent>(game).Single(fact => fact.ResolutionId == use.ResolutionId).TargetSeats.SequenceEqual([Owner]),
            "The original physical Slash targets only Rui Ji and Qingliang publicly reveals all three of her real hand cards.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("choice") == "discard");
        var offer = game.CreateSnapshot(Owner).PendingDecision;
        Require(offer is { PlayerSeat: Owner, SkillPrompt.SkillId: Qingliang } &&
            game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == reveal.FrameId).RuiJiQingliang is
                { Stage: "suit", ActorSeat: Attacker } pending && pending.ParentUseFrameId == use.ResolutionId &&
            !game.CardMovements.Any(move => move.Reason.Value == Payment),
            "The suit choice belongs to Rui Ji and suspends the original Slash and Qingliang frames before payment.");
        var heartChoice = offer!.Choices.Single(choice => choice.Parameters.GetValueOrDefault("suit") == nameof(Suit.Heart));
        var foreign = game.Submit(new AnswerPromptCommand(Attacker, offer.PromptId, heartChoice.Id, game.Revision));
        Require(!foreign.Accepted && game.CreateSnapshot(Owner).PendingDecision?.PromptId == offer.PromptId,
            "The original Slash user cannot choose Rui Ji's payment.");
        game = Cold(game, content);
        var suits = game.CreateSnapshot(Owner).PendingDecision!.Choices.Select(choice => choice.Parameters["suit"]).ToArray();
        Answer(game, choice => choice.Parameters.GetValueOrDefault("suit") == nameof(Suit.Heart));
        Settle(game);

        var paid = game.CardMovements.Where(move => move.Reason.Value == Payment).ToArray();
        int[] expectedPaid = withHongyan ? [heart, spade] : [heart];
        string[] expectedSuits = withHongyan ? [nameof(Suit.Heart), nameof(Suit.Club)] : [nameof(Suit.Spade), nameof(Suit.Heart), nameof(Suit.Club)];
        Require(suits.Order().SequenceEqual(expectedSuits.Order()) &&
            paid.Select(move => move.CardId).Order().SequenceEqual(expectedPaid.Order()),
            $"Qingliang must offer and pay the complete effective suit (Hongyan={withHongyan}). Offered {string.Join(", ", suits)}; paid {string.Join(", ", paid.Select(move => move.PrintedSuit))}.");
        var invocation = Facts<NativeLogicalDiscardInvocationRecordedEvent>(game).Single(fact => fact.Reason.Value == Payment);
        var materials = Facts<NativeLogicalDiscardMaterialCompletedEvent>(game).Where(fact => fact.InvocationId == invocation.InvocationId).ToArray();
        var result = Facts<ProgramQingliangResolutionEvent>(game).Single();
        Require(paid.All(move => move.From == CardLocation.Hand(Owner) && move.To == CardLocation.DiscardPile) &&
            invocation is { InitiatorSeat: Owner, ExecutorSeat: Owner, SubjectSeat: Owner } && invocation.ParentFrameId == reveal.FrameId &&
            invocation.ActualCount == expectedPaid.Length && invocation.HandCount == expectedPaid.Length &&
            materials.Select(material => (material.CardId, material.CompletionSequence)).Order().SequenceEqual(
                paid.Select(move => (move.CardId, (long)move.Sequence)).Order()) &&
            result is { OwnerSeat: Owner, ActorSeat: Attacker, Choice: "discard", Nullified: true } &&
            result.FrameId == reveal.FrameId && result.DiscardCount == expectedPaid.Length &&
            Player(game).Hand.Select(card => card.Id).Order().SequenceEqual(owner.Hand.Select(card => card.Id).Except(expectedPaid).Order()),
            "One native logical discard on the original Qingliang frame pays exactly the real hand entities and retains every other card.");
        Require(Facts<CardEffectSkippedEvent>(game).Single(fact => fact.ResolutionId == use.ResolutionId) is
                { SourceSeat: Attacker, TargetSeat: Owner, CardKind: CardKind.Slash, Reason: CardEffectSkipReason.SkillNullified } &&
            Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == use.ResolutionId && fact.CardId == slash.CardId) == 1 &&
            Player(game).Hp == owner.Hp,
            "The same original Slash is ineffective against Rui Ji and its physical use completes once.");
    }

    private static GameEngine Start(ContentRegistry content, bool withHongyan)
    {
        var peer = new ShanheCombatantDefinition(Peer) { StartingHand = [] };
        var ruiJi = new ShanheCombatantDefinition(Hero, ExtraSkillIds: withHongyan ? [Hongyan] : [])
        {
            StartingHand = [new(CardKind.Dodge, Suit.Heart, 4), new(CardKind.Dodge, Suit.Spade, 5), new(CardKind.Dodge, Suit.Club, 6)]
        };
        var setup = new ShanheBattleSetup(47, 1, "qingliang-effective-suits", Peer, 4, 0, 0, 0, 0, [],
            [new(CardKind.Slash, Suit.Diamond, 7)], [], [peer, ruiJi], [peer], new string('c', 64));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = Attacker, HumanRole = null,
            HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup,
            UseInteractiveSetup = false, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        Settle(game);
        return game;
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) &&
            JsonSerializer.Serialize(restored.ResolutionStack) == JsonSerializer.Serialize(game.ResolutionStack) &&
            Enumerable.Range(0, game.PlayerCount).All(seat => SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold recovery preserves the original Slash, full reveal, the issued suit choice and the unopened payment.");
        return restored;
    }

    private static PlayerSnapshot Player(GameEngine game) => game.CreateSnapshot(Owner).Players[Owner];
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>();

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-qingliang-suits", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero, "classic:xiao-qiao", "ol:lv-kai");
            builder.AddGeneral(new(Peer, "同桌", "supporter", "standard:none", "wei", 4));
            builder.AddDeck(new(Deck, "清靓有效花色场", 0, 0, [])
            {
                PhysicalCards = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Diamond, 8), 24).ToArray()
            });
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "清靓有效花色", 4, 4, new Dictionary<string, int>(), Deck,
                GeneralPoolIds: [Hero, Peer], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 2, [ShanheBattleSetup.EnemyTeamId] = 2 }));
        }
    }
}
