using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class SpringAutumnShiZhangYanFeijingChecks
{
    private const string SpringAutumnHero = "card:spring-autumn-shi-zhang-yan";
    private const string SpringAutumnFeijing = "card:spring-autumn-shi-feijing";
    private const string MobileHero = "mobile:shi-zhang-yan";
    private const string MobileFeijing = "mobile:shi-feijing";
    private const string FirstHero = "fixture:feijing-first";
    private const string SecondHero = "fixture:feijing-second";
    private const string TargetHero = "fixture:feijing-original-target";
    private const string Watch = "fixture:feijing-discard-observer";
    private const string Deck = "fixture:feijing-two-actor-deck";
    private const string Mode = "identity:feijing-two-actor";
    private const string DiscardReason = "skill.mobile-shi-zhang-yan.feijing.discard";
    private const string WatchDrawReason = "skill-program." + Watch + ".Draw";
    private const int Owner = 0;
    private const int First = 1;
    private const int Second = 2;
    private const int OriginalTarget = 3;

    internal static void FirstDiscardAndChildPrecedeSecondPrivateSelectionCold()
    {
        var (game, content) = Start(SpringAutumnHero, SpringAutumnFeijing);
        var firstCard = Seat(game, First).Hand.Single().Id;
        var secondOriginalCard = Seat(game, Second).Hand.Single().Id;
        var path = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == SpringAutumnFeijing);
        RequirePrivatePick(game, First, SpringAutumnFeijing, [firstCard]);
        Answer(game, choice => Branch(choice) == "commit" && choice.Cards.SequenceEqual([firstCard]));

        Reach(game, prompt => prompt.PlayerSeat == First && prompt.SkillPrompt?.SkillId == Watch);
        var firstPayment = Payments(game).Single();
        var child = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Batch.Id == firstPayment.BatchId);
        Require(firstPayment is { CardId: var paid, From: var source, To: var destination } && paid == firstCard &&
            source == CardLocation.Hand(First) && destination == CardLocation.DiscardPile &&
            child.Batch.ParentFrameId == path.Id && child.Batch.Movements.SequenceEqual([firstPayment]) &&
            Seat(game, First).Hand.Count == 0 && Seat(game, Second).Hand.Single().Id == secondOriginalCard &&
            game.CreateSnapshot(Second).PendingDecision is not { SkillPrompt.SkillId: SpringAutumnFeijing } && NoPathReveal(game, path.Id),
            "The first physical discard opens its own movement child before the second actor gets a choice, with no combined hand reveal.");

        game = Cold(game, content);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("program-action") == "select-target" && choice.Targets.SequenceEqual([Second]));
        Reach(game, prompt => IsPathPick(prompt, Second, SpringAutumnFeijing));
        var childDraw = game.CardMovements.Single(move => move.Reason.Value == WatchDrawReason);
        Require(childDraw is { From: var drawSource, To: var drawDestination } && drawSource == CardLocation.DrawPile &&
            drawDestination == CardLocation.Hand(Second) && childDraw.Sequence > firstPayment.Sequence &&
            Payments(game).SequenceEqual([firstPayment]) &&
            Facts<ProgramBindingResolvedEvent>(game).Any(item => item.SkillId == Watch && item.Completed) && NoPathReveal(game, path.Id),
            "The first actor's movement child completes its real draw before Feijing examines the second actor's current hand.");
        RequirePrivatePick(game, Second, SpringAutumnFeijing, [secondOriginalCard, childDraw.CardId]);

        game = Cold(game, content);
        Answer(game, choice => Branch(choice) == "commit" && choice.Cards.SequenceEqual([childDraw.CardId]));
        Reach(game, prompt => IsColorChoice(prompt, SpringAutumnFeijing));
        var payments = Payments(game).ToArray();
        Require(payments is [var first, var second] && first == firstPayment && second.CardId == childDraw.CardId &&
            second.From == CardLocation.Hand(Second) && second.To == CardLocation.DiscardPile &&
            second.Sequence > childDraw.Sequence && second.BatchId != first.BatchId &&
            Seat(game, Second).Hand.Single().Id == secondOriginalCard && NoPathReveal(game, path.Id),
            "The new draw is a real second payment, in its own batch, and the undiscarded hand card stays private.");

        game = Cold(game, content);
        Answer(game, choice => Branch(choice) == "color" && Token(choice) == "black");
        Settle(game);
        Require(Facts<ShiZyTargetAddedEvent>(game).Where(item => item.FrameId == path.Id)
                .Select(item => (item.Target, item.CardId, item.Sequence)).SequenceEqual(
                    [(First, firstCard, (long)firstPayment.Sequence), (Second, childDraw.CardId, (long)payments[1].Sequence)]) &&
            Facts<ShiZyPreventedEvent>(game).Select(item => item.Target).SequenceEqual([First, Second]) &&
            !Facts<ShiZyDuelIssuedEvent>(game).Any() && NoPathReveal(game, path.Id),
            "The shared Slash and Xiaoge consume both exact path-payment receipts without a unique-target Duel.");
        _ = Cold(game, content);
    }

    internal static void MobileControlRevealsBothCommitmentsBeforeAnyDiscard()
    {
        var (game, content) = Start(MobileHero, MobileFeijing);
        var firstCard = Seat(game, First).Hand.Single().Id;
        var secondCard = Seat(game, Second).Hand.Single().Id;
        var path = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == MobileFeijing);

        Answer(game, choice => Branch(choice) == "commit" && choice.Cards.SequenceEqual([firstCard]));
        Reach(game, prompt => IsPathPick(prompt, Second, MobileFeijing));
        Require(!Payments(game).Any() && NoPathReveal(game, path.Id) && Seat(game, First).Hand.Single().Id == firstCard,
            "Mobile Feijing keeps the first chosen card in hand while it privately requests the second commitment.");
        RequirePrivatePick(game, Second, MobileFeijing, [secondCard]);

        game = Cold(game, content);
        Answer(game, choice => Branch(choice) == "commit" && choice.Cards.SequenceEqual([secondCard]));
        Reach(game, prompt => prompt.PlayerSeat == First && prompt.SkillPrompt?.SkillId == Watch);
        var combined = game.Events.Single(entry => entry.Payload is ProgramCardsRevealedEvent reveal && reveal.FrameId == path.Id);
        var firstDiscard = game.Events.Single(entry => entry.Payload is CardMovedEvent move && move.CardId == firstCard && move.Reason.Value == DiscardReason);
        Require(combined.Payload is ProgramCardsRevealedEvent publicCards && publicCards.Cards.Select(card => card.Id).SequenceEqual([firstCard, secondCard]) &&
            combined.Sequence < firstDiscard.Sequence && Payments(game).Single().CardId == firstCard && Seat(game, Second).Hand.Single().Id == secondCard,
            "The mobile edition announces both choices together, pays only the first discard and pauses in its movement child.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("program-action") == "select-target" && choice.Targets.SequenceEqual([Second]));
        Reach(game, prompt => IsColorChoice(prompt, MobileFeijing));
        var childDraw = game.CardMovements.Single(move => move.Reason.Value == WatchDrawReason);
        Require(Payments(game).Select(move => move.CardId).SequenceEqual([firstCard, secondCard]) &&
            Seat(game, Second).Hand.Single().Id == childDraw.CardId,
            "The mobile edition still pays the second preselected card after the first discard child changes that hand.");
        Answer(game, choice => Branch(choice) == "color" && Token(choice) == "black");
        Settle(game);
        _ = Cold(game, content);
    }

    private static (GameEngine Game, ContentRegistry Content) Start(string hero, string feijing)
    {
        var generals = new[] { hero, FirstHero, SecondHero, TargetHero };
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture(generals));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 47, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [Owner, First, Second, OriginalTarget],
            HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            ConfirmOpeningHand = false, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        Reach(game, IsSetupOrPlay);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } setup)
        {
            Accept(game, new SelectGeneralCommand(setup.PlayerSeat, generals[setup.PlayerSeat], game.Revision, setup.PromptId));
            Reach(game, IsSetupOrPlay);
        }

        Require(game.CreateSnapshot(Owner).TableOrder?.SequenceEqual([Owner, First, Second, OriginalTarget]) == true &&
            game.GetCombatDistance(Owner, OriginalTarget) == 1,
            "The last seat is a legal adjacent Slash target, and the forward path visits both intermediate seats.");
        var slash = game.GetHumanLegalActions().First(action => action.Kind == LegalActionKind.Slash &&
            action.TargetSeats.SequenceEqual([OriginalTarget]));
        Accept(game, new PlayCardCommand(Owner, slash.CardId!.Value, slash.TargetSeats, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == feijing && prompt.Choices.Any(choice =>
            choice.Parameters.GetValueOrDefault("program-action") == "activate"));
        Activate(game);
        Answer(game, choice => Branch(choice) == "path" && Token(choice) == "1");
        Reach(game, prompt => IsPathPick(prompt, First, feijing));
        Require(Facts<ShiZyPathSeatEvent>(game).Select(item => item.Seat).SequenceEqual([First, Second]),
            "The original user and target are excluded from the selected forward path.");
        return (game, content);
    }

    private static bool IsSetupOrPlay(PendingDecision prompt) =>
        prompt.Kind == DecisionKind.SelectGeneral || prompt is { PlayerSeat: Owner, Kind: DecisionKind.PlayCard };

    private static bool IsPathPick(PendingDecision prompt, int seat, string feijing) =>
        prompt.PlayerSeat == seat && prompt.IsPrivate && prompt.SkillPrompt?.SkillId == feijing &&
        prompt.Choices.Any(choice => Branch(choice) == "commit");

    private static bool IsColorChoice(PendingDecision prompt, string feijing) =>
        prompt.PlayerSeat == Owner && prompt.SkillPrompt?.SkillId == feijing && prompt.Choices.Any(choice => Branch(choice) == "color");

    private static void RequirePrivatePick(GameEngine game, int seat, string feijing, int[] cards)
    {
        var own = game.CreateSnapshot(seat).PendingDecision!;
        Require(IsPathPick(own, seat, feijing) && own.ValidCardIds.ToHashSet().SetEquals(cards) &&
            Enumerable.Range(0, game.PlayerCount).Where(viewer => viewer != seat).All(viewer =>
                game.CreateSnapshot(viewer).PendingDecision is null && game.CreateSnapshot(viewer).Players[seat].Hand.Count == 0),
            "Only the path participant sees their actual hand candidates.");
    }

    private static bool NoPathReveal(GameEngine game, long frameId) =>
        !Facts<ProgramCardsRevealedEvent>(game).Any(item => item.FrameId == frameId) &&
        !Facts<ShiZyHandRevealedEvent>(game).Any(item => item.FrameId == frameId) &&
        Enumerable.Range(0, game.PlayerCount).All(viewer => game.CreateSnapshot(viewer).PublicRevealedCards.Count == 0);

    private static PlayerSnapshot Seat(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static IEnumerable<CardMovementRecord> Payments(GameEngine game) =>
        game.CardMovements.Where(move => move.Reason.Value == DiscardReason);
    private static string? Branch(PromptChoice choice) => choice.Parameters.GetValueOrDefault("branch");
    private static string? Token(PromptChoice choice) => choice.Parameters.GetValueOrDefault("token");
    private static IEnumerable<T> Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(item => item.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(game.CardMovements.SequenceEqual(restored.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(restored.CreateSnapshot(seat))),
            "Cold replay keeps each private prompt and the native payment and child movement ledger.");
        return restored;
    }

    private sealed class Fixture(string[] generals) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-feijing-two-actor", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            if (generals[Owner] == SpringAutumnHero)
                CharacterFixtureContent.Register(builder, SpringAutumnHero, MobileHero);
            else
                CharacterFixtureContent.Register(builder, MobileHero);

            var rules = $$"""
                {"skills":[{"id":"{{Watch}}","revision":1,"triggers":[{"id":"draw-after-discard","window":"cardsMoved",
                  "subject":"owner","sourceZones":["hand"],"movementOccurrence":"perBatch",
                  "movementReasons":["{{DiscardReason}}"],"optional":false,"isSkillInvocation":false,"effects":[
                    {"op":"selectTarget","target":"owner","targetKind":"otherLiving"},
                    {"op":"draw","target":"selectedTarget","amount":1}]}]}]}
                """;
            var presentation = JsonSerializer.Serialize(new
            {
                schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                skills = new Dictionary<string, object> { [Watch] = new { name = "飞径弃牌观察", description = "弃牌后令一名角色摸一张牌。" } }
            });
            var catalog = SkillProgramCatalog.LoadCurrent(rules, presentation);
            builder.AddSkill(new(Watch, catalog.Presentations[Watch].Name, catalog.Presentations[Watch].Description)
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            builder.AddGeneral(new(FirstHero, "路径首位", "supporter", Watch, "qun", 4));
            builder.AddGeneral(new(SecondHero, "路径次位", "supporter", "standard:none", "qun", 4));
            builder.AddGeneral(new(TargetHero, "原始目标", "supporter", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "飞径回归牌堆", 1, 0, [])
            {
                PhysicalCards = Enumerable.Range(1, 12).Select(rank => new ContentDeckPhysicalCard("standard:slash", Suit.Spade, rank)).ToArray()
            });
            builder.AddMode(new(Mode, "飞径双路径角色", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 }, Deck,
                GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }
}
