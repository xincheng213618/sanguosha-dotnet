using System.Text.Json.Serialization;

namespace CardGame.Core;

public sealed partial class SkillProgramEffect
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? TargetRequiresMovableCard { get; internal init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? ExcludeDiscardPhaseSuits { get; internal init; }
}

internal sealed class SelectAndMoveOwnedCardProgramOperationDescriptor : ProgramOperationDescriptorBase
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.SelectAndMoveOwnedCard;
    public override ISkillProgramEffectHandler Handler { get; } = new SelectAndMoveOwnedCardSkillProgramEffectHandler();
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
    public override ProgramOperationAiPolicy AiPolicy { get; } =
        new(ProgramOperationAiSemantic.SelectAndMoveOwnedCard, static (effect, context) => context.SelectAndMoveOwnedCard(effect));

    public override SkillProgramEffect Parse(ProgramOperationNodeReader r)
    {
        r.AllowOnly("op", "target", "chooserRef", "cardOwnerRef", "zones", "count", "countExpr", "exceptBind", "onInsufficient", "destination", "destinationZone", "targetRef", "resultBind", "cardCategories", "cardKinds", "suits", "suitFrom", "skipIfNoCards", "allowSameOwnerHandReturn", "coverageResultBind", "awaitMovementTriggers", "revealBeforeMove", "freezeMovedCardSuit", "prohibitReplacingEquipment", "allowDecline", "condition", "slashRedirectPostCostRange", "giveBy", "targetRequiresMovableCard", "excludeDiscardPhaseSuits");
        var target = r.RequiredEnum<SkillProgramEffectTarget>("target");
        if (target != SkillProgramEffectTarget.Owner)
            throw new InvalidOperationException($"Invalid skill program at {r.Path}.target: must be owner.");
        if (r.Has("count") == r.Has("countExpr"))
            throw new InvalidOperationException($"Invalid skill program at {r.Path}: requires exactly one count or countExpr.");
        var countExpression = r.Has("countExpr") ? r.RequiredIntExpression("countExpr") : null;
        var count = countExpression is null ? r.RequiredInt("count") : 0;
        if (countExpression is null && count is < 1 or > 20)
            throw new InvalidOperationException($"Invalid skill program at {r.Path}.count: must be between 1 and 20.");
        var zones = r.RequiredEnumArray<CardZoneKind>("zones");
        if (zones.Count == 0 || zones.Any(zone => zone is not (CardZoneKind.Hand or CardZoneKind.Equipment or CardZoneKind.Judgment)))
            throw new InvalidOperationException($"Invalid skill program at {r.Path}.zones: must contain hand, equipment, or judgment.");
        var destination = r.RequiredEnum<SkillProgramCardDestination>("destination");
        if (destination is not (SkillProgramCardDestination.OwnerHand or SkillProgramCardDestination.DiscardPile or SkillProgramCardDestination.DrawPileTop or
                SkillProgramCardDestination.SelectedTargetHand or SkillProgramCardDestination.SelectedTargetEquipment or
                SkillProgramCardDestination.SelectedTargetCorrespondingZone or SkillProgramCardDestination.OwnerPersistentZone))
            throw new InvalidOperationException($"Invalid skill program at {r.Path}.destination: unsupported destination.");
        var persistentDeposit = destination == SkillProgramCardDestination.OwnerPersistentZone;
        var destinationZone = r.Has("destinationZone") ? r.RequiredEnum<CardZoneKind>("destinationZone") : (CardZoneKind?)null;
        if (persistentDeposit ? destinationZone is not (CardZoneKind.Authority or CardZoneKind.BuquWound or CardZoneKind.Chunlao) : destinationZone is not null)
            throw new InvalidOperationException($"Invalid skill program at {r.Path}.destinationZone: only ownerPersistentZone requires a public persistent owner zone.");
        if ((destination is SkillProgramCardDestination.SelectedTargetHand
                or SkillProgramCardDestination.SelectedTargetEquipment
                or SkillProgramCardDestination.SelectedTargetCorrespondingZone) != r.Has("targetRef"))
            throw new InvalidOperationException($"Invalid skill program at {r.Path}: selectedTargetHand, selectedTargetEquipment, and selectedTargetCorrespondingZone require targetRef only.");
        if (destination == SkillProgramCardDestination.SelectedTargetEquipment &&
            (!r.Has("zones") || r.RequiredEnumArray<CardZoneKind>("zones").Count != 1 ||
             r.RequiredEnumArray<CardZoneKind>("zones")[0] != CardZoneKind.Hand ||
             r.OptionalEnumArray<SkillProgramCardCategory>("cardCategories") is not { Count: 1 } equipmentFilter ||
             equipmentFilter[0] != SkillProgramCardCategory.Equipment))
            throw new InvalidOperationException(
                $"Invalid skill program at {r.Path}: an equipment gift moves one category-filtered hand card.");
        if (destination == SkillProgramCardDestination.SelectedTargetCorrespondingZone &&
            zones.Any(zone => zone is not (CardZoneKind.Equipment or CardZoneKind.Judgment)) &&
            !(zones.Count == 1 && zones[0] == CardZoneKind.Hand))
            throw new InvalidOperationException(
                $"Invalid skill program at {r.Path}: corresponding-zone moves accept equipment, judgment, or (with prohibitReplacingEquipment) hand cards only.");
        var prohibitReplacingEquipment = r.Has("prohibitReplacingEquipment") && r.RequiredBool("prohibitReplacingEquipment");
        if (prohibitReplacingEquipment && (destination != SkillProgramCardDestination.SelectedTargetCorrespondingZone ||
            !(zones is [CardZoneKind.Hand] &&
                r.OptionalEnumArray<SkillProgramCardCategory>("cardCategories") is [SkillProgramCardCategory.Equipment] &&
                r.RequiredParticipantReference("targetRef").Kind == ProgramParticipantRef.SelectedTarget ||
              zones.Contains(CardZoneKind.Equipment) && zones.All(zone => zone is CardZoneKind.Equipment or CardZoneKind.Judgment) &&
                r.RequiredParticipantReference("targetRef").Kind is ProgramParticipantRef.SelectedTarget or
                    ProgramParticipantRef.SelectedFirst or ProgramParticipantRef.SelectedSecond)))
            throw new InvalidOperationException(
                $"Invalid skill program at {r.Path}: prohibitReplacingEquipment requires category-filtered hand cards and a selected target, or one equipment source and a selected participant.");
        if (!prohibitReplacingEquipment && destination == SkillProgramCardDestination.SelectedTargetCorrespondingZone &&
            zones.Count == 1 && zones[0] == CardZoneKind.Hand)
            throw new InvalidOperationException(
                $"Invalid skill program at {r.Path}: hand-source corresponding-zone moves must set prohibitReplacingEquipment.");
        var chooserRef = r.RequiredParticipantReference("chooserRef", allowTurnOwner: persistentDeposit);
        var cardOwnerRef = r.RequiredParticipantReference("cardOwnerRef", allowTurnOwner: persistentDeposit);
        var cardCategories = r.OptionalEnumArray<SkillProgramCardCategory>("cardCategories");
        if (cardCategories is { Count: 0 })
            throw new InvalidOperationException($"Invalid skill program at {r.Path}.cardCategories: must not be empty when specified.");
        if (cardCategories is not null && chooserRef != cardOwnerRef)
            throw new InvalidOperationException($"Invalid skill program at {r.Path}.cardCategories: category filtering requires chooserRef and cardOwnerRef to name the same participant.");
        var cardKinds = r.OptionalEnumArray<CardKind>("cardKinds");
        if (cardKinds is { Count: 0 })
            throw new InvalidOperationException($"Invalid skill program at {r.Path}.cardKinds: must not be empty when specified.");
        var skipIfNoCards = r.Has("skipIfNoCards") && r.RequiredBool("skipIfNoCards");
        var allowSameOwnerHandReturn = r.Has("allowSameOwnerHandReturn") && r.RequiredBool("allowSameOwnerHandReturn");
        var coverageResultBind = r.Has("coverageResultBind") ? r.OptionalIdentifier("coverageResultBind") : null;
        var awaitMovementTriggers = r.Has("awaitMovementTriggers") && r.RequiredBool("awaitMovementTriggers");
        if (persistentDeposit && (chooserRef != cardOwnerRef || chooserRef.Kind is not (ProgramParticipantRef.Owner or ProgramParticipantRef.TurnOwner) ||
            zones is not [CardZoneKind.Hand] || count != 1 || !awaitMovementTriggers || !skipIfNoCards || r.Has("resultBind") || r.Has("exceptBind") || r.Has("onInsufficient")))
            throw new InvalidOperationException($"Invalid skill program at {r.Path}: public pile deposits require one own hand card, optional empty-source skip and awaited movement.");
        var revealBeforeMove = r.Has("revealBeforeMove") && r.RequiredBool("revealBeforeMove");
        var allowDecline = r.Has("allowDecline") && r.RequiredBool("allowDecline");
        if (allowDecline && (!skipIfNoCards || !awaitMovementTriggers ||
            destination != SkillProgramCardDestination.SelectedTargetCorrespondingZone ||
            zones.Any(zone => zone is not (CardZoneKind.Equipment or CardZoneKind.Judgment)) ||
            chooserRef.Kind != ProgramParticipantRef.Owner || cardOwnerRef.Kind != ProgramParticipantRef.SelectedFirst ||
            r.RequiredParticipantReference("targetRef").Kind != ProgramParticipantRef.SelectedSecond))
            throw new InvalidOperationException("Decline requires an awaited optional public ordered field transfer.");
        if (revealBeforeMove && (chooserRef.Kind != ProgramParticipantRef.Owner ||
            cardOwnerRef.Kind != ProgramParticipantRef.Owner || zones.Count != 1 || zones[0] != CardZoneKind.Hand ||
            destination != SkillProgramCardDestination.SelectedTargetHand || !r.Has("resultBind") ||
            r.RequiredParticipantReference("targetRef").Kind != ProgramParticipantRef.SelectedTarget ||
            !awaitMovementTriggers || skipIfNoCards))
            throw new InvalidOperationException($"Invalid skill program at {r.Path}: public transfer requires the owner's single hand card, a selected recipient, resultBind and movement continuation.");
        var providerReward = chooserRef.Kind == ProgramParticipantRef.CardProvider &&
            cardOwnerRef.Kind == ProgramParticipantRef.Owner &&
            r.Has("targetRef") && r.RequiredParticipantReference("targetRef").Kind == ProgramParticipantRef.CardProvider &&
            zones.All(zone => zone is CardZoneKind.Hand or CardZoneKind.Equipment) && awaitMovementTriggers;
        if (allowSameOwnerHandReturn && destination != SkillProgramCardDestination.OwnerHand &&
            (destination != SkillProgramCardDestination.SelectedTargetHand ||
            !providerReward && (zones.Any(zone => zone is not (CardZoneKind.Equipment or CardZoneKind.Judgment)) ||
            r.RequiredParticipantReference("targetRef") != cardOwnerRef)))
            throw new InvalidOperationException($"Invalid skill program at {r.Path}: same-owner hand returns require matching cardOwnerRef/targetRef and public non-hand source zones.");
        if (coverageResultBind is not null && (zones.Count != 1 || zones[0] != CardZoneKind.Equipment ||
            destination is not (SkillProgramCardDestination.SelectedTargetHand or SkillProgramCardDestination.DiscardPile)))
            throw new InvalidOperationException($"Invalid skill program at {r.Path}: coverageResultBind requires equipment movement to hand or discard.");
        var suits = r.OptionalEnumArray<Suit>("suits");
        if (suits is { Count: 0 })
            throw new InvalidOperationException($"Invalid skill program at {r.Path}.suits: must not be empty when specified.");
        var suitFrom = r.Has("suitFrom") ? r.RequiredEnum<SkillProgramSuitSource>("suitFrom") : (SkillProgramSuitSource?)null;
        if (suitFrom is not null && (suits is not null ||
            zones is not [CardZoneKind.Hand] ||
            destination != SkillProgramCardDestination.OwnerHand ||
            cardOwnerRef.Kind != ProgramParticipantRef.EventTarget))
            throw new InvalidOperationException(
                $"Invalid skill program at {r.Path}.suitFrom: damage-card suit matching takes one event-target hand card to the owner's hand without static suits.");
        var effect = new SkillProgramEffect(Op, target, count, r.Condition(), zones: zones,
            destination: destination, destinationZone: destinationZone, resultBind: r.OptionalIdentifier("resultBind"),
            chooserRef: chooserRef, cardOwnerRef: cardOwnerRef, cardCategories: cardCategories,
            suits: suits,
            targetReference: r.Has("targetRef") ? r.RequiredParticipantReference("targetRef") : null,
            skipIfNoCards: skipIfNoCards, allowSameOwnerHandReturn: allowSameOwnerHandReturn,
            coverageResultBind: coverageResultBind, awaitMovementTriggers: awaitMovementTriggers,
            revealBeforeMove: revealBeforeMove, cardKinds: cardKinds,
            prohibitReplacingEquipment: prohibitReplacingEquipment, allowDecline: allowDecline,
            freezeMovedCardSuit: r.Has("freezeMovedCardSuit") && r.RequiredBool("freezeMovedCardSuit"),
            suitFrom: suitFrom, exceptBind: r.OptionalIdentifier("exceptBind"))
        { SlashRedirectPostCostRange = r.Has("slashRedirectPostCostRange") ? r.RequiredBool("slashRedirectPostCostRange") : null,
          GiveBy = ProgramCardGiving.Parse(r, destination), CountExpression = countExpression,
          OnInsufficient = r.Has("onInsufficient") ? r.RequiredEnum<ProgramInsufficientCardBehavior>("onInsufficient") : null,
          ExcludeDiscardPhaseSuits = r.Has("excludeDiscardPhaseSuits") ? r.RequiredBool("excludeDiscardPhaseSuits") : null,
          TargetRequiresMovableCard = r.Has("targetRequiresMovableCard") ? r.RequiredBool("targetRequiresMovableCard") : null };
        var ownPayment = cardOwnerRef.Kind == ProgramParticipantRef.Owner;
        if (effect.ExcludeDiscardPhaseSuits is not null &&
            (effect.ExcludeDiscardPhaseSuits != true || chooserRef.Kind != ProgramParticipantRef.Owner ||
             !ownPayment || count != 1 || destination != SkillProgramCardDestination.DiscardPile ||
             zones.Distinct().Count() != zones.Count || zones.Any(zone => zone is not (CardZoneKind.Hand or CardZoneKind.Equipment)) ||
             !awaitMovementTriggers || skipIfNoCards || effect.Condition.Kind != SkillProgramConditionKind.Always ||
             suits is not null || suitFrom is not null || effect.ExceptBind is not null ||
             effect.SlashRedirectPostCostRange is not null || effect.TargetRequiresMovableCard is not null))
            throw new InvalidOperationException($"Invalid skill program at {r.Path}.excludeDiscardPhaseSuits: requires one mandatory, awaited owner hand or equipment discard without another suit filter.");
        if (effect.TargetRequiresMovableCard is not null &&
            (effect.TargetRequiresMovableCard != true || chooserRef.Kind != ProgramParticipantRef.Owner ||
             cardOwnerRef.Kind is not (ProgramParticipantRef.Owner or ProgramParticipantRef.SelectedTarget) || count != 1 ||
             zones.Distinct().Count() != zones.Count ||
             destination is not (SkillProgramCardDestination.DiscardPile or SkillProgramCardDestination.OwnerHand) ||
             !skipIfNoCards || !awaitMovementTriggers || allowSameOwnerHandReturn ||
             effect.Condition.Kind != SkillProgramConditionKind.Always || effect.GiveBy is not null ||
             !ownPayment && effect.ResultBind is not null ||
             ownPayment && (destination != SkillProgramCardDestination.DiscardPile || allowDecline ||
                 zones.Any(zone => zone is not (CardZoneKind.Hand or CardZoneKind.Equipment)) ||
                 cardKinds is not null || suits is not null || cardCategories is not null || suitFrom is not null ||
                 effect.ExceptBind is not null || effect.OnInsufficient is not null) ||
             zones.Contains(CardZoneKind.Hand) && (cardKinds is not null || suits is not null || suitFrom is not null) ||
             effect.SlashRedirectPostCostRange is not null || ProgramOwnedCardRequests.IsExact(effect)))
            throw new InvalidOperationException($"Invalid skill program at {r.Path}.targetRequiresMovableCard: requires an unconditional awaited single-card move with an empty-source skip, from the selected character or as an unfiltered owner hand/equipment discard.");
        if (ProgramOwnedCardRequests.IsExact(effect) &&
            (chooserRef != cardOwnerRef || zones.Distinct().Count() != zones.Count ||
             zones.Any(zone => zone is not (CardZoneKind.Hand or CardZoneKind.Equipment)) ||
             destination is not (SkillProgramCardDestination.OwnerHand or SkillProgramCardDestination.SelectedTargetHand) ||
             effect.ResultBind is null || effect.ResultBind == effect.ExceptBind || !awaitMovementTriggers ||
             skipIfNoCards || allowDecline || allowSameOwnerHandReturn || revealBeforeMove ||
             prohibitReplacingEquipment || effect.FreezeMovedCardSuit || coverageResultBind is not null ||
             suitFrom is not null || effect.SlashRedirectPostCostRange == true))
            throw new InvalidOperationException($"Invalid skill program at {r.Path}: exact card requests require one material chooser, hand/equipment sources, a hand destination, resultBind and awaited mandatory movement.");
        var optionalEquipmentDiscard = effect.FreezeMovedCardSuit && effect.AwaitMovementTriggers &&
            effect.Destination == SkillProgramCardDestination.DiscardPile && effect.CardCategories is [SkillProgramCardCategory.Equipment] &&
            effect.ChooserRef?.Kind == ProgramParticipantRef.SelectedTarget && effect.CardOwnerRef?.Kind == ProgramParticipantRef.SelectedTarget;
        var actorTop = destination == SkillProgramCardDestination.DrawPileTop && cardOwnerRef.Kind == ProgramParticipantRef.Actor;
        if (destination == SkillProgramCardDestination.DrawPileTop)
        {
            var sourceAllowed = actorTop
                ? effect.Condition.Kind == SkillProgramConditionKind.ChoiceIs &&
                  cardKinds is null && suits is null && !effect.FreezeMovedCardSuit &&
                  (zones is [CardZoneKind.Hand] || zones.Count == 3 && zones.Distinct().Count() == 3)
                : ownPayment && zones is [CardZoneKind.Hand];
            if (!sourceAllowed || chooserRef.Kind != ProgramParticipantRef.Owner || count != 1 ||
                effect.ResultBind is null || !awaitMovementTriggers)
                throw new InvalidOperationException($"Invalid skill program at {r.Path}: a top-deck move requires the owner to select one own hand card or one choice-gated, unfiltered actor card from hand or all three zones, resultBind and awaited movement.");
        }
        if (effect.FreezeMovedCardSuit && (effect.ResultBind is null || effect.SkipIfNoCards && !optionalEquipmentDiscard))
            throw new InvalidOperationException($"Invalid skill program at {r.Path}: freezing a moved suit requires a nonempty resultBind selection.");
        if (effect.Condition.Kind != SkillProgramConditionKind.Always && effect.ResultBind is not null &&
            !(optionalEquipmentDiscard && effect.Condition.Kind == SkillProgramConditionKind.ChoiceIs) && !actorTop)
            throw new InvalidOperationException(
                $"Invalid skill program at {r.Path}.condition: conditional card movement cannot produce a result binding.");
        if (effect.CoverageResultBind is not null &&
            (effect.Condition.Kind != SkillProgramConditionKind.Always || effect.SkipIfNoCards))
            throw new InvalidOperationException(
                $"Invalid skill program at {r.Path}: coverageResultBind requires an unconditional non-skipping movement.");
        return effect;
    }

    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        ParticipantResources(effect.ChooserRef, effect.CardOwnerRef, effect.TargetReference)
            .Concat(effect.ExcludeDiscardPhaseSuits == true
                ? new ProgramResourceOperation[] { new RequireTriggerWindow(SkillProgramTriggerWindow.DiscardPhaseEnded) } : [])
            .Concat(effect.ChooserRef?.Kind == ProgramParticipantRef.TurnOwner
                ? new ProgramResourceOperation[] { new RequireTriggerWindow(SkillProgramTriggerWindow.AfterDamageApplied) } : [])
            .Concat(effect.GiveBy == ProgramGiveActor.SelectedTarget ? new ProgramResourceOperation[] { new ReadSelectedTarget() } : [])
            .Concat(effect.SlashRedirectPostCostRange == true ? new ProgramResourceOperation[] { new ReadSelectedTarget() } : [])
            .Concat(effect.ExceptBind is { } except ? new ProgramResourceOperation[] { new ReadCardSet(except) } : [])
            .Concat(effect.CoverageResultBind is { } coverage
                ? new ProgramResourceOperation[] { new CreateCoverageResult(coverage) }
                : Array.Empty<ProgramResourceOperation>())
            .Concat(effect.ResultBind is { } bind
                ? new ProgramResourceOperation[] { new CreateCardSet(bind, effect.CountExpression is not null ? int.MaxValue : effect.Amount, false,
                    AlreadyMoved: effect.RevealBeforeMove,
                    CardOwner: ProgramOwnedCardRequests.IsExact(effect) ? null : effect.Destination is SkillProgramCardDestination.SelectedTargetHand
                        or SkillProgramCardDestination.SelectedTargetEquipment
                        ? SkillProgramEffectTarget.SelectedTarget : SkillProgramEffectTarget.Owner,
                    Consumed: ProgramOwnedCardRequests.IsExact(effect)) }
                : Array.Empty<ProgramResourceOperation>()).ToArray();
}

