using System.Collections.Frozen;

namespace CardGame.Core;

// Operations declaring a public pile keyed by (owner, skill, instance).
internal interface IInstancePileOperation { }

/// <summary>
/// Whole-catalog skill/program facts compiled once after registry freezing. They deliberately
/// include programs not owned or currently enabled in a match: narrowing that
/// scope would change historical nullable facts and emitted event shapes.
/// </summary>
internal sealed class SkillProgramDependencies
{
    private readonly FrozenSet<SkillProgramTriggerConditionKind> _conditions;
    private readonly FrozenSet<(string SkillId, string BindingId)> _completedDamageSources;
    private readonly FrozenSet<SkillProgramTriggerValueKind> _values;
    private readonly FrozenSet<SkillProgramEffectOp> _activationOperations;
    private readonly FrozenDictionary<SkillProgramEffectOp, IReadOnlyList<string>> _triggerOperationSkillIds;
    private readonly FrozenSet<SkillProgramTriggerWindow> _windows;
    private readonly FrozenSet<SkillProgramCardPolicyKind> _cardPolicyKinds;
    private readonly FrozenSet<(CardKind Kind, SkillProgramCardCategory Category)> _finalizedCards;
    private readonly FrozenSet<(CardKind Kind, SkillProgramCardCategory Category)> _beforeTargetCards;
    private readonly int? _maximumCardPolicyKind;

