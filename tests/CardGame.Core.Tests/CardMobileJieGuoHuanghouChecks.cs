using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardMobileJieGuoHuanghouChecks
{
    private const string General = "card:mobile-jie-guo-huang-hou", Skill = "card:mobile-jie-jiaozhao";
    private const string Binding = "reveal-and-declare";
    private const string Danxin = "card:mobile-jie-danxin";
    private const string Mode = "identity:classic-card-mobile-jie-guo-huang-hou", Deck = "fixture:mobile-jie-jiaozhao-deck";
    private const int Owner = 0, FirstHolder = 1, Target = 2, SecondHolder = 3;
    private static readonly string[] Generals =
        [General, "fixture:mobile-jie-jiaozhao-first", "fixture:mobile-jie-jiaozhao-target", "fixture:mobile-jie-jiaozhao-second"];

    public static void RevealDeclareAndUseRetainOriginalHandEntity()
    {
        var standard = StandardContentRegistry.CreateWithClassicGenerals();
        Require(standard.Generals[General] is { BaseHp: 3, FactionId: "wei" } mobile &&
            mobile.SkillIds.SequenceEqual([Skill, Danxin]) &&
            standard.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(General) &&
            standard.Generals["boundary:guo-huang-hou"].SkillIds.Contains("boundary:jiaozhao-round-current"),
            "The classic roster carries both mobile and OL editions with their own skill bindings.");
        var (game, registry) = Start();
        var available = Activation(game);
        Require(available.SelectableTargetSeats.SequenceEqual([Owner, FirstHolder, SecondHolder]),
            "Jiaozhao offers the owner's own hand and the other living hands at distance one.");

        var firstCard = OpenSlotPrompt(game, FirstHolder);
        game = Cold(game, registry);
        RevealFirstSlot(game, FirstHolder, firstCard);
        game = Cold(game, registry);
        DeclareDuel(game);
        Require(Activation(game).SelectableTargetSeats.SequenceEqual([Owner, SecondHolder]),
            "The same holder cannot be declared again in this Play phase.");
        var play = P(game)!;
        var duplicate = game.Submit(new UseProgramSkillCommand(Owner, Skill, Binding, [], [FirstHolder], game.Revision, play.PromptId));
        Require(!duplicate.Accepted && P(game)?.PromptId == play.PromptId, "Submitting a duplicate holder leaves the original Play prompt.");

        var secondCard = OpenSlotPrompt(game, SecondHolder);
        RevealFirstSlot(game, SecondHolder, secondCard);
        DeclareDuel(game);
        ReachNextPlay(game, FirstHolder);

        var offered = ConvertedDuels(game, FirstHolder, firstCard);
        Require(offered.Length > 0 && offered.All(action => !action.TargetSeats.Contains(FirstHolder)),
            "Only the holder can pay the declared entity and Duel cannot target that holder.");
        var selected = offered.Single(action => action.TargetSeats.SequenceEqual([Target]));
        var declaration = Facts<MobileJiaozhaoDeclaredEvent>(game).Single(fact => fact.HolderSeat == FirstHolder);
        Require(declaration is { DeclaredKind: CardKind.Duel, HandEntry: > 0 } && declaration.CardId == firstCard &&
            selected.ConversionSource is { SkillId: Skill, BindingId: "declared-Duel", OwnerSeat: Owner } source &&
            source.SkillInstanceId == declaration.Issuer.SkillInstanceId,
            "The use option retains the exact holder's Hand entry and declaration source.");
        Accept(game, new PlayCardCommand(FirstHolder, firstCard, selected.TargetSeats, game.Revision, P(game)!.PromptId,
            selected.PlayedCardKind) { ConversionSource = selected.ConversionSource });
        Reach(game, prompt => FirstHolderPlay(prompt) || prompt.SkillPrompt?.SkillId == Danxin);
        if (P(game)?.SkillPrompt?.SkillId == Danxin)
        {
            Answer(game, choice => choice.Targets.Count == 0);
            Reach(game, FirstHolderPlay);
        }
        var accepted = Facts<CardActionAcceptedEvent>(game).Single(fact => fact.Action.ActorSeat == FirstHolder &&
            fact.Action.Type == CardActionType.Use && fact.Action.PhysicalCards.Any(cost => cost.CardId == firstCard)).Action;
        Require(accepted is { EffectiveKind: CardKind.Duel, PhysicalCards: [{ From: var from, CardKind: CardKind.Dodge }] } &&
            from == CardLocation.Hand(FirstHolder) && accepted.ConversionChain.SequenceEqual([selected.ConversionSource!]) &&
            Facts<DamageAppliedEvent>(game).Any(fact => fact.SourceSeat == FirstHolder && fact.TargetSeat == Target),
            "The native Duel pays the original physical Dodge from the holder's hand and damages its legal target.");
        ReachNextPlay(game, Target);
        ReachNextPlay(game, SecondHolder);
        var later = ConvertedDuels(game, SecondHolder, secondCard);
        Require(later.Length > 0 && later.All(action => !action.TargetSeats.Contains(Target) &&
            !action.TargetSeats.Contains(SecondHolder)), "A different holder's Jiaozhao excludes targets already used this round.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    public static void DanxinDrawAndForeignDrawTwoReturnToOriginalDuel()
    {
        var (game, registry) = Start();
        var firstCard = OpenSlotPrompt(game, FirstHolder);
        RevealFirstSlot(game, FirstHolder, firstCard);
        DeclareDuel(game);
        var secondCard = OpenSlotPrompt(game, SecondHolder);
        RevealFirstSlot(game, SecondHolder, secondCard);
        DeclareDuel(game);
        ReachNextPlay(game, FirstHolder);

        var before = game.CreateSnapshot(Owner);
        var secondHandBefore = before.Players[SecondHolder].HandCount;
        var ownerDrawsBefore = Facts<CardsDrawnEvent>(game).Count(fact => fact.PlayerSeat == Owner);
        var selected = ConvertedDuels(game, FirstHolder, firstCard).Single(action => action.TargetSeats.SequenceEqual([Owner]));
        Accept(game, new PlayCardCommand(FirstHolder, firstCard, selected.TargetSeats, game.Revision, P(game)!.PromptId,
            selected.PlayedCardKind) { ConversionSource = selected.ConversionSource });
        Reach(game, prompt => prompt is { Kind: DecisionKind.ProgramTrigger, PlayerSeat: Owner, SkillPrompt.SkillId: Danxin });

        var duel = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.CardId == firstCard);
        var offer = game.ResolutionStack.OfType<MobileDanxinOfferFrame>().Single();
        var during = game.CreateSnapshot(Owner);
        Require(offer.CompletedBinding.TriggerId == "after-receiving-damage" && during.CurrentSeat == FirstHolder &&
            during.Players[Owner].Hp == before.Players[Owner].Hp - 1 &&
            during.Players[Owner].HandCount == before.Players[Owner].HandCount + 1 &&
            Facts<CardsDrawnEvent>(game).Count(fact => fact.PlayerSeat == Owner) == ownerDrawsBefore + 1 &&
            !Facts<CardUseFinishedEvent>(game).Any(fact => fact.ResolutionId == duel.Id),
            "Receiving Duel damage draws the mandatory card before the optional nested offer and the original use is still live.");
        Require(P(game)!.Choices.Count == 2 && P(game)!.Choices.All(choice => choice.Cards.Count == 0),
            "The only live Jiaozhao Hand entity supports one foreign DrawTwo option and a decline.");

        game = Cold(game, registry);
        Answer(game, choice => choice.Targets.SequenceEqual([SecondHolder]));
        Reach(game, FirstHolderPlay);

        var result = game.CreateSnapshot(Owner);
        var converted = Facts<ProgramViewAsConvertedEvent>(game).Single(fact => fact.SkillId == Danxin);
        var accepted = Facts<CardActionAcceptedEvent>(game).Single(fact => fact.Action.ActorSeat == SecondHolder &&
            fact.Action.Type == CardActionType.Use && fact.Action.PhysicalCards.Any(card => card.CardId == secondCard)).Action;
        Require(converted is { BindingId: "after-receiving-damage", OutputKind: CardKind.DrawTwo, IsUse: true } &&
            converted.PhysicalCardIds.SequenceEqual([secondCard]) && converted.TargetSeats.SequenceEqual([SecondHolder]) &&
            accepted.PhysicalCards is [{ From: var from }] && from == CardLocation.Hand(SecondHolder) &&
            accepted.ParentActionId == duel.Action!.ActionId &&
            accepted.ConversionChain is [{ SkillId: Danxin, OwnerSeat: Owner }] &&
            result.Players[SecondHolder].HandCount == secondHandBefore + 1,
            "The different holder spends exactly their revealed Hand entity and draws two through a child of the original Duel.");
        var completed = Facts<CardUseFinishedEvent>(game).Where(fact => fact.ResolutionId == duel.Id ||
            fact.ResolutionId == converted.FrameId).ToArray();
        Require(completed.Select(fact => fact.ResolutionId).SequenceEqual([converted.FrameId, duel.Id]) &&
            result.CurrentSeat == FirstHolder && result.TurnNumber == before.TurnNumber && result.Phase == TurnPhase.Play &&
            Facts<CardsDrawnEvent>(game).Count(fact => fact.PlayerSeat == Owner) == ownerDrawsBefore + 2,
            "The native child finishes before the Duel resumes, the Jiaozhao use draws once, and the original Play phase continues.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static int OpenSlotPrompt(GameEngine game, int holder)
    {
        var hand = game.CreateSnapshot(holder).Players[holder].Hand;
        Accept(game, new UseProgramSkillCommand(Owner, Skill, Binding, [], [holder], game.Revision, P(game)!.PromptId));
        Require(P(game) is { Kind: DecisionKind.ProgramTrigger, IsPrivate: true, SkillPrompt.SkillId: Skill } prompt &&
            prompt.Choices.Count == hand.Count && prompt.Choices.All(choice => choice.Cards.Count == 0) &&
            game.CreateSnapshot(holder).PendingDecision is null, "Foreign Hand positions are private and expose no physical IDs.");
        return hand[0].Id;
    }

    private static void RevealFirstSlot(GameEngine game, int holder, int cardId)
    {
        var moveCount = game.CardMovements.Count;
        Answer(game, choice => choice.Parameters.GetValueOrDefault("slot") == "0");
        Require(P(game) is { Kind: DecisionKind.ProgramTrigger, IsPrivate: false, SkillPrompt.SkillId: Skill } prompt &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("kind") == nameof(CardKind.Duel)) &&
            prompt.Choices.All(choice => choice.Parameters.GetValueOrDefault("kind") is not ("Lightning" or "Crossbow")) &&
            Facts<CardsRevealedEvent>(game).Last().Cards.Select(card => card.Id).SequenceEqual([cardId]) &&
            game.CardMovements.Count == moveCount && game.CreateSnapshot(holder).Players[holder].Hand.Any(card => card.Id == cardId),
            "The chosen original Hand entity is publicly shown without moving before the Basic or ordinary-trick name choice.");
    }

    private static void DeclareDuel(GameEngine game)
    {
        Answer(game, choice => choice.Parameters.GetValueOrDefault("kind") == nameof(CardKind.Duel));
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner });
    }

    private static void ReachNextPlay(GameEngine game, int next)
    {
        var play = P(game)!;
        Accept(game, new EndPlayPhaseCommand(play.PlayerSeat, game.Revision, play.PromptId));
        Reach(game, prompt => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == next);
    }

    private static LegalAction Activation(GameEngine game) => game.GetLegalActions(Owner).Single(action =>
        action.ProgramSkillId == Skill && action.ProgramActivationId == Binding);
    private static bool FirstHolderPlay(PendingDecision prompt) => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: FirstHolder };
    private static LegalAction[] ConvertedDuels(GameEngine game, int holder, int cardId) => game.GetLegalActions(holder)
        .Where(action => action.CardId == cardId && action.Kind == LegalActionKind.Duel && action.ConversionSource?.SkillId == Skill).ToArray();
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(record => record.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, restored);
        return restored;
    }

    private static void AssertSame(GameEngine game, GameEngine replay) => Require(
        game.CardMovements.SequenceEqual(replay.CardMovements) &&
        Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(replay.CreateSnapshot(seat))),
        "Checkpoint restore and command replay preserve all four player views and exact movements.");

    private static (GameEngine Game, ContentRegistry Registry) Start()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = Owner,
            HumanSeats = [Owner, FirstHolder, Target, SecondHolder], HumanRole = Role.Lord, ModeId = Mode,
            UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, _ => true);
        }
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner });
        return (game, registry);
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-mobile-jie-jiaozhao", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, General);
            foreach (var id in Generals.Skip(1))
                builder.AddGeneral(new(id, id, "", "standard:none", "qun", 4));
            var stock = Enumerable.Range(0, 40)
                .Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, index % 13 + 1)).ToArray();
            builder.AddDeck(new(Deck, "矫诏回归牌堆", 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "矫诏回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