internal sealed class RefundCardUseDebitProgramOperationDescriptor : ProgramOperationDescriptorBase
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.RefundCardUseDebit;
    public override ISkillProgramEffectHandler Handler { get; } = new RefundCardUseDebitSkillProgramEffectHandler();
    public override ProgramContextCapability RequiredCapabilities => ProgramContextCapability.CardAction;
    public override ProgramOperationAiPolicy AiPolicy { get; } =
        new(ProgramOperationAiSemantic.RefundCardUseDebit, static (effect, context) => context.RefundCardUseDebit(effect));
    public override SkillProgramEffect Parse(ProgramOperationNodeReader r)
    {
        r.AllowOnly("op", "target", "condition");
        var target = r.RequiredEnum<SkillProgramEffectTarget>("target");
        if (target != SkillProgramEffectTarget.Owner)
            throw new InvalidOperationException($"Invalid skill program at {r.Path}.target: must be owner.");
        var effect = new SkillProgramEffect(Op, target, 0, r.Condition());
        RequireAlways(effect, r.Path);
        return effect;
    }
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) => [];
}

internal sealed class RestoreLimitedTriggerOnMatchingDiscardRankDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.RestoreLimitedTriggerOnMatchingDiscardRank;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramContextCapability RequiredCapabilities => ProgramContextCapability.CardAction;
    public override ProgramFactRequirements FactRequirements => new(Triggered: ProgramTrackedFact.NativeActionAppearance);
    public override ProgramOperationAiPolicy AiPolicy { get; } =
        new(ProgramOperationAiSemantic.RestoreLimitedTriggerUsage, static (_, _) => { });

    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target", "sourceBind", "skillId", "triggerId");
        var target = reader.RequiredEnum<SkillProgramEffectTarget>("target");
        if (target != SkillProgramEffectTarget.Owner)
            throw new InvalidOperationException($"Invalid skill program at {reader.Path}.target: must be owner.");
        return new(Op, target, 0, reader.Condition(), sourceBind: reader.RequiredIdentifier("sourceBind"),
            stateId: reader.RequiredIdentifier("triggerId"), skillIds: [reader.RequiredIdentifier("skillId")]);
    }

    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardUseCommitted), new ReadSingleCardSet(effect.SourceBind!)];

    internal static void Validate(ContentSkillDefinition source, IReadOnlyDictionary<string, ContentSkillDefinition> skills)
    {
        foreach (var trigger in source.Program!.Triggers)
        foreach (var effect in trigger.Effects.Where(effect => effect.Op == SkillProgramEffectOp.RestoreLimitedTriggerOnMatchingDiscardRank))
        {
            if (trigger.Effects[^1] != effect || !trigger.Effects.Take(trigger.Effects.Count - 1).Any(payment => payment is
                { Op: SkillProgramEffectOp.SelectAndMoveOwnedCard, Destination: SkillProgramCardDestination.DiscardPile,
                  Amount: 1, CountExpression: null, Condition.Kind: SkillProgramConditionKind.Always, SkipIfNoCards: false,
                  AwaitMovementTriggers: true, ChooserRef.Kind: ProgramParticipantRef.Owner, CardOwnerRef.Kind: ProgramParticipantRef.Owner } &&
                payment.ResultBind == effect.SourceBind && payment.Zones.All(zone => zone is CardZoneKind.Hand or CardZoneKind.Equipment)))
                throw new InvalidOperationException($"Skill '{source.Id}' must restore limited usage after its awaited owner discard.");
            if (!skills.TryGetValue(effect.SkillIds.Single(), out var target) || !target.Tags.HasFlag(SkillTag.Limited) ||
                target.Program?.Triggers.SingleOrDefault(candidate => candidate.Id == effect.StateId) is not
                    { Optional: true, UsageScope: SkillUsageScope.Game, UsageLimit: 1, NamedUsageGroup: null, ChoiceGroup: null })
                throw new InvalidOperationException($"Skill '{source.Id}' must restore a known limited trigger's once-per-game usage.");
        }
    }

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat, ISkillProgramEffectHost host)
    {
        host.RestoreLimitedTriggerOnMatchingDiscardRank(frame, effect.SourceBind!, effect.SkillIds.Single(), effect.StateId!);
        return SkillProgramStepOutcome.Continue;
    }
}

