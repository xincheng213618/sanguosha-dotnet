namespace CardGame.Core;

internal sealed partial class ProgramPaidCardRuntime
{
    internal int ResolveProgramParticipant(ProgramSkillFrame frame, ProgramParticipantReference reference)
    {
        return reference.Kind switch
        {
            ProgramParticipantRef.Owner => frame.OwnerSeat,
            ProgramParticipantRef.Actor when frame.WindowContext?.CardUse is { } context => context.ActorSeat,
            ProgramParticipantRef.CardProvider => _facts.ProviderSeat(frame),
            ProgramParticipantRef.TurnOwner => DamageTurnOwner(frame) ??
                throw new InvalidOperationException("The pending card selection lost its actual turn owner."),
            ProgramParticipantRef.EventTarget when frame.WindowContext?.TargetSeat is { } seat => seat,
            ProgramParticipantRef.EventSource when frame.WindowContext?.SourceSeat is { } seat => seat,
            ProgramParticipantRef.SelectedTarget when frame.SelectedTargetSeats is [var seat] => seat,
            ProgramParticipantRef.SelectedFirst when frame.SelectedTargetSeats.Count >= 1 => frame.SelectedTargetSeats[0],
            ProgramParticipantRef.SelectedSecond when frame.SelectedTargetSeats.Count >= 2 => frame.SelectedTargetSeats[1],
            ProgramParticipantRef.ResultSource => frame.PindianResultBindings
                .Single(item => item.Name == reference.ResultBind).SourceSeat,
            ProgramParticipantRef.ResultOpponent => frame.PindianResultBindings
                .Single(item => item.Name == reference.ResultBind).OpponentSeat,
            _ => throw new InvalidOperationException("The requested program participant is unavailable.")
        };
    }

    private int? DamageTurnOwner(ProgramSkillFrame frame)
    {
        if (frame.WindowContext is not { Window: SkillProgramTriggerWindow.AfterDamageApplied, DamageFrameId: { } damageId } context ||
            _frames.ParentOf(frame.Id) is not DamageTriggerWindowFrame parent || parent.Id != context.ParentFrameId ||
            parent.ParentFrameId != damageId || parent.TriggerWindow != context.Window)
            throw new InvalidOperationException("The turn owner requires its original after-damage window.");
        return _turn.TurnNumber > 0 && _turn.TurnOwnerTurn == _turn.TurnNumber && _facts.IsValidSeat(_turn.TurnOwnerSeat)
            ? _turn.TurnOwnerSeat : null;
    }

    internal SkillProgramStepOutcome SelectAndMoveProgramOwnedCard(
        ProgramSkillFrame frame,
        ProgramParticipantReference chooser,
        ProgramParticipantReference cardOwner,
        IReadOnlyList<CardZoneKind> zones,
        SkillProgramCardDestination destination,
        ProgramParticipantReference? destinationRef,
        string? resultBind,
        CardMoveReason reason,
        IReadOnlyList<SkillProgramCardCategory>? cardCategories = null,
        bool skipIfNoCards = false,
        bool allowSameOwnerHandReturn = false,
        string? coverageResultBind = null,
        bool awaitMovementTriggers = false,
        bool revealBeforeMove = false,
        IReadOnlyList<CardKind>? cardKinds = null,
        bool prohibitReplacingEquipment = false,
        IReadOnlyList<Suit>? suits = null)
    {
        var active = _frames.ActiveProgram(frame.Id);
        var turnOwner = chooser.Kind == ProgramParticipantRef.TurnOwner ? DamageTurnOwner(active) : null;
        if (chooser.Kind == ProgramParticipantRef.TurnOwner && (turnOwner is not { } actual || !_facts.IsAlive(actual)))
            return SkillProgramStepOutcome.Continue;
        var chooserSeat = turnOwner ?? ResolveProgramParticipant(active, chooser);
        var cardOwnerSeat = turnOwner ?? ResolveProgramParticipant(active, cardOwner);
        var destinationSeat = destinationRef is null ? (int?)null : ResolveProgramParticipant(active, destinationRef);
        var requestEffect = _facts.OwnedSelectionEffect(active);
        if (requestEffect.TargetRequiresMovableCard == true && !_facts.IsAlive(cardOwnerSeat))
            return SkillProgramStepOutcome.Continue;
        if (destination == SkillProgramCardDestination.SelectedTargetHand &&
            (destinationSeat is not { } seat || !_facts.IsAlive(seat) ||
             seat == cardOwnerSeat && !allowSameOwnerHandReturn))
        {
            if (ProgramOwnedCardRequests.IsExact(requestEffect))
                return InsufficientOwnedRequest(active, requestEffect);
            throw new InvalidOperationException("A selected-target transfer requires a distinct living recipient.");
        }
        if (destination == SkillProgramCardDestination.SelectedTargetEquipment &&
            (destinationSeat is not { } recipientSeat || !_facts.IsAlive(recipientSeat) ||
             recipientSeat == cardOwnerSeat))
            throw new InvalidOperationException("An equipment gift requires a distinct living recipient.");
        if (prohibitReplacingEquipment &&
            (destination != SkillProgramCardDestination.SelectedTargetCorrespondingZone ||
             destinationSeat is not { } recipient || !_facts.IsAlive(recipient)))
            throw new InvalidOperationException("A no-replace corresponding-zone transfer requires a living selected target.");
        var choices = BuildOwnedCardPaymentChoices(active.Id, chooserSeat, cardOwnerSeat, zones, OwnedMoveIntent(destination),
            cardCategories, cardKinds, suits, canSelect: requestEffect.ExcludeDiscardPhaseSuits == true
                ? (zone, card) => CanPayAbsentSuit(active.WindowContext, cardOwnerSeat, zone, card) : null,
            destination: destination, destinationSeat: destinationSeat,
            prohibitReplacingEquipment: prohibitReplacingEquipment);
        return BeginOwnedCardRequest(active, requestEffect, chooserSeat, cardOwnerSeat, choices, skipIfNoCards);
    }

