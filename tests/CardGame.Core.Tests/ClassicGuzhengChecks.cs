using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;

internal static class ClassicGuzhengChecks
{
    private const string Guzheng = "classic:guzheng", Hero = "classic:zhang-zhao-zhang-hong";
    private const string YuFan = "classic:yu-fan", Zongxuan = "classic:zongxuan", Zhiyan = "classic:zhiyan";
    private const string ZhangLiao = "anniversary:shen-zhang-liao", Cuixi = "anniversary:cuixi";
    private const string Duorui = "anniversary:duorui", Zhiti = "anniversary:zhiti";
    private const string ZhangLiaoDiscard = "skill-program.anniversary-zhang-liao.discard";
    private const string Driver = "fixture:classic-guzheng-driver", Discarder = "fixture:classic-guzheng-discarder";
    private const string Mode = "identity:classic-guzheng-test", Deck = "fixture:classic-guzheng-deck";
    private const string GainReason = "skill-program.classic:guzheng.RestorePhaseHandDiscards";
    private static readonly string[] Generals = [Discarder, Hero, "fixture:classic-guzheng-peer-2", "fixture:classic-guzheng-peer-3"];
    private static readonly string[] AutomaticGenerals = [YuFan, Hero, .. Generals.Skip(2)];
    private static readonly string[] TypedDiscardGenerals = [Discarder, ZhangLiao, Hero, Generals[3]];