internal sealed class ChooseOtherOwnedCardDiscardProgramOperationDescriptor : ProgramOperationDescriptorBase
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ChooseOtherOwnedCardDiscard;
    public override ISkillProgramEffectHandler Handler { get; } = new ChooseOtherOwnedCardDiscardSkillProgramEffectHandler();
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(
        ProgramOperationAiSemantic.ChooseOtherOwnedCardDiscard,
        static (effect, context) => context.ChooseOtherOwnedCardDiscard(effect));

    public override SkillProgramEffect Parse(ProgramOperationNodeReader r)
    {
        r.AllowOnly("op", "target", "chooserRef", "zones", "condition");
        var target = r.RequiredEnum<SkillProgramEffectTarget>("target");
        if (target != SkillProgramEffectTarget.Owner)
            throw new InvalidOperationException($"Invalid skill program at {r.Path}.target: must be owner.");
        var zones = r.RequiredEnumArray<CardZoneKind>("zones");
        if (zones.Count == 0 || zones.Any(zone => zone is not
                (CardZoneKind.Hand or CardZoneKind.Equipment or CardZoneKind.Judgment)))
            throw new InvalidOperationException(
                $"Invalid skill program at {r.Path}.zones: must contain hand, equipment, or judgment.");
        return new SkillProgramEffect(Op, target, 1, r.Condition(), zones: zones,
            chooserRef: r.RequiredParticipantReference("chooserRef"));
    }

    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        ParticipantResources(effect.ChooserRef);
}