    internal bool CanSelectMovableActivationTargetCard(int actorSeat, SkillProgramEffect effect, int targetSeat) =>
        effect is { Op: SkillProgramEffectOp.SelectAndMoveOwnedCard, TargetRequiresMovableCard: true, Destination: { } destination } &&
        destination is SkillProgramCardDestination.DiscardPile or SkillProgramCardDestination.OwnerHand &&
        actorSeat != targetSeat && _facts.IsValidSeat(actorSeat) && _facts.IsValidSeat(targetSeat) &&
        _facts.IsAlive(actorSeat) && _facts.IsAlive(targetSeat) &&
        MovableOwnedCardCandidates(actorSeat, targetSeat, effect.Zones, OwnedMoveIntent(destination),
            effect.CardCategories, effect.CardKinds, effect.Suits).Any();

    private static OwnedCardMoveIntent OwnedMoveIntent(SkillProgramCardDestination destination) =>
        destination == SkillProgramCardDestination.DiscardPile ? OwnedCardMoveIntent.Discard : OwnedCardMoveIntent.Transfer;

    internal bool HasOwnedProgramCardCategory(int ownerSeat,
        IReadOnlyList<CardZoneKind> zones, IReadOnlyList<SkillProgramCardCategory> categories,
        IReadOnlyList<CardKind> kinds) =>
        zones.Any(zone => _facts.CardsAt(new CardLocation(zone, ownerSeat))
            .Any(card => MatchesProgramCardFilter(card.Kind, categories, kinds)));

    internal IReadOnlyList<PromptChoice> BuildOwnedCardPaymentChoices(
        long frameId, int chooserSeat, int cardOwnerSeat, IReadOnlyList<CardZoneKind> zones, OwnedCardMoveIntent intent,
        IReadOnlyList<SkillProgramCardCategory>? cardCategories = null,
        IReadOnlyList<CardKind>? cardKinds = null,
        IReadOnlyList<Suit>? suits = null,
        Func<CardZoneKind, Card, bool>? canSelect = null,
        SkillProgramCardDestination destination = SkillProgramCardDestination.DiscardPile,
        int? destinationSeat = null,
        bool prohibitReplacingEquipment = false)
    {
        var frame = _frames.ActiveProgram(frameId);
        var result = new List<PromptChoice>();
        var targetPayment = TargetPaymentFor(frame);
        foreach (var (card, zone, slot) in OwnedCardPaymentCandidates(frame.OwnerSeat, frame.SkillId,
            frame.SkillInstanceId, chooserSeat, cardOwnerSeat, zones, intent, cardCategories, cardKinds,
            suits, canSelect, destination, destinationSeat, prohibitReplacingEquipment, targetPayment))
        {
            var hidden = zone == CardZoneKind.Hand && chooserSeat != cardOwnerSeat;
            var parameters = new Dictionary<string, string>
            {
                ["program-action"] = "select-and-move-owned-card",
                ["frame-id"] = frameId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["card-owner-seat"] = cardOwnerSeat.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["source-zone"] = zone.ToString(),
                ["slot-index"] = slot.ToString(System.Globalization.CultureInfo.InvariantCulture)
            };
            result.Add(new PromptChoice(
                new ChoiceId($"program-owned-card.frame-{frameId}.zone-{zone}.slot-{slot}"),
                zone switch
                {
                    CardZoneKind.Hand when hidden => $"选择第 {slot + 1} 张手牌",
                    // A field transfer names the public face even when the chooser placed a concealed card.
                    CardZoneKind.Equipment when destination == SkillProgramCardDestination.SelectedTargetCorrespondingZone
                        => $"选择【{_snapshots.Snapshot(card).DisplayName}】",
                    CardZoneKind.Equipment => $"选择【{_snapshots.EquipmentSnapshot(card, chooserSeat, revealAll: false).DisplayName}】",
                    CardZoneKind.Judgment => $"选择【{_snapshots.JudgmentSnapshot(card).DisplayName}】",
                    _ => $"选择【{_snapshots.Snapshot(card).DisplayName}】"
                },
                hidden ? [] : [card.Id], [], parameters));
        }
        return Array.AsReadOnly(result.ToArray());
    }

