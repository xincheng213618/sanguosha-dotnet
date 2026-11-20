using System.Globalization;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlSimaZhouCaiwangRetainedGainChecks
{
    private const string WeiYan = "happy:shen-wei-yan", SimaZhou = "ol:sima-zhou";
    private const string Gujing = "happy:gujing", Caiwang = "ol:caiwang", Najiang = "ol:najiang";
    private const string Mode = "identity:caiwang-retained-gain", Deck = "fixture:caiwang-retained-gain-deck";
    private static readonly string[] Generals = [WeiYan, SimaZhou, "fixture:caiwang-peer-a", "fixture:caiwang-peer-b"];

    internal static void NajiangCaiwangRetainsOriginalGujingEquipmentCold()
    {
        const int issuer = 0, owner = 1;
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 17, PlayerCount = 4, HumanSeat = issuer, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral or DecisionKind.SelectFaction } setup)
        {
            if (setup.Kind == DecisionKind.SelectFaction)
                Answer(game, choice => choice.Parameters.GetValueOrDefault("faction-id") == (setup.PlayerSeat == issuer ? "shu" : "jin"));
            else
                Accept(game, new SelectGeneralCommand(setup.PlayerSeat, Generals[setup.PlayerSeat], game.Revision, setup.PromptId));
        }

        var play = Play(game, issuer);
        var issuerHand = game.CreateSnapshot(issuer).Players[issuer].Hand;
        var ownerHand = game.CreateSnapshot(owner).Players[owner].Hand;
        Require(issuerHand.Any(card => card.Kind == CardKind.Duel) && issuerHand.Any(card => card.Kind == CardKind.Slash) &&
            issuerHand.Any(card => card.Kind == CardKind.BaguaFormation) && ownerHand.Any(card => card.Kind == CardKind.Dodge),
            $"Fixed public setup has the Duel, Slash, retained Armor and native Dodge. Wei Yan [{string.Join(", ", issuerHand.Select(c => c.Kind))}], Sima Zhou [{string.Join(", ", ownerHand.Select(c => c.Kind))}].");
        var bone = issuerHand.First(card => card.Kind == CardKind.Dodge).Id;
        var armor = issuerHand.First(card => card.Kind == CardKind.BaguaFormation).Id;
        var duel = issuerHand.First(card => card.Kind == CardKind.Duel).Id;
        var slash = issuerHand.First(card => card.Kind == CardKind.Slash).Id;
        var dodge = ownerHand.First(card => card.Kind == CardKind.Dodge).Id;
        Accept(game, new UseProgramSkillCommand(issuer, Gujing, "bone-path", [], [owner], game.Revision, play.PromptId));
        foreach (var option in new[] { "card:" + bone, "slot:Armor", "abolish:" + bone, "finish" })
        {
            Require(Next(game) is { PlayerSeat: issuer, SkillPrompt.SkillId: Gujing }, $"Expected the actual Gujing choice {option}.");
            Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option);
        }
        var gujing = Facts<HappyWeiYanGujingIssuedEvent>(game).Single();
        var abolition = Facts<HappyWeiYanGujingAbolishedEvent>(game).Single();
        Require(gujing.Source.OwnerSeat == issuer && abolition is { Holder: owner, Slot: EquipmentSlot.Armor } &&
            abolition.FrameId == gujing.FrameId && game.CardMovements.Any(move => move.CardId == bone &&
                move.From == CardLocation.Equipment(owner) && move.To == CardLocation.DiscardPile && move.Sequence == abolition.After),
            "Wei Yan actually discards his bone and abolishes Sima Zhou's armor slot through Gujing.");

        PlayPrinted(game, issuer, owner, duel, LegalActionKind.Duel);
        Require(Next(game) is { Kind: DecisionKind.RespondSlash, PlayerSeat: owner }, "Sima Zhou faces the actual Duel.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("response") is "pass" or "take-damage");
        if (Next(game) is { PlayerSeat: issuer, SkillPrompt.SkillId: "happy:zigu" })
            Skip(game);
        Play(game, issuer);
        var damage = Facts<DamageAppliedEvent>(game).Single();
        var grant = Facts<DamageCounterpartAcquisitionGrantedEvent>(game).Single();
        Require(damage is { SourceSeat: issuer, TargetSeat: owner, Amount: 1, SourceCardUseResolutionId: not null } &&
            grant is { CounterpartSeat: issuer, DamageSourceSeat: issuer, DamageTargetSeat: owner, TargetSkillId: Caiwang } &&
            grant.Source.SkillId == Najiang && grant.Source.OwnerSeat == owner && grant.AttackFrameId == damage.SourceCardUseResolutionId,
            "Najiang is issued for the actual Duel damage with Wei Yan as Sima Zhou's exact counterpart.");

        PlayPrinted(game, issuer, owner, slash, LegalActionKind.Slash);
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: owner }, "Wei Yan's printed Slash asks Sima Zhou for a real Dodge.");
        Answer(game, choice => choice.Cards.SequenceEqual([dodge]));
        Require(Next(game) is { PlayerSeat: owner, SkillPrompt.SkillId: Caiwang }, "The completed same-color native response offers Caiwang to the actual responder.");
        var response = Facts<CardActionAcceptedEvent>(game).Select(fact => fact.Action).Single(action =>
            action is { Type: CardActionType.Response, ActorSeat: owner, ProviderSeat: owner, EffectiveKind: CardKind.Dodge });
        var pair = Facts<PairedColorResponseLinkedEvent>(game).Single(fact => fact.ResponseActionId == response.ActionId);
        var original = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == pair.RootCardUseFrameId);
        Require(response.PhysicalCards is [{ CardKind: CardKind.Dodge } cost] && cost.CardId == dodge &&
            cost.From == CardLocation.Hand(owner) && response.ConversionChain.Count == 0 &&
            pair is { PairedSeat: issuer, ResponseSeat: owner, ResponseIsRed: false, PairedIsRed: false } &&
            pair.PairedActionId == response.ParentActionId && original.Action?.ActionId == pair.PairedActionId && original.CardId == slash &&
            game.CardMovements.Any(move => move.CardId == dodge && move.To == CardLocation.DiscardPile && move.Reason == CardMoveReasons.ResponseFinished),
            "The printed black Dodge already paid once for this exact printed black Slash.");

        Activate(game);
        var obtain = Next(game);
        var frame = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(item => item.SkillId == Caiwang);
        Require(obtain is { PlayerSeat: owner, TargetSeat: issuer, IsPrivate: true } &&
            frame.PairedColorDisposition is { Obtain: true, CounterpartSeat: issuer, Stage: PairedColorDispositionStage.ChoosingCard } receipt &&
            receipt.Pair == pair && receipt.Source.OwnerSeat == owner,
            "The original paired response grants Sima Zhou an obtain choice over Wei Yan's real hand.");
        var armorChoice = OpaqueHandChoice(game, obtain, issuer, armor);
        var ordinaryCard = game.CreateSnapshot(issuer).Players[issuer].Hand.First(card => card.Kind != CardKind.BaguaFormation);
        var ordinaryChoice = OpaqueHandChoice(game, obtain, issuer, ordinaryCard.Id);
        var checkpoint = GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint()));

        var restored = GameReplay.Restore(checkpoint, registry);
        Require(P(restored)?.PromptId == obtain.PromptId && restored.CardMovements.SequenceEqual(game.CardMovements) &&
            restored.ResolutionStack.OfType<ProgramSkillFrame>().Single(item => item.Id == frame.Id).PairedColorDisposition == frame.PairedColorDisposition,
            "Cold replay preserves the completed physical Dodge and the original private acquire choice.");
        var armorHistory = restored.CardMovements.Where(move => move.CardId == armor).ToArray();
        Answer(restored, choice => choice.Id == armorChoice.Id);
        Play(restored, issuer);
        Require(restored.CreateSnapshot(issuer).Players[issuer].Hand.Count(card => card.Id == armor) == 1 &&
            !restored.CreateSnapshot(owner).Players[owner].Hand.Any(card => card.Id == armor) &&
            restored.CardMovements.Where(move => move.CardId == armor).SequenceEqual(armorHistory) &&
            !Facts<PairedColorDispositionPaidEvent>(restored).Any(fact => fact.FrameId == frame.Id),
            "Gujing retains the selected equipment in Wei Yan's original hand without inventing a movement or acquisition.");
        ReturnedOnce(restored);

        var ordinary = GameReplay.Restore(checkpoint, registry);
        Answer(ordinary, choice => choice.Id == ordinaryChoice.Id);
        Play(ordinary, issuer);
        var payment = Facts<PairedColorDispositionPaidEvent>(ordinary).Single(fact => fact.FrameId == frame.Id);
        Require(payment.CardId == ordinaryCard.Id && payment.From == CardLocation.Hand(issuer) && payment.To == CardLocation.Hand(owner) &&
            ordinary.CardMovements.Where(move => move.CardId == ordinaryCard.Id && move.Reason.Value == "skill-program.paired-color-response.obtain")
                .ToArray() is [var gained] && gained.From == payment.From && gained.To == payment.To && gained.Sequence == payment.SequenceAfter &&
            ordinary.CreateSnapshot(owner).Players[owner].Hand.Count(card => card.Id == ordinaryCard.Id) == 1,
            "The other choice from the same restored menu delivers the exact non-equipment to Sima Zhou once.");
        ReturnedOnce(ordinary);

        void ReturnedOnce(GameEngine result) => Require(Facts<PairedColorDispositionCompletedEvent>(result).Count(fact => fact.FrameId == frame.Id &&
                fact.ResponseActionId == response.ActionId && fact.CounterpartSeat == issuer && fact.Obtain) == 1 &&
            Facts<ProgramBindingResolvedEvent>(result).Count(fact => fact.FrameId == frame.Id && fact.Completed) == 1 &&
            Facts<CardResponseCompletedEvent>(result).Count(fact => fact.ActionId == response.ActionId) == 1 &&
            Facts<CardUseFinishedEvent>(result).Count(fact => fact.ResolutionId == original.Id) == 1 &&
            !Facts<DamageAppliedEvent>(result).Any(fact => fact.SourceCardUseResolutionId == original.Id),
            "The original physical response, Caiwang selection and defended Slash each settle once.");
    }

    private static PromptChoice OpaqueHandChoice(GameEngine game, PendingDecision prompt, int seat, int cardId)
    {
        var slot = Array.FindIndex(game.CreateSnapshot(seat).Players[seat].Hand.ToArray(), card => card.Id == cardId);
        Require(slot >= 0, "The selected entity still occupies its original opaque hand slot.");
        var slotText = slot.ToString(CultureInfo.InvariantCulture);
        var choice = prompt.Choices.Single(item => item.Parameters.GetValueOrDefault("source-zone") == nameof(CardZoneKind.Hand) &&
            item.Parameters.GetValueOrDefault("slot-index") == slotText);
        Require(choice.Cards.Count == 0, "The selectable foreign hand slot exposes no physical card ID to Sima Zhou.");
        return choice;
    }

    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }

    private static PendingDecision Play(GameEngine game, int seat)
    {
        var prompt = Next(game);
        Require(prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat, $"Expected seat {seat}'s actual Play phase, found {prompt.Kind} for {prompt.PlayerSeat}.");
        return prompt;
    }

    private static void PlayPrinted(GameEngine game, int actor, int target, int card, LegalActionKind kind)
    {
        var play = Play(game, actor);
        var action = game.GetLegalActions(actor).Single(item => item.CardId == card && item.Kind == kind &&
            item.ConversionSource is null && item.TargetSeats.SequenceEqual([target]));
        Accept(game, new PlayCardCommand(actor, card, action.TargetSeats, game.Revision, play.PromptId, action.PlayedCardKind));
    }

    private static IEnumerable<T> Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>();

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-caiwang-retained-gain", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, WeiYan, SimaZhou);
            foreach (var peer in Generals.Skip(2))
                builder.AddGeneral(new(peer, "Fixed peer", "supporter", "standard:none", "wei", 6));
            var cards = new[] { "standard:duel", "standard:slash", "standard:dodge", "standard:bagua" };
            builder.AddDeck(new(Deck, "Caiwang native use and response deck", InitialHandSize: 16, DrawPerTurn: 0, [])
            {
                PhysicalCards = Enumerable.Range(0, 80).Select(index =>
                    new ContentDeckPhysicalCard(cards[index % cards.Length], Suit.Spade, index % 13 + 1)).ToArray()
            });
            builder.AddMode(new(Mode, "Caiwang retained acquisition", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