internal sealed class RestorePhaseHandDiscardsProgramOperationDescriptor : ProgramOperationDescriptorBase
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.RestorePhaseHandDiscards;
    public override ProgramFactRequirements FactRequirements => new(Triggered: ProgramTrackedFact.ActualDiscardRecoveryPhase);
    public override ISkillProgramEffectHandler Handler { get; } = new RestorePhaseHandDiscardsSkillProgramEffectHandler();
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(
        ProgramOperationAiSemantic.RestorePhaseHandDiscards,
        static (effect, context) => context.RestorePhaseHandDiscards(effect));

    public override SkillProgramEffect Parse(ProgramOperationNodeReader r)
    {
        r.AllowOnly("op", "target", "chooserRef", "phaseOwnerRef", "condition");
        var target = r.RequiredEnum<SkillProgramEffectTarget>("target");
        if (target != SkillProgramEffectTarget.Owner)
            throw new InvalidOperationException($"Invalid skill program at {r.Path}.target: must be owner.");
        var chooserRef = r.RequiredParticipantReference("chooserRef");
        var phaseOwnerRef = r.RequiredParticipantReference("phaseOwnerRef");
        if (phaseOwnerRef.Kind != ProgramParticipantRef.EventSource)
            throw new InvalidOperationException(
                $"Invalid skill program at {r.Path}.phaseOwnerRef: the phase owner must be the lifecycle eventSource.");
        return new SkillProgramEffect(Op, target, 1, r.Condition(),
            chooserRef: chooserRef, sourceRef: phaseOwnerRef);
    }

    // The discard-phase-ended boundary inherently supplies the phase owner as its
    // event source, so no damage context resource is required for reading it.
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        ParticipantResources(effect.ChooserRef);
}