    private IEnumerable<(Card Card, CardZoneKind Zone, int Slot)> OwnedCardPaymentCandidates(
        int programOwnerSeat, string skillId, string skillInstanceId, int chooserSeat, int cardOwnerSeat,
        IReadOnlyList<CardZoneKind> zones, OwnedCardMoveIntent intent,
        IReadOnlyList<SkillProgramCardCategory>? cardCategories = null,
        IReadOnlyList<CardKind>? cardKinds = null,
        IReadOnlyList<Suit>? suits = null,
        Func<CardZoneKind, Card, bool>? canSelect = null,
        SkillProgramCardDestination destination = SkillProgramCardDestination.DiscardPile,
        int? destinationSeat = null, bool prohibitReplacingEquipment = false, TargetPayment? targetPayment = null)
    {
        foreach (var (card, zone, slot) in MovableOwnedCardCandidates(
            chooserSeat, cardOwnerSeat, zones, intent, cardCategories, cardKinds, suits))
        {
            var source = new CardLocation(zone, cardOwnerSeat);
            if (targetPayment is { } pair && !AllowsTargetPayment(programOwnerSeat, pair, source, card))
                continue;
            if (canSelect is not null && !canSelect(zone, card))
                continue;
            if (destination == SkillProgramCardDestination.SelectedTargetEquipment &&
                (destinationSeat is not { } recipient || !CanEnterEquipmentSlot(recipient, card)))
                continue;
            if (destination == SkillProgramCardDestination.SelectedTargetCorrespondingZone &&
                (destinationSeat is not { } correspondingSeat ||
                 !CanPayIntoCorrespondingZone(card, source, correspondingSeat, prohibitReplacingEquipment, skillId)))
                continue;
            if (zone == CardZoneKind.Equipment && cardOwnerSeat == programOwnerSeat &&
                _facts.IsActiveSourceEquipment(cardOwnerSeat, skillId, skillInstanceId, card))
                continue;
            yield return (card, zone, slot);
        }
    }

    private IEnumerable<(Card Card, CardZoneKind Zone, int Slot)> MovableOwnedCardCandidates(
        int chooserSeat, int cardOwnerSeat, IReadOnlyList<CardZoneKind> zones, OwnedCardMoveIntent intent,
        IReadOnlyList<SkillProgramCardCategory>? cardCategories, IReadOnlyList<CardKind>? cardKinds,
        IReadOnlyList<Suit>? suits)
    {
        foreach (var zone in zones)
        {
            var cards = zone switch
            {
                CardZoneKind.Hand => _facts.Hand(cardOwnerSeat),
                CardZoneKind.Equipment => _facts.Equipment(cardOwnerSeat),
                CardZoneKind.Judgment => _facts.Judgment(cardOwnerSeat),
                _ => throw new InvalidOperationException("Unsupported payment card zone.")
            };
            for (var slot = 0; slot < cards.Count; slot++)
            {
                var card = cards[slot];
                var source = new CardLocation(zone, cardOwnerSeat);
                if (_facts.ForeignDiscardPrevented(chooserSeat, card, source, intent)) continue;
                if (cardCategories is { Count: > 0 } && !MatchesProgramCardCategory(card.Kind, cardCategories))
                    continue;
                if (cardKinds is { Count: > 0 } && !ProgramCardKindMatch.Contains(cardKinds, card.Kind))
                    continue;
                if (suits is { Count: > 0 } && !suits.Contains(card.Suit))
                    continue;
                yield return (card, zone, slot);
            }
        }
    }

