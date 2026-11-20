using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlXunChenMoushiActualPlayChecks
{
    private const string XunChen = "ol:xun-chen", Fenglve = "ol:fenglve", Moushi = "ol:moushi";
    private const string Driver = "fixture:moushi-slash-request", Mode = "identity:moushi-actual-play";
    private const string Deck = "fixture:moushi-actual-play-deck";
    private const int Giver = 0, Requester = 1, Recipient = 2, Other = 3;
    private static readonly string[] Generals = [XunChen, "fixture:moushi-requester", "fixture:moushi-recipient", "fixture:moushi-other"];

    internal static void PaidMoushiSurvivesForeignSlashUntilRecipientsActualPlayCold()
    {
        var (game, registry, slashIds, giverHand) = StartWithPaidGift();
        EndPlay(game, Giver);
        Reach(game, prompt => IsPlay(prompt, Requester));
        var foreignTurn = game.State.TurnNumber;
        Accept(game, new UseProgramSkillCommand(Requester, Driver, "request-slash", [], [Recipient], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt.PlayerSeat == Recipient && prompt.SkillPrompt?.SkillId == Driver &&
            prompt.Choices.Any(choice => Action(choice) == "request-slash" && choice.Cards.SequenceEqual([slashIds[0]])));
        game = Cold(game, registry);
        Answer(game, choice => Action(choice) == "request-slash" && choice.Cards.SequenceEqual([slashIds[0]]) && choice.Targets.SequenceEqual([Requester]));
        FinishSlash(game, Requester);
        var foreignUse = Facts<CardUseDeclaredEvent>(game).Single(fact => fact.CardId == slashIds[0]);
        var firstDamage = Facts<DamageAppliedEvent>(game).Single();
        Require(foreignUse.SourceSeat == Recipient && firstDamage is { SourceSeat: Recipient, TargetSeat: Requester, Amount: 1 } &&
            firstDamage.SourceCardUseResolutionId == foreignUse.ResolutionId && game.State.CurrentSeat == Requester && game.State.TurnNumber == foreignTurn &&
            game.CardMovements.Count(move => move.CardId == slashIds[0] && move.From == CardLocation.Hand(Recipient) && move.To == CardLocation.Processing) == 1 &&
            Facts<TurnStartedEvent>(game).All(fact => fact.ActorSeat != Recipient),
            "The recipient pays a genuine Slash and deals damage in another participant's actual Play before the recipient's next real turn.");
        var earlyDraws = GiverDraws(game);
        var earlyMarker = MarkerCount(game);
        Require(earlyMarker == 1 && earlyDraws.Length == 0 &&
            Facts<PlayerMarkerChangedEvent>(game).Count(fact => fact.Marker == PlayerMarkerKind.MouShi) == 1,
            $"Paid Moushi must survive the recipient's foreign-Play Slash. Issuer draws {earlyDraws.Length}, recipient marker {earlyMarker}.");

        EndPlay(game, Requester);
        Reach(game, prompt => IsPlay(prompt, Recipient));
        var ownTurn = Facts<TurnStartedEvent>(game).Single(fact => fact.ActorSeat == Recipient);
        Require(game.State.TurnNumber == ownTurn.TurnNumber && ownTurn.TurnNumber > foreignTurn && MarkerCount(game) == 1,
            "The same paid grant is still present at the recipient's first genuine next Play.");
        game = Cold(game, registry);
        Accept(game, new PlayCardCommand(Recipient, slashIds[1], [Requester], game.Revision, P(game)!.PromptId, CardKind.Slash));
        FinishSlash(game, Recipient);
        var ownUse = Facts<CardUseDeclaredEvent>(game).Single(fact => fact.CardId == slashIds[1]);
        var ownDamage = Facts<DamageAppliedEvent>(game).Single(fact => fact.SourceCardUseResolutionId == ownUse.ResolutionId);
        var draw = GiverDraws(game).Single();
        var used = Facts<PlayerMarkerChangedEvent>(game).Single(fact => fact.Marker == PlayerMarkerKind.MouShi && fact.Delta < 0);
        Require(ownUse.SourceSeat == Recipient && ownDamage is { SourceSeat: Recipient, TargetSeat: Requester, Amount: 1 } &&
            used is { SkillOwnerSeat: Giver, PlayerSeat: Recipient, Delta: -1, Count: 0 } && MarkerCount(game) == 0 &&
            View(game, Giver).Hand.Select(card => card.Id).Order().SequenceEqual(giverHand.Append(draw.CardId).Order()) &&
            game.CardMovements.Count(move => move.CardId == slashIds[1] && move.From == CardLocation.Hand(Recipient) && move.To == CardLocation.Processing) == 1 &&
            Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == ownUse.ResolutionId && fact.CardId == slashIds[1]) == 1 &&
            game.State.TurnNumber == ownTurn.TurnNumber && game.State.CurrentSeat == Recipient,
            "The recipient's next own Play pays and finishes a different real Slash, and the original Moushi issuer draws one entity and clears its own grant once.");
    }

    internal static void PaidMoushiExpiresWhenRecipientsNextActualTurnSkipsPlayCold()
    {
        var (game, registry, slashIds, giverHand) = StartWithPaidGift();
        EndPlay(game, Giver);
        Reach(game, prompt => IsPlay(prompt, Requester));
        var requesterTurn = game.State.TurnNumber;
        Accept(game, new UseProgramSkillCommand(Requester, Driver, "turn-over-recipient", [], [Recipient], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => IsPlay(prompt, Requester));
        Require(View(game, Recipient).IsFaceDown && MarkerCount(game) == 1 && Facts<TurnStartedEvent>(game).All(fact => fact.ActorSeat != Recipient),
            "The original paid marker survives a real flip before the recipient has started any turn.");
        game = Cold(game, registry);

        EndPlay(game, Requester);
        Reach(game, prompt => IsPlay(prompt, Recipient) || IsPlay(prompt, Other));
        var skippedStart = game.Events.Single(entry => entry.Payload is TurnStartedEvent start && start.ActorSeat == Recipient);
        var skippedTurn = ((TurnStartedEvent)skippedStart.Payload).TurnNumber;
        var skippedEnd = game.Events.Single(entry => Equals(entry.Payload, new TurnEndedEvent(skippedTurn, Recipient)));
        var successorStart = game.Events.Single(entry => entry.Payload is TurnStartedEvent start && start.ActorSeat == Other);
        Require(IsPlay(P(game)!, Other) && requesterTurn < skippedTurn && skippedStart.Sequence < skippedEnd.Sequence && skippedEnd.Sequence < successorStart.Sequence &&
            !View(game, Recipient).IsFaceDown && Facts<DamageAppliedEvent>(game).Length == 0 &&
            slashIds.All(id => View(game, Recipient).Hand.Any(card => card.Id == id)),
            "The marked recipient really starts, turns face up and ends an actual turn without reaching Play before the next seat acts.");
        var marker = MarkerCount(game);
        var expirations = game.Events.Where(entry => entry.Payload is PlayerMarkerChangedEvent
            { Marker: PlayerMarkerKind.MouShi, SkillOwnerSeat: Giver, PlayerSeat: Recipient, Delta: -1, Count: 0 }).ToArray();
        Require(marker == 0 && expirations is [var expired] && expired.Sequence > skippedStart.Sequence && expired.Sequence < successorStart.Sequence &&
            GiverDraws(game).Length == 0,
            $"Paid Moushi must expire on the recipient's skipped next actual turn. Marker {marker}, matching expirations {expirations.Length}.");

        EndPlay(game, Other);
        Reach(game, prompt => IsPlay(prompt, Giver) || IsOffer(prompt, Moushi) || IsOffer(prompt, Fenglve));
        while (!IsPlay(P(game)!, Giver))
        {
            Skip(game);
            Reach(game, prompt => IsPlay(prompt, Giver) || IsOffer(prompt, Moushi) || IsOffer(prompt, Fenglve));
        }
        EndPlay(game, Giver);
        Reach(game, prompt => IsPlay(prompt, Requester));
        EndPlay(game, Requester);
        Reach(game, prompt => IsPlay(prompt, Recipient));
        var laterTurn = Facts<TurnStartedEvent>(game).Last(fact => fact.ActorSeat == Recipient);
        Require(laterTurn.TurnNumber == game.State.TurnNumber && laterTurn.TurnNumber > skippedTurn && MarkerCount(game) == 0,
            "The recipient reaches an actual later Play with no renewed grant.");
        game = Cold(game, registry);
        Accept(game, new PlayCardCommand(Recipient, slashIds[0], [Requester], game.Revision, P(game)!.PromptId, CardKind.Slash));
        FinishSlash(game, Recipient);
        var use = Facts<CardUseDeclaredEvent>(game).Single(fact => fact.CardId == slashIds[0]);
        Require(use.SourceSeat == Recipient && Facts<DamageAppliedEvent>(game).Single() is { SourceSeat: Recipient, TargetSeat: Requester, Amount: 1 } damage &&
            damage.SourceCardUseResolutionId == use.ResolutionId && Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == use.ResolutionId) == 1 &&
            GiverDraws(game).Length == 0 && MarkerCount(game) == 0 && Facts<PlayerMarkerChangedEvent>(game).Count(fact => fact.Marker == PlayerMarkerKind.MouShi) == 2 &&
            View(game, Giver).Hand.Select(card => card.Id).Order().SequenceEqual(giverHand.Order()),
            "The later real Slash still settles normally, and its damage cannot pay or consume the expired grant again.");
    }

    private static (GameEngine Game, ContentRegistry Registry, int[] SlashIds, int[] GiverHand) StartWithPaidGift()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 28).ToArray();
        var probe = Start(ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock)));
        var slashIds = View(probe, Recipient).Hand.Select(card => card.Id).Order().ToArray();
        foreach (var id in slashIds)
            stock[id - 1] = new("standard:slash", Suit.Spade, 7);
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = Start(registry);
        Require(View(game, Recipient).Hand.Select(card => card.Id).Order().SequenceEqual(slashIds) &&
            View(game, Recipient).Hand.All(card => card.Kind == CardKind.Slash),
            "The future recipient has two original physical Slashes for different actual turns.");

        Reach(game, prompt => IsOffer(prompt, Fenglve) || IsOffer(prompt, Moushi));
        if (IsOffer(P(game)!, Fenglve))
        {
            Answer(game, choice => Action(choice) == "skip");
            Reach(game, prompt => IsOffer(prompt, Moushi));
        }
        Answer(game, choice => Action(choice) == "activate" && ChoiceSkill(P(game)!, choice) == Moushi);
        Reach(game, prompt => prompt.PlayerSeat == Giver && prompt.Choices.Any(choice => Action(choice) == "select-target" && choice.Targets.SequenceEqual([Recipient])));
        Answer(game, choice => Action(choice) == "select-target" && choice.Targets.SequenceEqual([Recipient]));
        Reach(game, prompt => prompt.PlayerSeat == Giver && prompt.Choices.Any(choice => choice.Cards.Count == 1));
        var giftFrame = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Moushi);
        var giftChoice = P(game)!.Choices.First(choice => Action(choice) == "select-and-move-owned-card" && choice.Cards.Count == 1);
        var giftCard = giftChoice.Cards.Single();
        Answer(game, choice => choice.Id == giftChoice.Id);
        Reach(game, prompt => IsPlay(prompt, Giver) || IsOffer(prompt, Fenglve));
        if (IsOffer(P(game)!, Fenglve))
        {
            Require(game.ResolutionStack.OfType<PlayPhaseStartingBoundaryFrame>().Single().Id == giftFrame.WindowContext?.ParentFrameId,
                "The independent Fenglve offer follows the paid gift on the same original Play opening.");
            Answer(game, choice => Action(choice) == "skip" && ChoiceSkill(P(game)!, choice) == Fenglve);
        }
        Reach(game, prompt => IsPlay(prompt, Giver));
        var cardMoves = game.CardMovements.Where(move => move.CardId == giftCard).ToArray();
        var giftMoves = cardMoves.Where(move => move.Reason.Value == "skill-program.ol:moushi.SelectAndMoveOwnedCard").ToArray();
        Require(giftFrame.SelectedTargetSeats.SequenceEqual([Recipient]) && giftMoves is [var paid, var delivered] &&
            paid.From == CardLocation.Hand(Giver) && paid.To == CardLocation.Processing && delivered.From == paid.To &&
            delivered.To == CardLocation.Hand(Recipient) && delivered.Sequence > paid.Sequence,
            "The chosen gift entity must pass through native Processing into the original recipient's hand. " +
            JsonSerializer.Serialize(new { giftFrame.SelectedTargetSeats, giftCard, giftChoice.Parameters, cardMoves }));
        var issue = Facts<PlayerMarkerChangedEvent>(game).Single(fact => fact.Marker == PlayerMarkerKind.MouShi);
        var giverHand = View(game, Giver).Hand.Select(card => card.Id).ToArray();
        Require(issue is { SkillOwnerSeat: Giver, PlayerSeat: Recipient, Delta: 1, Count: 1 } && issue.ResolutionId == giftFrame.Id &&
            Facts<ProgramBindingResolvedEvent>(game).Single(fact => fact.FrameId == giftFrame.Id) is { OwnerSeat: Giver, SkillId: Moushi, Completed: true } &&
            View(game, Recipient).Hand.Any(card => card.Id == giftCard) && !giverHand.Contains(giftCard),
            "The registered Moushi has paid and delivered a physical hand card to the original recipient, with its own issuer's marker.");
        return (game, registry, slashIds, giverHand);
    }

    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static bool IsPlay(PendingDecision prompt, int seat) => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat;
    private static string? Action(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action");
    private static string? ChoiceSkill(PendingDecision prompt, PromptChoice choice) =>
        choice.Parameters.GetValueOrDefault("skill-id") ?? prompt.SkillPrompt?.SkillId;
    private static bool IsOffer(PendingDecision prompt, string skillId) => prompt.PlayerSeat == Giver &&
        prompt.Choices.Any(choice => Action(choice) == "activate" && ChoiceSkill(prompt, choice) == skillId);
    private static int MarkerCount(GameEngine game) => View(game, Recipient).Markers?.SingleOrDefault(marker => marker.Kind == PlayerMarkerKind.MouShi)?.Count ?? 0;
    private static CardMovementRecord[] GiverDraws(GameEngine game) => game.CardMovements.Where(move =>
        move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(Giver) && move.Reason.Value == "skill-program.ol:moushi.Draw").ToArray();
    private static T[] Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();

    private static void FinishSlash(GameEngine game, int turnOwner)
    {
        Reach(game, prompt => IsPlay(prompt, turnOwner) || prompt is { Kind: DecisionKind.RespondDodge, PlayerSeat: Requester });
        if (P(game) is { Kind: DecisionKind.RespondDodge })
            Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "take-damage");
        Reach(game, prompt => IsPlay(prompt, turnOwner));
    }

    private static void EndPlay(GameEngine game, int seat) => Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(restored.Revision == game.Revision && restored.ResolutionStack.Select(frame => frame.Id).SequenceEqual(game.ResolutionStack.Select(frame => frame.Id)) &&
            restored.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
                SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold replay retains the original issued gift, physical entity and seat-specific Slash choices.");
        return restored;
    }

    private static GameEngine Start(ContentRegistry registry)
    {
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 31, PlayerCount = 4, ModeId = Mode, HumanSeat = Giver,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, IsSetupOrPlay);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, IsSetupOrPlay);
        }
        return game;
    }

    private static bool IsSetupOrPlay(PendingDecision prompt) => prompt.Kind is DecisionKind.SelectGeneral or DecisionKind.PlayCard ||
        IsOffer(prompt, Fenglve) || IsOffer(prompt, Moushi);

    private sealed class Fixture(IReadOnlyList<ContentDeckPhysicalCard> stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-moushi-actual-play", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, XunChen);
            var rules = $$$"""
                {"skills":[{"id":"{{{Driver}}}","revision":1,"activations":[
                    {"id":"request-slash","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving",
                        "usesPerTurn":1,"effects":[{"op":"requestSlashByTarget","target":"selectedTarget","resultBind":"slash"}]},
                    {"id":"turn-over-recipient","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving",
                        "usesPerTurn":1,"effects":[{"op":"turnOver","target":"selectedTarget"}]}
                ]}]}
                """;
            var catalog = SkillProgramCatalog.LoadCurrent(rules, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                skills = new Dictionary<string, object> { [Driver] = new { name = "实际请求杀和翻面", description = "令一名其他角色对你使用杀或翻面。" } } }));
            builder.AddSkill(new(Driver, catalog.Presentations[Driver].Name, catalog.Presentations[Driver].Description)
                { Program = catalog.Programs[Driver], ProgramPresentation = catalog.Presentations[Driver] });
            builder.AddGeneral(new(Generals[Requester], "请求者", "supporter", Driver, "wei", 5));
            builder.AddGeneral(new(Generals[Recipient], "收牌者", "supporter", "standard:none", "wei", 5));
            builder.AddGeneral(new(Generals[3], "旁观者", "supporter", "standard:none", "wei", 5));
            builder.AddDeck(new(Deck, "谋识实际伤害", 2, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "谋识收牌者实际回合", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 }, Deck,
                GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
