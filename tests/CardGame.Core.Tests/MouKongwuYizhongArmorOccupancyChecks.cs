using System.Globalization;
using CardGame.Content.Standard;
using CardGame.Core;

using static BoundaryLiDianChecks;

internal static class MouKongwuYizhongArmorOccupancyChecks
{
    private const int Attacker = 0, Defender = 1, Caster = 2;
    private const string Hero = "mou:hu-che-er", Kongwu = "mou:kongwu";
    private const string Weishu = "ol:weishu", WeishuHolder = "fixture:kongwu-weishu-holder";
    private const string ChariotCard = "guandu:equipment-thunder-chariot", ChariotSkill = "guandu:thunder-chariot";
    private const string KongwuDiscard = "skill-program.mou:kongwu.discard", WeishuDiscard = "skill-program.ol:weishu.outside-phase-discard";
    private const string Mode = "identity:classic-kongwu-yizhong", Deck = "fixture:kongwu-yizhong";
    private static readonly string[] Generals =
        ["fixture:kongwu-attacker", "classic:yu-jin", Hero, "fixture:kongwu-peer"];
    private static readonly string[] WeishuGenerals = [Hero, WeishuHolder, Generals[Attacker], Generals[3]];

    internal static void DisabledArmorStillOccupiesYizhongSlotCold()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        VerifyBlackSlash(registry, equipArmor: false);
        VerifyBlackSlash(registry, equipArmor: true);
        VerifyTypedKongwuDiscardOffersWeishu(equipChariot: false);
        VerifyTypedKongwuDiscardOffersWeishu(equipChariot: true);
    }

    private static void VerifyTypedKongwuDiscardOffersWeishu(bool equipChariot)
    {
        const int owner = 0, victim = 1;
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(weishu: true, equipChariot: equipChariot));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = true, AdvanceAfterHumanCommands = false
        }, registry);
        PendingDecision Next()
        {
            Reach(game, _ => true);
            return P(game)!;
        }

        Accept(game, new StartGameCommand());
        while (Next() is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, WeishuGenerals[selection.PlayerSeat], game.Revision, selection.PromptId));
        var play = Next();
        var victimHand = game.CreateSnapshot(victim).Players[victim].Hand;
        Require(play is { PlayerSeat: owner, Kind: DecisionKind.PlayCard } && victimHand.Count == 3 &&
            victimHand.All(card => card.Suit == (equipChariot ? Suit.Diamond : Suit.Club)),
            "Kongwu begins in its own actual Play with three same-suit cards held by the foreign Weishu owner.");
        int? chariot = null;
        if (equipChariot)
        {
            var hand = game.CreateSnapshot(owner).Players[owner].Hand;
            var equip = game.GetLegalActions(owner).First(action => action.Kind == LegalActionKind.Equip &&
                hand.Any(card => card.Id == action.CardId && card.Kind == CardKind.ThunderChariot));
            chariot = equip.CardId!.Value;
            Accept(game, new PlayCardCommand(owner, chariot.Value, equip.TargetSeats, game.Revision, play.PromptId));
            play = Next();
            Require(play is { PlayerSeat: owner, Kind: DecisionKind.PlayCard } &&
                game.CreateSnapshot(owner).Players[owner].Equipment is [{ Id: var equipped, Kind: CardKind.ThunderChariot,
                    Suit: Suit.Diamond, Rank: 9 }] && equipped == chariot &&
                game.CardMovements.Single(move => move.CardId == chariot && move.Reason == CardMoveReasons.EquipmentEnter)
                    .To == CardLocation.Equipment(owner),
                "The ordinary play command equips the physical Diamond-nine Thunder Chariot before Kongwu.");
        }

        Accept(game, new UseProgramSkillCommand(owner, Kongwu, "show-hand", [], [], game.Revision, play.PromptId));
        Require(Next() is { PlayerSeat: owner, SkillPrompt.SkillId: Kongwu }, "Kongwu must publish its real selection.");
        Answer(game, choice => choice.Targets.SequenceEqual([victim]));
        Require(Next() is { PlayerSeat: owner, SkillPrompt.SkillId: Kongwu }, "Kongwu must publish the original hidden hand slots.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("slot-index") == "0");

        var reaction = Next();
        var discards = game.CardMovements.Where(move => move.Reason.Value == KongwuDiscard).ToArray();
        var facts = game.Events.Select(entry => entry.Payload).ToArray();
        var invoice = facts.OfType<NativeLogicalDiscardInvocationRecordedEvent>().Single(entry => entry.Reason.Value == KongwuDiscard);
        Require(game.State.Phase == TurnPhase.Play && discards.Length == victimHand.Count &&
            discards.Select(move => move.CardId).ToHashSet().SetEquals(victimHand.Select(card => card.Id)) &&
            discards.All(move => move.From == CardLocation.Hand(victim) && move.To == CardLocation.DiscardPile && move.BatchId == discards[0].BatchId) &&
            invoice is { InitiatorSeat: owner, ExecutorSeat: victim, SubjectSeat: victim, ActualCount: 3, HandCount: 3,
                Phase: { Kind: ActualDiscardRecoveryPhaseKind.Play, ActorSeat: owner } },
            "Kongwu really discards the victim's three same-suit originals as one typed batch in the caster's Play.");
        Require(reaction is { PlayerSeat: victim, SkillPrompt.SkillId: Weishu, IsPrivate: true } &&
            reaction.Choices.All(choice => choice.Parameters.GetValueOrDefault("branch") == "discard-card") &&
            Enumerable.Range(0, game.PlayerCount).Where(seat => seat != victim).All(seat =>
                game.CreateSnapshot(seat).PendingDecision?.PromptId != reaction.PromptId),
            $"The foreign hand owner receives the sole private Weishu settlement for the typed discard batch. Next prompt: {reaction.Prompt}");
        var receipt = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Weishu).OutsidePhaseDrawDiscard;
        Require(receipt is { OriginalPhase: { } phase } && phase == invoice.Phase && receipt.OriginalBatchId == discards[0].BatchId &&
            receipt.OriginalDiscards.Select(entry => (entry.CardId, entry.MovementSequence, entry.OriginalFrom)).SequenceEqual(
                discards.Select(move => (move.CardId, (long)move.Sequence, move.From))),
            "The pending Weishu receipt freezes the exact original card entries and foreign Play token.");

        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold replay preserves the original typed batch and the private settlement choice.");
        var restoredFrame = restored.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Weishu);
        Require(restored.GetRuntimeModule<CardGame.Core.EngineOwners.CoreGameEngineOutsidePhaseDrawDiscardObserversRuntime>()
            .ValidOutsidePhaseDrawDiscardReceipt(restoredFrame),
            "The restored observer validates the same original typed discard entries on the owning response frame.");
        game = restored;
        var paid = chariot ?? game.CreateSnapshot(owner).Players[owner].Hand[0].Id;
        var source = equipChariot ? CardLocation.Equipment(owner) : CardLocation.Hand(owner);
        var destination = equipChariot ? CardLocation.OutsideGame : CardLocation.DiscardPile;
        var choice = Next().Choices.Single(item => item.Targets.SequenceEqual([owner]) &&
            item.Parameters.GetValueOrDefault("source-zone") == source.Zone.ToString() &&
            item.Parameters.GetValueOrDefault("slot-index") == "0");
        Require(equipChariot ? choice.Cards.SequenceEqual([paid]) : choice.Cards.Count == 0,
            "The published choice identifies the public equipped chariot or preserves the opaque foreign hand slot.");
        Answer(game, item => item.Id == choice.Id);
        var resumed = Next();
        var payment = game.CardMovements.Single(move => move.Reason.Value == WeishuDiscard);
        var paymentFacts = game.Events.Select(entry => entry.Payload).ToArray();
        var issued = paymentFacts.OfType<OutsidePhaseDrawDiscardMovementIssuedEvent>().Single(entry => entry.FrameId == restoredFrame.Id);
        var completed = paymentFacts.OfType<OutsidePhaseDrawDiscardCompletedEvent>().Single(entry => entry.FrameId == restoredFrame.Id);
        Require(resumed is { PlayerSeat: owner, Kind: DecisionKind.PlayCard } && payment.CardId == paid &&
            payment.From == source && payment.To == destination && payment.Sequence > discards[^1].Sequence &&
            issued.ActualCount == 1 && issued.BatchId == payment.BatchId && issued.SequenceAfter == payment.Sequence &&
            issued.PaidMaterial?.CardId == paid && completed.ActualCount == 1 &&
            paymentFacts.OfType<OutsidePhaseDrawDiscardStartedEvent>().Count(entry =>
                entry.Source.SkillId == Weishu && entry.Op == SkillProgramEffectOp.DiscardAfterActualOutsideDiscard) == 1,
            "Weishu pays the chosen physical card once and then returns to Kongwu's original Play.");
        if (equipChariot)
        {
            Require(game.CreateCardZoneDiagnostics().Single(card => card.CardId == paid).Location == CardLocation.OutsideGame &&
                game.CardMovements.Count(move => move.CardId == paid && move.From == source) == 1 &&
                game.CardMovements.All(move => move.CardId != paid || move.To != CardLocation.DiscardPile) &&
                paymentFacts.OfType<GuanduChariotDestroyedEvent>().Count(entry =>
                    entry.CardId == paid && entry.MovementSequence == payment.Sequence) == 1,
                "Weishu destroys the single equipped chariot directly in OutsideGame and records its one matching destruction fact.");
            var settled = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
            Require(settled.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
                SnapshotJson.Serialize(settled.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
                "Cold replay reproduces the settled chariot destruction and resumed Play for every seat.");
        }
    }

    private static void VerifyBlackSlash(ContentRegistry registry, bool equipArmor)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = Attacker, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = true, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        ReachBoundary(prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Attacker });
        EndPlay(Attacker);
        ReachBoundary(prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Defender });
        int? armorId = null;
        if (equipArmor)
        {
            var equip = game.GetLegalActions(Defender).First(action => action.Kind == LegalActionKind.Equip &&
                Player(Defender).Hand.Any(card => card.Id == action.CardId && card.Kind == CardKind.RenwangShield));
            armorId = equip.CardId!.Value;
            Accept(game, new PlayCardCommand(Defender, armorId.Value, equip.TargetSeats, game.Revision, P(game)!.PromptId));
            ReachBoundary(prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Defender });
            Require(Player(Defender).Equipment is [{ Kind: CardKind.RenwangShield, Id: var equipped }] && equipped == armorId,
                "Classic Yu Jin equips the exact physical Renwang Shield through the ordinary play command.");
        }
        EndPlay(Defender);
        ReachBoundary(prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Caster });
        Accept(game, new UseProgramSkillCommand(Caster, Kongwu, "show-hand", [], [], game.Revision, P(game)!.PromptId));
        ReachBoundary(prompt => prompt.SkillPrompt?.SkillId == Kongwu &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("branch") == "target"));
        Answer(game, choice => choice.Targets.SequenceEqual([Defender]));
        ReachBoundary(prompt => prompt.SkillPrompt?.SkillId == Kongwu &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("branch") == "hand"));
        var hand = Player(Defender).Hand.ToArray();
        var slot = Array.FindIndex(hand, card => card.Kind == CardKind.RenwangShield);
        Require(slot >= 0 && hand.Any(card => card.Kind == CardKind.Dodge),
            $"Yu Jin retains a physical Club armor to reveal and a Heart Dodge to respond. Held {string.Join(", ", hand.Select(card => card.Kind))}.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("slot-index") == slot.ToString(CultureInfo.InvariantCulture));
        if (equipArmor)
        {
            ReachBoundary(prompt => prompt is { Kind: DecisionKind.RespondDodge, PlayerSeat: Defender, SourceSeat: Caster });
            Answer(game, IsDecline);
        }
        ReachBoundary(prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Caster });
        var paid = Facts<MouHuCheErCompletedEvent>().Single();
        Require(paid is { Source.OwnerSeat: Caster, Target: Defender } &&
            Facts<MouHuCheErCountedEvent>().Single().Count == (equipArmor ? 1 : 0) &&
            Facts<MouHuCheErDiscardedEvent>().Any(fact => fact.CardId == hand[slot].Id),
            "Kongwu pays its original reveal and real discards before resolving the actual remaining equipment category.");
        EndPlay(Caster);
        ReachBoundary(prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: 3 });
        EndPlay(3);
        ReachBoundary(prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Attacker });

        var debt = Facts<MouHuCheErDebtEvent>().Single();
        var restriction = Facts<SkillStateChangedEvent>().Single(fact =>
            fact.Origin?.FrameId == paid.FrameId && fact.Action == SkillStateAction.Suppress);
        Require(debt.FrameId == paid.FrameId && debt.Target == Defender && restriction.Seat == Defender &&
            Facts<SkillStateExpiredEvent>().All(fact => fact.Origin != restriction.Origin) &&
            Player(Defender).Equipment.Select(card => card.Id).SequenceEqual(armorId is { } id ? [id] : []) &&
            Player(Defender).Hand.Any(card => card.Kind == CardKind.Dodge),
            "The original Kongwu restriction is active when the other seat can use its ordinary Slash.");
        Cold();

        var health = Player(Defender).Hp;
        var priorHits = Facts<DamageAppliedEvent>().Count;
        var priorNullifications = Facts<YizhongNullifiedEvent>().Count;
        var slash = game.GetLegalActions(Attacker).First(action => action.Kind == LegalActionKind.Slash &&
            action.TargetSeats.SequenceEqual([Defender]) && Player(Attacker).Hand.Any(card =>
                card.Id == action.CardId && card.Kind == CardKind.Slash && card.Suit == Suit.Spade));
        var slashId = slash.CardId!.Value;
        Accept(game, new PlayCardCommand(Attacker, slashId, slash.TargetSeats, game.Revision, P(game)!.PromptId, slash.PlayedCardKind));
        var result = ReachBoundary(prompt => prompt is { Kind: DecisionKind.RespondDodge, PlayerSeat: Defender, SourceSeat: Attacker }
            or { Kind: DecisionKind.PlayCard, PlayerSeat: Attacker });
        if (equipArmor)
        {
            Require(result is { Kind: DecisionKind.RespondDodge, IncomingCard: CardKind.Slash },
                $"A disabled Renwang Shield still occupies the armor slot, so Yizhong must leave the physical black Slash answerable. Found {result.Kind} and {Facts<YizhongNullifiedEvent>().Count - priorNullifications} Yizhong nullifications.");
            var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.CardId == slashId);
            var response = game.ResolutionStack.OfType<ResponseWindowFrame>().Single(frame => frame.ParentFrameId == use.Id);
            Require(use.TargetSeats.SequenceEqual([Defender]) && response.RequiredCardKind == CardKind.Dodge &&
                result.Choices.Any(choice => choice.Cards.Any(card => Player(Defender).Hand.Any(dodge => dodge.Id == card && dodge.Kind == CardKind.Dodge))) &&
                Player(Defender).Equipment.Single().Id == armorId && Player(Defender).Hp == health &&
                Facts<ArmorEffectAppliedEvent>().All(fact => fact.ResolutionId != use.Id),
                "The original black Slash awaits a real Dodge from Yu Jin while the disabled physical armor remains equipped.");
            Cold();
            Answer(game, IsDecline);
            ReachBoundary(prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Attacker });
        }
        else
        {
            Require(result.Kind == DecisionKind.PlayCard, "With an empty armor slot, Yizhong nullifies the black Slash before Dodge.");
        }

        var finished = Facts<CardUseFinishedEvent>().Single(fact => fact.CardId == slashId);
        var hits = Facts<DamageAppliedEvent>().Skip(priorHits).ToArray();
        var nullified = Facts<YizhongNullifiedEvent>().Skip(priorNullifications).ToArray();
        Require(equipArmor
                ? Player(Defender).Hp == health - 1 && hits is [{ Amount: 1, SourceSeat: Attacker, TargetSeat: Defender }] &&
                    hits[0].SourceCardUseResolutionId == finished.ResolutionId && nullified.Length == 0
                : Player(Defender).Hp == health && hits.Length == 0 &&
                    nullified.SequenceEqual([new(finished.ResolutionId, Attacker, Defender, CardKind.Slash)]),
            "Only the actual empty armor slot invokes Yizhong against the original physical black Slash.");

        PlayerSnapshot Player(int seat) => game.CreateSnapshot(seat).Players[seat];
        IReadOnlyList<T> Facts<T>() where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();
        void EndPlay(int seat) => Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));

        PendingDecision ReachBoundary(Func<PendingDecision, bool> goal)
        {
            for (var step = 0; step < 160; step++)
            {
                var prompt = P(game);
                if (prompt is null)
                    Accept(game, new AdvanceOneStepCommand(game.Revision));
                else if (goal(prompt))
                    return prompt;
                else if (prompt.Kind == DecisionKind.SelectGeneral)
                    Accept(game, new SelectGeneralCommand(prompt.PlayerSeat, Generals[prompt.PlayerSeat], game.Revision, prompt.PromptId));
                else if (prompt.Kind == DecisionKind.DiscardCards)
                {
                    var seat = prompt.PlayerSeat;
                    var cards = Player(seat).Hand.Where(card => prompt.ValidCardIds.Contains(card.Id))
                        .OrderBy(card => card.Kind == (seat == Defender ? CardKind.Dodge : CardKind.Slash))
                        .ThenBy(card => card.Kind == CardKind.RenwangShield).Take(prompt.RequiredCardCount).Select(card => card.Id).ToArray();
                    Accept(game, new DiscardCardsCommand(seat, cards, prompt.PromptId, game.Revision));
                }
                else
                    throw new InvalidOperationException($"Unexpected {prompt.Kind} for seat {prompt.PlayerSeat}.");
            }
            throw new InvalidOperationException("The Kongwu armor fixture did not reach its expected public-command boundary.");
        }

        void Cold()
        {
            var views = Enumerable.Range(0, game.PlayerCount).Select(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat))).ToArray();
            var checkpoint = GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint()));
            game = GameReplay.Restore(checkpoint, registry);
            Require(views.SequenceEqual(Enumerable.Range(0, game.PlayerCount).Select(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)))),
                "Cold replay preserves all views of the paid restriction and the physical Slash response.");
        }
    }

    private static bool IsDecline(PromptChoice choice) => choice.Parameters.GetValueOrDefault("response") == "take-damage";

    private sealed class Fixture(bool weishu = false, bool equipChariot = false) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-kongwu-yizhong-armor", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero, weishu ? "ol:yang-hu" : Generals[Defender]);
            if (weishu)
                builder.AddGeneral(new(WeishuHolder, "卫戍同桌", "supporter", Weishu, "wei", 4));
            if (equipChariot)
            {
                var card = CardCatalog.Get(CardKind.ThunderChariot);
                builder.AddCard(new(ChariotCard, card.DisplayName, card.CategoryName, card.Description, card.Kind));
                var bundle = CharacterFixtureContent.EmbeddedProgramBundle("guandu-activity");
                var presentation = bundle.Presentations[ChariotSkill];
                builder.AddSkill(new(ChariotSkill, presentation.Name, presentation.Description)
                    { Program = bundle.Programs[ChariotSkill], ProgramPresentation = presentation });
            }
            builder.AddGeneral(new(Generals[Attacker], "出杀同桌", "supporter", "standard:none", "wei", 4));
            builder.AddGeneral(new(Generals[3], "同桌", "supporter", "standard:none", "wei", 4));
            builder.AddDeck(new(Deck, "固定孔武实体牌", weishu ? 3 : 8, weishu ? 0 : 2, [])
            {
                PhysicalCards = weishu ? Enumerable.Repeat(equipChariot ? new ContentDeckPhysicalCard(ChariotCard, Suit.Diamond, 9)
                        : new ContentDeckPhysicalCard("standard:dodge", Suit.Club, 2), 32).ToArray()
                    : Enumerable.Repeat(new ContentDeckPhysicalCard("standard:renwang_shield", Suit.Club, 7), 44)
                    .Concat(Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 24))
                    .Concat(Enumerable.Repeat(new ContentDeckPhysicalCard("standard:slash", Suit.Spade, 7), 24)).ToArray()
            });
            builder.AddMode(new(Mode, "孔武防具失效与毅重", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 }, Deck,
                GeneralCandidateCount: 4, GeneralPoolIds: weishu ? WeishuGenerals : Generals));
        }
    }
}
