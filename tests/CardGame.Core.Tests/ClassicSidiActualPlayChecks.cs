using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class ClassicSidiActualPlayChecks
{
    private const string CaoZhen = "classic:cao-zhen", ZhangShiPing = "ol:zhang-shi-ping";
    private const string Sidi = "classic:sidi", Hongji = "ol:hongji";
    private const string Mode = "identity:classic-sidi-actual-play", Deck = "fixture:classic-sidi-actual-play-deck";
    private const string SidiEnding = "slash-after-no-slash-play";
    private const int Owner = 0, Issuer = 1, Actor = 3;
    private static readonly string[] Generals = [CaoZhen, ZhangShiPing, "fixture:classic-sidi-peer-2", "fixture:classic-sidi-peer-3"];

    internal static void SidiEndsWithOriginalPlayBeforeHongjiPlayCold()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Club, 2), 64).ToArray();
        var probe = Start(ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock)));
        var ownerHand = probe.CreateSnapshot(Owner).Players[Owner].Hand;
        var crossbow = ownerHand[0].Id;
        var cost = ownerHand[1].Id;
        var redSlash = probe.CreateSnapshot(Actor).Players[Actor].Hand[0].Id;
        stock[crossbow - 1] = new("standard:crossbow", Suit.Heart, 1);
        stock[cost - 1] = new("standard:draw_two", Suit.Heart, 7);
        stock[redSlash - 1] = new("standard:slash", Suit.Heart, 9);

        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = Start(content);
        var equip = game.GetLegalActions(Owner).Single(action => action.CardId == crossbow);
        Accept(game, new PlayCardCommand(Owner, crossbow, equip.TargetSeats, game.Revision, P(game)!.PromptId, equip.PlayedCardKind));
        Reach(game, prompt => prompt is { PlayerSeat: Owner, Kind: DecisionKind.PlayCard });
        var crossbowMoves = game.CardMovements.Where(move => move.CardId == crossbow &&
            (move.Reason == CardMoveReasons.EquipmentUse || move.Reason == CardMoveReasons.EquipmentEnter)).ToArray();
        Require(crossbowMoves is [var paidEquipment, var enteredEquipment] &&
            paidEquipment.From == CardLocation.Hand(Owner) && paidEquipment.To == CardLocation.Processing &&
            paidEquipment.Reason == CardMoveReasons.EquipmentUse && enteredEquipment.From == CardLocation.Processing &&
            enteredEquipment.To == CardLocation.Equipment(Owner) && enteredEquipment.Reason == CardMoveReasons.EquipmentEnter &&
            game.CreateSnapshot(Owner).Players[Owner].Equipment.Any(card => card.Id == crossbow && card.Suit == Suit.Heart),
            "Cao Zhen equips the physical red Crossbow through its original Processing payment before the later turn.");
        EndPlay(game);

        ReachActorHongjiOffer(game);
        Activate(game);
        Reach(game, prompt => prompt is { PlayerSeat: Issuer, SkillPrompt.SkillId: Hongji } &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("branch") == "play" && choice.Targets.SequenceEqual([Actor])));
        Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == "play" && choice.Targets.SequenceEqual([Actor]));
        Reach(game, IsSidiOffer);
        var turn = game.State.TurnNumber;
        var promise = Facts<ZhangShiPingHongjiGrantedEvent>(game).Single();
        var original = ActorPlayPhases(game, turn).Single();
        Require(promise is { RecipientSeat: Actor, Phase: TurnPhase.Play, Source.OwnerSeat: Issuer } && promise.ActualTurn == turn &&
            Facts<ProgramPhaseScheduledEvent>(game).All(fact => fact.SkillId != Hongji),
            "The actual preparation promise is frozen for the later player while their original Play has already started.");
        Activate(game);
        Reach(game, prompt => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Sidi } &&
            prompt.Choices.Any(choice => choice.Cards.SequenceEqual([cost])));
        Answer(game, choice => choice.Cards.SequenceEqual([cost]));
        Reach(game, IsActorPlay);

        var grant = Facts<ProgramPhaseColorRestrictionGrantedEvent>(game).Single().Restriction;
        Require(grant is { SkillId: Sidi, OwnerSeat: Owner, TargetSeat: Actor, IsRed: true } && grant.TurnNumber == turn && grant.PlayPhase == original &&
            game.CardMovements.Count(move => move.CardId == cost && move.From == CardLocation.Hand(Owner) &&
                move.To == CardLocation.DiscardPile && move.Reason.Value == "skill-program.classic:sidi.PayEquipmentColorDiscard") == 1 &&
            HandHasSlash(game, redSlash) && !CanSlashCaoZhen(game, redSlash) && ShowsSidi(game),
            "One real red nonbasic payment forbids the original adjacent red Slash during the original Play.");
        var revision = game.Revision;
        var refused = game.Submit(new PlayCardCommand(Actor, redSlash, [Owner], revision, P(game)!.PromptId, CardKind.Slash));
        Require(!refused.Accepted && game.Revision == revision && HandHasSlash(game, redSlash),
            "The actual restricted-phase command cannot use or spend the red Slash.");

        EndPlay(game);
        Reach(game, prompt => prompt is { PlayerSeat: Actor, Kind: DecisionKind.RespondDodge });
        var ending = Facts<ProgramBindingStartedEvent>(game).Single(fact => fact is { SkillId: Sidi, BindingId: SidiEnding });
        var slashUse = Facts<CardUseDeclaredEvent>(game).Single(fact => fact is { SourceSeat: Owner, CardKind: CardKind.Slash });
        var dodge = P(game)!.Choices.First(choice => choice.Cards.Count == 1).Cards[0];
        var promptId = P(game)!.PromptId;
        VerifyOriginalSlash(game, slashUse.ResolutionId, ending.FrameId);
        game = Cold(game, content);
        Require(P(game)?.PromptId == promptId && ShowsSidi(game), "Cold restore keeps the exact original ending response and paid restriction.");
        VerifyOriginalSlash(game, slashUse.ResolutionId, ending.FrameId);
        Answer(game, choice => choice.Cards.SequenceEqual([dodge]));

        Reach(game, prompt => IsActorPlay(prompt) || IsSidiOffer(prompt));
        if (IsSidiOffer(P(game)!))
        {
            Skip(game);
            Reach(game, IsActorPlay);
        }
        var consumed = Facts<ZhangShiPingHongjiConsumedEvent>(game).Single();
        var scheduled = Facts<ProgramPhaseScheduledEvent>(game).Single(fact => fact is
            { SkillId: Hongji, OwnerSeat: Issuer, Phase: TurnPhase.Play, Started: true });
        var phases = ActorPlayPhases(game, turn);
        Require(game.State.TurnNumber == turn && phases is [var first, var extra] && first == original && extra.Token > first.Token &&
            consumed.PromiseFrameId == promise.FrameId && scheduled.FrameId == consumed.FrameId &&
            Facts<ZhangShiPingHongjiReturnedEvent>(game).Length == 0 &&
            Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == slashUse.ResolutionId) == 1 &&
            game.CardMovements.Count(move => move.CardId == dodge && move.From == CardLocation.Hand(Actor) &&
                move.To == CardLocation.Processing && move.Reason == CardMoveReasons.Respond) == 1 &&
            Facts<ProgramPhaseColorRestrictionGrantedEvent>(game).Length == 1 && HandHasSlash(game, redSlash),
            "The original ending Slash has finished once, with the red Slash still in hand in the promised extra Play of the same turn.");
        var actions = game.GetLegalActions(Actor).Where(action => action.CardId == redSlash).ToArray();
        Require(CanSlashCaoZhen(game, redSlash) && !ShowsSidi(game),
            "The original paid Sidi must stop restricting the same physical red Slash when Hongji starts a distinct Play phase in the same turn. " +
            $"Active Sidi {ShowsSidi(game)}. Red Slash actions [{string.Join(", ", actions.Select(action => $"{action.Kind}/{action.PlayedCardKind}→{string.Join('/', action.TargetSeats)}"))}].");

        var withSlash = Cold(game, content);
        var allowedSlash = withSlash.GetLegalActions(Actor).Single(action => IsCaoZhenSlash(action, redSlash));
        Accept(withSlash, new PlayCardCommand(Actor, redSlash, allowedSlash.TargetSeats, withSlash.Revision, P(withSlash)!.PromptId, allowedSlash.PlayedCardKind));
        Reach(withSlash, prompt => prompt is { PlayerSeat: Owner, Kind: DecisionKind.RespondDodge });
        var extraSlash = Facts<CardUseDeclaredEvent>(withSlash).Single(fact => fact.SourceSeat == Actor && fact.CardId == redSlash);
        Answer(withSlash, choice => choice.Cards.Count == 1);
        Reach(withSlash, IsActorPlay);
        Require(Facts<CardUseFinishedEvent>(withSlash).Count(fact => fact.ResolutionId == extraSlash.ResolutionId) == 1 &&
            withSlash.CardMovements.Count(move => move.CardId == redSlash && move.From == CardLocation.Hand(Actor) && move.To == CardLocation.Processing) == 1,
            "The same red Slash now pays for one native use in the new Play after a cold restore.");

        EndPlay(game);
        Reach(game, prompt => game.State.TurnNumber > turn || prompt is { PlayerSeat: Actor, Kind: DecisionKind.RespondDodge });
        Require(game.State.TurnNumber > turn &&
            Facts<ProgramBindingStartedEvent>(game).Count(fact => fact is { SkillId: Sidi, BindingId: SidiEnding }) == 1 &&
            Facts<CardUseDeclaredEvent>(game).Count(fact => fact is { SourceSeat: Owner, CardKind: CardKind.Slash }) == 1 &&
            Facts<ZhangShiPingHongjiReturnedEvent>(game).Single() == new ZhangShiPingHongjiReturnedEvent(promise.FrameId, consumed.FrameId, turn, Actor, TurnPhase.Play) &&
            Facts<ActualDiscardRecoveryPhaseRestoredEvent>(game).Count(fact => fact.ProducerFrameId == consumed.FrameId && fact.Phase == original) == 1,
            "Ending the extra phase returns the original phase once without re-settling its Sidi Slash.");
    }

    private static bool IsActorPlay(PendingDecision prompt) => prompt is { PlayerSeat: Actor, Kind: DecisionKind.PlayCard };
    private static bool IsSidiOffer(PendingDecision prompt) => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Sidi } &&
        prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");
    private static bool IsHongjiOffer(PendingDecision prompt) => prompt is { PlayerSeat: Issuer, SkillPrompt.SkillId: Hongji } &&
        prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");
    private static bool CanSlashCaoZhen(GameEngine game, int slash) => game.GetLegalActions(Actor).Any(action => IsCaoZhenSlash(action, slash));
    private static bool IsCaoZhenSlash(LegalAction action, int slash) => action.Kind == LegalActionKind.Slash &&
        action.CardId == slash && action.ConversionSource is null && action.TargetSeats.SequenceEqual([Owner]);
    private static bool HandHasSlash(GameEngine game, int slash) => game.CreateSnapshot(Actor).Players[Actor].Hand.Any(card => card.Id == slash);
    private static bool ShowsSidi(GameEngine game) => game.CreateSnapshot(Actor).Players[Actor].ActiveEffects?.Any(effect =>
        effect is { SkillId: Sidi, SourceSeat: Owner, Expiry: ActivePlayerEffectExpiry.PlayPhaseEnd }) == true;
    private static ActualDiscardRecoveryPhaseKey[] ActorPlayPhases(GameEngine game, int turn) =>
        Facts<ActualDiscardRecoveryPhaseStartedEvent>(game).Select(fact => fact.Phase).Where(phase =>
            phase is { ActorSeat: Actor, ActualTurnOwnerSeat: Actor, Kind: ActualDiscardRecoveryPhaseKind.Play } && phase.TurnNumber == turn).ToArray();
    private static T[] Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();

    private static void VerifyOriginalSlash(GameEngine game, long useId, long programId)
    {
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == useId);
        Require(use is { SourceSeat: Owner, CardId: 0, CardKind: CardKind.Slash,
                Action: { Type: CardActionType.Use, PhysicalCards.Count: 0 } action } && use.TargetSeats.SequenceEqual([Actor]) &&
            action.ConversionChain is [{ SkillId: Sidi, BindingId: SidiEnding, OwnerSeat: Owner }] &&
            game.ResolutionStack.OfType<ProgramSkillFrame>().Any(frame => frame.Id == programId && frame.OwnerSeat == Owner) &&
            Facts<TargetsConfirmedEvent>(game).Single(fact => fact.ResolutionId == useId).TargetSeats.SequenceEqual([Actor]),
            "The paid original Play ending owns one native virtual Slash targeting the restricted player.");
    }

    private static void EndPlay(GameEngine game)
    {
        var prompt = P(game)!;
        Accept(game, new EndPlayPhaseCommand(prompt.PlayerSeat, game.Revision, prompt.PromptId));
    }

    private static void ReachActorHongjiOffer(GameEngine game)
    {
        for (var step = 0; step < 12; step++)
        {
            Reach(game, prompt => prompt.Kind == DecisionKind.PlayCard || IsSidiOffer(prompt) || IsHongjiOffer(prompt));
            var prompt = P(game)!;
            if (game.State.CurrentSeat == Actor && IsHongjiOffer(prompt))
            {
                var players = game.CreateSnapshot(Issuer).Players;
                Require(players[Actor].HandCount == players.Where(player => player.IsAlive).Max(player => player.HandCount) &&
                    Facts<ZhangShiPingHongjiGrantedEvent>(game).Length == 0, HongjiPosition(game, prompt));
                return;
            }
            if (game.State.CurrentSeat == Actor)
                throw new InvalidOperationException(HongjiPosition(game, prompt));
            if (prompt.Kind == DecisionKind.PlayCard)
                EndPlay(game);
            else
                Skip(game);
        }
        throw new InvalidOperationException("The designated player never reached their actual Hongji preparation offer.");
    }

    private static string HongjiPosition(GameEngine game, PendingDecision prompt)
    {
        var players = game.CreateSnapshot(Issuer).Players.Select(player =>
            $"seat {player.Seat} {player.GeneralId} has {player.HandCount} cards and HP {player.Hp}/{player.MaxHp}");
        var promises = Facts<ZhangShiPingHongjiGrantedEvent>(game).Length;
        return $"The target turn must offer Hongji at the maximum hand count before Play. Turn {game.State.TurnNumber}, " +
            $"actor {game.State.CurrentSeat}, prompt {prompt.Kind}/{prompt.SkillPrompt?.SkillId} at seat {prompt.PlayerSeat}, " +
            $"{promises} prior promises. {string.Join(", ", players)}.";
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold restore preserves the paid physical cost, original native Slash and all player views.");
        return restored;
    }

    private static GameEngine Start(ContentRegistry content)
    {
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 47, PlayerCount = 4, ModeId = Mode,
            HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, content);
        Accept(game, new StartGameCommand());
        Reach(game, prompt => prompt.Kind is DecisionKind.SelectGeneral or DecisionKind.PlayCard || IsHongjiOffer(prompt));
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, prompt => prompt.Kind is DecisionKind.SelectGeneral or DecisionKind.PlayCard || IsHongjiOffer(prompt));
        }
        if (IsHongjiOffer(P(game)!))
        {
            Skip(game);
            Reach(game, prompt => prompt.Kind == DecisionKind.PlayCard);
        }
        Require(P(game) is { PlayerSeat: Owner, Kind: DecisionKind.PlayCard }, "Cao Zhen takes the first ordinary Play phase.");
        return game;
    }

    private sealed class Fixture(IReadOnlyList<ContentDeckPhysicalCard> stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-classic-sidi-actual-play", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, CaoZhen, ZhangShiPing);
            foreach (var peer in Generals.Skip(2))
                builder.AddGeneral(new(peer, "同桌", "supporter", "standard:none", "wei", 4));
            builder.AddDeck(new(Deck, "固定司敌实体牌", 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "司敌实际出牌阶段期限", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