    internal void ResolveSelectAndMoveOwnedCardChoice(
        ProgramSkillFrame frame, SkillProgramEffect effect, PromptChoice selected)
    {
        if (ResolveOwnedCardRequestSelection(ref frame, effect, selected)) return;
        var chooserSeat = ResolveProgramParticipant(frame, effect.ChooserRef!);
        var ownerSeat = ResolveProgramParticipant(frame, effect.CardOwnerRef!);
        if (!_facts.IsAlive(frame.OwnerSeat) || !_facts.IsAlive(chooserSeat) || !_facts.IsAlive(ownerSeat) ||
            (!_facts.CanInvokeProgramSkill(frame) && !_facts.CanContinueAfterSkillLoss(frame)))
        {
            _prompts.Clear();
            _operations.Cancel(frame, "支付参与者或技能实例已失效，技能剩余步骤取消。");
            return;
        }
        if (selected.Parameters.GetValueOrDefault("frame-id") != frame.Id.ToString(System.Globalization.CultureInfo.InvariantCulture) ||
            selected.Parameters.GetValueOrDefault("card-owner-seat") != ownerSeat.ToString(System.Globalization.CultureInfo.InvariantCulture) ||
            !Enum.TryParse<CardZoneKind>(selected.Parameters.GetValueOrDefault("source-zone"), out var zone) ||
            !effect.Zones.Contains(zone) ||
            !int.TryParse(selected.Parameters.GetValueOrDefault("slot-index"), out var slot))
            throw new InvalidOperationException("The selected payment no longer matches its suspended instruction.");
        var cards = zone switch
        {
            CardZoneKind.Hand => _facts.Hand(ownerSeat),
            CardZoneKind.Equipment => _facts.Equipment(ownerSeat),
            CardZoneKind.Judgment => _facts.Judgment(ownerSeat),
            _ => throw new InvalidOperationException("Unsupported payment card zone.")
        };
        if (slot < 0 || slot >= cards.Count)
        {
            _prompts.Clear();
            _operations.Cancel(frame, "公布的支付牌位已失效，技能结算已取消。");
            return;
        }
        var card = cards[slot];
        if (effect.ExcludeDiscardPhaseSuits == true && !CanPayAbsentSuit(frame.WindowContext, ownerSeat, zone, card))
        {
            _prompts.Clear();
            _operations.Cancel(frame, "所选牌已不满足本弃牌阶段的花色限制，技能结算取消。");
            return;
        }
        if (!AllowsTargetPayment(frame, new CardLocation(zone, ownerSeat), card))
        {
            _prompts.Clear();
            _operations.Cancel(frame, "所选弃牌与原目标已不能组成合法付款，技能结算取消。");
            return;
        }
        if (effect.Destination == SkillProgramCardDestination.DiscardPile &&
            _facts.ForeignDiscardPrevented(chooserSeat, card, new CardLocation(zone, ownerSeat), OwnedCardMoveIntent.Discard))
        {
            _prompts.Clear();
            _operations.Cancel(frame, "目标装备已不能被他人弃置，支付结算已取消。");
            return;
        }
        if (zone == CardZoneKind.Equipment && ownerSeat == frame.OwnerSeat &&
            _facts.IsActiveSourceEquipment(ownerSeat, frame.SkillId, frame.SkillInstanceId, card))
        {
            _prompts.Clear();
            _operations.Cancel(frame, "提供当前技能的装备牌不能用于支付。");
            return;
        }
        if (effect.CardCategories.Count > 0 &&
            !MatchesProgramCardCategory(card.Kind, effect.CardCategories))
        {
            _prompts.Clear();
            _operations.Cancel(frame, "公布的支付牌类别已失效，技能结算已取消。");
            return;
        }
        if (effect.CardKinds.Count > 0 && !ProgramCardKindMatch.Contains(effect.CardKinds, card.Kind))
        {
            _prompts.Clear();
            _operations.Cancel(frame, "公布的支付牌种类已失效，技能结算已取消。");
            return;
        }
        var destinationSeat = effect.Destination == SkillProgramCardDestination.SelectedTargetCorrespondingZone
            ? ResolveProgramParticipant(frame, effect.TargetReference!) : (int?)null;
        var source = new CardLocation(zone, ownerSeat);
        if (destinationSeat is { } correspondingSeat &&
            !CanPayIntoCorrespondingZone(card, source, correspondingSeat, effect.ProhibitReplacingEquipment, frame.SkillId))
        {
            _prompts.Clear();
            _operations.Cancel(frame, "对应区域已无法接收所选牌，技能剩余结算已取消。");
            return;
        }
        if (!(zone == CardZoneKind.Hand && chooserSeat != ownerSeat) &&
            (selected.Cards.Count != 1 || selected.Cards[0] != card.Id))
            throw new InvalidOperationException("The visible payment card identity changed.");
        var destination = effect.Destination switch
        {
            SkillProgramCardDestination.OwnerHand => CardLocation.Hand(frame.OwnerSeat),
            SkillProgramCardDestination.SelectedTargetHand => CardLocation.Hand(
                ResolveProgramParticipant(frame, effect.TargetReference!)),
            SkillProgramCardDestination.SelectedTargetEquipment => CardLocation.Equipment(
                ResolveProgramParticipant(frame, effect.TargetReference!)),
            SkillProgramCardDestination.SelectedTargetCorrespondingZone when effect.ProhibitReplacingEquipment &&
                zone is CardZoneKind.Hand or CardZoneKind.Equipment => CardLocation.Equipment(destinationSeat!.Value),
            SkillProgramCardDestination.SelectedTargetCorrespondingZone => ProgramCorrespondingZoneLocation(
                card, zone, destinationSeat!.Value),
            SkillProgramCardDestination.DiscardPile => CardLocation.DiscardPile,
            SkillProgramCardDestination.DrawPileTop => CardLocation.DrawPile,
            SkillProgramCardDestination.OwnerPersistentZone => new CardLocation(effect.DestinationZone!.Value, frame.OwnerSeat),
            _ => throw new InvalidOperationException("Unsupported selected-card destination.")
        };
        if (destination.OwnerSeat is { } recipientSeat && !_facts.IsAlive(recipientSeat))
        {
            _prompts.Clear();
            _operations.Cancel(frame, "受牌角色已失效，技能结算已取消。");
            return;
        }
        if (effect.Destination == SkillProgramCardDestination.SelectedTargetEquipment)
        {
            var recipient = destination.OwnerSeat!.Value;
            var slotAvailable = !_facts.EquipmentAreaAbolished(recipient) && CanEnterEquipmentSlot(recipient, card);
            if (!slotAvailable)
            {
                // The target's corresponding slot was filled (or the area was
                // abolished) between selection and resolution: the gift cancels.
                _prompts.Clear();
                _operations.Cancel(frame, "目标装备槽不可用，技能结算已取消。");
                return;
            }
        }
        var selfProviderReward = effect.AllowSameOwnerHandReturn &&
            effect.ChooserRef?.Kind == ProgramParticipantRef.CardProvider &&
            effect.CardOwnerRef?.Kind == ProgramParticipantRef.Owner &&
            effect.TargetReference?.Kind == ProgramParticipantRef.CardProvider && effect.AwaitMovementTriggers;
        if (destination == source && source == CardLocation.Hand(ownerSeat) &&
            (selfProviderReward || effect.AllowSameOwnerHandReturn))
        {
            // Obtaining one's own hand card is already satisfied. Do not manufacture
            // a hand loss/gain pair or unrelated movement-trigger rewards.
            _prompts.Clear();
            if (effect.ResultBind is { } sameHandBind)
                _operations.SetCardSet(frame.Id, sameHandBind, [card.Id], SkillProgramCardSetVisibility.Private, [source]);
            _frames.AdvanceProgram(frame.Id);
            return;
        }
        if (destination == CardLocation.Hand(ownerSeat) && source == CardLocation.Hand(ownerSeat) && !selfProviderReward)
            throw new InvalidOperationException("A same-hand card movement is not a payment.");
        if (destination == CardLocation.Hand(ownerSeat) &&
            effect.Destination == SkillProgramCardDestination.SelectedTargetHand &&
            (!effect.AllowSameOwnerHandReturn || zone is not (CardZoneKind.Equipment or CardZoneKind.Judgment) && !selfProviderReward))
            throw new InvalidOperationException("A same-owner hand return requires an authorized public source zone.");
        if (effect.CoverageResultBind is not null && zone != CardZoneKind.Equipment)
            throw new InvalidOperationException("Attack-range coverage requires a public equipment movement.");
        if (effect.Destination == SkillProgramCardDestination.SelectedTargetCorrespondingZone &&
            destination.Zone == CardZoneKind.Equipment && !effect.ProhibitReplacingEquipment)
        {
            var recipient = destination.OwnerSeat!.Value;
            var replacedSlot = _facts.FieldEquipmentSlot(card);
            var replaced = _facts.Equipment(recipient)
                .SingleOrDefault(item => _facts.FieldEquipmentSlot(item) == replacedSlot);
            if (replaced is not null && replaced.Id != card.Id)
            {
                _operations.Move(replaced, CardLocation.Equipment(recipient), CardLocation.DiscardPile,
                    CardMoveReasons.EquipmentReplace);
            }
        }
        _prompts.Clear();
        var frozenMovedSuit = effect.FreezeMovedCardSuit ? _facts.EffectiveSuit(ownerSeat, card) : (Suit?)null;
        var beforeCoverage = effect.CoverageResultBind is null ? 0 : _facts.CountLivingInAttackRange(ownerSeat);
        var recordMovement = effect.AwaitMovementTriggers
            ? BeginSelectedMovementPayment(frame, effect, card, source, destination) : null;
        if (effect.AwaitMovementTriggers && recordMovement is null)
        {
            _frames.ReplaceTop(frame with
            {
                PendingMovementContinuation = new ProgramMovementContinuation(
                    ownerSeat, beforeCoverage, effect.CoverageResultBind)
            });
        }
        var reason = SelectedOwnedCardMoveReason(frame.SkillId);
        var discardInvocation = destination == CardLocation.DiscardPile
            ? _logicalDiscards.Capture(frame.OwnerSeat, chooserSeat, [card.Id], reason, frame.Id) : null;
        if (effect.RevealBeforeMove)
        {
            _frames.ReplaceTop(_frames.ActiveProgram(frame.Id) with { PendingMovementContinuation = null, PublicHandRevealSelection = new("selected-card-pre-move",frame.InstructionIndex,0,
                card.Id,card.Kind,source,destination,ownerSeat,chooserSeat,effect.ResultBind,frozenMovedSuit,beforeCoverage,discardInvocation) });
            _events.AdvanceFact(new ProgramCardsRevealedEvent(frame.Id, frame.SkillId,
                RuntimeSkills.RuntimeRules_Core_ProgramLifecycle.GetProgramBindingId(frame), frame.OwnerSeat, effect.ResultBind!,
                Array.AsReadOnly(new[] { _snapshots.Snapshot(card) })));
            if(_operations.BeginPublicHandReveal(frame.Id,"selected-card-pre-move"))return;
            ContinueSelectedCardAfterPublicReveal(_frames.ActiveProgram(frame.Id));return;
        }
        if (TryCompleteRetainedSelectedCard(frame, effect, card, source, destination, reason,
            ownerSeat, beforeCoverage, frozenMovedSuit)) return;
        var disclosure = (source.Zone, destination.Zone) switch
        {
            (CardZoneKind.Equipment, CardZoneKind.Equipment) => _facts.FieldEquipmentTransferDisclosure(card),
            (_, CardZoneKind.DiscardPile or CardZoneKind.Equipment or CardZoneKind.Judgment or
                CardZoneKind.Authority or CardZoneKind.BuquWound or CardZoneKind.Chunlao) => CardMovementDisclosure.FaceUp,
            _ => CardMovementDisclosure.FaceDown
        };
        CardLocation? paidDiscard = null;
        if (ProgramCardGiving.Giver(frame, effect.GiveBy, [source]) is { } giver)
            _operations.Give(frame, giver, card, source, destination, reason, effect.Destination == SkillProgramCardDestination.SelectedTargetHand, disclosure, recordMovement);
        else if (effect.Destination == SkillProgramCardDestination.SelectedTargetHand)
        {
            if (_operations.MoveToProcessing(frame, card, source, reason, disclosure, recordMovement))
                _operations.Move(card, CardLocation.Processing, destination, reason, disclosure, recordMovement);
        }
        else paidDiscard = MoveSelectedCard(effect, card, source, destination, reason, disclosure, recordMovement);
        _logicalDiscards.Complete(discardInvocation);
        if (effect.Destination == SkillProgramCardDestination.SelectedTargetEquipment)
        {
            // Mirror CompleteEquipmentUse's public entry trio (move + event + log);
            // a gifted card never replaces anything, so there is no replaced card.
            _events.AdvanceFact(new EquipmentChangedEvent(frame.Id, destination.OwnerSeat!.Value,
                EquipmentCatalog.Get(card.Kind).Slot, card.Id, card.Kind, ReplacedCardId: null));
            _operations.Log("EquipmentChanged",
                $"{_facts.Name(frame.OwnerSeat)} 将【{EquipmentCatalog.Get(card.Kind).DisplayName}】置于 " +
                $"{_facts.Name(destination.OwnerSeat.Value)} 的装备区。",
                destination.OwnerSeat.Value);
        }
        if (effect.ResultBind is { } bind)
            _operations.SetCardSet(frame.Id, bind, [card.Id],
                effect.RevealBeforeMove || effect.SkipIfNoCards && effect.FreezeMovedCardSuit && effect.Destination == SkillProgramCardDestination.DiscardPile && effect.CardOwnerRef?.Kind == ProgramParticipantRef.SelectedTarget
                    ? SkillProgramCardSetVisibility.Public : SkillProgramCardSetVisibility.Private,
                [paidDiscard ?? _facts.Location(card.Id)], frozenMovedSuit ?? (effect.RevealBeforeMove ? card.Suit : null));
        if (effect.AwaitMovementTriggers)
        {
            if (!_operations.BeginMovementWindow())
                _operations.ReturnMovement(frame.Id);
            return;
        }
        if (effect.CoverageResultBind is { } coverageBind)
            SetProgramAttackRangeCoverage(frame.Id, coverageBind, ownerSeat, beforeCoverage,
                _facts.CountLivingInAttackRange(ownerSeat));
        _frames.AdvanceProgram(frame.Id);
    }