    internal SkillProgramDependencies(IEnumerable<ContentSkillDefinition> skills)
    {
        var definitions = skills.ToArray();
        var programs = definitions.Select(skill => skill.Program).OfType<SkillProgram>().ToArray();
        var triggers = programs.SelectMany(program => program.Triggers).ToArray();
        var declarationBoundaries = programs.SelectMany(program => program.SkillStates)
            .SelectMany(declaration => declaration.State.Until).ToArray();
        var skillStateBoundaries = triggers.SelectMany(trigger => trigger.Effects)
            .Concat(programs.SelectMany(program => program.Activations).SelectMany(activation => activation.Effects))
            .SelectMany(effect => ProgramOperationCatalog.Default.LifetimeBoundariesFor(effect))
            .Concat(declarationBoundaries).ToArray();
        UsesSkillStatePhaseEnds = skillStateBoundaries.Any(end => end.Event == SkillStateBoundaryEvent.PhaseEnded);
        UsesConsumedAlcoholSlash = triggers.Any(trigger => trigger.RequiresConsumedAlcoholSlash);
        HpSensitiveSkillIds = definitions.Where(skill => skill.Program?.SkillGrants.Any(rule =>
                rule.While.Nodes().Any(node => node.Op is "hp" or "maxHp" or "lostHp" or "hasHp" or "ruleWounded")) == true)
            .Select(skill => skill.Id).ToFrozenSet(StringComparer.Ordinal);
        ConditionalSkillGrantCapabilitySkillIds = definitions.Where(skill => skill.Program?.SkillGrants.Count > 0)
            .Select(skill => skill.Id).ToFrozenSet(StringComparer.Ordinal);
        EquipmentPresenceSkillIds = definitions.Where(skill => skill.Program is { } p &&
            (p.Modifiers.Any(m => m.Condition.ContainsEquipmentPresence()) || p.CardPolicies.Any(c => c.Condition.ContainsEquipmentPresence()) ||
             p.ViewAs.Any(v => v.Condition.ContainsEquipmentPresence()) ||
             p.Activations.Any(a => a.Condition.ContainsEquipmentPresence() || a.Effects.Any(e => e.Condition.ContainsEquipmentPresence())) ||
             p.Triggers.Any(t => t.Effects.Any(e => e.Condition.ContainsEquipmentPresence()))))
            .Select(skill => skill.Id).ToFrozenSet(StringComparer.Ordinal);
        UsesLordSkillProjection = programs.Any(program => program.LordSkillProjection);
        UsesGainPhaseQualification = triggers.Any(trigger => trigger.GainPhaseQualification is not null);
        UsesAnyLivingTurnStart = triggers.Any(trigger => trigger.Window == SkillProgramTriggerWindow.TurnStartBeforeNormalFlow &&
            trigger.TurnOwnerScope is SkillProgramTurnOwnerScope.AnyLiving or SkillProgramTurnOwnerScope.OtherLiving);
        UsesOwnerMarkerCount = programs.Any(program => program.Modifiers.Any(modifier => modifier.ValueExpression == SkillRuleValueExpression.OwnerMarkerCount));
        UsesDrawPhaseDrawCountHandLimit = programs.Any(program => program.Modifiers.Any(modifier =>
            modifier.ValueExpression == SkillRuleValueExpression.CurrentTurnDrawPhaseDrawCountHalfFloor));
        UsesLeiluanBasicUse = programs.Any(program => program.ViewAs.Any(rule => rule.LeiluanBasicUse is not null));
        var resolver = ProgramInstructionResolver.Default;
        RequiredFacts = ProgramFactRequirements.Close(triggers.Aggregate(ProgramTrackedFact.None, (facts, trigger) =>
                facts | resolver.Features(trigger).FactRequirements.Triggered) |
            (triggers.Any(trigger => trigger.UsageScope == SkillUsageScope.Round)
                ? ProgramTrackedFact.ActualRound : ProgramTrackedFact.None) |
            programs.SelectMany(program => program.Activations).Aggregate(ProgramTrackedFact.None,
                (facts, activation) => facts | resolver.Features(activation).FactRequirements.Activated) |
            ProgramPassiveFactRequirementsAttribute.ForSkills(definitions) |
            (UsesLeiluanBasicUse ? ProgramTrackedFact.NativeLegacyActualUseCompletion : ProgramTrackedFact.None) |
            (triggers.Any(trigger => trigger.Invocation?.Source == SkillProgramInvocationSource.InitialHandGain ||
                trigger.MovementOccurrence == SkillProgramMovementOccurrence.PerOtherHandGainBatch)
                ? ProgramTrackedFact.HandGainOccurrence : ProgramTrackedFact.None) |
            (triggers.Any(trigger => trigger.Window == SkillProgramTriggerWindow.CardsMoved &&
                trigger.MovementOccurrence == SkillProgramMovementOccurrence.PerNativeGive)
                ? ProgramTrackedFact.NativeGive : ProgramTrackedFact.None) |
            (triggers.Any(trigger => trigger.ObservesOwnedDiscardEntries)
                ? ProgramTrackedFact.ActualTurnDiscardEntries : ProgramTrackedFact.None) |
            (triggers.Any(trigger => trigger.MovementOccurrence == SkillProgramMovementOccurrence.PerOffTurnLastHandLoss)
                ? ProgramTrackedFact.MovementTiming : ProgramTrackedFact.None) |
            (triggers.Any(trigger => trigger.MovementOccurrence == SkillProgramMovementOccurrence.PerOtherOwnerLoss)
                ? ProgramTrackedFact.ActualTurnCardLoss | ProgramTrackedFact.MovementTiming : ProgramTrackedFact.None) |
            (triggers.Any(trigger => trigger.MovementOccurrence.IsOwnerAcquisition())
                ? ProgramTrackedFact.OwnedCardAcquisition : ProgramTrackedFact.None) |
            (programs.SelectMany(ProgramInstructionFeatures.ExpressionRoots).SelectMany(expression => expression.Nodes())
                .Any(expression => expression.Op is "gainCards" or "gainInitiallyAlive" or "gainFirstOutsideDraw" or "gainPhaseIs" or "gainActualTurn" or "gainRecipientAlive" or "gainHasSource")
                ? ProgramTrackedFact.HandGainOccurrence : ProgramTrackedFact.None) |
            ProgramRuleLifetimeFacts.ForBoundaries(declarationBoundaries).Triggered |
            (programs.SelectMany(ProgramInstructionFeatures.ExpressionRoots).Any(expression =>
                expression.Reads("gainFirstOutsideDraw") || expression.Reads("gainPhaseIs"))
                ? ProgramTrackedFact.MovementTiming : ProgramTrackedFact.None) |
            (UsesGainPhaseQualification ? ProgramTrackedFact.MovementTiming : ProgramTrackedFact.None) |
            (UsesDrawPhaseDrawCountHandLimit || triggers.Any(trigger =>
                resolver.Features(trigger).ConditionKinds.Contains(SkillProgramTriggerConditionKind.NativeDrawActualTurnOrdinalIs))
                ? ProgramTrackedFact.NativeDrawInvocation : ProgramTrackedFact.None) |
            (programs.SelectMany(ProgramInstructionFeatures.ExpressionRoots).Any(expression =>
                expression.Reads("cardUses") || expression.Reads("currentUse"))
                ? ProgramTrackedFact.ActualCardUseHistory : ProgramTrackedFact.None) |
            (programs.SelectMany(ProgramInstructionFeatures.ExpressionRoots).Any(expression => expression.Reads("useSuitCount"))
                ? ProgramTrackedFact.ActualCardUseSuit : ProgramTrackedFact.None) |
            (triggers.Any(trigger => resolver.Features(trigger).UsesCondition(SkillProgramTriggerConditionKind.CardActionMatchesPreviousActualUse))
                ? ProgramTrackedFact.ActualCardUseSuit | ProgramTrackedFact.ActualCardUseRank : ProgramTrackedFact.None) |
            (triggers.Any(trigger => resolver.Features(trigger).UsesCondition(SkillProgramTriggerConditionKind.CardActionRankDividesPreviousActualUse))
                ? ProgramTrackedFact.ActualCardUseRank : ProgramTrackedFact.None) |
            (programs.SelectMany(ProgramInstructionFeatures.ExpressionRoots).Any(expression => expression.Reads("publicRevealCards"))
                ? ProgramTrackedFact.PublicCardRevealHistory : ProgramTrackedFact.None) |
            (programs.SelectMany(ProgramInstructionFeatures.ExpressionRoots).Any(expression => expression.Reads("givenCards"))
                ? ProgramTrackedFact.NativeGive : ProgramTrackedFact.None) |
            (triggers.Any(trigger => trigger.Window == SkillProgramTriggerWindow.ActualPhaseEnded)
                ? ProgramTrackedFact.ActualPhaseEnd : ProgramTrackedFact.None) |
            (UsesDrawPhaseDrawCountHandLimit ||
                programs.Any(program => program.ViewAs.Any(rule => rule.EqualNameLengthUse) ||
                    program.CardPolicies.Any(policy => policy.Kind == SkillProgramCardPolicyKind.HellShiyouIntercept)) ||
                triggers.Any(trigger => trigger.Window == SkillProgramTriggerWindow.NativeDrawStarting)
                || programs.SelectMany(ProgramInstructionFeatures.ExpressionRoots).Any(expression => expression.Reads("phaseCount"))
                ? ProgramTrackedFact.ActualDiscardRecoveryPhase : ProgramTrackedFact.None) |
            (programs.Any(program => program.DamageModifiers.Any(modifier =>
                modifier.Condition == SkillProgramDamageModifierCondition.OwnerUsedHeartSlash) ||
                program.ViewAs.Any(rule => rule.RankTwoDamageUse || rule.EqualNameLengthUse))
                ? ProgramTrackedFact.NativeActionAppearance : ProgramTrackedFact.None));
        _conditions = triggers.SelectMany(trigger => resolver.Features(trigger).ConditionKinds).ToFrozenSet();
        _completedDamageSources = triggers
            .Where(trigger => resolver.Features(trigger).UsesCondition(SkillProgramTriggerConditionKind.CardUseDamagedEventTarget))
            .Select(trigger => (trigger.SourceSkillId!, trigger.SourceViewAsId!)).ToFrozenSet();
        TracksActualTurnUseOrdinal = triggers.Any(trigger => trigger.Effects.Any(effect => effect.Op == SkillProgramEffectOp.NullifyWushuangSecondUse)) || UsesTriggerCondition(SkillProgramTriggerConditionKind.CardActionActualTurnUseOrdinalIs) ||
            triggers.Any(trigger => trigger.Effects.Any(effect => effect.Op == SkillProgramEffectOp.ResolveCuipoActualTurnUse));
        UsesEqualNameLengthUse = programs.Any(program => program.ViewAs.Any(rule => rule.EqualNameLengthUse));
        UsesRankTwoDamageUse = programs.Any(program => program.ViewAs.Any(rule => rule.RankTwoDamageUse));
        HasRoundSlashUseDamageModifiers = programs.Any(program => program.DamageModifiers.Any(modifier =>
            modifier.Condition == SkillProgramDamageModifierCondition.OwnerRoundSlashUseOrdinalWithinLimit));
        HasRoundFirstSlashTargetPolicy = programs.Any(program => program.CardPolicies.Any(policy =>
            policy.Kind == SkillProgramCardPolicyKind.RoundFirstSlashAdditionalTargets));
        HasActualTurnElementalSlashUseDamageModifiers = programs.Any(program => program.DamageModifiers.Any(modifier =>
            modifier.Condition == SkillProgramDamageModifierCondition.OwnerActualTurnElementalSlashUseOrdinalWithinLimit));
        HasGameSlashUseDamageModifiers = programs.Any(program => program.DamageModifiers.Any(modifier =>
            modifier.Condition == SkillProgramDamageModifierCondition.OwnerGameSlashUseOrdinalMultipleOfThree));
        TracksCurrentRoundActualUses = UsesLeiluanBasicUse || HasRoundSlashUseDamageModifiers || HasRoundFirstSlashTargetPolicy || programs.Any(program => program.Modifiers.Any(modifier =>
            modifier.ValueExpression == SkillRuleValueExpression.NegatedCurrentRoundActualUseCount));
        HasWholeActualTurnTrickDamageModifiers = programs.Any(program => program.DamageModifiers.Any(modifier =>
            modifier.Condition == SkillProgramDamageModifierCondition.OwnerActualTurnTrickUseOrdinalWithinLimit));
        HasPublicEnemyParticipantDamageModifiers = programs.Any(program => program.DamageModifiers.Any(modifier =>
            modifier.SourceScope == SkillProgramDamageModifierSourceScope.AllLivingSkillOwners));
        HasMaximumHandRoundDamageModifiers = programs.Any(program => program.DamageModifiers.Any(modifier =>
            modifier.Condition == SkillProgramDamageModifierCondition.OwnerMaximumHandCurrentRound));
        HasSourceDistanceDamageModifiers = programs.Any(program => program.DamageModifiers.Any(modifier =>
            modifier.SourceScope == SkillProgramDamageModifierSourceScope.DamageSource &&
            modifier.Condition == SkillProgramDamageModifierCondition.SourceToTargetDistanceGreaterThan));
        HasSourceHpDamageModifiers = programs.Any(program => program.DamageModifiers.Any(modifier =>
            modifier.SourceScope == SkillProgramDamageModifierSourceScope.DamageSource &&
            modifier.Condition == SkillProgramDamageModifierCondition.SourceHpAtMost));
        HasSourceRoundDamageModifiers = programs.Any(program => program.DamageModifiers.Any(modifier =>
            modifier.SourceScope == SkillProgramDamageModifierSourceScope.DamageSource &&
            modifier.Condition is SkillProgramDamageModifierCondition.SourceRoundIsOdd or SkillProgramDamageModifierCondition.SourceRoundIsEven or
                SkillProgramDamageModifierCondition.SourcePreviousRoundNoDamage or SkillProgramDamageModifierCondition.SourcePreviousRoundDamageBelowThree));
        HasFixedTargetDamageCaps = programs.Any(program => program.DamageModifiers.Any(modifier =>
            modifier.CapsToAmount && modifier.SourceScope == SkillProgramDamageModifierSourceScope.DamageParticipant &&
            modifier.Condition == SkillProgramDamageModifierCondition.Always));
        TracksEffectiveUseNames = triggers.Any(trigger => trigger.Effects.Any(effect => effect.Op == SkillProgramEffectOp.ResolveLeCaiYongFeibai));
        TracksWholeActualTurnUseOrdinal = RequiresFact(ProgramTrackedFact.WholeActualUseDeclaration) || TracksEffectiveUseNames || programs.Any(program => program.CardPolicies.Any(policy => policy.Kind == SkillProgramCardPolicyKind.OwnTurnFirstLostHpUses)) || HasWholeActualTurnTrickDamageModifiers || HasActualTurnElementalSlashUseDamageModifiers || HasGameSlashUseDamageModifiers || triggers.Any(trigger => trigger.Effects.Any(effect =>
            effect.Op is SkillProgramEffectOp.ResolveBingzhongExtraTargets or SkillProgramEffectOp.ResolveMouHuangYueyingBingcai or SkillProgramEffectOp.CaptureWushuangWangongUse));
        TracksCurrentTurnUseKinds = UsesLeiluanBasicUse || TracksActualTurnUseOrdinal || TracksCurrentRoundActualUses || TracksWholeActualTurnUseOrdinal || programs.Any(program =>
            program.Modifiers.Any(modifier => modifier.ValueExpression == SkillRuleValueExpression.CurrentTurnUsedHandSuitCount) ||
            program.Triggers.SelectMany(trigger => trigger.Effects).Any(effect => effect.NumberExpression == SkillProgramNumberExpression.CurrentTurnUsedCardCategoryCount)) ||
            UsesTriggerCondition(SkillProgramTriggerConditionKind.TurnOwnerUsedSameSuitCards);
        _triggerOperationSkillIds = definitions.Where(skill => skill.Program is not null)
            .SelectMany(skill => skill.Program!.Triggers.SelectMany(trigger => trigger.Effects)
                .Select(effect => (effect.Op, SkillId: skill.Id)))
            .GroupBy(entry => entry.Op).ToFrozenDictionary(group => group.Key,
                group => (IReadOnlyList<string>)Array.AsReadOnly(group.Select(entry => entry.SkillId)
                    .Distinct(StringComparer.Ordinal).ToArray()));
        _values = triggers.SelectMany(trigger => resolver.Features(trigger).ValueKinds)
            .Concat(HasTriggerOperation(SkillProgramEffectOp.AddEndingTurnDamageMarker)
                ? new[] { SkillProgramTriggerValueKind.TurnOwnerDamageDealtThisTurn }
                : Array.Empty<SkillProgramTriggerValueKind>()).ToFrozenSet();
        UsesActualTurnDeathBenefits = UsesTriggerValue(SkillProgramTriggerValueKind.ActualTurnDeathCount) ||
            triggers.Any(trigger => trigger.Effects.Any(e => e.NumberExpression == SkillProgramNumberExpression.ActualTurnDeathBenefits));
        _activationOperations = programs.SelectMany(program => program.Activations)
            .SelectMany(activation => activation.Effects).Select(effect => effect.Op).ToFrozenSet();
        _windows = triggers.Select(trigger => trigger.Window).ToFrozenSet();
        _cardPolicyKinds = programs.SelectMany(program => program.CardPolicies).Select(policy => policy.Kind).ToFrozenSet();
        UsesActualPlayPhaseUseLedger = HasCardPolicy(SkillProgramCardPolicyKind.FirstActualPlayUseDistanceUnlimited) ||
            HasCardPolicy(SkillProgramCardPolicyKind.MaximumOwnPlayCardUses) ||
            programs.Any(program => ProgramCommittedUseContracts.RequiresPlayPhaseOrdinals(program.Id)) ||
            HasCardPolicy(SkillProgramCardPolicyKind.StopUsingAfterTrickOrHpCount) ||
            triggers.Any(trigger => trigger.Window == SkillProgramTriggerWindow.CardUseCommitted &&
                trigger.Effects.Any(effect => effect.Op == SkillProgramEffectOp.ObtainDeckCards)) ||
            _triggerOperationSkillIds.Keys.Concat(_activationOperations).Any(op =>
                ProgramOperationCatalog.Default.Resolve(op) is IActualPlayPhaseUseLedgerOperation);
        UsesRoundOnceCardlessBasics = programs.Any(program => program.ViewAs.Any(rule => rule.RoundOnceCardlessBasic is not null));
        UsesTieredRoundConversions = programs.Any(program => program.ViewAs.Any(rule => rule.TieredRoundConversion is not null));
        UsesRoundDistinctBasicUse = programs.Any(program => program.ViewAs.Any(rule => rule.RoundDistinctBasicUse is not null));
        UsesInstancePiles = _triggerOperationSkillIds.Keys.Concat(_activationOperations)
            .Any(op => ProgramOperationCatalog.Default.Resolve(op) is IInstancePileOperation);
        UsesRequestedSlashSources = _activationOperations.Any(op =>
            ProgramOperationCatalog.Default.Resolve(op) is IRequestedSlashSource);
        UsesOwnPublicPileConversions = programs.Any(program => program.ViewAs.Any(rule => rule.SourcePileSkillId is not null));
        UsesRoundGainedRedHandOnly = programs.Any(program => program.ViewAs.Any(rule => rule.RoundGainedRedHandOnly == true));
        UsesDynamicRoundUsage = triggers.Any(trigger => trigger.DynamicUsageLimit is not null);
        UsesRoundTracking = RequiresFact(ProgramTrackedFact.ActualRound) || HasMaximumHandRoundDamageModifiers ||
            HasTriggerOperation(SkillProgramEffectOp.DiscardBoundCardForRoundScaledTurnDuel) ||
            triggers.Any(trigger => trigger.UsageScope == SkillUsageScope.Round) ||
            HasTriggerOperation(SkillProgramEffectOp.ResolveMouYuJinXiayuan) || HasSourceRoundDamageModifiers || HasTriggerOperation(SkillProgramEffectOp.ResolveJiguDamageEquipmentDraw) || HasCardPolicy(SkillProgramCardPolicyKind.FirstRoundCardDamageBecomesMaximumHpLoss) || UsesLeiluanBasicUse || HasTriggerWindow(SkillProgramTriggerWindow.RoundStarting) || HasTriggerWindow(SkillProgramTriggerWindow.RoundEnding) || HasTriggerOperation(SkillProgramEffectOp.ResolveSayingPlayStartObtainAndReply) || HasTriggerOperation(SkillProgramEffectOp.ResolveFengweiRoundStartDraw) || HasTriggerOperation(SkillProgramEffectOp.ResolveZonghuRequiredUseRequest) || HasActivationOperation(SkillProgramEffectOp.ResolveZonghuRequiredUseRequest) || HasActivationOperation(SkillProgramEffectOp.ResolveHuanpeiHandAdjustmentAndBasicUse) || HasTriggerOperation(SkillProgramEffectOp.ResolveGongjieRoundFirstGifts) || HasTriggerOperation(SkillProgramEffectOp.ResolveQiejianLastHandLoss) || HasTriggerOperation(SkillProgramEffectOp.ResolveHuiyunCompletedFireAttack) || HasTriggerOperation(SkillProgramEffectOp.ArmHanyongNativeGroupDamage) || TracksCurrentRoundActualUses || HasTriggerOperation(SkillProgramEffectOp.ResolveMiuyanCompletedUse) || HasTriggerOperation(SkillProgramEffectOp.ResolveXianyingDrawDiscard) || HasTriggerOperation(SkillProgramEffectOp.GiveCardSkipDrawForEnding) || HasTriggerOperation(SkillProgramEffectOp.DrawDyingExitRoundDistance) || HasTriggerOperation(SkillProgramEffectOp.TransferQuxiAtRoundOrDeath) || UsesTriggerValue(SkillProgramTriggerValueKind.RoundTurnSeatCount) || HasTriggerOperation(SkillProgramEffectOp.HoldRoundFocusCards) || HasTriggerOperation(SkillProgramEffectOp.AdjustOneRoundGainedOrdinaryTrickTarget) || HasTriggerOperation(SkillProgramEffectOp.BeginPhaseNamePrediction) || HasTriggerOperation(SkillProgramEffectOp.DrawThenDiscardSuitsForDyingPeach) || UsesTieredRoundConversions || UsesRoundOnceCardlessBasics || HasTriggerWindow(SkillProgramTriggerWindow.TurnBeforeStart) || UsesRoundDistinctBasicUse || UsesRoundGainedRedHandOnly || UsesDynamicRoundUsage || HasActivationOperation(SkillProgramEffectOp.ScheduleFirstRoundGameUsageRefund) || HasTriggerOperation(SkillProgramEffectOp.UseRoundPricedPileDyingAlcohol) || HasTriggerOperation(SkillProgramEffectOp.DrawEndingPairThenBlockRoundIfUnequal) || HasTriggerOperation(SkillProgramEffectOp.ZecaiRoundSettlement) || HasTriggerOperation(SkillProgramEffectOp.FengjiRoundChoice) || HasTriggerOperation(SkillProgramEffectOp.KanggeHealVictim) || HasTriggerOperation(SkillProgramEffectOp.QualifyFirstRoundDamage) || HasTriggerOperation(SkillProgramEffectOp.ArmHongjiNextPhase);
        UsesRoundTracking |= HasTriggerOperation(SkillProgramEffectOp.PayAndDrawWushuangJinzhi) || programs.Any(program => program.Activations.Any(a => a.UsesPerPhaseExpression is not null));
        UsesRoundTracking |= HasActivationOperation(SkillProgramEffectOp.ResolveShanheS5Qiangxi);
        UsesRoundTracking |= skillStateBoundaries.Any(end => end.Event == SkillStateBoundaryEvent.RoundAdvanced);
        UsesRoundTracking |= programs.Any(program => program.Modifiers.Any(modifier => modifier.MinimumRound is not null) ||
            program.DamageModifiers.Any(modifier => modifier.MinimumRound is not null));
        UsesRoundTracking |= HasTriggerOperation(SkillProgramEffectOp.ResolveMouDongZhaoShunji);
        UsesRoundTracking |= HasTriggerOperation(SkillProgramEffectOp.ResolveMobileShiLuSuHaoshi);
        UsesRoundTracking |= HasTriggerOperation(SkillProgramEffectOp.ResolveShiCaoShuangSheQuan);
        UsesRoundTracking |= HasActivationOperation(SkillProgramEffectOp.ResolveChenJiaoQingYan);
        UsesRoundTracking |= HasTriggerOperation(SkillProgramEffectOp.ResolveShiZrFuan);
        UsesRoundTracking |= HasTriggerOperation(SkillProgramEffectOp.ResolveShiLyHuilv);
        UsesRoundTracking |= HasTriggerOperation(SkillProgramEffectOp.AwakenHappyTaishiCiPowei);
        UsesRoundTracking |= HasTriggerOperation(SkillProgramEffectOp.ResolveAnniversaryCheZhouPigua);
        UsesRoundTracking |= HasActivationOperation(SkillProgramEffectOp.ResolveAnniversaryYanXiangYuzheng);
        UsesRoundTracking |= HasTriggerOperation(SkillProgramEffectOp.ChooseMobileShiShepan);
        UsesRoundTracking |= HasActivationOperation(SkillProgramEffectOp.ResolveMouZhugeJinTaozhou);
        UsesRoundTracking |= HasTriggerOperation(SkillProgramEffectOp.GrantDamageTargetSkillAndDrawByRound) ||
            HasTriggerOperation(SkillProgramEffectOp.ResolvePrepPoisonOutcomeByRound);
        UsesRoundTracking |= HasActivationOperation(SkillProgramEffectOp.ResolveShenHuaTuoLuxin) ||
            definitions.Any(skill => skill.Id is "anniversary-god:jingyu" or "mobile-god:renjie" or "mobile:shi-daozhuan");
        _maximumCardPolicyKind = _cardPolicyKinds.Select(kind => (int?)kind).Max();
        var finalized = triggers.Where(trigger => trigger.Window == SkillProgramTriggerWindow.CardUseTargetsFinalized).ToArray();
        _finalizedCards = (from kind in Enum.GetValues<CardKind>()
            from category in Enum.GetValues<SkillProgramCardCategory>()
            where finalized.Any(trigger =>
                (trigger.CardKinds.Count == 0 || ProgramCardKindMatch.Contains(trigger.CardKinds, kind)) &&
                (trigger.CardCategories.Count == 0 || trigger.CardCategories.Contains(category)))
            select (kind, category)).ToFrozenSet();
        var beforeTarget = triggers.Where(trigger => trigger.Window == SkillProgramTriggerWindow.CardUseBeforeTargetEffects).ToArray();
        _beforeTargetCards = (from kind in Enum.GetValues<CardKind>()
            from category in Enum.GetValues<SkillProgramCardCategory>()
            where beforeTarget.Any(trigger =>
                (trigger.CardKinds.Count == 0 || ProgramCardKindMatch.Contains(trigger.CardKinds, kind)) &&
                (trigger.CardCategories.Count == 0 || trigger.CardCategories.Contains(category)))
            select (kind, category)).ToFrozenSet();
        CapturesCompletedResponseSuit = RequiresFact(ProgramTrackedFact.ActualCardUseSuit) ||
            HasTriggerOperation(SkillProgramEffectOp.ResolveMobileShiCaoZhenSifengUse) ||
            HasTriggerOperation(SkillProgramEffectOp.ResolveGouXiangResponse) ||
            HasActivationOperation(SkillProgramEffectOp.ResolveMobileShiXiongtu) || triggers.Any(trigger =>
            trigger.Window == SkillProgramTriggerWindow.CardUseCompleted && trigger.IncludeResponseUses &&
            resolver.Features(trigger).UsesCondition(SkillProgramTriggerConditionKind.CardActionSuitIs));
        TracksPlayCardHistory = RequiresFact(ProgramTrackedFact.NativeActionAppearance) ||
            HasTriggerOperation(SkillProgramEffectOp.BeginPhaseNamePrediction) || HasTriggerOperation(SkillProgramEffectOp.ReplaceAllSlashTargets) ||
            HasTriggerOperation(SkillProgramEffectOp.GrantRandomSkillAndSuitShield) ||
            programs.Any(program => program.ViewAs.Any(rule => rule.InheritPreviousPlaySuit)) ||
            UsesTriggerCondition(SkillProgramTriggerConditionKind.CardActionMatchesPreviousPlayCard) ||
            UsesTriggerCondition(SkillProgramTriggerConditionKind.CardActionSuitIs) ||
            UsesTriggerCondition(SkillProgramTriggerConditionKind.PreviousPlayCardIsBasic) ||
            programs.Any(program => program.Modifiers.Any(item => item.Condition.ContainsPreviousPlayCardIsBasic()) ||
                program.CardPolicies.Any(item => item.Condition.ContainsPreviousPlayCardIsBasic()));
    }

