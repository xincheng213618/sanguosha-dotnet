using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class AnniversaryXuJingShangyuDiscardEntryChecks
{
    private const string Shangyu = "anniversary:shangyu", Reenter = "fixture:shangyu-reentry";
    private const string Rediscard = "skill-program.fixture:shangyu-reentry.SelectAndMoveOwnedCard";
    private const string ShangyuMove = "skill.anniversary.shangyu.entity";
    private const string Mode = "identity:classic-shangyu-discard-entry", Deck = "fixture:shangyu-deck";
    private static readonly string[] Generals = ["fixture:shangyu-attacker", "fixture:shangyu-defender", "anniversary:xu-jing", "fixture:shangyu-peer"];

    public static void ShangyuNewestDiscardKeepsItsOwnGiftCold()
    {
        const int attacker = 0, defender = 1, owner = 2;
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 47, PlayerCount = 4, ModeId = Mode,
            HumanSeat = attacker, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } setup)
            Accept(game, new SelectGeneralCommand(setup.PlayerSeat, Generals[setup.PlayerSeat], game.Revision, setup.PromptId));
        Require(Next(game) is { PlayerSeat: owner, SkillPrompt.SkillId: Shangyu }, "Xu Jing must choose where to give the actual opening marked Slash.");
        var marked = Facts<AnniversaryXuJingMarkedEvent>(game).Single().CardId;
        Answer(game, choice => choice.Targets.SequenceEqual([attacker]));
        var play = Next(game);
        Require(play is { PlayerSeat: attacker, Kind: DecisionKind.PlayCard } &&
            game.CreateSnapshot(attacker) is { DrawPileCount: 0, DiscardPileCount: 0 } &&
            game.CreateSnapshot(attacker).Players[attacker].Hand.Any(card => card.Id == marked && card.Kind == CardKind.Slash),
            "The first actual Play begins with the original marked Slash in the attacker's hand and both piles empty.");
        var slash = game.GetHumanLegalActions().Single(action => action.CardId == marked && action.Kind == LegalActionKind.Slash && action.TargetSeats.SequenceEqual([defender]));
        Accept(game, new PlayCardCommand(attacker, slash.CardId!.Value, slash.TargetSeats, game.Revision, play.PromptId, slash.PlayedCardKind));
        var offer = Next(game);
        if (offer is { PlayerSeat: defender, Kind: DecisionKind.RespondDodge })
        {
            Answer(game, choice => choice.Parameters.GetValueOrDefault("response") is "pass" or "take-damage");
            offer = Next(game);
        }
        var original = game.CardMovements.Single(move => move.CardId == marked && move.Reason == CardMoveReasons.UseFinished);
        var finished = Facts<CardUseFinishedEvent>(game).Single(fact => fact.CardId == marked && fact.CardKind == CardKind.Slash);
        Require(offer is { PlayerSeat: attacker, SkillPrompt.SkillId: Reenter } &&
            original.From == CardLocation.Processing && original.To == CardLocation.DiscardPile &&
            Facts<DamageAppliedEvent>(game).Any(damage => damage.SourceCardUseResolutionId == finished.ResolutionId &&
                damage.SourceSeat == attacker && damage.TargetSeat == defender && damage.Amount > 0) &&
            game.CreateSnapshot(attacker) is { DrawPileCount: 0, DiscardPileCount: 1 } &&
            !Facts<AnniversaryXuJingStartedEvent>(game).Any(start => start.Mode == "discard"),
            "The genuine marked Slash hits and reaches the discard pile before its completed-use observer, with the original circulation still pending.");

        var control = Cold(game, registry);
        Answer(control, choice => choice.Parameters.GetValueOrDefault("program-action") == "skip");
        Require(GiftOrigin(control, owner).Entry == original, "The untouched original entry publishes its own ordinary Shangyu gift.");
        Answer(control, choice => choice.Targets.SequenceEqual([owner]));
        Require(Next(control) is { PlayerSeat: attacker, Kind: DecisionKind.PlayCard } &&
            control.CardMovements.Count(move => move.CardId == marked && move.From == CardLocation.DiscardPile &&
                move.To == CardLocation.Hand(owner) && move.Reason.Value == ShangyuMove) == 1,
            "The original control gift transfers the marked entity once and returns to regular Play.");

        Answer(game, choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");
        var reentry = Next(game);
        var returning = game.CardMovements.Where(move => move.CardId == marked && move.Sequence > original.Sequence).ToArray();
        Require(reentry is { PlayerSeat: attacker, SkillPrompt.SkillId: Reenter } &&
            reentry.Choices.Any(choice => choice.Cards.SequenceEqual([marked])) && returning is [var shuffled, var drawn] &&
            shuffled.From == CardLocation.DiscardPile && shuffled.To == CardLocation.DrawPile && shuffled.Reason == CardMoveReasons.Reshuffle &&
            drawn.From == CardLocation.DrawPile && drawn.To == CardLocation.Hand(attacker) &&
            !Facts<AnniversaryXuJingStartedEvent>(game).Any(start => start.Mode == "discard"),
            "The completed-use child actually reshuffles and draws the sole mark before asking the attacker which hand card to discard.");
        game = Cold(game, registry);
        Answer(game, choice => choice.Cards.SequenceEqual([marked]));
        var newer = game.CardMovements.Single(move => move.CardId == marked && move.Reason.Value == Rediscard);
        Require(newer.From == CardLocation.Hand(attacker) && newer.To == CardLocation.DiscardPile &&
            newer.Sequence > original.Sequence && newer.BatchId != original.BatchId,
            "An accepted private choice pays the same physical mark into a distinct later Discard entry.");

        var gift = GiftOrigin(game, owner);
        Require(gift.Entry == newer && !Facts<AnniversaryXuJingStartedEvent>(game).Any(start => start.Mode == "discard" && start.ParentId == original.BatchId),
            $"Shangyu must offer only the separately qualified later entry {newer.Sequence} (batch {newer.BatchId}). The actual offer uses entry {gift.Entry.Sequence} (batch {gift.Entry.BatchId}).");
        game = Cold(game, registry);
        Require(GiftOrigin(game, owner).Entry == newer, "Cold replay preserves the independently published later discard offer.");
        Answer(game, choice => choice.Targets.SequenceEqual([owner]));
        Require(Next(game) is { PlayerSeat: attacker, Kind: DecisionKind.PlayCard } &&
            Facts<AnniversaryXuJingGiftIssuedEvent>(game).Count(issue => issue.FrameId == gift.FrameId && issue.CardId == marked && issue.TargetSeat == owner) == 1 &&
            game.CardMovements.Count(move => move.CardId == marked && move.From == CardLocation.DiscardPile &&
                move.To == CardLocation.Hand(owner) && move.Reason.Value == ShangyuMove && move.Sequence > newer.Sequence) == 1,
            "The later native frame gifts the same marked entity exactly once and returns the original attacker's Play.");
    }

    private static (long FrameId, CardMovementRecord Entry) GiftOrigin(GameEngine game, int owner)
    {
        Require(Next(game) is { SkillPrompt.SkillId: Shangyu } prompt && prompt.PlayerSeat == owner,
            "A live marked discard independently publishes Xu Jing's choice of recipient.");
        var frame = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(program => program.AnniversaryXuJing is { Mode: "discard" });
        var context = frame.WindowContext!;
        var entry = context.MovementBatch!.Movements[context.MovementIndex!.Value];
        Require(context.ParentFrameId == entry.BatchId && game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Any(window => window.Id == entry.BatchId),
            "The actual private gift choice still belongs to the exact published discard window and movement index.");
        return (frame.Id, entry);
    }

    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }

    private static IEnumerable<T> Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(game.CardMovements.SequenceEqual(restored.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(restored.CreateSnapshot(seat))),
            "Cold replay preserves physical entries and each viewer's original private prompt.");
        return restored;
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-shangyu-discard-entry", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Generals[2]);
            var catalog = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[{"id":"{{Reenter}}","revision":1,"triggers":[
                    {"id":"draw-then-rediscard","window":"cardUseCompleted","ownerRelation":"actor","cardKinds":["slash"],
                     "singleActionInstance":true,"optional":true,"effects":[
                      {"op":"draw","target":"owner","amount":1},
                      {"op":"selectAndMoveOwnedCard","target":"owner","chooserRef":{"kind":"owner"},"cardOwnerRef":{"kind":"owner"},
                       "zones":["hand"],"count":1,"destination":"discardPile"}]}]}]}
                """, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object> { [Reenter] = new { name = "再次弃置", description = "摸一张牌，然后选择一张手牌弃置。" } } }));
            var presentation = catalog.Presentations[Reenter];
            builder.AddSkill(new(Reenter, presentation.Name, presentation.Description) { Program = catalog.Programs[Reenter], ProgramPresentation = presentation });
            builder.AddGeneral(new(Generals[0], "Actual attacker", "supporter", Reenter, "wei", 8));
            builder.AddGeneral(new(Generals[1], "Actual defender", "supporter", "standard:none", "wei", 4));
            builder.AddGeneral(new(Generals[3], "Quiet peer", "supporter", "standard:none", "wei", 6));
            builder.AddDeck(new(Deck, "Five physical Slash cards", 1, 0, []) { PhysicalCards = Enumerable.Range(0, 5)
                .Select(_ => new ContentDeckPhysicalCard("standard:slash", Suit.Spade, 7)).ToArray() });
            builder.AddMode(new(Mode, "Shangyu original discard", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 }, Deck,
                GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