    internal static CardMoveReason SelectedOwnedCardMoveReason(string skillId) =>
        new($"skill-program.{skillId}.{SkillProgramEffectOp.SelectAndMoveOwnedCard}");

    private CardLocation? MoveSelectedCard(SkillProgramEffect effect, Card card, CardLocation source,
        CardLocation destination, CardMoveReason reason, CardMovementDisclosure disclosure,
        Action<CardMovementRecord>? recordMovement = null)
    {
        // Capture the actual discard before an equipment lifetime policy can retire the card.
        // A redirect straight to OutsideGame never enters the discard pile.
        CardLocation? paid = null;
        if (effect.ResultBind is not null && destination == CardLocation.DiscardPile && card.EquipmentOrigin is not null)
            recordMovement += move =>
            {
                if (move.CardId == card.Id && move.From == source && move.To == destination && move.Reason == reason)
                    paid = move.To;
            };
        _operations.Move(card, source, destination, reason, disclosure, recordMovement);
        return paid;
    }

    private bool CanPayIntoCorrespondingZone(Card card, CardLocation source, int recipient,
        bool prohibitReplacingEquipment, string skillId) =>
        prohibitReplacingEquipment && source.Zone is CardZoneKind.Hand or CardZoneKind.Equipment
            ? _facts.CanTransferOwnedEquipmentToFreeSlot(card, source, recipient, SelectedOwnedCardMoveReason(skillId))
            : CanMoveProgramCardToCorrespondingZone(card, source.Zone, recipient);

