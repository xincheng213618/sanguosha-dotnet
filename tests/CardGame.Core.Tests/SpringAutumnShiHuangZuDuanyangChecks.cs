using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using static BoundaryLiDianChecks;

internal static class SpringAutumnShiHuangZuDuanyangChecks
{
    private const string Hero = "card:spring-autumn-shi-huang-zu";
    private const string Duanyang = "card:spring-autumn-shi-duanyang";
    private const string MobileHero = "mobile:shi-huang-zu";
    private const string MobileDuanyang = "mobile:shi-duanyang";
    private const string Dodger = "fixture:duanyang-phase-dodger";
    private const string Peer = "fixture:duanyang-phase-peer";
    private const string Deck = "fixture:duanyang-phase-deck";
    private const string StoreReason = "skill-program.mobile-shi-huang-zu.store";
    private const int Owner = 0;

    internal static void ChoosesOneOriginalSlashAndUsesItAtItsDiscardPhaseEndCold()
    {
        var scene = OpenAfterHandLimitDiscard(springAutumn: true);
        var game = scene.Game;
        Activate(game);
        Reach(game, prompt => IsChoice(prompt, Duanyang, "store"));
        var draft = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Duanyang);
        var materialChoices = P(game)!.Choices.Where(choice => Branch(choice) == "store").ToArray();
        Require(materialChoices.Select(choice => choice.Cards.Single()).ToHashSet().SetEquals([scene.Slash.CardId, scene.FireSlash.CardId]) &&
            materialChoices.All(choice => choice.Targets.Count == 0) && scene.Peach.To == CardLocation.DiscardPile &&
            !Facts<ShiHzStoredEvent>(game).Any() && !game.CardMovements.Any(move => move.Reason.Value == StoreReason),
            "Duanyang offers the two live original Slash entities from the same discard batch and waits without storing either one.");

        var ordinary = Cold(game, scene.Content);
        Answer(ordinary, choice => Branch(choice) == "store" && choice.Cards.SequenceEqual([scene.Slash.CardId]));
        Reach(ordinary, prompt => IsChoice(prompt, Duanyang, "use"));
        var ordinaryStored = CheckStore(ordinary, scene, scene.Slash, random: false);
        Answer(ordinary, choice => Branch(choice) == "use" && choice.Targets.SequenceEqual([scene.PeerSeat]));
        Reach(ordinary, prompt => prompt.PlayerSeat == Owner && prompt.SkillPrompt?.SkillId == Duanyang &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate"));
        Activate(ordinary);
        Reach(ordinary, prompt => IsChoice(prompt, Duanyang, "card"));
        Answer(ordinary, choice => Branch(choice) == "card" && choice.Cards.Count == 0 &&
            choice.Parameters.GetValueOrDefault("source-zone") == nameof(CardZoneKind.Hand));
        ordinary = Cold(ordinary, scene.Content);
        Answer(ordinary, choice => Branch(choice) == "finish");
        FinishOriginalPhase(ordinary, ordinaryStored.Phase);
        Require(Facts<CardRecastEvent>(ordinary).Single() is { ActorSeat: var receiver, CardId: var recast, DrawCount: 1 } &&
            receiver == scene.PeerSeat && recast == scene.PeerCard &&
            Facts<ShiHzRewardIssuedEvent>(ordinary).Single() is { OwnerSeat: Owner, ActualCount: 4 },
            "A chosen Slash that hits opens the same Duanyang recast and produces one four-card reward for the spring-autumn owner.");
        _ = Cold(ordinary, scene.Content);

        game = Cold(game, scene.Content);
        Answer(game, choice => Branch(choice) == "store" && choice.Cards.SequenceEqual([scene.FireSlash.CardId]));
        Reach(game, prompt => IsChoice(prompt, Duanyang, "use"));
        var stored = CheckStore(game, scene, scene.FireSlash, random: false);
        var phaseUse = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Duanyang);
        var phase = game.ResolutionStack.OfType<ActualPhaseEndFrame>().Single(frame => frame.Phase == stored.Phase);
        Require(stored.GrantId == draft.Id && phaseUse.Id != draft.Id &&
            phaseUse.WindowContext?.ActualPhaseEnd is { } due && due.EntitlementId == stored.GrantId && due.Phase == stored.Phase &&
            phase.Phase is { ActorSeat: Owner, ActualTurnOwnerSeat: Owner, Kind: ActualDiscardRecoveryPhaseKind.Discard } &&
            phase.Items.Count(item => item.EntitlementId == stored.GrantId) == 1 &&
            !Facts<ActualPhaseEndedEvent>(game).Any(item => item.Phase == stored.Phase) &&
            P(game)!.Choices.Where(choice => Branch(choice) == "use").All(choice => choice.Cards.SequenceEqual([stored.CardId])),
            "The chosen Fire Slash is due at the original Discard phase ending and every target choice uses that same entity.");

