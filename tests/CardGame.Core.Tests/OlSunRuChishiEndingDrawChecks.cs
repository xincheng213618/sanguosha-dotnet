using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlSunRuChishiEndingDrawChecks
{
    private const string SunRu = "ol:sun-ru", Chishi = "ol:chishi", Zenrun = "ol:zenrun";
    private const string Driver = "fixture:chishi-ending-discard";
    private const string Mode = "identity:chishi-ending-draw", Deck = "fixture:chishi-ending-draw-deck";
    private const string Discard = "skill-program.fixture:chishi-ending-discard.SelectAndMoveOwnedCard";
    private const string Draw = "skill-program.sun-ru.ol.chishi.draw";
    private const string Take = "skill-program.sun-hong.zenrun.obtain";
    private const string Compensation = "skill-program.sun-hong.zenrun.compensation";
    private const int Owner = 0, Actor = 1, Donor = 2;
    private static readonly string[] Generals = [SunRu, "fixture:chishi-ending-actor", "fixture:chishi-donor", "fixture:chishi-peer"];

    internal static void ForeignEndingLastHandLossUsesOriginalDrawTwoOnceCold()
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 17, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        EndPlay(game, Owner);
        Require(Next(game) is { PlayerSeat: Actor, Kind: DecisionKind.PlayCard }, "The Zenrun holder reaches his own actual Play after Sun Ru.");
        var turn = game.State.TurnNumber;
        var originalHand = Hand(game, Actor);
        var donorHand = Hand(game, Donor);
        Require(originalHand.Length == 2 && donorHand.Length == 2, "The two real hands have the fixed discard and replacement materials.");
        EndPlay(game, Actor);
        DiscardBoth(game, originalHand);

        var offer = Next(game);
        var firstDiscards = game.CardMovements.Where(move => move.Reason.Value == Discard).ToArray();
        var loss = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Batch.Id == firstDiscards[^1].BatchId);
        var ending = game.ResolutionStack.OfType<TurnEndingBoundaryFrame>().Single(frame => frame.OwnerSeat == Actor);
        Require(offer is { PlayerSeat: Owner, SkillPrompt.SkillId: Chishi } && ending.TurnNumber == turn &&
            firstDiscards.Select(move => move.CardId).SequenceEqual(originalHand) &&
            firstDiscards.All(move => move.From == CardLocation.Hand(Actor) && move.To == CardLocation.DiscardPile) &&
            loss.Batch.SunRuOlLastZoneLoss == new SunRuOlTurnToken(turn, Actor) && loss.Batch.Movements.SequenceEqual([firstDiscards[^1]]) &&
            loss.Batch.SourceCounts.Any(count => count.Location == CardLocation.Hand(Actor) && count.CountBefore == 1 && count.CountAfter == 0) &&
            Hand(game, Actor).Length == 0 && !Facts<SunRuOlChishiAppliedEvent>(game).Any(),
            "Sun Ru's optional Chishi belongs to the actual foreign Ending actor's last paid hand departure.");
        Activate(game);

        var next = Next(game);
        var issued = Facts<SunRuOlChishiAppliedEvent>(game).Single();
        var modifier = Facts<TurnRuleModifierGrantedEvent>(game).Single(fact => fact.Modifier.Source.SkillId == Chishi).Modifier;
        Require(issued.Source.OwnerSeat == Owner && issued.MovementWindowId == loss.Id && issued.Turn == new SunRuOlTurnToken(turn, Actor) &&
            modifier is { Query: SkillRuleQuery.HandLimit, Operation: SkillRuleOperation.Add, Amount: 2, AffectedSeat: Actor, TurnSeat: Actor } &&
            modifier.ParentFrameId == issued.FrameId && modifier.TurnNumber == turn,
            "The original Chishi once issues the +2 hand limit to the actual Ending actor.");
        Require(next is { PlayerSeat: Actor, SkillPrompt.SkillId: Zenrun } &&
            next.Choices.Any(choice => Choice(choice, "program-action", "activate")),
            $"The original Chishi Draw2 must offer Zenrun to the Ending actor. Next {next.PlayerSeat}/{next.Kind}/{next.SkillPrompt?.SkillId}, " +
            $"physical Chishi draws {game.CardMovements.Count(move => move.Reason.Value == Draw)}.");
        var request = game.ResolutionStack.OfType<NativeDrawAttemptFrame>().Single();
        var producer = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == issued.FrameId);
        Require(producer.OwnerSeat == Owner && producer.WindowContext?.ParentFrameId == loss.Id &&
            request.Context is { RecipientSeat: Actor, ActualTurnOwnerSeat: Actor, RequestedCount: 2, ActualPhase.Kind: ActualDiscardRecoveryPhaseKind.Ending } &&
            request.Context.ParentFrameId == producer.Id && request.Context.Reason.Value == Draw &&
            request.Return.Kind == NativeDrawAttemptReturnKind.ProgramOperation && Hand(game, Actor).Length == 0,
            "The original Sun Ru frame owns one unpaid native request for a different actual Ending actor.");

        var ordinary = Cold(game, content);
        Activate(game);
        Require(Next(game) is { PlayerSeat: Actor, SkillPrompt.SkillId: Zenrun }, "The original draw recipient chooses Zenrun's source.");
        Answer(game, choice => Choice(choice, "branch", "target") && choice.Targets.SequenceEqual([Donor]));
        for (var index = 0; index < donorHand.Length; index++)
            Answer(game, choice => Choice(choice, "branch", "pick") && Choice(choice, "source-zone", nameof(CardZoneKind.Hand)));
        Answer(game, choice => Choice(choice, "branch", "take"));
        var compensation = Next(game);
        var paid = game.ResolutionStack.OfType<NativeDrawAttemptFrame>().Single(frame => frame.Id == request.Id).Replacement;
        var paidFact = Facts<ZenrunPaidEvent>(game).Single();
        Require(compensation is { PlayerSeat: Donor, SkillPrompt.SkillId: Zenrun } &&
            paid is { SourceSeat: Donor } && paid.GainedIds.Order().SequenceEqual(donorHand.Order()) &&
            Hand(game, Actor).Order().SequenceEqual(donorHand.Order()) &&
            paidFact is { SourceSeat: Donor, Count: 2 } && paidFact.AttemptFrameId == request.Id &&
            !Facts<NativeDrawAttemptDecidedEvent>(game).Any(fact => fact.AttemptFrameId == request.Id),
            "The two original donor cards have been transferred exactly, while the same paid draw awaits the donor's compensation choice.");
        game = Cold(game, content);
        Require(Next(game).PromptId == compensation.PromptId && game.ResolutionStack.OfType<NativeDrawAttemptFrame>()
            .Single(frame => frame.Id == request.Id).Replacement?.GainedIds.Order().SequenceEqual(donorHand.Order()) == true,
            "Cold replay preserves the paid draw replacement and the donor's exact pending choice.");
        Answer(game, choice => Choice(choice, "branch", "draw"));
        VerifyEnding(game, donorHand, replaced: true);
        var taken = game.CardMovements.Where(move => move.Reason.Value == Take).ToArray();
        Require(taken.Select(move => move.CardId).Order().SequenceEqual(donorHand.Order()) &&
            taken.All(move => move.From == CardLocation.Hand(Donor) && move.To == CardLocation.Hand(Actor)) &&
            !game.CardMovements.Any(move => move.Reason.Value == Draw),
            "Zenrun replaces both pile cards through the original actor's two actual physical gains.");
        var compensated = game.CardMovements.Where(move => move.Reason.Value == Compensation).ToArray();
        var compensationRequest = Facts<ZenrunCompensationRequestedEvent>(game).Single();
        var compensationReturn = Facts<ZenrunCompensationReturnedEvent>(game).Single();
        Require(compensationRequest is { RecipientSeat: Donor, RequestedCount: 2 } && compensationRequest.FrameId == paidFact.FrameId &&
            compensationReturn is { ActualDrawCount: 2, ReplacementGainedCount: 0 } && compensationReturn.FrameId == paidFact.FrameId &&
            compensated.Length == 2 && compensated.Select(move => move.CardId).Distinct().Count() == 2 &&
            compensated.All(move => move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(Donor) &&
                move.Sequence > compensationReturn.SequenceBefore && move.Sequence <= compensationReturn.SequenceAfter) &&
            Facts<ZenrunCompensationEntityEvent>(game).Where(fact => fact.FrameId == paidFact.FrameId).OrderBy(fact => fact.Index)
                .Select(fact => fact.CardId).SequenceEqual(compensated.Select(move => move.CardId)),
            "The original Zenrun compensation draws exactly two physical pile cards for the donor before returning to Chishi.");

        Skip(ordinary);
        Next(ordinary);
        var drawn = ordinary.CardMovements.Where(move => move.Reason.Value == Draw).ToArray();
        Require(drawn.Length == 2 && drawn.All(move => move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(Actor)) &&
            !Facts<ZenrunPaidEvent>(ordinary).Any(), "Declining Zenrun performs the original physical Draw2 for the same Ending actor.");
        VerifyEnding(ordinary, drawn.Select(move => move.CardId).ToArray(), replaced: false);

        void VerifyEnding(GameEngine current, int[] returnedCards, bool replaced)
        {
            DiscardBoth(current, returnedCards);
            Require(Next(current) is { PlayerSeat: Donor, Kind: DecisionKind.PlayCard } &&
                Facts<NativeDrawAttemptDecidedEvent>(current).Count(fact => fact == new NativeDrawAttemptDecidedEvent(request.Id, producer.Id, Actor, 2, replaced)) == 1 &&
                Facts<SunRuOlChishiAppliedEvent>(current).SequenceEqual([issued]) &&
                Facts<TurnRuleModifierGrantedEvent>(current).Where(fact => fact.Modifier.Source.SkillId == Chishi)
                    .Select(fact => fact.Modifier).SequenceEqual([modifier]) &&
                Facts<ProgramBindingResolvedEvent>(current).Count(fact => fact.FrameId == producer.Id && fact.Completed) == 1 &&
                Facts<TurnEndedEvent>(current).Count(fact => fact.ActorSeat == Actor && fact.TurnNumber == turn) == 1 &&
                current.CardMovements.Where(move => move.Reason.Value == Discard).Skip(2).Select(move => move.CardId).SequenceEqual(returnedCards),
                "A second real hand exhaustion in the same Ending pays no repeat Chishi, then the exact original Ending completes once.");
        }
    }

    private static void DiscardBoth(GameEngine game, IReadOnlyList<int> cards)
    {
        foreach (var card in cards)
        {
            var prompt = Next(game);
            var selected = prompt.Choices.SingleOrDefault(choice =>
                Choice(choice, "program-action", "select-and-move-owned-card") &&
                Choice(choice, "source-zone", nameof(CardZoneKind.Hand)) && choice.Cards.SequenceEqual([card]));
            Require(prompt.PlayerSeat == Actor && selected is not null,
                $"The actual Ending asks its original actor to discard physical card {card}. " +
                $"Next {prompt.PlayerSeat}/{prompt.Kind}/{prompt.SkillPrompt?.SkillId}: {prompt.Prompt}. " +
                $"Choices [{string.Join(", ", prompt.Choices.Select(choice => $"{choice.Parameters.GetValueOrDefault("program-action")}={string.Join("/", choice.Cards)}"))}].");
            Accept(game, new AnswerPromptCommand(Actor, prompt.PromptId, selected!.Id, game.Revision));
        }
    }

    private static bool Choice(PromptChoice choice, string key, string value) => choice.Parameters.GetValueOrDefault(key) == value;
    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }
    private static int[] Hand(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat].Hand.Select(card => card.Id).ToArray();
    private static IEnumerable<T> Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>();

    private static void EndPlay(GameEngine game, int seat)
    {
        var play = Next(game);
        Require(play is { Kind: DecisionKind.PlayCard } && play.PlayerSeat == seat, "The actual requested actor ends their own Play.");
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, play.PromptId));
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) &&
            JsonSerializer.Serialize(restored.ResolutionStack) == JsonSerializer.Serialize(game.ResolutionStack),
            "Cold replay retains the exact original native frames and movements.");
        return restored;
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-sun-ru-chishi-ending", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            const string discardCard = """
                "op":"selectAndMoveOwnedCard","target":"owner","chooserRef":{"kind":"owner"},"cardOwnerRef":{"kind":"owner"},
                "zones":["hand"],"count":1,"destination":"discardPile","awaitMovementTriggers":true
                """;
            const string hasReturnedCard = """
                "condition":{"kind":"expression","expr":[">",["handCount","owner"],0]}
                """;
            var catalog = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[{"id":"{{Driver}}","revision":1,"triggers":[
                  {"id":"actual-ending-discard","window":"turnEnding","subject":"owner","optional":false,
                   "effects":[
                    { {{discardCard}} }, { {{discardCard}} },
                    { {{discardCard}}, {{hasReturnedCard}} }, { {{discardCard}}, {{hasReturnedCard}} }]}]}]}
                """, JsonSerializer.Serialize(new
                {
                    schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object>
                    {
                        [Driver] = new { name = "实际结束弃牌", description = "结束阶段，依次弃置手牌。" }
                    }
                }));
            var presentation = catalog.Presentations[Driver];
            builder.AddSkill(new(Driver, presentation.Name, presentation.Description)
                { Program = catalog.Programs[Driver], ProgramPresentation = presentation });
            CharacterFixtureContent.Register(builder, SunRu);
            var sunHong = CharacterFixtureContent.EmbeddedProgramBundle("ol-sun-hong");
            var zenrun = sunHong.Presentations[Zenrun];
            builder.AddSkill(new(Zenrun, zenrun.Name, zenrun.Description)
                { Program = sunHong.Programs[Zenrun], ProgramPresentation = zenrun });
            builder.AddGeneral(new(Generals[Actor], "结束阶段受领者", "supporter", Zenrun, "qun", 4, [Driver]));
            foreach (var id in Generals.Skip(2))
                builder.AddGeneral(new(id, "固定同桌", "supporter", "standard:none", "wei", 5));
            builder.AddDeck(new(Deck, "固定红桃闪", InitialHandSize: 2, DrawPerTurn: 0, [])
            {
                PhysicalCards = Enumerable.Range(0, 24).Select(rank => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, rank % 13 + 1)).ToArray()
            });
            builder.AddMode(new(Mode, "持室原结束摸牌", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