    internal bool CanMoveProgramCardToCorrespondingZone(Card card, CardZoneKind sourceZone,
        int destinationSeat)
    {
        if (!_facts.IsValidSeat(destinationSeat) || !_facts.IsAlive(destinationSeat))
            return false;
        var recipient = destinationSeat;
        if (sourceZone == CardZoneKind.Judgment && _facts.JudgmentAttachmentSlot(card.Id) is { } slot)
            return _facts.Location(card.Id).OwnerSeat != recipient && !_facts.JudgmentAreaAbolished(recipient) &&
                !_facts.HasJudgmentEffectiveCard(recipient, slot);
        if (sourceZone == CardZoneKind.Judgment)
            return !_facts.JudgmentAreaAbolished(recipient) && !_facts.HasCardPolicy(recipient, SkillProgramCardPolicyKind.ProhibitDelayedTrickTarget) &&
                _facts.IsDelayedCard(_facts.JudgmentKind(card)) &&
                !_facts.HasJudgmentEffectiveCard(recipient, _facts.JudgmentKind(card));
        return sourceZone is CardZoneKind.Hand or CardZoneKind.Equipment &&
            EquipmentCatalog.IsEquipment(card.Kind) && !_facts.EquipmentAreaAbolished(recipient);
    }

    internal CardLocation ProgramCorrespondingZoneLocation(Card card, CardZoneKind sourceZone,
        int destinationSeat)
    {
        if (!CanMoveProgramCardToCorrespondingZone(card, sourceZone, destinationSeat))
            throw new InvalidOperationException("The corresponding-zone recipient cannot receive this card.");
        if (sourceZone == CardZoneKind.Judgment) return CardLocation.Judgment(destinationSeat);
        if (sourceZone is CardZoneKind.Hand or CardZoneKind.Equipment)
            return CardLocation.Equipment(destinationSeat);
        throw new InvalidOperationException(
            $"Card '{card.Kind}' has no corresponding zone; only delayed tricks and equipment are transferable.");
    }