        game = Cold(game, scene.Content);
        Answer(game, choice => Branch(choice) == "use" && choice.Targets.SequenceEqual([scene.DodgerSeat]));
        Reach(game, prompt => prompt is { Kind: DecisionKind.RespondDodge } && prompt.PlayerSeat == scene.DodgerSeat);
        var issued = Facts<ShiHzNativeIssuedEvent>(game).Single(item => item.GrantId == stored.GrantId);
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == issued.UseId);
        Require(issued.FrameId == phaseUse.Id && issued.CardId == stored.CardId && issued.Target == scene.DodgerSeat &&
            use is { CardKind: CardKind.FireSlash, UnlimitedUse: true,
                Action: { Type: CardActionType.Use, EffectiveKind: CardKind.FireSlash, PhysicalCards: [var payment] } } &&
            payment.CardId == stored.CardId && payment.From == stored.Pile.Location &&
            game.CardMovements.Count(move => move.CardId == stored.CardId && move.From == stored.Pile.Location &&
                move.To == CardLocation.Processing && move.Reason == CardMoveReasons.Use) == 1 &&
            P(game)!.Choices.Any(choice => choice.Cards.SequenceEqual([scene.DodgeCard])),
            "The original stored Fire Slash alone pays a native unlimited use, and the target can play its real Dodge.");

        game = Cold(game, scene.Content);
        Accept(game, new AdvanceOneStepCommand(game.Revision));
        FinishOriginalPhase(game, stored.Phase);
        Require(Facts<CardActionAcceptedEvent>(game).Any(item =>
                item.Action is { Type: CardActionType.Response, EffectiveKind: CardKind.Dodge } action &&
                action.ActorSeat == scene.DodgerSeat && action.ParentActionId == issued.ActionId &&
                action.PhysicalCards.Single().CardId == scene.DodgeCard) &&
            Facts<CardUseFinishedEvent>(game).Count(item => item.ResolutionId == issued.UseId && item.CardId == stored.CardId) == 1 &&
            Facts<ShiHzNativeReturnedEvent>(game).Count(item => item.GrantId == stored.GrantId && item.UseId == issued.UseId) == 1 &&
            Facts<ActualPhaseEndedEvent>(game).Count(item => item.BoundaryFrameId == phase.Id && item.Phase == stored.Phase) == 1 &&
            Facts<ActualPhaseEndItemResolvedEvent>(game).Count(item => item.BoundaryFrameId == phase.Id && item.EntitlementId == stored.GrantId) == 1 &&
            Location(game, scene.Slash.CardId) == CardLocation.DiscardPile && Location(game, stored.CardId) == CardLocation.DiscardPile,
            "The native Dodge answers the same Fire Slash, whose single return finishes the same Discard phase and leaves other discarded cards untouched.");
        _ = Cold(game, scene.Content);
    }

    internal static void MobileControlStillRandomizesTheSameOriginalBatch()
    {
        var scene = OpenAfterHandLimitDiscard(springAutumn: false);
        var game = scene.Game;
        Activate(game);
        Reach(game, prompt => IsChoice(prompt, MobileDuanyang, "use"));
        var stored = Facts<ShiHzStoredEvent>(game).Single();
        var candidates = new[] { scene.Slash, scene.FireSlash }.OrderBy(move => move.Sequence).ToArray();
        Require(stored.CandidateIndex is >= 0 and < 2 && stored.Source.SkillId == MobileDuanyang &&
            game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == MobileDuanyang).WindowContext?.ActualPhaseEnd?.Phase == stored.Phase,
            "The mobile edition resolves the random store directly and opens the phase-end use without a material picker.");
        CheckStore(game, scene, candidates[stored.CandidateIndex], random: true);
        _ = Cold(game, scene.Content);
    }

    private static ShiHzStoredEvent CheckStore(GameEngine game, Scene scene, CardMovementRecord selected, bool random)
    {
        var stored = Facts<ShiHzStoredEvent>(game).Single();
        var paid = game.CardMovements.Single(move => move.Reason.Value == StoreReason);
        Require(stored.CardId == selected.CardId && stored.DiscardSequence == selected.Sequence && stored.BatchId == selected.BatchId &&
            stored.CandidateCount == 2 && (stored.RandomBefore != stored.RandomAfter) == random &&
            paid.CardId == selected.CardId && paid.From == CardLocation.DiscardPile && paid.To == stored.Pile.Location &&
            paid.Sequence > selected.Sequence && Location(game, scene.Peach.CardId) == CardLocation.DiscardPile,
            "The stored card keeps its own original movement witness, and the random generator advances only for the mobile edition.");
        return stored;
    }

    private static void FinishOriginalPhase(GameEngine game, ActualDiscardRecoveryPhaseKey phase)
    {
        for (var step = 0; step < 100 && !Facts<ActualPhaseEndedEvent>(game).Any(item => item.Phase == phase); step++)
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        Require(Facts<ActualPhaseEndedEvent>(game).Count(item => item.Phase == phase) == 1,
            "Returning from Duanyang completes the original Discard phase exactly once.");
    }

    private static Scene OpenAfterHandLimitDiscard(bool springAutumn)
    {
        var hero = springAutumn ? Hero : MobileHero;
        var skill = springAutumn ? Duanyang : MobileDuanyang;
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture(hero));
        var setup = new ShanheBattleSetup(244, 1, "duanyang-real-discard-phase", hero, 4, 0, 0, 0, 0, [],
            [new(CardKind.Slash, Suit.Spade, 7), new(CardKind.FireSlash, Suit.Heart, 6), new(CardKind.Peach, Suit.Diamond, 5),
                new(CardKind.Dodge, Suit.Heart, 2), new(CardKind.Dodge, Suit.Heart, 3), new(CardKind.Dodge, Suit.Heart, 4),
                new(CardKind.Dodge, Suit.Heart, 5)], [],
            [new(Dodger, Hp: 4) { StartingHand = [new(CardKind.Dodge, Suit.Diamond, 9)] },
                new(Peer, Hp: 4) { StartingHand = [new(CardKind.Peach, Suit.Heart, 8)] },
                new(Peer, Hp: 4) { StartingHand = [] }], [], new string('d', 64));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = Owner, HumanRole = null,
            HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup,
            UseInteractiveSetup = false, ConfirmOpeningHand = false, UseInteractiveDiscard = true,
            AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        Settle(game);
        var current = game.CreateSnapshot(Owner).Players;
        var ownerHand = current[Owner].Hand;
        var slash = ownerHand.Single(card => card.Kind == CardKind.Slash).Id;
        var fire = ownerHand.Single(card => card.Kind == CardKind.FireSlash).Id;
        var peach = ownerHand.Single(card => card.Kind == CardKind.Peach).Id;
        var dodger = current.Single(player => player.GeneralId == Dodger).Seat;
        var dodge = game.CreateSnapshot(dodger).Players[dodger].Hand.Single().Id;
        var peer = current.Single(player => player.GeneralId == Peer && player.HandCount == 1).Seat;
        var peerCard = game.CreateSnapshot(peer).Players[peer].Hand.Single().Id;
        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { PlayerSeat: Owner, Kind: DecisionKind.DiscardCards });
        var discard = P(game)!;
        Require(discard.RequiredCardCount == 3 && new[] { slash, fire, peach }.All(discard.ValidCardIds.Contains),
            "The real Discard phase asks for three original hand entities from the seven-card hand.");
        Accept(game, new DiscardCardsCommand(Owner, [slash, fire, peach], discard.PromptId, game.Revision));
        Reach(game, prompt => prompt.PlayerSeat == Owner && prompt.SkillPrompt?.SkillId == skill && prompt.Choices.Any(choice =>
            choice.Parameters.GetValueOrDefault("program-action") == "activate"));
        var movements = game.CardMovements.Where(move => move.Reason == CardMoveReasons.HandLimitDiscard).ToArray();
        Require(movements.Length == 3 && movements[0].BatchId > 0 && movements.All(move =>
                move.BatchId == movements[0].BatchId && move.From == CardLocation.Hand(Owner) && move.To == CardLocation.DiscardPile),
            "The live trigger belongs to a single native hand-limit discard batch containing both Slash entities and the Peach.");
        return new(game, content, movements.Single(move => move.CardId == slash), movements.Single(move => move.CardId == fire),
            movements.Single(move => move.CardId == peach), dodger, dodge, peer, peerCard);
    }

    private static string? Branch(PromptChoice choice) => choice.Parameters.GetValueOrDefault("branch");
    private static bool IsChoice(PendingDecision prompt, string skill, string branch) => prompt.PlayerSeat == Owner &&
        prompt.SkillPrompt?.SkillId == skill && prompt.Choices.Any(choice =>
            choice.Parameters.GetValueOrDefault("program-action") == "shi-huang-zu" && Branch(choice) == branch);

    private static CardLocation Location(GameEngine game, int cardId) =>
        game.CreateCardZoneDiagnostics().Single(card => card.CardId == cardId).Location;

    private static IEnumerable<T> Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(game.CardMovements.SequenceEqual(restored.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(restored.CreateSnapshot(seat))),
            "Cold replay preserves the original discard, physical card use, and each viewer's prompt and hand.");
        return restored;
    }

    private sealed record Scene(GameEngine Game, ContentRegistry Content, CardMovementRecord Slash,
        CardMovementRecord FireSlash, CardMovementRecord Peach, int DodgerSeat, int DodgeCard, int PeerSeat, int PeerCard);

    private sealed class Fixture(string hero) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-duanyang-real-discard-phase", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            if (hero == Hero)
                CharacterFixtureContent.Register(builder, Hero, MobileHero);
            else
                CharacterFixtureContent.Register(builder, MobileHero);
            builder.AddGeneral(new(Dodger, "应闪目标", "supporter", "standard:none", "wu", 4));
            builder.AddGeneral(new(Peer, "其他角色", "supporter", "standard:none", "wu", 4));
            builder.AddDeck(new(Deck, "断鞅阶段回归牌堆", 0, 0, [])
            {
                PhysicalCards = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:peach", Suit.Heart, 9), 16).ToArray()
            });
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "断鞅实际弃牌阶段", 4, 4, new Dictionary<string, int>(), Deck,
                GeneralPoolIds: [hero, Dodger, Peer], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 1, [ShanheBattleSetup.EnemyTeamId] = 3 }));
        }
    }
}