    public static void ActualDiscardScopeAndOptionalClaimReplay()
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 47, PlayerCount = 4, ModeId = Mode,
            HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, content);
        game.DriveStart();
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Submit(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));

        var beforePhase = Answer(game, choice => choice.Cards.Count == 1).Cards.Single();
        var play = Next(game);
        var equip = game.GetHumanLegalActions().First(action => action.Kind == LegalActionKind.Equip);
        var armor = equip.CardId!.Value;
        Submit(game, new PlayCardCommand(0, armor, equip.TargetSeats, game.Revision, play.PromptId, equip.PlayedCardKind));
        play = Next(game);
        Submit(game, new EndPlayPhaseCommand(0, game.Revision, play.PromptId));
        Answer(game, choice => choice.Cards.SequenceEqual([armor]));
        var additionalHandDiscard = Answer(game, choice => choice.Cards.Count == 1).Cards.Single();
        Answer(game, choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");

        var returns = Next(game);
        var handDiscards = game.CardMovements.Where(m => m.From == CardLocation.Hand(0) &&
            m.To == CardLocation.DiscardPile && m.Reason == CardMoveReasons.HandLimitDiscard).Select(m => m.CardId).ToHashSet();
        handDiscards.Add(additionalHandDiscard);
        Check(returns.SkillPrompt?.SkillId == Guzheng && returns.PlayerSeat == 1 && handDiscards.Count >= 3 &&
            returns.Choices.SelectMany(c => c.Cards).ToHashSet().SetEquals(handDiscards),
            "Only the phase owner's hand discards can be returned, including a genuine discard outside hand-limit payment.");
        Check(game.CreateSnapshot(0).PendingDecision is null, "The return choice must remain private to the skill owner.");
        Answer(game, choice => choice.Cards.SequenceEqual([additionalHandDiscard]));

        var remaining = handDiscards.Where(id => id != additionalHandDiscard).Append(armor).ToHashSet();
        var child = Next(game);
        Check(child.SkillPrompt?.SkillId == Driver && child.PlayerSeat == 0 &&
            game.CreateSnapshot(0).Players[0].Hand.Any(c => c.Id == additionalHandDiscard) &&
            game.CreateCardZoneDiagnostics().Where(c => remaining.Contains(c.CardId)).All(c => c.Location == CardLocation.DiscardPile),
            "The return must be delivered and its gain child must run before asking about the remaining cards.");
        var coldChild = Restore(game, content);
        var afterReturn = Answer(game, choice => choice.Cards is [var id] && id != additionalHandDiscard).Cards.Single();
        Answer(coldChild, choice => choice.Cards.SequenceEqual([afterReturn]));
        var claim = Next(game);
        Check(claim.SkillPrompt?.SkillId == Guzheng && claim.Choices.Select(c => c.Parameters["program-action"]).ToHashSet()
            .SetEquals(["restore-phase-hand-claim", "restore-phase-hand-leave"]), "The claim needs its own take and leave choices.");
        Next(coldChild);
        Compare(game, coldChild);
        var coldClaim = Restore(coldChild, content);

        foreach (var (run, take) in new[] { (game, true), (coldClaim, false) })
        {
            Answer(run, choice => choice.Parameters["program-action"] == (take ? "restore-phase-hand-claim" : "restore-phase-hand-leave"));
            Check(Next(run) is { Kind: DecisionKind.PlayCard, PlayerSeat: 1 }, "The next player should reach Play.");
            var zones = run.CreateCardZoneDiagnostics().ToDictionary(c => c.CardId, c => c.Location);
            Check(zones[additionalHandDiscard] == CardLocation.Hand(0) && zones[beforePhase] == CardLocation.DiscardPile &&
                zones[afterReturn] == CardLocation.DiscardPile && remaining.All(id => zones[id] ==
                    (take ? CardLocation.Hand(1) : CardLocation.DiscardPile)),
                "Only the frozen phase discards may be claimed, and leaving them must preserve the completed return.");
        }

        AutomaticDiscardMovementPrecedesGuzheng(trackPhaseEnd: false);
        AutomaticDiscardMovementPrecedesGuzheng(trackPhaseEnd: true);
        TypedZhitiDiscardRemainsAvailableToGuzheng();
    }

    private static void TypedZhitiDiscardRemainsAvailableToGuzheng()
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new TypedDiscardFixture());
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 47, PlayerCount = 4, ModeId = Mode,
            HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, content);
        Submit(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral or DecisionKind.SelectFaction } setupPrompt)
        {
            if (setupPrompt.Kind == DecisionKind.SelectFaction)
                Answer(game, _ => true);
            else
                Submit(game, new SelectGeneralCommand(setupPrompt.PlayerSeat, TypedDiscardGenerals[setupPrompt.PlayerSeat], game.Revision, setupPrompt.PromptId));
        }

        Check(Next(game) is { PlayerSeat: 1, SkillPrompt.SkillId: Cuixi }, "The real foreign turn start offers Cuixi before the discard phase.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");
        var cuixiCard = Answer(game, choice => choice.Cards.Count == 1).Cards.Single();
        var earlier = game.CardMovements.Single(move => move.CardId == cuixiCard && move.Reason.Value == ZhangLiaoDiscard);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == "damage");
        Check(Next(game) is { PlayerSeat: 1, SkillPrompt.SkillId: Duorui }, "Real Cuixi damage opens Duorui for the current actor.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == "slot:Weapon");

        var play = Next(game);
        var player = game.CreateSnapshot(0).Players[0];
        var required = player.HandCount - (player.HandLimit ?? throw new InvalidOperationException("The phase actor has no hand limit."));
        Check(play is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 } && required >= 2 &&
            game.Events.Select(entry => entry.Payload).OfType<AnniversaryDuoruiLeaseEvent>().Single() is { Target: 0, Slot: EquipmentSlot.Weapon },
            "The original Play has the abolished slot and enough cards to make an ordinary hand-limit payment.");
        Submit(game, new EndPlayPhaseCommand(0, game.Revision, play.PromptId));
        var zhiti = Next(game);
        var ordinary = AutomaticPayments(game);
        Check(zhiti is { PlayerSeat: 1, SkillPrompt.SkillId: Zhiti } && game.State.Phase == TurnPhase.Discard &&
            ordinary.Length == required && earlier.From == CardLocation.Hand(1) && earlier.To == CardLocation.DiscardPile && earlier.Sequence < ordinary[0].Sequence,
            "Zhiti reaches the original foreign Discard-ended window after the ordinary payment and the outside-phase Cuixi cost.");
        var zhitiCard = game.CreateSnapshot(0).Players[0].Hand[0].Id;
        Answer(game, choice => choice.Parameters.GetValueOrDefault("source-zone") == nameof(CardZoneKind.Hand) &&
            choice.Parameters.GetValueOrDefault("slot-index") == "0");

        var offer = Next(game);
        var discard = game.CardMovements.Single(move => move.CardId == zhitiCard && move.Reason.Value == ZhangLiaoDiscard);
        var facts = game.Events.Select(entry => entry.Payload).ToArray();
        var material = facts.OfType<NativeLogicalDiscardMaterialCompletedEvent>().Single(entry => entry.CompletionSequence == discard.Sequence);
        var invocation = facts.OfType<NativeLogicalDiscardInvocationRecordedEvent>().Single(entry => entry.InvocationId == material.InvocationId);
        Check(discard.From == CardLocation.Hand(0) && discard.To == CardLocation.DiscardPile &&
            material.CardId == zhitiCard && material.From == discard.From && material.To == discard.To &&
            invocation is { InitiatorSeat: 1, ExecutorSeat: 1, SubjectSeat: 0, ActualCount: 1, HandCount: 1,
                Phase: { Kind: ActualDiscardRecoveryPhaseKind.Discard, ActorSeat: 0 } } &&
            offer is { PlayerSeat: 2, SkillPrompt.SkillId: Guzheng },
            "Zhiti records the exact native hand discard and Guzheng follows on the same Discard-ended window.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");
        var returns = Next(game);
        Check(returns is { PlayerSeat: 2, SkillPrompt.SkillId: Guzheng } &&
            returns.Choices.SelectMany(choice => choice.Cards).ToHashSet().SetEquals(ordinary.Select(move => move.CardId)),
            "Guzheng offers the actor's own hand discards for return and reserves the foreign executor's discard for the remaining claim.");
        Answer(game, choice => choice.Cards.SequenceEqual([ordinary[0].CardId]));
        var claim = Next(game);
        var phaseSelection = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Guzheng).PhaseHandDiscard;
        Check(claim is { PlayerSeat: 2, SkillPrompt.SkillId: Guzheng } &&
            phaseSelection is { Stage: PhaseHandDiscardStage.SelectingClaim } &&
            phaseSelection.Entries.Any(entry => entry.CardId == zhitiCard && entry.OriginalFrom == discard.From &&
                entry.OriginalExecutorSeat == 1 && entry.MovementSequence == discard.Sequence) &&
            phaseSelection.Entries.All(entry => entry.CardId != cuixiCard),
            "Guzheng keeps the typed Zhiti discard in its remaining phase claim and excludes the same-reason earlier cost.");

        game = Restore(game, content);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("program-action") == "restore-phase-hand-claim");
        var acquired = game.CardMovements.Where(move => move.Reason.Value == GainReason && move.To == CardLocation.Hand(2)).ToArray();
        Check(acquired.All(move => move.From == CardLocation.DiscardPile && move.Sequence > discard.Sequence) &&
            acquired.Select(move => move.CardId).Order().SequenceEqual(ordinary.Skip(1).Select(move => move.CardId).Append(zhitiCard).Order()) &&
            game.CreateSnapshot(0).Players[0].Hand.Any(item => item.Id == ordinary[0].CardId) &&
            game.CreateCardZoneDiagnostics().Single(item => item.CardId == cuixiCard).Location == CardLocation.DiscardPile,
            "Cold replay acquires exactly the remaining ordinary and Zhiti discards and leaves the outside-phase cost behind.");
    }

    private static void AutomaticDiscardMovementPrecedesGuzheng(bool trackPhaseEnd)
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture(automatic: true, trackPhaseEnd));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 47, PlayerCount = 4, ModeId = Mode,
            HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, content);
        Submit(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Submit(game, new SelectGeneralCommand(selection.PlayerSeat, AutomaticGenerals[selection.PlayerSeat], game.Revision, selection.PromptId));

        var play = Next(game);
        var owner = game.CreateSnapshot(0).Players[0];
        var limit = owner.HandLimit ?? throw new InvalidOperationException("The actual Play boundary has no hand limit.");
        var required = owner.HandCount - limit;
        Check(play is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 } && required >= 3,
            "Classic Yu Fan begins with enough excess cards for the automatic payment and Guzheng.");
        Submit(game, new EndPlayPhaseCommand(0, game.Revision, play.PromptId));

        var zongxuan = Next(game);
        Check(zongxuan is { PlayerSeat: 0, SkillPrompt.SkillId: Zongxuan } && game.State.Phase == TurnPhase.Discard &&
            !game.ResolutionStack.OfType<ProgramLifecycleTriggerWindowFrame>().Any(frame => frame.Window == SkillProgramTriggerWindow.DiscardPhaseEnded),
            "The automatic discard's original Zongxuan child waits before the phase-end window opens.");
        var paid = AutomaticPayments(game);
        Check(paid.Length == required && paid.Select(move => move.CardId).Distinct().Count() == required &&
            paid.Select(move => move.BatchId).Distinct().Count() == 1 && paid.All(move => move.To == CardLocation.DiscardPile),
            "The automatic discard pays its exact original batch once.");
        long PaymentFrameId(GameEngine run)
        {
            var child = run.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Batch.Id == paid[0].BatchId);
            Check(child.Batch.Movements.SequenceEqual(paid), "The original movement child holds the exact paid discard batch.");
            if (trackPhaseEnd)
            {
                var parent = run.ResolutionStack.OfType<ActualPhaseEndFrame>().Single();
                Check(parent is { ItemsCaptured: false, PendingDiscardPhaseEndedWindow: true,
                        Phase: { Kind: ActualDiscardRecoveryPhaseKind.Discard, ActorSeat: 0 } } &&
                    parent.InheritedMovementBatchIds.SequenceEqual([child.Batch.Id]) &&
                    child.ResumeActualPhaseEndFrameId == parent.Id && !run.ResolutionStack.OfType<ManualDiscardFrame>().Any(),
                    "Tracked automatic discard uses the actual phase to inherit its paid batch.");
                return parent.Id;
            }
            var payment = run.ResolutionStack.OfType<ManualDiscardFrame>().Single();
            Check(payment is { OwnerSeat: 0, RemainingCount: 0 } && payment.PaidCount == required &&
                payment.InheritedAutomaticMovementBatchIds?.SequenceEqual([child.Batch.Id]) == true &&
                child.ResumeManualDiscardFrameId == payment.Id,
                "Without phase-end demand, the movement child retains the fully paid discard frame.");
            return payment.Id;
        }
        var paymentFrameId = PaymentFrameId(game);
        var draw = game.CardMovements.Single(move => move.Reason.Value == $"skill-program.{Driver}.Draw");
        Check(draw.Sequence > paid[^1].Sequence &&
            draw.From == CardLocation.DrawPile && draw.To == CardLocation.Hand(0) && game.CreateSnapshot(0).Players[0].HandCount == limit + 1,
            "A genuine child draw has raised the payer's hand above the limit after the original payment.");

        game = Restore(game, content);
        Check(AutomaticPayments(game).SequenceEqual(paid) && PaymentFrameId(game) == paymentFrameId,
            "Restoring the waiting movement child preserves the exact already-paid batch.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");
        var card = paid[0].CardId;
        Answer(game, choice => choice.Parameters.GetValueOrDefault("program-action") == "discard-top-select" && choice.Cards.SequenceEqual([card]));
        Answer(game, choice => choice.Parameters.GetValueOrDefault("program-action") == "discard-top-finish");

        Check(Next(game) is { PlayerSeat: 1, SkillPrompt.SkillId: Guzheng }, "Guzheng is offered after the paid movement child returns.");
        if (trackPhaseEnd)
        {
            void CheckGuzhengParent(GameEngine run)
            {
                var parent = run.ResolutionStack.OfType<ActualPhaseEndFrame>().Single();
                var window = run.ResolutionStack.OfType<ProgramLifecycleTriggerWindowFrame>()
                    .Single(frame => frame.Window == SkillProgramTriggerWindow.DiscardPhaseEnded);
                Check(parent.Id == paymentFrameId && parent.ActiveWindowFrameId == window.Id &&
                    !parent.ItemsCaptured && !parent.PendingDiscardPhaseEndedWindow &&
                    window.ResumeDiscardActualPhaseEndFrameId == parent.Id &&
                    !run.Events.Select(item => item.Payload).OfType<ActualPhaseEndingEvent>()
                        .Any(fact => fact.BoundaryFrameId == parent.Id),
                    "The ordinary Guzheng window returns to the same original phase before it captures its ending items.");
            }
            CheckGuzhengParent(game);
            game = Restore(game, content);
            CheckGuzhengParent(game);
        }
        Answer(game, choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");
        var returns = Next(game);
        var placement = game.CardMovements.Single(move => move.Reason.Value == $"skill-program.{Zongxuan}.PutDiscardedCardsOnDrawPileTop");
        Check(placement.CardId == card && placement.From == CardLocation.DiscardPile && placement.To == CardLocation.DrawPile &&
            placement.Sequence > paid[0].Sequence && game.CreateCardZoneDiagnostics().Where(item => item.Location == CardLocation.DrawPile).MaxBy(item => item.ZoneIndex)!.CardId == card &&
            returns is { PlayerSeat: 1, SkillPrompt.SkillId: Guzheng } &&
            returns.Choices.SelectMany(choice => choice.Cards).ToHashSet().SetEquals(paid.Skip(1).Select(move => move.CardId)) &&
            AutomaticPayments(game).SequenceEqual(paid),
            "The placed original discard stays on top and is excluded from Guzheng, with no second automatic payment after the child draw.");

        Answer(game, choice => choice.Cards.SequenceEqual([paid[1].CardId]));
        Answer(game, choice => choice.Parameters.GetValueOrDefault("program-action") == "restore-phase-hand-leave");
        if (Next(game).SkillPrompt?.SkillId == Zhiyan)
            Answer(game, choice => choice.Parameters.GetValueOrDefault("program-action") == "skip");
        Check(Next(game) is { PlayerSeat: 1, Kind: DecisionKind.PlayCard } && AutomaticPayments(game).SequenceEqual(paid),
            "The original discard exit returns to normal turn flow with exactly the original payment.");
        if (trackPhaseEnd)
            Check(game.Events.Select(item => item.Payload).OfType<ActualPhaseEndedEvent>()
                .Count(fact => fact.Phase is { TurnNumber: 1, ActorSeat: 0, Kind: ActualDiscardRecoveryPhaseKind.Discard } &&
                    fact.BoundaryFrameId == paymentFrameId) == 1 &&
                !game.ResolutionStack.Any(frame => frame.Id == paymentFrameId),
                "The original actual phase ends exactly once after its Guzheng child returns.");
    }

    private static CardMovementRecord[] AutomaticPayments(GameEngine game) => game.CardMovements.Where(move =>
        move.Reason == CardMoveReasons.HandLimitDiscard && move.From == CardLocation.Hand(0)).ToArray();

    private static GameEngine Restore(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Next(restored);
        Compare(game, restored);
        return restored;
    }

    private static void Compare(GameEngine expected, GameEngine actual) =>
        Check(Enumerable.Range(0, expected.PlayerCount).All(seat => SnapshotJson.Serialize(expected.CreateSnapshot(seat)) ==
            SnapshotJson.Serialize(actual.CreateSnapshot(seat))), "Command replay must restore each seat's view at the same choice.");

    private static PendingDecision Next(GameEngine game)
    {
        for (var step = 0; step < 150; step++)
        {
            foreach (var seat in Enumerable.Range(0, game.PlayerCount))
                if (game.CreateSnapshot(seat).PendingDecision is { } prompt) return prompt;
            game.DriveAdvanceOneStep();
        }
        throw new InvalidOperationException("Classic Guzheng did not reach the next public command boundary.");
    }

    private static PromptChoice Answer(GameEngine game, Func<PromptChoice, bool> choose)
    {
        var prompt = Next(game);
        var choice = prompt.Choices.FirstOrDefault(choose) ?? throw new InvalidOperationException(
            $"No matching choice for seat {prompt.PlayerSeat} at {prompt.Kind} ({prompt.SkillPrompt?.SkillId}).");
        Submit(game, new AnswerPromptCommand(prompt.PlayerSeat, prompt.PromptId, choice.Id, game.Revision));
        return choice;
    }

    private static void Submit(GameEngine game, GameCommand command)
    {
        var result = game.Submit(command);
        Check(result.Accepted, result.Error?.Message ?? "Classic Guzheng command rejected.");
    }

    private static void Check(bool valid, string message) { if (!valid) throw new InvalidOperationException(message); }

    private sealed class Fixture(bool automatic = false, bool trackPhaseEnd = false) : IGameContentPackage
    {
        private const string PhaseDemand = "fixture:classic-guzheng-phase-demand";
        public PackageManifest Manifest { get; } = new("fixture-classic-guzheng", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            if (automatic)
                CharacterFixtureContent.Register(new WithDiscardObserver(builder), Hero, YuFan);
            else
                CharacterFixtureContent.Register(builder, Hero);
            var handCost = DiscardFrom("hand");
            var equipmentCost = DiscardFrom("equipment");
            var phaseDemand = trackPhaseEnd ? $$$"""
                {"id":"{{{PhaseDemand}}}","revision":1,"triggers":[{"id":"phase-consumer","window":"gameStarting","subject":"owner","optional":false,
                 "effects":[{"op":"skillState","target":"owner","action":"suppress","match":{"skillIds":["{{{Driver}}}"]},
                 "until":[{"event":"phaseEnded","participant":{"kind":"owner"},"phase":"discard"}]}]}]},
                """ : "";
            var rules = automatic ? $$$"""
                {"schemaVersion":{{{SkillProgramCatalog.RulesSchemaVersion}}},"skills":[{{{phaseDemand}}}{"id":"{{{Driver}}}","revision":1,"triggers":[
                    {"id":"draw-after-automatic-discard","window":"cardsMoved","subject":"owner","sourceZones":["hand"],
                     "movementOccurrence":"perOwnerBatch","movementReasons":["rule.hand-limit-discard"],"priority":100,
                     "optional":false,"usageScope":"turn","usageLimit":1,"effects":[{"op":"draw","target":"owner","amount":1}]}]}]}
                """ : $$$"""
                {"schemaVersion":{{{SkillProgramCatalog.RulesSchemaVersion}}},"skills":[{"id":"{{{Driver}}}","revision":1,"triggers":[
                    {"id":"earlier-hand-discard","window":"playPhaseStarting","subject":"owner","turnOwnerScope":"own","optional":false,
                     "usageScope":"game","usageLimit":1,"effects":[{{{handCost}}}]},
                    {"id":"phase-discards","window":"discardPhaseEnded","subject":"owner","turnOwnerScope":"own","allowOwnDiscardPhaseEnded":true,
                     "optional":false,"usageScope":"game","usageLimit":1,"effects":[{{{equipmentCost}}},{{{handCost}}}]},
                    {"id":"late-discard","window":"cardsGained","subject":"owner","destinationZones":["hand"],"movementOccurrence":"perBatch",
                     "movementReasons":["{{{GainReason}}}"],"optional":false,"effects":[{{{handCost}}}]}]}]}
                """;
            var labels = new Dictionary<string, object> { [Driver] = new { name = "弃置", description = "在指定时机弃置一张牌。" } };
            if (trackPhaseEnd)
                labels[PhaseDemand] = new { name = "阶段事实需求", description = "启用实际弃牌阶段的结束事实。" };
            var presentation = JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion, skills = labels });
            var catalog = SkillProgramCatalog.Load(rules, presentation);
            foreach (var (id, program) in catalog.Programs)
                builder.AddSkill(new(id, catalog.Presentations[id].Name, catalog.Presentations[id].Description)
                    { Program = program, ProgramPresentation = catalog.Presentations[id] });
            if (!automatic)
                builder.AddGeneral(new(Discarder, "弃牌角色", "supporter", Driver, "wei", 2));
            foreach (var id in Generals.Skip(2)) builder.AddGeneral(new(id, "其他角色", "supporter", "standard:none", "wei", 4));
            RegisterTable(builder, automatic ? AutomaticGenerals : Generals, initialHand: 8, drawCount: 0);
        }

        private static string DiscardFrom(string zone) => $$"""
            {"op":"selectAndMoveOwnedCard","target":"owner","chooserRef":{"kind":"owner"},"cardOwnerRef":{"kind":"owner"},
             "zones":["{{zone}}"],"count":1,"destination":"discardPile","awaitMovementTriggers":true}
            """;
    }

    private static void RegisterTable(IContentRegistryBuilder builder, IReadOnlyList<string> generals, int initialHand, int drawCount)
    {
        builder.AddDeck(new(Deck, "装备牌", initialHand, drawCount, []) { PhysicalCards = Enumerable.Range(0, 64)
            .Select(_ => new ContentDeckPhysicalCard("standard:bagua", Suit.Club, 7)).ToArray() });
        builder.AddMode(new(Mode, "经典固政规则场景", 4, 4, new Dictionary<string, int>
            { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 }, Deck,
            GeneralCandidateCount: 4, GeneralPoolIds: generals));
    }

    private sealed class TypedDiscardFixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-classic-guzheng-typed-discard", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero, ZhangLiao);
            builder.AddGeneral(new(Discarder, "弃牌角色", "supporter", "standard:none", "wei", 2));
            builder.AddGeneral(new(Generals[3], "其他角色", "supporter", "standard:none", "wei", 4));
            RegisterTable(builder, TypedDiscardGenerals, initialHand: 3, drawCount: 2);
        }
    }

    private sealed class WithDiscardObserver(IContentRegistryBuilder inner) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => inner.AddGeneral(general.Id == YuFan
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Driver] }
            : general);
        public void AddSkill(ContentSkillDefinition skill) => inner.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => inner.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => inner.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => inner.AddMode(mode);
    }
}