    internal void SetProgramAttackRangeCoverage(long frameId, string name, int subjectSeat,
        int beforeCount, int afterCount)
    {
        var frame = _frames.ActiveProgram(frameId);
        if (frame.AttackRangeCoverageBindings.Any(item => item.Name == name))
            throw new InvalidOperationException("The attack-range coverage result was already produced.");
        _frames.ReplaceTop(frame with
        {
            AttackRangeCoverageBindings = Array.AsReadOnly(frame.AttackRangeCoverageBindings
                .Append(new ProgramAttackRangeCoverageBinding(name, subjectSeat, beforeCount, afterCount)).ToArray())
        });
    }

    internal static bool IsProgramAttackRangeCoverageDecreased(ProgramSkillFrame frame, string bind) =>
        RuntimeSkills.RuntimeRules_Core_ProgramCardPayments.IsProgramAttackRangeCoverageDecreased(frame,bind);

    internal static bool MatchesProgramCardCategory(
        CardKind kind,
        IReadOnlyList<SkillProgramCardCategory> categories) =>
        RuntimeSkills.RuntimeRules_Core_ProgramCardPayments.MatchesProgramCardCategory(kind,categories);

    internal static bool MatchesSkillProgramCardCategory(CardKind kind, SkillProgramCardCategory category) =>
        RuntimeSkills.RuntimeRules_Core_ProgramCardPayments.MatchesSkillProgramCardCategory(kind,category);

    internal static bool MatchesProgramCardFilter(
        CardKind kind,
        IReadOnlyList<SkillProgramCardCategory> categories,
        IReadOnlyList<CardKind> kinds) =>
        RuntimeSkills.RuntimeRules_Core_ProgramCardPayments.MatchesProgramCardFilter(kind,categories,kinds);

    internal bool CanEnterEquipmentSlot(int recipientSeat, Card card) =>
        EquipmentCatalog.IsEquipment(card.Kind) &&
        _facts.Equipment(recipientSeat).Count(equipped =>
            _facts.FieldEquipmentSlot(equipped) == _facts.FieldEquipmentSlot(card)) <
        _facts.EquipmentSlotCapacity(recipientSeat, EquipmentCatalog.Get(card.Kind).Slot);

    internal static SkillProgramCardCategory GetProgramCardCategory(CardKind kind) =>
        RuntimeSkills.RuntimeRules_Core_ProgramCardPayments.GetProgramCardCategory(kind);

    private Action<CardMovementRecord>? BeginSelectedMovementPayment(ProgramSkillFrame frame,
        SkillProgramEffect effect, Card card, CardLocation source, CardLocation destination)
    {
        if (frame.TriggerId is not null || effect.ResultBind is not { } bind ||
            _facts.Skill(frame.SkillId).Program!.Activations.Single(a => a.Id == frame.ActivationId)
                .ContinueAfterSkillLossAfter != bind) return null;
        var active = _frames.ActiveProgram(frame.Id);
        if (active.SelectedCardPayment is not null && active.SelectedCardPaymentResult is null)
            throw new InvalidOperationException("The selected movement already has an unfinished payment.");
        _frames.ReplaceTop(active with
        {
            SelectedCardPayment = new(frame.InstructionIndex, effect.Op,
                Array.AsReadOnly(new[] { card.Id }), destination.OwnerSeat!.Value) { PlacementSourceLocation = source },
            SelectedCardPaymentResult = null
        });
        return movement =>
        {
            var paid = _frames.ActiveProgram(frame.Id);
            _frames.ReplaceTop(paid with { SelectedCardPayment = paid.SelectedCardPayment! with
            {
                MovementCommitted = true,
                Movement = new(movement.CardId, movement.From, movement.To,
                    _facts.ActiveMovementBatchId, movement.Sequence, movement.To == destination)
            } });
        };
    }

    private bool TryCompleteRetainedSelectedCard(ProgramSkillFrame frame, SkillProgramEffect effect,
        Card card, CardLocation source, CardLocation destination, CardMoveReason reason,
        int ownerSeat, int beforeCoverage, Suit? frozenMovedSuit)
    {
        if (destination.Zone != CardZoneKind.Hand ||
            !_operations.SettleRetainedGain(frame, card, source, destination, reason)) return false;
        var active = _frames.ActiveProgram(frame.Id);
        if (active.SelectedCardPayment is { Operation: SkillProgramEffectOp.SelectAndMoveOwnedCard } payment &&
            active.SelectedCardPaymentResult is null)
        {
            _frames.ReplaceTop(active with { SelectedCardPayment = payment with { MovementCommitted = true } });
            _operations.ReturnMovement(frame.Id);
            return true;
        }
        _frames.ReplaceTop(active with { PendingMovementContinuation = null });
        if (effect.ResultBind is { } bind)
            _operations.SetCardSet(frame.Id, bind, [card.Id], effect.RevealBeforeMove
                ? SkillProgramCardSetVisibility.Public : SkillProgramCardSetVisibility.Private,
                [source], frozenMovedSuit ?? (effect.RevealBeforeMove ? card.Suit : null));
        if (effect.CoverageResultBind is { } coverageBind)
            SetProgramAttackRangeCoverage(frame.Id, coverageBind, ownerSeat, beforeCoverage,
                _facts.CountLivingInAttackRange(ownerSeat));
        _frames.AdvanceProgram(frame.Id);
        return true;
    }

