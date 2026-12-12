#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreDirectedTurnCardPoliciesRuntime
{
    internal void GrantProgramDirectedTurnCardPolicy(ProgramSkillFrame frame, ProgramParticipantReference actorReference, ProgramParticipantReference targetReference, IReadOnlyList<CardKind> cardKinds, DirectedTurnCardPolicyEffect effects, DirectedCardPolicyOptions? options = null)
    {
        CardColor? armorColor = null;
        if (options?.ArmorColorSourceBind is { } bind)
        {
            var payment = ProgramBoundCardRuntime.GetProgramCardSet(frame, bind);
            if (payment.CardIds.Count != 1 || payment.SourceLocations.Count != 1 || payment.FrozenRevealedSuit is not { } suit)
                throw new InvalidOperationException("An armor color requires its original frozen discard payment.");
            if (CoreGameEnginePublicPileColorsRuntime.SuitColor(suit) is not { } isRed)
                return;
            armorColor = isRed ? CardColor.Red : CardColor.Black;
        }
        GrantDirectedCardPolicy(frame, _coreProgramCardPaymentsOperations.ResolveProgramParticipant(frame, actorReference),
            _coreProgramCardPaymentsOperations.ResolveProgramParticipant(frame, targetReference), cardKinds, effects, options, armorColor: armorColor);
    }

    internal void GrantDirectedCardPolicy(ProgramSkillFrame frame, int actorSeat, int targetSeat,
        IReadOnlyList<CardKind> cardKinds, DirectedTurnCardPolicyEffect effects, DirectedCardPolicyOptions? options = null, int issuanceSlot = 0,
        CardColor? armorColor = null)
    {
        _coreCardUseModulesOperations.ValidateProgramTurnEffectGrant(frame);
        GrantPolicy(frame, actorSeat, targetSeat, cardKinds, effects, options, issuanceSlot, armorColor,
            CoreGameEngineCardUseModulesRuntime.CreateProgramTurnEffectSource(frame));
    }

    // A rule observing another skill's payment can issue a lasting relation from its own effective instance.
    internal void GrantPermanentAttackRange(ProgramSkillFrame frame, CardUseEffectSource source, int actorSeat,
        int targetSeat, int issuanceSlot)
    {
        // Setup can issue a permanent relation before turn one. Validate the same issuing frame there.
        if (frame.WindowContext?.Window == SkillProgramTriggerWindow.GameStarting)
        {
            if (_resolutionStackOperations._resolutionStack.LastOrDefault() != frame ||
                frame.TriggerId is null || frame.InstructionIndex < 1)
                throw new InvalidOperationException("A setup relation requires its active game-start instruction.");
        }
        else
            _coreCardUseModulesOperations.ValidateProgramTurnEffectGrant(frame);

        if ((uint)source.OwnerSeat >= (uint)_coreMatchParticipantsPlayersAccess._players.Count ||
            source.OwnerSeat != actorSeat && source.OwnerSeat != targetSeat || string.IsNullOrWhiteSpace(source.BindingId) ||
            _coreMatchParticipantsPlayersAccess._players[source.OwnerSeat] is not { IsAlive: true } owner ||
            !_coreNationalSkillsOperations.HasRuntimeSkillInstance(owner, source.SkillId, source.SkillInstanceId))
            throw new InvalidOperationException("A permanent attack-range grant requires an effective participant skill.");

        // Reacquiring the skill does not retire or duplicate an already issued permanent relation.
        var policies = _coreDirectedTurnCardPoliciesDirectedTurnCardPoliciesDirectedTurnCardPolicySequenceAccess._directedTurnCardPolicies;
        if (policies.Any(item => item is { Effects: DirectedTurnCardPolicyEffect.InAttackRange,
                RequiresEffectiveSource: false, Until.Count: 0, While: null } &&
            item.ActorSeat == actorSeat && item.TargetSeat == targetSeat && item.Source.OwnerSeat == source.OwnerSeat &&
            item.Source.SkillId == source.SkillId && item.Source.BindingId == source.BindingId))
            return;

        GrantPolicy(frame, actorSeat, targetSeat, [], DirectedTurnCardPolicyEffect.InAttackRange,
            new() { RequiresEffectiveSource = false, Until = [] }, issuanceSlot, null, source);
    }

    private void GrantPolicy(ProgramSkillFrame frame, int actorSeat, int targetSeat, IReadOnlyList<CardKind> cardKinds,
        DirectedTurnCardPolicyEffect effects, DirectedCardPolicyOptions? options, int issuanceSlot,
        CardColor? armorColor, CardUseEffectSource source)
    {
        if (actorSeat < 0 || actorSeat >= _coreMatchParticipantsPlayersAccess._players.Count ||
            targetSeat < 0 || targetSeat >= _coreMatchParticipantsPlayersAccess._players.Count ||
            actorSeat == targetSeat && effects != DirectedTurnCardPolicyEffect.BypassUseLimit ||
            effects == DirectedTurnCardPolicyEffect.None || issuanceSlot < 0)
            throw new InvalidOperationException("A directed policy requires valid participants, effects and an original issuance slot.");
        if (effects.HasFlag(DirectedTurnCardPolicyEffect.BypassUseLimit) && cardKinds.Count > 0)
            throw new InvalidOperationException("An all-use quota allowance requires all card kinds.");
        options ??= new();
        if ((options.ArmorColorSourceBind is null) != (armorColor is null) || armorColor is { } color &&
            (!Enum.IsDefined(color) || effects != DirectedTurnCardPolicyEffect.IgnoreArmor || options.CaptureOnUse))
            throw new InvalidOperationException("A frozen armor color requires live ignoreArmor as the only policy effect.");
        if (effects.HasFlag(DirectedTurnCardPolicyEffect.InAttackRange) &&
            (effects != DirectedTurnCardPolicyEffect.InAttackRange || cardKinds.Count > 0 || options.CaptureOnUse) ||
            options.While is not null && effects != DirectedTurnCardPolicyEffect.InAttackRange)
            throw new InvalidOperationException("An attack-range relation is independent of card-specific policy effects and card-use snapshots.");
        var effectIndex = frame.InstructionIndex - 1;
        var normalizedKinds = cardKinds.Distinct().Order().ToArray();
        var existing = _coreDirectedTurnCardPoliciesDirectedTurnCardPoliciesDirectedTurnCardPolicySequenceAccess._directedTurnCardPolicies.SingleOrDefault(item => item.ParentFrameId == frame.Id && item.EffectIndex == effectIndex && item.IssuanceSlot == issuanceSlot);
        if (existing is not null)
        {
            if (existing.Source != source || existing.ActorSeat != actorSeat || existing.TargetSeat != targetSeat || !existing.CardKinds.SequenceEqual(normalizedKinds) || existing.Effects != effects ||
                existing.RequiresEffectiveSource != options.RequiresEffectiveSource || existing.CaptureOnUse != options.CaptureOnUse || existing.ArmorColor != armorColor ||
                (existing.While is null ? options.While is not null : options.While is null || !existing.While.StructurallyEquals(options.While)))
                throw new InvalidOperationException("A directed-policy grant key changed its meaning.");
            return;
        }

        var lifetime = _ruleLifetimes.CreateApplicationLifetime(source.OwnerSeat, targetSeat, options.Until,
            new(source.OwnerSeat, targetSeat, IssuedTurnNumber: _coreActualTurnProgressCurrentSeatTurnNumberAccess._turnNumber))
            ?? throw new InvalidOperationException("A directed policy requires a valid boundary lifetime.");
        var policy = new DirectedTurnCardPolicy(++_coreDirectedTurnCardPoliciesDirectedTurnCardPoliciesDirectedTurnCardPolicySequenceAccess._directedTurnCardPolicySequence, _coreActualTurnProgressCurrentSeatTurnNumberAccess._turnNumber, _coreActualTurnProgressCurrentSeatTurnNumberAccess._currentSeat, frame.Id, effectIndex, source, actorSeat, targetSeat, Array.AsReadOnly(normalizedKinds), effects)
        { IssuanceSlot = issuanceSlot, Until = lifetime.Until, RequiresEffectiveSource = options.RequiresEffectiveSource, CaptureOnUse = options.CaptureOnUse, While = options.While, ArmorColor = armorColor };
        _coreDirectedTurnCardPoliciesDirectedTurnCardPoliciesDirectedTurnCardPolicySequenceAccess._directedTurnCardPolicies.Add(policy);
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new DirectedTurnCardPolicyGrantedEvent(policy));
    }

    internal IReadOnlyList<DirectedTurnCardPolicy> ActiveDirectedPolicies() => Array.AsReadOnly(
        _coreDirectedTurnCardPoliciesDirectedTurnCardPoliciesDirectedTurnCardPolicySequenceAccess._directedTurnCardPolicies
            .Where(IsDirectedSourceQualified).ToArray());

    private bool IsDirectedSourceQualified(DirectedTurnCardPolicy item) => !item.RequiresEffectiveSource ||
        _coreNationalSkillsOperations.HasRuntimeSkillInstance(_coreMatchParticipantsPlayersAccess._players[item.Source.OwnerSeat],
            item.Source.SkillId, item.Source.SkillInstanceId);

    internal IReadOnlyList<DirectedTurnCardPolicy> CaptureDirectedPolicies(int actorSeat) => Array.AsReadOnly(
        _coreDirectedTurnCardPoliciesDirectedTurnCardPoliciesDirectedTurnCardPolicySequenceAccess._directedTurnCardPolicies
            .Where(item => item.CaptureOnUse && item.ActorSeat == actorSeat && IsDirectedSourceQualified(item)).ToArray());

    internal bool HasDirectedTurnCardPolicy(int actorSeat, int targetSeat, CardKind cardKind, DirectedTurnCardPolicyEffect effect, long? cardUseFrameId = null)
    {
        var flags = DirectedTurnCardPolicyEffect.None;
        foreach (var item in DirectedPoliciesForUse(actorSeat, cardUseFrameId))
            if (item.TargetSeat == targetSeat && (item.CardKinds.Count == 0 || ProgramCardKindMatch.Contains(item.CardKinds, cardKind)) &&
                (item.ArmorColor is not { } color || effect == DirectedTurnCardPolicyEffect.IgnoreArmor && CoversEquippedArmor(targetSeat, color)))
                flags |= item.Effects;
        return flags.HasFlag(effect) && (effect == DirectedTurnCardPolicyEffect.ForbidTarget ||
            !flags.HasFlag(DirectedTurnCardPolicyEffect.ForbidTarget));
    }

    private bool CoversEquippedArmor(int targetSeat, CardColor color)
    {
        if (_pipelineHooks.ProgramVirtualEquipment(targetSeat, EquipmentSlot.Armor) is not null)
            return false;
        var target = _coreMatchParticipantsPlayersAccess._players[targetSeat];
        var location = CardLocation.Equipment(targetSeat);
        var armor = _fieldEquipment.GetEquipmentWithPrintedEffects(target)
            .Where(card => _fieldEquipment.FieldEquipmentSlot(card) == EquipmentSlot.Armor).ToArray();
        return armor.Length > 0 && armor.All(card =>
            CoreGameEnginePublicPileColorsRuntime.SuitColor(_appearance.EffectiveSuit(target, card, location)) == (color == CardColor.Red));
    }

    internal IEnumerable<DirectedTurnCardPolicy> DirectedPoliciesForUse(int actorSeat, long? cardUseFrameId = null)
    {
        var accepted = GetDirectedPolicySnapshot(actorSeat, cardUseFrameId);
        if (accepted is not null)
            foreach (var item in accepted) yield return item;
        foreach (var item in _coreDirectedTurnCardPoliciesDirectedTurnCardPoliciesDirectedTurnCardPolicySequenceAccess._directedTurnCardPolicies)
            if (item.ActorSeat == actorSeat && (!item.CaptureOnUse || accepted is null) && IsDirectedSourceQualified(item))
                yield return item;
    }
    internal bool IsDirectedCardTargetProhibited(int actorSeat, int targetSeat, CardKind cardKind,
        long? cardUseFrameId = null, CardConversionSource? conversionSource = null) =>
        _coreProgramTargetRulesOperations.TargetRules.IsDirectedProhibited(new(actorSeat, targetSeat, cardKind, cardUseFrameId, conversionSource));
    internal bool IsProvidedSlashTargetProhibited(int actorSeat, int targetSeat, CardKind kind) =>
        _coreProgramTargetRulesOperations.TargetRules.IsProvidedSlashProhibited(new(actorSeat, targetSeat, kind));
    [ProgramTargetRule(ProgramTargetRulePoint.DirectedProhibition, 90)]
    internal bool DirectedTurnTargetProhibited(ProgramDirectedTargetQuery query) => HasDirectedTurnCardPolicy(query.ActorSeat, query.TargetSeat, query.Kind, DirectedTurnCardPolicyEffect.ForbidTarget, query.ExistingUseFrameId);
    [ProgramDistanceRule(ProgramDistanceStage.CardUseExemption, 170)]
    internal bool DistanceCardUseExemption170HasDirectedTurnCardPolicy(ProgramCardDistanceQuery q) => HasDirectedTurnCardPolicy(q.Actor.Seat, q.Target.Seat, q.Kind, DirectedTurnCardPolicyEffect.IgnoreDistance, q.CardUseFrameId);
    [ProgramTargetRule(ProgramTargetRulePoint.SlashQuotaAfterLimit, 100)]
    internal bool DirectedTurnSlashQuotaAfterLimit(ProgramSlashQuotaQuery query) =>
        HasDirectedTurnCardPolicy(query.Actor.Seat, query.Target.Seat, query.Kind, DirectedTurnCardPolicyEffect.BypassSlashLimit) ||
        HasDirectedTurnCardPolicy(query.Actor.Seat, query.Target.Seat, query.Kind, DirectedTurnCardPolicyEffect.BypassUseLimit);
    [ProgramTargetRule(ProgramTargetRulePoint.QuotaAllowance, 90)]
    internal bool DirectedUseQuotaAllowed(ProgramTargetQuotaQuery query) =>
        HasDirectedTurnCardPolicy(query.ActorSeat, query.TargetSeat, CardKind.Slash, DirectedTurnCardPolicyEffect.BypassUseLimit);
}
