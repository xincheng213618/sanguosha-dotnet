using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class MobileGuzhengReturnReplacementChecks
{
    private const string Guzheng = "boundary:guzheng-mobile", Gujing = "happy:gujing";
    private const string Mode = "identity:classic-mobile-guzheng-return", Deck = "fixture:mobile-guzheng-return-deck";
    private const string Return = "skill-program.boundary:guzheng-mobile.phase-return";
    private const string Claim = "skill-program.boundary:guzheng-mobile.phase-claim";
    private const string OlGuzheng = "boundary:guzheng";
    private const string OlReturn = "skill-program.boundary:guzheng.actual-discard-return";
    private const string OlClaim = "skill-program.boundary:guzheng.actual-discard-claim";
    private const string ReturnWatch = "fixture:mobile-guzheng-paid-return";
    private const string OlDiscard = "fixture:ol-guzheng-redirect-discard";
    private static readonly string[] Generals = ["happy:shen-wei-yan", "fixture:guzheng-return-discarder",
        "boundary:zhang-zhao-zhang-hong-mobile", "fixture:guzheng-return-peer"];

    internal static void OnlyTheActualReturnToThePhaseOwnerUnlocksTheRestCold()
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture(Generals));
        CheckReturn(content, redirect: false);
        CheckReturn(content, redirect: true);
        string[] olGenerals = [Generals[0], Generals[1], "boundary:zhang-zhao-zhang-hong", Generals[3]];
        CheckOlRedirect(ContentRegistry.Build(new StandardContentPackage(), new Fixture(olGenerals, olRedirect: true)), olGenerals);
    }

    private static GameEngine ReachDiscardOwnerPlay(ContentRegistry content, string[] generals, bool redirect)
    {
        var game = Start(content, generals);
        if (redirect)
        {
            var bone = game.CreateSnapshot(0).Players[0].Hand.First().Id;
            Accept(game, new UseProgramSkillCommand(0, Gujing, "bone-path", [], [1], game.Revision, Next(game).PromptId));
            GujingChoice(game, "card:" + bone);
            GujingChoice(game, "slot:Weapon");
            GujingChoice(game, "abolish:" + bone);
            GujingChoice(game, "finish");
            var issue = game.Events.Select(entry => entry.Payload).OfType<HappyWeiYanGujingIssuedEvent>().Single();
            var removed = game.Events.Select(entry => entry.Payload).OfType<HappyWeiYanGujingAbolishedEvent>().Single();
            Require(issue.Source.OwnerSeat == 0 && removed is { Holder: 1, Slot: EquipmentSlot.Weapon } &&
                Zone(game, bone) == CardLocation.DiscardPile,
                "Actual Gujing places and discards its bone to abolish the future discarding player's weapon slot.");
        }

        EndPlay(game, 0);
        if (redirect)
        {
            Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: "happy:ezhi" },
                "The original bone reaches its own actual turn-end window before seat one plays.");
            Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == "skip");
        }
        Require(Next(game) is { PlayerSeat: 1, Kind: DecisionKind.PlayCard }, "The future discard owner reaches its actual play phase.");
        return game;
    }

    private static void CheckReturn(ContentRegistry content, bool redirect)
    {
        var game = ReachDiscardOwnerPlay(content, Generals, redirect);
        var discarder = game.CreateSnapshot(1).Players[1];
        Require(discarder.HandLimit is { } limit && discarder.HandCount - limit >= 2,
            $"Seat one's actual live hand must exceed its limit by two or more: hand {discarder.HandCount}, HP {discarder.Hp}/{discarder.MaxHp}, limit {discarder.HandLimit}.");
        EndPlay(game, 1);
        var activation = Next(game);
        Require(activation is { PlayerSeat: 2, SkillPrompt.SkillId: Guzheng } &&
            activation.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate"),
            "Actual mobile Guzheng is offered after seat one's real discard phase.");
        Activate(game);
        var prompt = Next(game);
        var handToDiscard = game.CardMovements.Where(move => move.From == CardLocation.Hand(1) &&
            move.To == CardLocation.DiscardPile).ToArray();
        var originalDiscards = handToDiscard.Where(move => move.Reason == CardMoveReasons.HandLimitDiscard).ToArray();
        var view = game.CreateSnapshot(1);
        Require(prompt is { PlayerSeat: 2, SkillPrompt.SkillId: Guzheng } && originalDiscards.Length >= 2 &&
            originalDiscards.All(move => move.CardKind == CardKind.Crossbow) &&
            prompt.Choices.SelectMany(choice => choice.Cards).ToHashSet().SetEquals(originalDiscards.Select(move => move.CardId)),
            $"The phase owner's actual hand-discarded weapons must form the return choices. Redirect={redirect}, " +
            $"turn {view.TurnNumber} {view.Phase}, seat {prompt.PlayerSeat} {prompt.Kind} {prompt.SkillPrompt?.SkillId}, " +
            $"choices [{string.Join(", ", prompt.Choices.Select(choice => $"{choice.Id}:{string.Join('/', choice.Cards)}"))}], " +
            $"seat 1 hand-to-discard [{string.Join(", ", handToDiscard.Select(move => $"{move.Sequence}/{move.CardId}/{move.CardKind}/{move.Reason.Value}/turn {move.TurnNumber}/{move.MovementTiming?.Phase}"))}].");

        game = Cold(game, content);
        var parentId = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Guzheng).Id;
        var returned = originalDiscards[0].CardId;
        var remaining = originalDiscards.Skip(1).Select(move => move.CardId).ToArray();
        Answer(game, choice => choice.Cards.SequenceEqual([returned]));
        var next = Next(game);
        var delivered = game.CardMovements.Single(record => record.CardId == returned && record.Reason.Value == Return);
        Require(delivered.From == CardLocation.DiscardPile && delivered.Sequence > originalDiscards[0].Sequence &&
            delivered.To == CardLocation.Hand(redirect ? 0 : 1) && Zone(game, returned) == delivered.To &&
            remaining.All(card => Zone(game, card) == CardLocation.DiscardPile),
            "The selected original discard really moves to the actual receiving hand while the rest are still available.");
        if (redirect)
        {
            Require(delivered.HappyWeiYanGainDestination is { } replacement && replacement.RequestedTo == CardLocation.Hand(1) &&
                replacement.ActualTo == CardLocation.Hand(0),
                "The physical return receipt proves Gujing replaced the intended recipient before movement.");
            Require(next is { PlayerSeat: 2, Kind: DecisionKind.PlayCard } &&
                game.CardMovements.All(record => record.Reason.Value != Claim),
                $"A redirected Guzheng return must end without a claim offer. Move {delivered.Sequence} reached seat {delivered.To.OwnerSeat}; next prompt: {next.Prompt}");
            return;
        }

        var paidParent = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == parentId);
        Require(next is { PlayerSeat: 1, SkillPrompt.SkillId: ReturnWatch } &&
            paidParent is { PendingMovementContinuation: not null, BoundaryZhangZhaoPhase: { Stage: "return-children" } paid } &&
            paid.ReturnedCardId == returned && paid.ReturnMovementSequence == delivered.Sequence &&
            game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Any(frame => frame.Batch.AwaitingProgramFrameId == parentId &&
                frame.Batch.ParentFrameId == parentId && frame.Batch.Id == delivered.BatchId),
            "The actual gain child waits on the original paid Guzheng frame before any claim is offered.");
        game = Cold(game, content);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        next = Next(game);
        Require(next is { PlayerSeat: 2, SkillPrompt.SkillId: Guzheng } &&
            game.ResolutionStack.OfType<ProgramSkillFrame>().Any(frame => frame.Id == parentId &&
                frame is { PendingMovementContinuation: null, BoundaryZhangZhaoPhase.Stage: "claim" }) &&
            next.Choices.Any(choice => choice.Parameters.GetValueOrDefault("branch") == "claim"),
            "The original gain child returns once and clears its marker before the original Guzheng frame offers the optional claim.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == "claim");
        Require(Next(game) is { PlayerSeat: 2, Kind: DecisionKind.PlayCard } &&
            game.CardMovements.Count(record => record.Reason.Value == Return) == 1 &&
            remaining.All(card => Zone(game, card) == CardLocation.Hand(2)) &&
            game.CardMovements.Where(record => record.Reason.Value == Claim).Select(record => record.CardId).ToHashSet().SetEquals(remaining),
            "The original skill holder really receives the rest after successful return.");
    }

    private static void CheckOlRedirect(ContentRegistry content, string[] generals)
    {
        var game = ReachDiscardOwnerPlay(content, generals, redirect: true);
        var originalDiscards = DiscardInPlay(game);
        var offer = Next(game);
        var qualification = game.Events.Select(entry => entry.Payload).OfType<ActualDiscardRecoveryBatchQualifiedEvent>().Single(fact =>
            fact.BatchId == originalDiscards[0].BatchId && fact.DiscardOwnerSeat == 1);
        Require(offer is { PlayerSeat: 2, SkillPrompt.SkillId: OlGuzheng } &&
            originalDiscards.Length == 2 && originalDiscards.All(move => move.CardKind == CardKind.Crossbow &&
                move.BatchId == originalDiscards[0].BatchId) &&
            qualification is { OriginalCount: 2, Phase: { ActorSeat: 1, Kind: ActualDiscardRecoveryPhaseKind.Play } },
            "The first real two-card discard batch offers OL Guzheng during the original Play phase.");
        Activate(game);
        var prompt = Next(game);
        Require(prompt is { PlayerSeat: 2, SkillPrompt.SkillId: OlGuzheng } &&
            prompt.Choices.All(choice => choice.Cards.Count == 1 && choice.Targets.SequenceEqual([1])) &&
            prompt.Choices.SelectMany(choice => choice.Cards).ToHashSet().SetEquals(originalDiscards.Select(move => move.CardId)),
            "OL Guzheng offers the original batch's discarded weapons for return to their discard owner.");

        game = Cold(game, content);
        var parentId = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == OlGuzheng).Id;
        var returned = originalDiscards[0];
        Answer(game, choice => choice.Cards.SequenceEqual([returned.CardId]));
        var next = Next(game);
        var delivered = game.CardMovements.Single(move => move.Reason.Value == OlReturn);
        Require(delivered.CardId == returned.CardId && delivered.Sequence > returned.Sequence &&
            delivered.From == CardLocation.DiscardPile && delivered.To == CardLocation.Hand(0) &&
            delivered.HappyWeiYanGainDestination is { } replacement && replacement.RequestedTo == CardLocation.Hand(1) &&
            replacement.ActualTo == CardLocation.Hand(0) && Zone(game, returned.CardId) == delivered.To,
            "Gujing redirects the selected OL Guzheng return from the discard owner's hand to seat zero's hand.");

        var parent = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == parentId);
        Require(next is { PlayerSeat: 0, SkillPrompt.SkillId: ReturnWatch } &&
            parent.ActualDiscardRecovery is { ReturnedCardId: null, ReturnMovementSequence: var sequence } &&
            sequence == delivered.Sequence &&
            game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Any(frame =>
                frame.Batch.ParentFrameId == parentId && frame.Batch.Id == delivered.BatchId),
            "The actual recipient's gain child waits on the original redirected return and its exact movement.");
        var events = game.Events.Select(entry => entry.Payload).ToArray();
        var redirected = events.OfType<ActualDiscardRecoveryReturnRedirectedEvent>().Single();
        Require(redirected.ProgramFrameId == parentId && redirected.Phase == qualification.Phase &&
            redirected.BatchId == qualification.BatchId && redirected.DiscardOwnerSeat == 1 &&
            redirected.CardId == returned.CardId && redirected.MovementSequence == delivered.Sequence &&
            redirected.ActualTo == delivered.To && !events.OfType<ActualDiscardRecoveryReturnedEvent>().Any(),
            "The redirect records its actual destination and consumes the original scope without reporting a successful return.");

        game = Cold(game, content);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        next = Next(game);
        Require(next is { PlayerSeat: 1, Kind: DecisionKind.PlayCard } &&
            game.CardMovements.All(move => move.Reason.Value != OlClaim) &&
            originalDiscards.Skip(1).All(move => Zone(game, move.CardId) == CardLocation.DiscardPile),
            $"A redirected OL Guzheng return does not unlock the remaining cards. Next prompt: {next.Prompt}");

        var laterDiscards = DiscardInPlay(game);
        Require(laterDiscards.Length == 2 && Next(game) is { PlayerSeat: 1, Kind: DecisionKind.PlayCard } &&
            game.Events.Select(entry => entry.Payload).OfType<ActualDiscardRecoveryBatchQualifiedEvent>().Any(fact =>
                fact.BatchId == laterDiscards[0].BatchId && fact.DiscardOwnerSeat == 1 && fact.Phase == qualification.Phase) &&
            game.CardMovements.Count(move => move.Reason.Value == OlReturn) == 1,
            "A second qualifying batch in the original Play phase cannot spend the same once-per-phase use.");
        _ = Cold(game, content);
    }

    private static CardMovementRecord[] DiscardInPlay(GameEngine game)
    {
        var prompt = Next(game);
        var cards = game.CreateSnapshot(1).Players[1].Hand.Take(2).Select(card => card.Id).ToArray();
        var precedingSequence = game.CardMovements[^1].Sequence;
        Accept(game, new UseProgramSkillCommand(1, OlDiscard, "discard", cards, [], game.Revision, prompt.PromptId));
        return game.CardMovements.Where(move => move.Sequence > precedingSequence &&
            move.From == CardLocation.Hand(1) && move.To == CardLocation.DiscardPile && cards.Contains(move.CardId)).ToArray();
    }

    private static void GujingChoice(GameEngine game, string option)
    {
        Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: Gujing }, $"Actual Gujing must offer {option}.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option);
    }

    private static void EndPlay(GameEngine game, int seat)
    {
        var play = Next(game);
        Require(play.Kind == DecisionKind.PlayCard && play.PlayerSeat == seat, $"Seat {seat} must reach its actual play phase, got {play.PlayerSeat} {play.Prompt}.");
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, play.PromptId));
    }

    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }
    private static CardLocation Zone(GameEngine game, int id) => game.CreateCardZoneDiagnostics().Single(card => card.CardId == id).Location;

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold replay preserves the original discards, actual return movements and each seat's current choice.");
        return restored;
    }

    private static GameEngine Start(ContentRegistry content, string[] generals)
    {
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 17, PlayerCount = 4, ModeId = Mode,
            HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, content);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral or DecisionKind.SelectFaction } selection)
        {
            if (selection.Kind == DecisionKind.SelectFaction)
                Answer(game, choice => choice.Parameters.GetValueOrDefault("faction-id") == "shu");
            else
                Accept(game, new SelectGeneralCommand(selection.PlayerSeat, generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        }
        return game;
    }

    private sealed class Fixture(string[] generals, bool olRedirect = false) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-mobile-guzheng-return", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(olRedirect ? new WithReturnWatch(builder) : builder, generals[0]);
            CharacterFixtureContent.Register(builder, generals[2]);
            var catalog = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[{"id":"{{ReturnWatch}}","revision":1,"triggers":[
                  {"id":"wait-for-return","window":"cardsGained","subject":"owner","destinationZones":["hand"],
                   "movementOccurrence":"perBatch","movementReasons":["{{Return}}","{{OlReturn}}"],"optional":false,
                   "effects":[{"op":"chooseOption","target":"owner","resultBind":"continue","options":[{"id":"continue"}]}]}]},
                  {"id":"{{OlDiscard}}","revision":1,"activations":[
                    {"id":"discard","minCards":2,"maxCards":2,"sourceZones":["hand"],"minTargets":0,"maxTargets":0,
                     "targetKind":"anyLiving","usesPerTurn":null,"effects":[
                       {"op":"captureSelectedCards","target":"owner","resultBind":"paid"},
                       {"op":"moveBoundCards","target":"owner","sourceBind":"paid","destination":"discardPile","awaitMovementTriggers":true}]}]}]}
                """, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object> { [ReturnWatch] = new { name = "归还后继续", description = "收到固政归还的牌后等待继续。",
                        optionLabels = new Dictionary<string, string> { ["continue"] = "继续" } },
                        [OlDiscard] = new { name = "本阶段弃两张牌", description = "出牌阶段弃置两张手牌。" } } }));
            var watch = catalog.Presentations[ReturnWatch];
            builder.AddSkill(new(ReturnWatch, watch.Name, watch.Description)
                { Program = catalog.Programs[ReturnWatch], ProgramPresentation = watch });
            var discard = catalog.Presentations[OlDiscard];
            if (olRedirect)
                builder.AddSkill(new(OlDiscard, discard.Name, discard.Description)
                    { Program = catalog.Programs[OlDiscard], ProgramPresentation = discard });
            builder.AddGeneral(new(generals[1], "弃牌角色", "supporter", ReturnWatch, "wei", 2, olRedirect ? [OlDiscard] : []));
            builder.AddGeneral(new(generals[3], "同桌", "supporter", "standard:none", "wu", 6));
            builder.AddDeck(new(Deck, "骨径与固政的实体武器", InitialHandSize: 5, DrawPerTurn: 0, [])
            {
                PhysicalCards = Enumerable.Range(0, 36).Select(index =>
                    new ContentDeckPhysicalCard("standard:crossbow", Suit.Club, index % 13 + 1)).ToArray()
            });
            builder.AddMode(new(Mode, "移动固政归还替代", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }

    private sealed class WithReturnWatch(IContentRegistryBuilder inner) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) =>
            inner.AddGeneral(general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], ReturnWatch] });
        public void AddSkill(ContentSkillDefinition skill) => inner.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => inner.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => inner.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => inner.AddMode(mode);
    }
}