    [PublicHandRevealReturn("selected-card-pre-move")]
    private void ContinueSelectedCardAfterPublicReveal(ProgramSkillFrame frame)
    {
        var r=frame.PublicHandRevealSelection??throw new InvalidOperationException("Selected payment lost its original real entity.");
        if(r.ReturnKey!="selected-card-pre-move"||r.InstructionIndex!=frame.InstructionIndex)throw new InvalidOperationException("Selected payment changed its accepted instruction.");
        var effect=_facts.OwnedSelectionEffect(frame);var source=r.From;var destination=r.To;var ownerSeat=r.ActorSeat;var chooserSeat=r.ChooserSeat;var beforeCoverage=r.BeforeCoverage;var frozenMovedSuit=r.FrozenSuit;var discardInvocation=r.DiscardInvocation;
        _frames.ReplaceTop(frame=frame with{PublicHandRevealSelection=null});
        var card=_facts.CardsAt(source).SingleOrDefault(c=>c.Id==r.CardId&&c.Kind==r.PrintedKind);
        if(card is null||destination.OwnerSeat is{}recipient&&!_facts.IsAlive(recipient)){_operations.Cancel(frame,"展示后原支付实体或受牌人已失效。");return;}
        var reason=new CardMoveReason($"skill-program.{frame.SkillId}.{effect.Op}");
        if (TryCompleteRetainedSelectedCard(frame, effect, card, source, destination, reason,
            ownerSeat, beforeCoverage, frozenMovedSuit)) return;
        if(effect.AwaitMovementTriggers)_frames.ReplaceTop(frame=frame with{PendingMovementContinuation=new(ownerSeat,beforeCoverage,effect.CoverageResultBind)});
        var disclosure = effect.RevealBeforeMove || destination.Zone is CardZoneKind.DiscardPile or CardZoneKind.Equipment or CardZoneKind.Judgment
            ? CardMovementDisclosure.FaceUp : CardMovementDisclosure.FaceDown;
        CardLocation? paidDiscard = null;
        if (ProgramCardGiving.Giver(frame, effect.GiveBy, [source]) is { } giver)
            _operations.Give(frame, giver, card, source, destination, reason, effect.Destination == SkillProgramCardDestination.SelectedTargetHand, disclosure);
        else if (effect.Destination == SkillProgramCardDestination.SelectedTargetHand)
        {
            if (_operations.MoveToProcessing(frame, card, source, reason, disclosure))
                _operations.Move(card, CardLocation.Processing, destination, reason, disclosure: disclosure);
        }
        else paidDiscard = MoveSelectedCard(effect, card, source, destination, reason, disclosure);
        _logicalDiscards.Complete(discardInvocation);
        if (effect.Destination == SkillProgramCardDestination.SelectedTargetEquipment)
        {
            // Mirror CompleteEquipmentUse's public entry trio (move + event + log);
            // a gifted card never replaces anything, so there is no replaced card.
            _events.AdvanceFact(new EquipmentChangedEvent(frame.Id, destination.OwnerSeat!.Value,
                EquipmentCatalog.Get(card.Kind).Slot, card.Id, card.Kind, ReplacedCardId: null));
            _operations.Log("EquipmentChanged",
                $"{_facts.Name(frame.OwnerSeat)} 将【{EquipmentCatalog.Get(card.Kind).DisplayName}】置于 " +
                $"{_facts.Name(destination.OwnerSeat.Value)} 的装备区。",
                destination.OwnerSeat.Value);
        }
        if (effect.ResultBind is { } bind)
            _operations.SetCardSet(frame.Id, bind, [card.Id],
                effect.RevealBeforeMove || effect.SkipIfNoCards && effect.FreezeMovedCardSuit && effect.Destination == SkillProgramCardDestination.DiscardPile && effect.CardOwnerRef?.Kind == ProgramParticipantRef.SelectedTarget
                    ? SkillProgramCardSetVisibility.Public : SkillProgramCardSetVisibility.Private,
                [paidDiscard ?? _facts.Location(card.Id)], frozenMovedSuit ?? (effect.RevealBeforeMove ? card.Suit : null));
        if (effect.AwaitMovementTriggers)
        {
            if (!_operations.BeginMovementWindow())
                _operations.ReturnMovement(frame.Id);
            return;
        }
        if (effect.CoverageResultBind is { } coverageBind)
            SetProgramAttackRangeCoverage(frame.Id, coverageBind, ownerSeat, beforeCoverage,
                _facts.CountLivingInAttackRange(ownerSeat));
        _frames.AdvanceProgram(frame.Id);
    }

}