internal sealed class ChooseOwnCardDiscardProgramOperationDescriptor : ProgramOperationDescriptorBase
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ChooseOwnCardDiscard;
    public override ISkillProgramEffectHandler Handler { get; } = new ChooseOwnCardDiscardSkillProgramEffectHandler();
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(
        ProgramOperationAiSemantic.ChooseOwnCardDiscard,
        static (effect, context) => context.ChooseOwnCardDiscard(effect));

    public override SkillProgramEffect Parse(ProgramOperationNodeReader r)
    {
        r.AllowOnly("op", "target", "chooserRef", "zones", "condition");
        var target = r.RequiredEnum<SkillProgramEffectTarget>("target");
        if (target != SkillProgramEffectTarget.Owner)
            throw new InvalidOperationException($"Invalid skill program at {r.Path}.target: must be owner.");
        var zones = r.RequiredEnumArray<CardZoneKind>("zones");
        if (zones.Count == 0 || zones.Any(zone => zone is not
                (CardZoneKind.Hand or CardZoneKind.Equipment)))
            throw new InvalidOperationException(
                $"Invalid skill program at {r.Path}.zones: must contain hand or equipment.");
        var chooserRef = r.Has("chooserRef") ? r.RequiredParticipantReference("chooserRef") : null;
        if (chooserRef is not null && chooserRef.Kind is not
            (ProgramParticipantRef.EventSource or ProgramParticipantRef.EventTarget))
            throw new InvalidOperationException(
                $"Invalid skill program at {r.Path}.chooserRef: own-card discard choosers must be eventSource or eventTarget.");
        return new SkillProgramEffect(Op, target, 1, r.Condition(), zones: zones, chooserRef: chooserRef);
    }

    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        ParticipantResources(effect.ChooserRef);
}
