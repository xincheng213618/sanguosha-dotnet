using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlGaoLanXizhenRecoveryOrderChecks
{
    private const string GaoLan = "ol:gao-lan", JiKang = "classic:ji-kang";
    private const string Xizhen = "ol:xizhen", Qingxian = "classic:qingxian", Wusheng = "classic:wusheng";
    private const string EndingSlash = "fixture:xizhen-ending-slash", InsertPlay = "fixture:xizhen-insert-play";
    private const string Counterspell = "fixture:xizhen-counterspell";
    private const string Mode = "identity:xizhen-recovery-order", Deck = "fixture:xizhen-recovery-order-deck";
    private const string DrawReason = "skill-program.ol:xizhen.xizhen";
    private static readonly string[] Generals = [GaoLan, JiKang, "fixture:xizhen-peer-one", "fixture:xizhen-peer-two"];

    internal static void PaidDodgeWaitsForActualQingxianBeforeDrawCold()
    {
        const int owner = 0, holder = 1;
        var (game, registry, initialHp) = StartWithMarkedJiKang();

        var slashMaterial = Player(owner).Hand.First(card => card.Kind == CardKind.Dodge);
        var dodge = Player(holder).Hand.First(card => card.Kind == CardKind.Dodge);
        var action = game.GetLegalActions(owner).Single(candidate => candidate.CardId == slashMaterial.Id &&
            candidate.Kind == LegalActionKind.Slash && candidate.TargetSeats.SequenceEqual([holder]) &&
            candidate.ConversionSource?.SkillId == Wusheng);
        var play = P(game)!;
        Accept(game, new PlayCardCommand(owner, slashMaterial.Id, action.TargetSeats, game.Revision, play.PromptId, action.PlayedCardKind)
        {
            ConversionSource = action.ConversionSource,
            AdditionalConversionSources = action.AdditionalConversionSources
        });
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: holder },
            "The real Wusheng Slash asks the marked holder to pay a physical Dodge.");
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.CardId == slashMaterial.Id);
        Answer(game, choice => choice.Cards.SequenceEqual([dodge.Id]));

        var observed = Next(game);
        var payment = game.CardMovements.Single(move => move.CardId == dodge.Id && move.Reason == CardMoveReasons.Respond);
        Require(payment.From == CardLocation.Hand(holder) && payment.To == CardLocation.Processing &&
            Facts<CardRespondedEvent>().Single() is { ResponderSeat: holder, SourceSeat: owner, EffectiveCardKind: CardKind.Dodge } response &&
            response.CardId == dodge.Id && Facts<RecoveryAppliedEvent>().Single() == new RecoveryAppliedEvent(owner, holder, 1, initialHp) &&
            Player(holder).Hp == initialHp,
            "The accepted physical Dodge has already caused exactly one real HP recovery on the original marked holder.");
        Require(observed is { PlayerSeat: holder, SkillPrompt.SkillId: Qingxian } && Draws().Length == 0,
            $"The real Qingxian recovery offer must open before Gao Lan draws; observed {observed.Kind}/{observed.SkillPrompt?.SkillId}, with {Draws().Length} Xizhen draw movements already committed.");

        var parent = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Xizhen && frame.TriggerId == "xizhen-response");
        var recovery = game.ResolutionStack.OfType<HpChangedTriggerWindowFrame>().Single(window => window.Change.ParentFrameId == parent.Id);
        Require(parent.OwnerSeat == owner && parent.WindowContext?.Window == SkillProgramTriggerWindow.CardResponseAccepted &&
            recovery.ResumeFrameId == parent.Id && recovery.Change is
                { SourceSeat: owner, TargetSeat: holder, Kind: HpChangeKind.Recovery, Amount: 1 } delta &&
            delta.HpBefore == initialHp - 1 && delta.HpAfter == initialHp &&
            Facts<ProgramBindingResolvedEvent>().All(fact => fact.FrameId != parent.Id),
            "The real recovery observer belongs to the original still-pending Xizhen response program.");

        game = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(P(game)?.PromptId == observed.PromptId && game.ResolutionStack.OfType<HpChangedTriggerWindowFrame>()
            .Any(window => window.Id == recovery.Id && window.ResumeFrameId == parent.Id && window.Change == recovery.Change) &&
            Draws().Length == 0 && Facts<RecoveryAppliedEvent>().Length == 1,
            "Cold restore retains the actual recovery and Qingxian prompt before any Xizhen draw.");
        Skip(game);
        Settle(game);

        var drawn = Draws();
        var hand = Player(owner).Hand.Select(card => card.Id).ToHashSet();
        Require(drawn.Length == 2 && drawn.Select(move => move.CardId).Distinct().Count() == 2 &&
            drawn.All(move => move.Sequence > payment.Sequence && move.From == CardLocation.DrawPile &&
                move.To == CardLocation.Hand(owner) && hand.Contains(move.CardId)),
            "When the real recovery child returns, the fully recovered holder yields exactly two physical cards to Gao Lan on the original program.");
        Require(Facts<RecoveryAppliedEvent>().Length == 1 && Facts<DamageAppliedEvent>().Length == 1 &&
            Facts<CardUseFinishedEvent>().Count(fact => fact.ResolutionId == use.Id && fact.CardId == slashMaterial.Id) == 1 &&
            Facts<ProgramBindingResolvedEvent>().Count(fact => fact.FrameId == parent.Id && fact.Completed) == 1 &&
            game.CardMovements.Count(move => move.CardId == dodge.Id && move.Reason == CardMoveReasons.ResponseFinished) == 1,
            "Cold continuation finishes the paid response, original Slash and Xizhen once without inflicting Slash damage.");

        T[] Facts<T>() where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();
        PlayerSnapshot Player(int seat) => game.CreateSnapshot(seat).Players[seat];
        CardMovementRecord[] Draws() => game.CardMovements.Where(move => move.Reason.Value == DrawReason).ToArray();
    }

    internal static void EndingSlashDoesNotPayPlayXizhenCold() => VerifyLaterPhaseResponse(EndingSlash);

    internal static void InsertedPlayDoesNotPayEarlierPlayXizhenCold() => VerifyLaterPhaseResponse(InsertPlay);

    internal static void DirectTrickReplyPaysButCounterToForeignNullificationDoesNotCold() => VerifyCounterspellChain(foreignRoot: false);

    internal static void ReplyToGaoLanNullificationPaysWithForeignRootCold() => VerifyCounterspellChain(foreignRoot: true);

    private static void VerifyCounterspellChain(bool foreignRoot)
    {
        const int owner = 0, holder = 1, other = 2, secondSeat = 3;
        var (game, registry, initialHp) = StartWithMarkedJiKang(Counterspell);
        var originalTurn = game.State.TurnNumber;
        var firstSeat = foreignRoot ? owner : other;
        var rootActor = foreignRoot ? other : owner;
        CardMovementRecord[] Draws() => game.CardMovements.Where(move => move.Reason.Value == DrawReason).ToArray();
        int CounterspellInHand(int seat) => game.CreateSnapshot(seat).Players[seat].Hand.First(card => card.Kind == CardKind.Nullification).Id;
        void Pass() => Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "pass");
        void Respond(int card) => Answer(game, choice => choice.Cards.SequenceEqual([card]) &&
            choice.Parameters.GetValueOrDefault("response") == "nullification");

        var play = P(game)!;
        if (foreignRoot)
            Accept(game, new UseProgramSkillCommand(owner, Counterspell, "foreign-duel", [], [other], game.Revision, play.PromptId));
        else
        {
            var material = CounterspellInHand(owner);
            var duel = game.GetLegalActions(owner).Single(action => action.CardId == material && action.PlayedCardKind == CardKind.Duel &&
                action.ConversionSource?.SkillId == Counterspell && action.TargetSeats.SequenceEqual([other]));
            Accept(game, new PlayCardCommand(owner, material, duel.TargetSeats, game.Revision, play.PromptId, CardKind.Duel)
            { ConversionSource = duel.ConversionSource });
        }

        var first = CounterspellInHand(firstSeat);
        var second = CounterspellInHand(secondSeat);
        var initialWindow = SeekResponse(firstSeat, first, depth: 0);
        var root = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == initialWindow.ParentFrameId);
        Require(root.Action is { Type: CardActionType.Use, EffectiveKind: CardKind.Duel } trick && trick.ActorSeat == rootActor &&
            root.TargetSeats.SequenceEqual([foreignRoot ? owner : other]),
            "The actual Duel root has the expected actor, with Gao Lan's original marked Ji Kang outside this Duel.");
        Respond(first);
        if (!foreignRoot)
        {
            Require(Next(game) is { PlayerSeat: holder, SkillPrompt.SkillId: Qingxian } && Draws().Length == 0 &&
                Facts<RecoveryAppliedEvent>(game).SequenceEqual([new RecoveryAppliedEvent(owner, holder, 1, initialHp)]),
                "A direct response to Gao Lan's actual Play card recovers the original marked holder before drawing.");
            Skip(game);
        }

        var beforeCounter = SeekResponse(secondSeat, second, depth: 1);
        var firstAction = beforeCounter.ResponseRuleNode?.Action;
        var firstRecorded = Facts<ActualCardActionRecordedEvent>(game).Single(record => record.Action.ActionId == firstAction?.ActionId);
        var rootRecorded = Facts<ActualCardActionRecordedEvent>(game).Single(record => record.Action.ActionId == root.Action!.ActionId);
        Require(beforeCounter.Id == initialWindow.Id && beforeCounter.ParentFrameId == root.Id && beforeCounter.EffectNullified &&
            beforeCounter.ResponseRuleNode?.ChainDepth == 1 && firstAction is
                { Type: CardActionType.Response, EffectiveKind: CardKind.Nullification, PhysicalCards: [{ CardId: var paidFirst }] } &&
            firstAction.ActorSeat == firstSeat && paidFirst == first && firstAction.ParentActionId == root.Action!.ActionId &&
            firstRecorded is { Phase: TurnPhase.Play, TurnOwner: owner, IsSelfNativeResponseUse: true } &&
            firstRecorded.ActualTurn == originalTurn && firstRecorded.PlayPhaseInstanceId == rootRecorded.PlayPhaseInstanceId &&
            Draws().Length == (foreignRoot ? 0 : 2) && game.CreateSnapshot(holder).Players[holder].Hp == initialHp - (foreignRoot ? 1 : 0),
            "The first genuine response has flipped the same native window. Only a direct response to Gao Lan's own root paid Xizhen.");

        var prompt = P(game)!;
        var stack = JsonSerializer.Serialize(game.ResolutionStack);
        game = Cold(game, registry);
        Require(P(game)?.PromptId == prompt.PromptId && JsonSerializer.Serialize(game.ResolutionStack) == stack,
            "Cold replay preserves the accepted first counterspell and the exact offer to answer it.");
        Respond(second);
        var next = Next(game);
        if (next is { PlayerSeat: holder, SkillPrompt.SkillId: Qingxian })
        {
            Require(foreignRoot && Draws().Length == 0 && Facts<RecoveryAppliedEvent>(game)
                .SequenceEqual([new RecoveryAppliedEvent(owner, holder, 1, initialHp)]),
                "When the foreign root's first counterspell is Gao Lan's own, answering it recovers the original holder before drawing.");
            Skip(game);
            next = Next(game);
        }
        for (var step = 0; step < 24 &&
            (next.Kind is DecisionKind.Nullification or DecisionKind.RespondSlash); step++)
        {
            if (next.Kind == DecisionKind.Nullification)
                Pass();
            else
                Answer(game, choice => choice.Cards.Count == 0);
            next = Next(game);
        }

        var answers = Facts<NullificationRespondedEvent>(game).Where(fact => fact.WindowFrameId == initialWindow.Id).ToArray();
        var secondAction = Facts<CardActionAcceptedEvent>(game).Single(fact => fact.Action is
            { Type: CardActionType.Response, EffectiveKind: CardKind.Nullification, ActorSeat: secondSeat, PhysicalCards: [{ CardId: var card }] } &&
            card == second).Action;
        Require(next is { PlayerSeat: owner, Kind: DecisionKind.PlayCard } && game.State.TurnNumber == originalTurn &&
            answers is [{ ChainDepth: 1, EffectNullified: true } opened, { ChainDepth: 2, EffectNullified: false } backed] &&
            opened.ResponderSeat == firstSeat && opened.NullificationCardId == first &&
            backed.ResponderSeat == secondSeat && backed.NullificationCardId == second &&
            secondAction.ParentActionId == root.Action!.ActionId && secondAction.ActionId != firstAction!.ActionId &&
            Facts<NullificationResolvedEvent>(game).Single(fact => fact.WindowFrameId == initialWindow.Id) is
                { EffectNullified: false, ChainDepth: 2 } resolved && resolved.ResolutionId == root.Id &&
            Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == root.Id) == 1 &&
            new[] { first, second }.All(card => game.CardMovements.Count(move => move.CardId == card &&
                move.From == CardLocation.Processing && move.To == CardLocation.DiscardPile && move.Reason == CardMoveReasons.NullificationFinished) == 1),
            "Both physical counterspells settle on the original native window, flip it twice and complete the exact root Duel once.");

        var draws = Draws();
        var recoveries = Facts<RecoveryAppliedEvent>(game);
        Require(draws.Length == 2 && draws.All(move => move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(owner)) &&
            recoveries.SequenceEqual([new RecoveryAppliedEvent(owner, holder, 1, initialHp)]),
            $"Only the response to Gao Lan's own directly answered card pays Xizhen. Foreign root {foreignRoot}, draws {draws.Length}, recoveries {recoveries.Length}.");

        NullificationWindowFrame SeekResponse(int seat, int card, int depth)
        {
            var pending = Next(game);
            for (var step = 0; step < 4 && pending is { Kind: DecisionKind.Nullification } && pending.PlayerSeat != seat; step++)
            {
                Pass();
                pending = Next(game);
            }
            Require(pending is { Kind: DecisionKind.Nullification } && pending.PlayerSeat == seat &&
                pending.Choices.Any(choice => choice.Cards.SequenceEqual([card]) && choice.Parameters.GetValueOrDefault("response") == "nullification"),
                $"The actual chain must offer depth {depth} to seat {seat}; got {pending.Kind}/{pending.PlayerSeat}/{pending.SkillPrompt?.SkillId}.");
            var window = game.ResolutionStack.OfType<NullificationWindowFrame>().Single();
            Require(window.ChainDepth == depth, $"The native response must be at depth {depth}; got {window.ChainDepth}.");
            return window;
        }
    }

    private static void VerifyLaterPhaseResponse(string driver)
    {
        const int owner = 0, holder = 1;
        var (game, registry, initialHp) = StartWithMarkedJiKang(driver);
        var issuingTurn = game.State.TurnNumber;
        Accept(game, new EndPlayPhaseCommand(owner, game.Revision, P(game)!.PromptId));
        Require(Next(game) is { PlayerSeat: owner, SkillPrompt.SkillId: var skill } && skill == driver,
            "The actual phase continuation asks Gao Lan for the declared test action's target.");
        Answer(game, choice => choice.Targets.SequenceEqual([driver == InsertPlay ? owner : holder]));

        if (driver == InsertPlay)
        {
            var next = Next(game);
            if (next.SkillPrompt?.SkillId == Xizhen)
            {
                Skip(game);
                next = Next(game);
            }
            Require(next is { PlayerSeat: owner, Kind: DecisionKind.PlayCard } && Facts<ProgramPhaseScheduledEvent>(game)
                .Single(fact => fact.SkillId == InsertPlay) is { OwnerSeat: owner, Phase: TurnPhase.Play, Started: true },
                "A separate inserted Play is actually running in the original turn without any second Xizhen accepted.");
            var material = game.CreateSnapshot(owner).Players[owner].Hand.First(card => card.Kind == CardKind.Dodge);
            var slash = game.GetLegalActions(owner).Single(action => action.CardId == material.Id && action.Kind == LegalActionKind.Slash &&
                action.TargetSeats.SequenceEqual([holder]) && action.ConversionSource?.SkillId == Wusheng);
            Accept(game, new PlayCardCommand(owner, material.Id, slash.TargetSeats, game.Revision, next.PromptId, slash.PlayedCardKind)
            { ConversionSource = slash.ConversionSource, AdditionalConversionSources = slash.AdditionalConversionSources });
        }

        var response = Next(game);
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.CardKind == CardKind.Slash);
        var dodge = game.CreateSnapshot(holder).Players[holder].Hand.First(card => card.Kind == CardKind.Dodge);
        Require(response is { PlayerSeat: holder, Kind: DecisionKind.RespondDodge } && game.State.TurnNumber == issuingTurn &&
            response.Choices.Any(choice => choice.Cards.SequenceEqual([dodge.Id])) &&
            use.Action is { Type: CardActionType.Use, ActorSeat: owner } action && use.TargetSeats.SequenceEqual([holder]) &&
            Facts<CardActionAcceptedEvent>(game).Any(fact => fact.Action.ActionId == action.ActionId) &&
            Facts<PlayerMarkerChangedEvent>(game).Count(fact => fact.Marker == PlayerMarkerKind.XiZhen && fact.Delta > 0) == 1 &&
            (driver == InsertPlay ? game.State.Phase == TurnPhase.Play :
                game.State.Phase != TurnPhase.Play && game.ResolutionStack.OfType<TurnEndingBoundaryFrame>()
                    .Any(window => window.OwnerSeat == owner)),
            "A real accepted Slash by Gao Lan is waiting for the marked Ji Kang's physical Dodge outside the issuing Play.");

        game = Cold(game, registry);
        Require(P(game)?.PromptId == response.PromptId, "Cold restore preserves the same native Dodge choice and use.");
        Answer(game, choice => choice.Cards.SequenceEqual([dodge.Id]));
        var after = Next(game);
        var paid = Facts<CardActionAcceptedEvent>(game).Single(fact => fact.Action.Type == CardActionType.Response &&
            fact.Action.ParentActionId == use.Action!.ActionId).Action;
        Require(paid.ActorSeat == holder && paid.OpponentSeat == owner && paid.PhysicalCards.Single() is
            { From: { Zone: CardZoneKind.Hand, OwnerSeat: holder }, CardKind: CardKind.Dodge } cost && cost.CardId == dodge.Id &&
            game.CardMovements.Count(move => move.CardId == dodge.Id && move.Reason == CardMoveReasons.Respond) == 1,
            "The restored responder pays exactly the selected physical Dodge on Gao Lan's original accepted Slash.");
        Require(game.CreateSnapshot(holder).Players[holder].Hp == initialHp - 1 && !Facts<RecoveryAppliedEvent>(game).Any() &&
            game.CardMovements.All(move => move.Reason.Value != DrawReason),
            $"An accepted response outside the issuing Play cannot pay Xizhen again. Actual HP {game.CreateSnapshot(holder).Players[holder].Hp}, " +
            $"next prompt {after.Kind}/{after.SkillPrompt?.SkillId}, Xizhen draws {game.CardMovements.Count(move => move.Reason.Value == DrawReason)}.");
        Require(Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == use.Id) == 1 &&
            game.CardMovements.Count(move => move.CardId == dodge.Id && move.Reason == CardMoveReasons.ResponseFinished) == 1,
            "The original Slash and its exact physical response finish once.");
    }

    private static (GameEngine Game, ContentRegistry Registry, int InitialHp) StartWithMarkedJiKang(string? driver = null)
    {
        const int owner = 0, holder = 1;
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(driver));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 17, PlayerCount = 4, HumanSeat = owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));

        var opening = P(game)!;
        var initialHp = game.CreateSnapshot(holder).Players[holder].Hp;
        Require(opening is { PlayerSeat: owner, SkillPrompt.SkillId: Xizhen } && initialHp == game.CreateSnapshot(holder).Players[holder].MaxHp,
            "Gao Lan offers the real first Play Xizhen with a full-health Ji Kang.");
        Activate(game);
        Require(Next(game) is { PlayerSeat: owner, SkillPrompt.SkillId: Xizhen }, "Xizhen asks for its original other target.");
        Answer(game, choice => choice.Targets.SequenceEqual([holder]));
        Require(Next(game) is { PlayerSeat: owner, SkillPrompt.SkillId: Xizhen }, "Xizhen lets Gao Lan choose the real virtual Duel.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "duel");

        Require(Next(game) is { PlayerSeat: holder, SkillPrompt.SkillId: Qingxian } &&
            Facts<DamageAppliedEvent>(game).Single() is { SourceSeat: owner, TargetSeat: holder, Amount: 1 } wound &&
            wound.RemainingHp == initialHp - 1 && game.CreateSnapshot(holder).Players[holder].Hp == wound.RemainingHp,
            "The virtual Duel wounds Ji Kang by one and offers his real damage Qingxian.");
        Skip(game);
        Settle(game);
        Require(Facts<PlayerMarkerChangedEvent>(game).Single(fact => fact.Marker == PlayerMarkerKind.XiZhen) is
            { PlayerSeat: holder, SkillOwnerSeat: owner, Delta: 1, Count: 1 },
            "The resolved Duel issues Xizhen's original marker to its wounded target.");
        return (game, registry, initialHp);
    }

    private static T[] Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry) =>
        GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);

    private static PendingDecision Next(GameEngine game)
    {
        Reach(game, _ => true);
        return P(game)!;
    }

    private sealed class Fixture(string? driver) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-xizhen-recovery-order", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            if (driver is not null)
            {
                var body = driver switch
                {
                    Counterspell => """
                        "viewAs":[{"id":"duel","inputKinds":["nullification"],"inputSuits":[],"outputKind":"duel","forPlay":true,"forResponse":false,"useOnly":true,"singleCardTrickUse":true}],
                        "activations":[{"id":"foreign-duel","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving","usesPerTurn":null,"usesPerPhase":2,"effects":[{"op":"useSelectedActorDuel","target":"owner"}]}]
                        """,
                    InsertPlay => """
                        "triggers":[{"id":"insert","window":"playEnding","subject":"owner","optional":false,"usageScope":"game","usageLimit":1,"effects":[{"op":"selectTarget","target":"owner","targetKind":"currentTurnPlayer"},{"op":"insertPhase","target":"selectedTarget","phase":"play","phaseContinuation":"beforeNormalPreparation"}]}]
                        """,
                    _ => """
                        "triggers":[{"id":"slash","window":"turnEnding","subject":"owner","optional":false,"usageScope":"game","usageLimit":1,"effects":[{"op":"selectTarget","target":"owner","targetKind":"otherLiving"},{"op":"useVirtualSlash","target":"selectedTarget"}]}]
                        """
                };
                var presentation = JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object> { [driver] = new { name = "阶段见证", description = "由原生阶段发起一项规则动作。" } } });
                var catalog = SkillProgramCatalog.LoadCurrent(
                    $$$"""
                    {"skills":[{"id":"{{{driver}}}","revision":1,
                      {{{body}}}
                    }]}
                    """, presentation);
                builder.AddSkill(new(driver, "阶段见证", "由原生阶段发起一项规则动作。")
                { Program = catalog.Programs[driver], ProgramPresentation = catalog.Presentations[driver] });
            }
            CharacterFixtureContent.Register(new GaoLanBuilder(builder, driver), GaoLan, JiKang, "classic:guan-yu");
            foreach (var peer in Generals.Skip(2))
                builder.AddGeneral(new(peer, "同桌", "supporter", "standard:none", "wei", 6));
            var (deckName, cardId, suit) = driver == Counterspell
                ? ("固定梅花无懈", "standard:nullification", Suit.Club)
                : ("固定红桃闪", "standard:dodge", Suit.Heart);
            builder.AddDeck(new(Deck, deckName, InitialHandSize: 4, DrawPerTurn: 0, [])
            {
                PhysicalCards = Enumerable.Range(0, 24).Select(index => new ContentDeckPhysicalCard(cardId, suit, index % 13 + 1)).ToArray()
            });
            builder.AddMode(new(Mode, "袭阵回复回返", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class GaoLanBuilder(IContentRegistryBuilder inner, string? driver) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => inner.AddGeneral(general.Id == GaoLan
            ? general with { AdditionalSkillIds = driver is null
                ? [.. general.AdditionalSkillIds ?? [], Wusheng]
                : [.. general.AdditionalSkillIds ?? [], Wusheng, driver] }
            : general);
        public void AddSkill(ContentSkillDefinition skill) => inner.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => inner.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => inner.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => inner.AddMode(mode);
    }
}