    internal IReadOnlySet<string> EquipmentPresenceSkillIds { get; }
    internal IReadOnlySet<string> ConditionalSkillGrantCapabilitySkillIds { get; }
    internal bool UsesOwnerMarkerCount { get; }
    internal bool UsesDrawPhaseDrawCountHandLimit { get; }
    internal IReadOnlySet<string> HpSensitiveSkillIds { get; }
    internal bool UsesLordSkillProjection { get; }
    internal bool UsesGainPhaseQualification { get; }
    internal bool UsesConsumedAlcoholSlash { get; }
    internal bool UsesAnyLivingTurnStart { get; }
    internal bool UsesActualTurnDeathBenefits { get; }
    internal bool UsesActualPlayPhaseUseLedger { get; }
    internal ProgramTrackedFact RequiredFacts { get; }
    internal bool RequiresFact(ProgramTrackedFact fact) => (RequiredFacts & fact) != ProgramTrackedFact.None;
    internal bool TracksCurrentTurnUseKinds { get; }
    internal bool TracksActualTurnUseOrdinal { get; }
    internal bool TracksCurrentRoundActualUses { get; }
    internal bool TracksWholeActualTurnUseOrdinal { get; }
    internal bool TracksEffectiveUseNames { get; }
    internal bool HasWholeActualTurnTrickDamageModifiers { get; }
    internal bool HasRoundSlashUseDamageModifiers { get; }
    internal bool HasRoundFirstSlashTargetPolicy { get; }
    internal bool HasActualTurnElementalSlashUseDamageModifiers { get; }
    internal bool HasGameSlashUseDamageModifiers { get; }
    internal bool TracksSlashDamageUseOrdinals => HasRoundSlashUseDamageModifiers || HasActualTurnElementalSlashUseDamageModifiers || HasGameSlashUseDamageModifiers || HasRoundFirstSlashTargetPolicy;
    internal bool HasPublicEnemyParticipantDamageModifiers { get; }
    internal bool HasSourceDistanceDamageModifiers { get; }
    internal bool HasSourceHpDamageModifiers { get; }
    internal bool HasSourceRoundDamageModifiers { get; }
    internal bool HasMaximumHandRoundDamageModifiers { get; }
    internal bool HasFixedTargetDamageCaps { get; }
    internal bool UsesDynamicRoundUsage { get; }
    internal bool UsesTieredRoundConversions { get; }
    internal bool UsesLeiluanBasicUse { get; }
    internal bool UsesEqualNameLengthUse { get; }
    internal bool UsesRankTwoDamageUse { get; }
    internal bool UsesRoundOnceCardlessBasics { get; }
    internal bool UsesRoundDistinctBasicUse { get; }
    internal bool UsesRoundGainedRedHandOnly { get; }
    internal bool UsesInstancePiles { get; }
    internal bool UsesRequestedSlashSources { get; }
    internal bool UsesOwnPublicPileConversions { get; }
    internal bool UsesRoundTracking { get; }
    internal bool UsesSkillStatePhaseEnds { get; }
    internal bool CapturesCompletedResponseSuit { get; }
    internal bool TracksPlayCardHistory { get; }
    internal bool UsesTriggerCondition(SkillProgramTriggerConditionKind kind) => _conditions.Contains(kind);
    internal bool TracksCompletedDamageSource(CardConversionSource source) =>
        _completedDamageSources.Contains((source.SkillId, source.BindingId));
    internal bool UsesTriggerValue(SkillProgramTriggerValueKind kind) => _values.Contains(kind);
    internal bool HasTriggerOperation(SkillProgramEffectOp op) => _triggerOperationSkillIds.ContainsKey(op);
    internal bool HasActivationOperation(SkillProgramEffectOp op) => _activationOperations.Contains(op);
    internal IReadOnlyList<string> GetTriggerOperationSkillIds(SkillProgramEffectOp op) =>
        _triggerOperationSkillIds.GetValueOrDefault(op) ?? Array.Empty<string>();
    internal bool HasTriggerWindow(SkillProgramTriggerWindow window) => _windows.Contains(window);
    internal bool HasCardPolicy(SkillProgramCardPolicyKind kind) => _cardPolicyKinds.Contains(kind);
    internal bool HasFinalizedCardTrigger(CardKind kind, SkillProgramCardCategory category) => _finalizedCards.Contains((kind, category));
    internal bool HasBeforeTargetCardTrigger(CardKind kind, SkillProgramCardCategory category) => _beforeTargetCards.Contains((kind, category));
    internal bool HasCardPolicyKindAtOrAbove(int minimum) => _maximumCardPolicyKind >= minimum;
}
