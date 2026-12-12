namespace CardGame.Core;

internal sealed record ProgramAiEstimate(
    SkillProgramAiHint Hint,
    double Score,
    bool IsSelfLethal,
    string Approximation);

internal sealed record ProgramAiPublicContext(
    int LivingFactionCount,
    int NormalDrawCount = 0,
    bool ReplacesNormalDraw = false,
    PlayerSkillContext? SelectedTarget = null,
    bool CanUseSlashOnOther = true,
    bool? CardUseIsRed = null,
    bool CardActionActorIsOwner = false,
    bool CardUseDebitActive = false,
    Func<string, bool>? PindianWon = null,
    Func<string, bool>? BooleanState = null,
    Func<string, string?>? ChoiceResult = null,
    PlayerSkillContext? Actor = null,
    CardKind? CardUseEffectiveKind = null,
    // Active action scoring prices these exact input cards separately from effects.
    int? ActivationCardCount = null,
    bool HasClaimableDamageCards = false,
    int? EligibleTargetCount = null,
    int? EventMovedCardCount = null,
    Func<string, bool>? AttackRangeCoverageDecreased = null,
    Func<IReadOnlyList<CardZoneKind>, IReadOnlyList<SkillProgramCardCategory>, IReadOnlyList<CardKind>, bool>? HasOwnedCardCategory = null,
    double CardEffectInterventionScore = 0d,
    Func<string, int>? PhaseUsageCount = null,
    int AttackRange = 0,
    int? LivingPlayersMinHp = null,
    int? TurnOwnerDiscardPhaseHandDiscardCount = null,
    IReadOnlyDictionary<PlayerMarkerKind,int>? AttributedMarkerPaymentCounts = null,
    int? TurnCriterionQuota = null, SkillProgramTriggerFacts? FinalTargetFacts = null,
    double? HpDamageShieldTargetValue = null,
    bool PricePhaseHandExtraTurnTarget = false, int? CurrentTurnUsedCardCategoryCount = null, int? PublicLivingFactionCount = null,
    int EquipmentCardCount = 0,
    Func<string, bool?>? PindianOutcome = null,
    double PairedColorDispositionScore = 0d,
    int? ActualTurnDeathBenefits = null, double TargetedTrickHandHpScore = 0d, double EndRefillNextTurnScore = 0d,
    int LivingPlayerCount = 0,
    double? WholeCardUseNullificationScore = null,
    Func<int, int, int>? SourceOccurrenceDamageBonus = null,
    Func<int, PublicDamagePrediction>? VirtualSlashDamagePrediction = null,
    int? AfterDamageAmount = null,
    ProgramPendingDamageAiContext? PendingDamage = null,
    Func<string, string?>? LastParticipantChoice = null,
    bool SelectedCardCountMatchesTargets = false,
    Func<CardZoneKind, int>? OwnerPersistentZoneCount = null,
    CardZoneKind? ActivationInputZone = null,
    PlayerSkillContext? EventTarget = null,
    int? OwnPublicPileCount = null);

/// <summary>
/// Pure, public-state estimate for schema-23 program compositions. Unknown cards use a
/// uniform four-suit prior; subset size uses the configured maximum and mean rank seven.
/// </summary>
internal static class ProgramCompositionAi
{
    internal static ProgramAiEstimate Estimate(
        IEnumerable<SkillProgramEffect> effects,
        PlayerSkillContext player,
        bool faceDown = false,
        ProgramAiPublicContext? publicContext = null,
        IProgramExpressionWorld? ownerWindowFacts = null)
    {
        ArgumentNullException.ThrowIfNull(effects);
        ArgumentNullException.ThrowIfNull(player);
        var instructions = effects.ToArray();
        var choices = new Dictionary<string, string>(StringComparer.Ordinal);
        var supplied = publicContext ?? new ProgramAiPublicContext(0);
        var handReturn = PindianHandReturnContract.Matches(instructions);
        if (handReturn && supplied.PindianOutcome is null && supplied.PindianWon is null)
        {
            // Opponent faces and deck order are private; retain an even contest
            // prior, and simulate the two coherent branches rather than half moves.
            var won = Estimate(instructions, player, faceDown, supplied with { PindianWon = _ => true, PindianOutcome = _ => true }, ownerWindowFacts);
            var lost = Estimate(instructions, player, faceDown, supplied with { PindianWon = _ => false, PindianOutcome = _ => false }, ownerWindowFacts);
            var hint = new SkillProgramAiHint((int)Math.Round((won.Hint.OwnerDraw + lost.Hint.OwnerDraw) / 2d), 0, 0,
                (int)Math.Round((won.Hint.TargetDraw + lost.Hint.TargetDraw) / 2d), 0, 0, false, false)
            { ValueAdjustment = (won.Hint.ValueAdjustment + lost.Hint.ValueAdjustment) / 2d,
              TargetValueAdjustment = (won.Hint.TargetValueAdjustment + lost.Hint.TargetValueAdjustment) / 2d };
            return new(hint, (won.Score + lost.Score) / 2d, false, "公开手牌数量与未知拼点胜负各半；赠回在完整获牌后按半手估计。");
        }
        var facts = supplied with { ChoiceResult = name => choices.GetValueOrDefault(name) ?? supplied.ChoiceResult?.Invoke(name) };
        var context = new ProgramAiEstimateContext(player, faceDown, facts, ownerWindowFacts);
        if (handReturn) context.PricePindianHandReturnInputs();
        for (var index = 0; index < instructions.Length; index++)
        {
            if (context.PathCancelled) break;
            var effect = instructions[index];
            // Price this paid category prior only when execution reaches its step;
            // a preceding cancelled expression cannot issue its future benefit.
            if (effect is
                { Op: SkillProgramEffectOp.SelectAndMoveOwnedCard, Destination: SkillProgramCardDestination.DiscardPile,
                  ResultBind: not null, CardOwnerRef.Kind: ProgramParticipantRef.EventTarget, Condition.Kind: SkillProgramConditionKind.Always })
            {
                var branches = instructions.Where(next => next.Condition is
                    { Kind: SkillProgramConditionKind.BoundCardsMatchCategories } condition && condition.SourceBind == effect.ResultBind).ToArray();
                var claim = branches.Any(next => next.Op == SkillProgramEffectOp.ClaimCurrentUsePhysicalCards);
                var prevent = branches.Any(next => next.Op == SkillProgramEffectOp.PreventCurrentTargetSlashCancellationByRule);
                if (claim || prevent) context.CurrentUseDiscardCategoryValue(claim, prevent,
                    branches.Any(next => next is { Op: SkillProgramEffectOp.GrantTurnRuleModifier, RuleQuery: SkillRuleQuery.SlashLimit, RuleOperation: SkillRuleOperation.Add, Amount: > 0 }));
            }
            if (effect.Op == SkillProgramEffectOp.UseVirtualOrdinaryTrick &&
                effect.Condition.Kind is SkillProgramConditionKind.PindianWon or SkillProgramConditionKind.PindianNotWon)
            {
                var outcome = facts.PindianOutcome is { } frozenOutcome
                    ? frozenOutcome(effect.Condition.SourceBind!)
                    : facts.PindianWon?.Invoke(effect.Condition.SourceBind!);
                if (outcome is null)
                    context.UseVirtualOrdinaryTrick(effect, 0.5d);
                else if (outcome.Value == (effect.Condition.Kind == SkillProgramConditionKind.PindianWon))
                    context.UseVirtualOrdinaryTrick(effect);
                continue;
            }
            if (!context.EvaluateExpressionCondition(effect.Condition)) continue;
            if (effect.Op == SkillProgramEffectOp.AccumulateSelectedCardCount)
            {
                var before = supplied.PhaseUsageCount?.Invoke(effect.StateId!) ?? 0;
                var after = before + Math.Max(0, supplied.ActivationCardCount ?? 0);
                choices[effect.ResultBind!] = before < effect.Amount && after >= effect.Amount
                    ? "crossed" : "not-crossed";
                continue;
            }
            if (effect.Op is SkillProgramEffectOp.ChooseOption or SkillProgramEffectOp.ChooseDifferentCategoryDiscard)
            {
                if (supplied.ChoiceResult?.Invoke(effect.ResultBind!) is { } committed)
                {
                    choices[effect.ResultBind!] = committed;
                    continue;
                }
                if (effect.Op == SkillProgramEffectOp.ChooseDifferentCategoryDiscard)
                {
                    choices[effect.ResultBind!] = ChooseDifferentCategoryDiscardProgramOperationDescriptor.DeclinedOption;
                    continue;
                }
                var chooser = ProgramChoiceAi.Target(effect.Target, player, facts, effect.ChooserRef);
                if (chooser is null) continue;
                var lastOption = effect.ChoiceMemorySubject is null ? null : facts.LastParticipantChoice?.Invoke(effect.ResultBind!);
                var selected = effect.Options.Where(option => option.Id != lastOption && option.Condition.EvaluateOption(chooser,
                        () => supplied.HasClaimableDamageCards,
                        facts.AttackRangeCoverageDecreased,
                        hasOwnedCardCategory: facts.HasOwnedCardCategory,
                        activationCardCount: facts.ActivationCardCount,
                        boundCardSuitMatchesChoice: (_, _) => false))
                    .OrderByDescending(option => ProgramChoiceAi.Score(instructions.Skip(index + 1),
                        player, chooser, facts with { ChoiceResult = name => name == effect.ResultBind ? option.Id : facts.ChoiceResult!(name) }))
                    .ThenBy(option => option.Id, StringComparer.Ordinal).FirstOrDefault();
                if (selected is not null) choices[effect.ResultBind!] = selected.Id;
                else if (effect.ChoiceMemorySubject is not null) break;
                continue;
            }
            var descriptor = ProgramOperationCatalog.Default.Resolve(effect.Op);
            if (descriptor.LegalityPolicy.CanEstimate(player, facts.SelectedTarget))
            {
                descriptor.AiPolicy.Apply(effect, context);
                if (effect.Op == SkillProgramEffectOp.RecastBoundCards && index == instructions.Length - 2 &&
                    RecastDrawBonus.Find(instructions, effect.SourceBind!) is not null)
                    context.PublicControlValue(4d);
                if (index == 0) context.RecordInitialCardSetCount(effect);
            }
        }
        return context.Build();
    }

    internal static bool EvaluateCondition(SkillProgramCondition condition, PlayerSkillContext player,
        ProgramAiPublicContext? context, Func<ProgramExpression, bool?>? expressionEvaluator = null,
        Func<string, bool>? boundCardsSameColor = null)
    {
        if (condition.Kind == SkillProgramConditionKind.PindianWon && context?.PindianWon is null) return false;
        if (condition.Kind == SkillProgramConditionKind.BooleanState && context?.BooleanState is null) return false;
        return condition.Evaluate(player, context?.SelectedTarget,
            context?.PindianWon ?? (_ => false), context?.BooleanState ?? (_ => false),
            context?.CardUseIsRed, context?.ChoiceResult,
            boundCardsSameColor: boundCardsSameColor,
            attackRangeCoverageDecreased: context?.AttackRangeCoverageDecreased,
            activationCardCount: context?.ActivationCardCount,
            boundCardSuitMatchesChoice: (_, _) => false,
            boundCardCategoryMatchesCardAction: (_, _) => false,
            eventSourceExists: context?.PendingDamage?.SourceSeat is not null,
            expression: expressionEvaluator ?? (expression => ProgramExpressions.EvaluateBool(expression,
                new SkillContextExpressionWorld(player, context?.SelectedTarget, context?.EquipmentCardCount, windowFacts: context?.FinalTargetFacts))));
    }
}

internal sealed partial class ProgramAiEstimateContext
{
    private readonly Dictionary<string, int> _expressionNumbers = new(StringComparer.Ordinal);
    internal bool PathCancelled { get; private set; }
    internal bool EvaluateExpressionCondition(SkillProgramCondition condition) =>
        ProgramCompositionAi.EvaluateCondition(condition, _player, _publicContext,
            expression => ProgramExpressions.EvaluateBool(expression, CurrentExpressionWorld()),
            name => _bindings.TryGetValue(name, out var cards) && ExactCardCount(cards) == 1);
    internal void CaptureExpressionNumber(SkillProgramEffect effect)
    {
        if (ProgramExpressions.EvaluateInt(effect.ValueExpression!, CurrentExpressionWorld()) is { } value)
            _expressionNumbers[effect.ResultBind!] = value;
        else PathCancelled = true;
    }
    internal void CaptureExpressionCards(SkillProgramEffect effect)
    {
        if (ProgramExpressions.EvaluateCardSet(effect.CardSetExpression!, CurrentExpressionWorld()) is { } cards)
            _bindings[effect.ResultBind!] = new(cards.Count,
                EstimatedSuits.Select(suit => (double)cards.Count(card => card.EffectiveSuit == suit)).ToArray(), false,
                CardIds: Array.AsReadOnly(cards.Select(card => card.CardId).ToArray()), CardFacts: cards);
        else PathCancelled = true;
    }
    private static readonly Suit[] EstimatedSuits = Enum.GetValues<Suit>();
    private sealed record CardSetEstimate(double Count, double[] Suits, bool OwnerHeld, bool TargetHeld = false,
        bool ActivationInput = false, IReadOnlyList<int>? CardIds = null,
        IReadOnlyList<ProgramExpressionCardFact>? CardFacts = null, int? ExactCount = null);

    private static int? ExactCardCount(CardSetEstimate cards) => cards.ExactCount ?? cards.CardFacts?.Count;

    internal void RecordInitialCardSetCount(SkillProgramEffect effect)
    {
        // Before other effects, this unfiltered binding has the public size of the owner's hand.
        if (effect is { Op: SkillProgramEffectOp.SelectOwnedCards, Target: SkillProgramEffectTarget.Owner,
                TargetReference: null, NumberExpression: SkillProgramNumberExpression.AllOwnedZoneCards,
                Zones: [CardZoneKind.Hand], CardKinds.Count: 0, Suits.Count: 0, ResultBind: { } name } &&
            _bindings.TryGetValue(name, out var cards))
            _bindings[name] = cards with { ExactCount = _player.HandCount };
    }

    private readonly PlayerSkillContext _player;
    private readonly ProgramAiPublicContext _publicContext;
    private readonly IProgramExpressionWorld? _ownerWindowFacts;
    private readonly Dictionary<string, CardSetEstimate> _bindings = new(StringComparer.Ordinal);
    // True means a known departure; false means a move whose source/destination
    // is unknown. Neither may be replaced by the live pre-simulation location.
    private readonly Dictionary<int, bool> _expressionCardRelocations = [];
    private double _ownerDraw;
    private double _ownerRecovery;
    private double _ownerHpLoss;
    private double _targetDraw;
    private double _targetRecovery;
    private double _targetHpLoss;
    private double _otherAdjustment;
    private double _targetAdjustment;
    private double _estimatedHp;
    private int _estimatedArmor;
    private int _estimatedMaxHp;
    private int _ownerDamage;
    private int _ownerArmorLoss;
    private int _ownerDirectHpLoss;
    private int _ownerMaximumHpLoss;
    private bool _hasOwnerHealthPrediction;
    private readonly List<PublicHealthEffect> _targetHealthEffects = [];
    private PublicDamageSequencePrediction? _targetHealthPrediction;
    private double _estimatedHandCount;
    private bool _becameSelfLethal;
    private bool _faceDown;
    private bool _givesSelected;
    private bool _discardsSelected;
    private bool _canUseSlashOnOther;
    private bool _usesExpressionTargetMaximum;
    private int? _estimatedSelectedTargetCount;
    private int _estimatedNormalDrawAdjustment;

    internal ProgramAiEstimateContext(
        PlayerSkillContext player,
        bool faceDown,
        ProgramAiPublicContext? publicContext = null,
        IProgramExpressionWorld? ownerWindowFacts = null)
    {
        _player = player;
        _publicContext = publicContext ?? new ProgramAiPublicContext(0);
        _ownerWindowFacts = ownerWindowFacts;
        _canUseSlashOnOther = _publicContext.CanUseSlashOnOther;
        _estimatedHp = player.Hp;
        _estimatedArmor = player.Armor;
        _estimatedMaxHp = player.MaxHp;
        _estimatedHandCount = player.HandCount;
        _faceDown = faceDown;
        if (_publicContext.ReplacesNormalDraw)
            _ownerDraw = -Math.Max(0, _publicContext.NormalDrawCount);
    }

    internal void RelativeZoneDemand(SkillProgramEffect effect)
    {
        // One unknown card or equipment loss has public expected value; input cost is priced separately.
        _otherAdjustment += 12d;
    }

    internal void DeckPrograms(SkillProgramEffect effect)
    {
        // Price only public opportunity; deck order and other hands remain unknown.
        _otherAdjustment += effect.Op == SkillProgramEffectOp.ExchangeOwnedCardThroughDeckEnd ? 4d : 6d;
    }

    internal void FinalTargetPublicPile(SkillProgramEffect effect)
    {
        // Only the known public opportunity is priced; anonymous hands remain unknown.
        if (effect.Op == SkillProgramEffectOp.ObtainPublicPileCard)
            Draw(new SkillProgramEffect(SkillProgramEffectOp.Draw, SkillProgramEffectTarget.Owner, 1, effect.Condition));
        else _otherAdjustment += effect.Op == SkillProgramEffectOp.ExchangePublicPileHand ? 1d : 8d;
    }

    internal void FinalTargetTurnCount(SkillProgramEffect effect)
    {
        // Prices only a public discard/draw opportunity; no other player's hand identities are inspected.
        _otherAdjustment += effect.Op == SkillProgramEffectOp.DiscardNonFinalTargetCardThenDraw ? 4d : -2d;
    }

    internal void PublicPersistentPile(SkillProgramEffect effect)
    {
        if (effect.Op == SkillProgramEffectOp.ObtainOwnPublicPile)
        {
            // The legal offer guarantees a nonempty pile. Normal draw is charged by the context.
            var count = Math.Max(1, _publicContext.OwnPublicPileCount ?? 1);
            _ownerDraw += count;
            _estimatedHandCount += count;
            return;
        }
        // Storage improves the public reserve/hand limit; optional exchange can finish
        // at zero cost. This prior reads no unknown deck or other player's private hand.
        _otherAdjustment += effect.Op == SkillProgramEffectOp.StoreTopCardInPublicPile ? 3d :
            effect.Op == SkillProgramEffectOp.ExchangePublicPile ? 1d : 0d;
    }

    internal void PublicPileCashOut(SkillProgramEffect effect)
    {
        if (effect.Op != SkillProgramEffectOp.StoreBoundCardsInPublicPile) return;
        var count = Binding(effect.SourceBind).Count;
        _ownerDraw -= count;
        _estimatedHandCount = Math.Max(0d, _estimatedHandCount - count);
        // Price a bounded future draw/use opportunity; the stored card is paid now.
        // Neither the next deck identities nor another player's private hand is known.
        _otherAdjustment += Math.Min(1d, count) * 10d;
    }

    internal void PriceTurnQuotaPeek(SkillProgramEffect effect)
    {
        var quota = _publicContext.TurnCriterionQuota ?? effect.Amount;
        if (quota == 0) LoseHp(new SkillProgramEffect(SkillProgramEffectOp.LoseHp, SkillProgramEffectTarget.Owner, 1, effect.Condition));
        else Draw(new SkillProgramEffect(SkillProgramEffectOp.Draw, SkillProgramEffectTarget.Owner, quota, effect.Condition));
    }

    internal void Draw(SkillProgramEffect effect)
    {
        if (effect.Target is SkillProgramEffectTarget.HpPairHigher or SkillProgramEffectTarget.HpPairLower &&
            (_publicContext.SelectedTarget is null || _publicContext.SelectedTarget.Hp == _player.Hp ||
             _publicContext.SelectedTarget.Seat == _player.Seat)) return;
        var amount = effect.NumberExpression switch
        {
            SkillProgramNumberExpression.OwnerMaxHp => Math.Max(0, _player.MaxHp),
            SkillProgramNumberExpression.CurrentHandEmptyTwoOtherwiseOne => _estimatedHandCount == 0 ? 2 : 1,
            // Zero is always tied for least; this composition estimate has no peer hand-count context.
            SkillProgramNumberExpression.OwnerLeastHandTwoOtherwiseOne => _estimatedHandCount == 0 ? 2 : 1,
            SkillProgramNumberExpression.CurrentTurnUsedCardCategoryCount => _publicContext.CurrentTurnUsedCardCategoryCount ?? 0,
            // The native offer exists only when there is at least one common target.
            SkillProgramNumberExpression.PreviousActualUseCommonTargetCount => 1,
            SkillProgramNumberExpression.ActualTurnDeathBenefits => _publicContext.ActualTurnDeathBenefits ?? 0,
            SkillProgramNumberExpression.OwnerLostHp or SkillProgramNumberExpression.BoundaryWangYiMijiCount => Math.Max(0, _player.MaxHp - _player.Hp),
            SkillProgramNumberExpression.LivingFactionCount => _publicContext.LivingFactionCount,
            SkillProgramNumberExpression.LivingPlayersMinHp => _publicContext.LivingPlayersMinHp ?? _player.Hp,
            SkillProgramNumberExpression.TargetLostHp => TargetsOwner(effect)
                ? Math.Max(0, _player.MaxHp - _player.Hp)
                : _publicContext.SelectedTarget is { } wounded ? Math.Max(0, wounded.MaxHp - wounded.Hp) : 1d,
            SkillProgramNumberExpression.BoundCardCount => Binding(effect.SourceBind).Count,
            SkillProgramNumberExpression.CurrentAttackRange =>
                Math.Max(1, _publicContext.AttackRange > 0 ? _publicContext.AttackRange : 1),
            _ => effect.Amount
        };
        if (effect.AmountExpression is { } expression)
        {
            if (EvaluateAmount(expression, effect.OnUnknownAmount) is not { } evaluated) return;
            amount = evaluated;
        }
        if (_publicContext.PendingDamage is { } pendingDamage &&
            pendingDamage.TryScoreDraw(effect, Rounded(amount), out var recipient, out var score))
        {
            _otherAdjustment += score;
            if (recipient == _player.Seat)
                _estimatedHandCount += amount;
        }
        else if (TargetsOwner(effect))
        {
            _ownerDraw += amount;
            _estimatedHandCount += amount;
        }
        else _targetDraw += amount;
        if (effect.ResultBind is { } bind)
            _bindings[bind] = UnknownCards(amount, ownerHeld: true);
    }

    internal void FinalTargetGift()
    {
        _givesSelected = true;
        _targetDraw += 1d;
        // Public estimate only: one paid entity and a bounded two-category reward prior.
        _ownerDraw += 0.5d;
    }

    internal void PhaseOwnerAlcohol(SkillProgramEffect effect)
    {
        if (_publicContext.SelectedTarget?.Seat == _player.Seat) _otherAdjustment += 6d;
        else if (_publicContext.SelectedTarget is not null)
        {
            _targetHpLoss += effect.Amount;
            _targetAdjustment += 6d; // Public Wine buff prior, without target hand inspection.
        }
    }

    internal void PlaceSelectedEquipment()
    {
        _givesSelected = true;
        // Public placement value; no fictitious Draw or hidden target hand inspection.
        _targetAdjustment += 5d;
        _otherAdjustment += 2d;
    }

    internal void FrozenHpPairBenefits()
    {
        // Before a recipient is selected, price the public draw/recovery opportunity
        // without inventing a Draw receipt or inspecting a target's hidden hand.
        if (_publicContext.SelectedTarget is null) _otherAdjustment += 14d;
    }

    internal void ConvertingGiftDamage(int handLimit)
    {
        _givesSelected = true;
        _targetDraw += 1d;
        _targetHpLoss += 1d;
        if (_publicContext.SelectedTarget is { Hp: <= 1 }) _ownerDraw += Math.Max(0, handLimit - _estimatedHandCount);
    }
    internal void ObserveDamageGift(int handLimit)
    {
        // Retention is uncertain; use public owner hand count and a bounded prior.
        _targetDraw += 1d;
        _ownerDraw += Math.Max(0, handLimit - Math.Max(0, _estimatedHandCount - 1)) * 0.5d;
        _otherAdjustment += 1d;
    }
    internal void DrawToHandCount(SkillProgramEffect effect)
    {
        var limit = effect.NumberExpression == SkillProgramNumberExpression.LivingPlayerCount
            ? _publicContext.LivingPlayerCount : effect.Amount;
        if (effect.CapAtTargetMaxHp)
        {
            if (TargetsOwner(effect))
            {
                if (_player.HpUndefined) return;
                limit = Math.Min(limit, _estimatedMaxHp);
            }
            else
            {
                if (_publicContext.SelectedTarget is not { HpUndefined: false } target) return;
                limit = Math.Min(limit, _targetHealthPrediction?.MaxHpAfter ?? target.MaxHp);
            }
        }
        if (TargetsOwner(effect))
        { var count=Math.Max(0,limit-_estimatedHandCount); _ownerDraw+=count; _estimatedHandCount+=count; }
        else _targetDraw += Math.Max(0,limit-(_publicContext.SelectedTarget?.HandCount ?? limit));
    }
    internal void DeferredHandAlignment()
    {
        // The immediate delta uses public hand counts. Future hand changes are
        // unknown; keep only a small opportunity prior for the second actual end.
        if (_publicContext.SelectedTarget is { } target)
            _targetDraw += target.HandCount < _estimatedHandCount
                ? Math.Max(0, Math.Min(5, _estimatedHandCount) - target.HandCount)
                : -Math.Max(0, target.HandCount - _estimatedHandCount);
        _otherAdjustment += 1d;
    }

    internal void GrantArmor(SkillProgramEffect effect)
    {
        if (TargetsOwner(effect))
        {
            ApplyOwnerHealth(new(PublicHealthEffectKind.GrantArmor, effect.Amount));
            _otherAdjustment += effect.Amount * 8d;
        }
        else
        {
            ApplyTargetHealth(new(PublicHealthEffectKind.GrantArmor, effect.Amount));
            _targetAdjustment += effect.Amount * 8d *
                (effect.Target == SkillProgramEffectTarget.SelectedTargets ? _estimatedSelectedTargetCount ?? 1 : 1);
        }
    }

    internal void Recover(SkillProgramEffect effect)
    {
        if (effect.Target is SkillProgramEffectTarget.HpPairHigher or SkillProgramEffectTarget.HpPairLower &&
            (_publicContext.SelectedTarget is null || _publicContext.SelectedTarget.Hp == _player.Hp ||
             _publicContext.SelectedTarget.Seat == _player.Seat)) return;
        var amount = effect.NumberExpression switch
        {
            SkillProgramNumberExpression.BoundCardCount => Binding(effect.SourceBind).Count,
            SkillProgramNumberExpression.AfterDamageAmount => Math.Max(0, _publicContext.AfterDamageAmount ?? 1),
            _ => effect.Amount
        };
        if (effect.AmountExpression is { } expression)
        {
            if (EvaluateAmount(expression, effect.OnUnknownAmount) is not { } evaluated) return;
            amount = evaluated;
        }
        if (TargetsOwner(effect))
        {
            var actual = Math.Min(amount, Math.Max(0, _estimatedMaxHp - _estimatedHp));
            _ownerRecovery += actual;
            ApplyOwnerHealth(new(PublicHealthEffectKind.Recover, Rounded(amount)));
        }
        else
        {
            ApplyTargetHealth(new(PublicHealthEffectKind.Recover, Rounded(amount)));
            _targetRecovery += Rounded(amount * (effect.Target == SkillProgramEffectTarget.SelectedTargets
                ? _estimatedSelectedTargetCount ?? 2 : 1));
        }
    }

    internal void PriceParticipantMarker(SkillProgramEffect effect)
    {
        // A forced random target and possible HP loss are a liability for the holder.
        _otherAdjustment += effect.Amount * 8d;
        if (effect.Target == SkillProgramEffectTarget.SelectedTarget)
            _targetAdjustment += effect.Amount * (effect.Marker == PlayerMarkerKind.Dun ? -14d : 14d);
    }
    internal void PriceAttributedMarkerOrHpPayment(SkillProgramEffect effect)
    {
        // New attributed gift programs opt into exact public affordability; old Rage estimates stay unchanged.
        if(_publicContext.AttributedMarkerPaymentCounts is not { } counts)return;
        if(counts.GetValueOrDefault(effect.Marker!.Value)<effect.Amount)
            LoseHp(new SkillProgramEffect(SkillProgramEffectOp.LoseHp,SkillProgramEffectTarget.Owner,effect.Amount,effect.Condition));
        else _otherAdjustment-=effect.Amount*6d;
    }
    internal void LoseHp(SkillProgramEffect effect)
    {
        var amount = effect.AmountExpression is { } expression ? EvaluateAmount(expression, effect.OnUnknownAmount) : effect.Amount;
        if (amount is null) return;
        if (TargetsOwner(effect)) ApplyOwnerHealth(new(PublicHealthEffectKind.HpLoss, amount.Value));
        else ApplyTargetHealth(new(PublicHealthEffectKind.HpLoss, amount.Value));
    }

    private IProgramExpressionWorld CurrentExpressionWorld() => new SkillContextExpressionWorld(_player with
        {
            Hp = Rounded(_estimatedHp), MaxHp = Rounded(_estimatedMaxHp),
            HandCount = Rounded(_estimatedHandCount), HpValueProvider = null
        }, _publicContext.SelectedTarget, _publicContext.EquipmentCardCount,
            ReadEstimatedBindingStat,
            name => _expressionNumbers.TryGetValue(name, out var value) ? value : null, _publicContext.FinalTargetFacts,
            _ownerWindowFacts, (cardId, name) => _bindings.TryGetValue(name, out var binding) && binding.CardIds is { } ids
                ? ids.Contains(cardId) : null,
            name => _bindings.TryGetValue(name, out var binding) ? binding.CardFacts : _ownerWindowFacts?.BoundCards(name),
            card => card.SourceEntrySequence is null ? null :
                _expressionCardRelocations.TryGetValue(card.CardId, out var departed) ? departed ? false : null :
                _ownerWindowFacts?.CardStillAtSource(card),
            _publicContext.OwnerPersistentZoneCount is null ? null : ReadEstimatedOwnerPersistentZoneCount);

    private int? ReadEstimatedBindingStat(string stat, string name)
    {
        if (!_bindings.TryGetValue(name, out var cards)) return null;
        return stat switch
        {
            "boundCount" => Rounded(cards.Count),
            "boundDistinctRankCount" when ExactCardCount(cards) is int count and (0 or 1) => count,
            _ => null
        };
    }

    private int? ReadEstimatedOwnerPersistentZoneCount(CardZoneKind zone)
    {
        var currentCount = _publicContext.OwnerPersistentZoneCount?.Invoke(zone);
        if (currentCount is null || !_discardsSelected || _publicContext.ActivationInputZone != zone)
            return currentCount;
        return Math.Max(0, currentCount.Value - (_publicContext.ActivationCardCount ?? 0));
    }

    private int? EvaluateAmount(ProgramExpression expression, SkillProgramUnknownAmountBehavior onUnknown)
    {
        if (ProgramExpressions.EvaluateInt(expression, CurrentExpressionWorld()) is { } amount)
            return Math.Max(0, amount);
        if (onUnknown == SkillProgramUnknownAmountBehavior.CancelBinding) PathCancelled = true;
        return null;
    }

    internal void Reveal(SkillProgramEffect effect)
    {
        var amount = effect.NumberExpression switch
        {
            // Each legal remaining-use offer has at least one card slot.
            // Price only that guaranteed slot without consulting the private deck.
            SkillProgramNumberExpression.RemainingTurnUsesIncludingCurrent => 1,
            SkillProgramNumberExpression.OwnerLostHp => Math.Max(0, _player.MaxHp - _player.Hp),
            _ => effect.Amount
        };
        if (effect.AmountExpression is { } expression)
        {
            if (EvaluateAmount(expression, effect.OnUnknownAmount) is not { } evaluated) return;
            amount = evaluated;
        }
        _bindings[effect.ResultBind!] = UnknownCards(amount, ownerHeld: false);
    }

    internal void Filter(SkillProgramEffect effect)
    {
        var source = Binding(effect.SourceBind);
        var suits = new double[EstimatedSuits.Length];
        for (var index = 0; index < EstimatedSuits.Length; index++)
            suits[index] = source.Suits[index] *
                ProgramCardSetFilter.PriorForSuit(EstimatedSuits[index], effect.Suits, effect.CardCategories,
                    effect.EquipmentSlots, effect.CardKinds);
        _bindings[effect.ResultBind!] = new CardSetEstimate(suits.Sum(), suits, source.OwnerHeld, source.TargetHeld,
            source.ActivationInput);
    }

    internal void Subset(SkillProgramEffect effect)
    {
        var source = Binding(effect.SourceBind);
        var rankCapacity = effect.MaximumRankSum / 7d;
        var count = Math.Min(source.Count, Math.Min(effect.MaximumCards, rankCapacity));
        count = Math.Min(source.Count, Math.Max(effect.MinimumCards, count));
        var ratio = source.Count <= 0 ? 0 : count / source.Count;
        _bindings[effect.ResultBind!] = new CardSetEstimate(
            count, source.Suits.Select(value => value * ratio).ToArray(), source.OwnerHeld, source.TargetHeld,
            source.ActivationInput);
        if (!source.OwnerHeld && count > 0 && source.Count > count)
            _otherAdjustment += Math.Min(8d, (source.Count - count) * 2d);
    }

    internal void Move(SkillProgramEffect effect)
    {
        var source = Binding(effect.SourceBind);
        var except = effect.ExceptBind is null ? null : Binding(effect.ExceptBind);
        var count = Math.Max(0, source.Count - (except?.Count ?? 0));
        var ids = source.CardIds is { } sourceIds && (except is null || except.CardIds is not null)
            ? Array.AsReadOnly(sourceIds.Except(except?.CardIds ?? []).ToArray()) : null;
        if (ids is not null)
            foreach (var id in ids)
            {
                var card = source.CardFacts?.SingleOrDefault(fact => fact.CardId == id);
                var destination = ExpressionMoveDestination(effect, card);
                if (destination is { } target && card?.CapturedLocation is { } origin)
                {
                    if (target != origin) _expressionCardRelocations[id] = true;
                }
                else _expressionCardRelocations.TryAdd(id, false);
            }
        if (effect.ResultBind is { } result)
            _bindings[result] = source with
            {
                Count = count, OwnerHeld = false, TargetHeld = false, ActivationInput = false, CardIds = ids,
                ExactCount = except is null ? source.ExactCount : ids?.Count,
                CardFacts = ids is not null && source.CardFacts is { } facts
                    ? Array.AsReadOnly(facts.Where(card => ids.Contains(card.CardId))
                        .Select(card => ExpressionMoveDestination(effect, card) is { } destination && card.CapturedLocation == destination
                            ? card : card with { CapturedLocation = ExpressionMoveDestination(effect, card), SourceEntrySequence = null }).ToArray()) : null
            };
        if (effect.Destination == SkillProgramCardDestination.OwnerHand && !source.OwnerHeld)
        {
            _ownerDraw += count;
            _estimatedHandCount += count;
        }
        else if (effect.Destination == SkillProgramCardDestination.DiscardPile && source.OwnerHeld)
        {
            if (source.ActivationInput && _publicContext.ActivationCardCount is not null)
                _discardsSelected = true;
            else
                _ownerDraw -= count;
            _estimatedHandCount = Math.Max(0d, _estimatedHandCount - count);
        }
        else if (effect.Destination == SkillProgramCardDestination.OwnerPersistentZone && source.OwnerHeld)
        {
            _otherAdjustment += count * 4d;
            _estimatedHandCount = Math.Max(0d, _estimatedHandCount - count);
        }
        else if (effect.Destination == SkillProgramCardDestination.SelectedTargetHand && source.OwnerHeld)
        {
            _ownerDraw -= count;
            _estimatedHandCount = Math.Max(0d, _estimatedHandCount - count);
            _targetDraw += count;
        }
        if (source.TargetHeld && effect.Destination is SkillProgramCardDestination.DiscardPile or
                SkillProgramCardDestination.OwnerHand or SkillProgramCardDestination.DrawPileTop)
            _targetDraw -= count;
        // Bindings retain their original location. A move can consume only
        // part of a source through exceptBind; its remaining cards did not move.
    }

    private CardLocation? ExpressionMoveDestination(SkillProgramEffect effect, ProgramExpressionCardFact? card) => effect.Destination switch
    {
        SkillProgramCardDestination.OwnerHand => CardLocation.Hand(_player.Seat),
        SkillProgramCardDestination.DiscardPile => CardLocation.DiscardPile,
        SkillProgramCardDestination.DrawPileTop or SkillProgramCardDestination.DrawPileBottom or SkillProgramCardDestination.DrawPileTopOrBottom => CardLocation.DrawPile,
        SkillProgramCardDestination.OwnerPersistentZone when effect.DestinationZone is { } zone => new(zone, _player.Seat),
        SkillProgramCardDestination.SelectedTargetHand when _publicContext.SelectedTarget is { } target => CardLocation.Hand(target.Seat),
        SkillProgramCardDestination.SelectedTargetEquipment when _publicContext.SelectedTarget is { } target => CardLocation.Equipment(target.Seat),
        SkillProgramCardDestination.SelectedTargetCorrespondingZone when _publicContext.SelectedTarget is { } target &&
            card?.CapturedLocation is { Zone: CardZoneKind.Hand or CardZoneKind.Equipment or CardZoneKind.Judgment } source => new(source.Zone, target.Seat),
        _ => null
    };
    internal void AcceptBoundMovement(SkillProgramEffect effect)
    {
        var source = Binding(effect.SourceBind);
        if (source.Count <= 0) { PathCancelled = true; return; }
        _bindings[effect.ResultBind!] = source with { OwnerHeld = true, TargetHeld = false, ActivationInput = false };
    }

    internal void ShownBoundGift(SkillProgramEffect effect)
    {
        var count = Binding(effect.SourceBind).Count;
        _ownerDraw -= count;
        _estimatedHandCount = Math.Max(0, _estimatedHandCount - count);
        _targetDraw += count;
        _otherAdjustment += Math.Min(3, count);
    }

    internal void GiftedSlashUseReward(SkillProgramEffect effect)
    {
        if (effect.Op != SkillProgramEffectOp.GiveBoundHandAsSlashWithUseReward) return;
        ShownBoundGift(effect);
        // The real owner pays now; later use and its one/two-card reward are only
        // a bounded public opportunity, with no recipient hand or deck inspection.
        _otherAdjustment += Math.Min(1d, Binding(effect.SourceBind).Count) * 8d;
    }

    internal void Gift(SkillProgramEffect effect)
    {
        _ = Binding(effect.SourceBind); // The owner may keep the card, so the choice has no forced cost.
    }

    internal void TransferRandomOwnedCard(SkillProgramEffect effect)
    {
        _ownerDraw -= 1d;
        _estimatedHandCount = Math.Max(0d, _estimatedHandCount - 1d);
        _targetDraw += 1d;
        _bindings[effect.ResultBind!] = UnknownCards(1d, ownerHeld: false) with { TargetHeld = true };
    }

    internal void AccumulateSelectedCardCount(SkillProgramEffect effect) { }

    internal void SelectTarget(SkillProgramEffect effect) { }

    internal void SelectTargets(SkillProgramEffect effect)
    {
        if (effect.SourceBind is not null)
        {
            var cap = (int)Math.Floor(Math.Min(effect.MaximumTargets, Math.Max(0d, Binding(effect.SourceBind).Count)));
            _estimatedSelectedTargetCount = Math.Min(cap, Math.Max(0,
                _publicContext.EligibleTargetCount ?? 1));
            return;
        }
        if (effect.ValueExpression is { } expression)
        {
            if (EvaluateAmount(expression, SkillProgramUnknownAmountBehavior.CancelBinding) is not { } maximum)
                return;
            _usesExpressionTargetMaximum = true;
            _estimatedSelectedTargetCount = Math.Min(Math.Min(maximum, effect.MaximumTargets),
                Math.Max(0, _publicContext.EligibleTargetCount ?? effect.MinimumTargets));
            return;
        }
        var expressionLimit = effect.NumberExpression switch
        {
            SkillProgramNumberExpression.EventMovedCardCount => Math.Max(0, _publicContext.EventMovedCardCount ?? 0),
            SkillProgramNumberExpression.PlannedNormalDrawCount => Math.Max(0,
                checked(_publicContext.NormalDrawCount + _estimatedNormalDrawAdjustment)),
            SkillProgramNumberExpression.CurrentHandCount => Math.Max(0, (int)Math.Floor(_estimatedHandCount)),
            _ => effect.MaximumTargets
        };
        var upperBound = Math.Min(effect.MaximumTargets, expressionLimit);
        // A draw-phase candidate supplies an exact public target count. Other callers
        // may omit it; use the minimum legal selection rather than inventing zero.
        _estimatedSelectedTargetCount = _publicContext.EligibleTargetCount is { } eligible
            ? Math.Min(upperBound, Math.Max(0, eligible))
            : Math.Min(upperBound, effect.MinimumTargets);
    }

    internal void SelectSourceCard(SkillProgramEffect effect) =>
        _bindings[effect.ResultBind!] = UnknownCards(1d, ownerHeld: false);

    internal void DyingRescue(SkillProgramEffect effect) => _otherAdjustment += 6d;

    internal void SelectOwnedCards(SkillProgramEffect effect)
    {
        var count = effect.MinimumCards > 0 ? effect.MinimumCards :
            effect.NumberExpression switch
            {
                SkillProgramNumberExpression.OwnerLostHp => Math.Max(0, _player.MaxHp - _player.Hp),
                SkillProgramNumberExpression.HandHalfFloor => (int)(_estimatedHandCount / 2d),
                SkillProgramNumberExpression.HandHalfCeiling => (int)Math.Ceiling(_estimatedHandCount / 2d),
                SkillProgramNumberExpression.LivingFactionCount => _publicContext.LivingFactionCount,
                SkillProgramNumberExpression.LivingPlayersMinHp =>
                    _publicContext.LivingPlayersMinHp ?? _player.Hp,
                SkillProgramNumberExpression.SelectedPairHandDifference => Math.Max(0,
                    (_publicContext.SelectedTarget?.HandCount ?? 0) - _estimatedHandCount),
                _ => effect.Amount
            };
        var ownedByActor = TargetsOwner(effect);
        // Only hand counts and a bounded public-zone prior are available here.
        var knownHand = ownedByActor ? _estimatedHandCount
            : (_publicContext.SelectedTarget?.HandCount ?? 1) + _targetDraw;
        var available = (effect.Zones.Contains(CardZoneKind.Hand) ? Math.Max(0, knownHand) : 0) +
            effect.Zones.Count(zone => zone is CardZoneKind.Equipment or CardZoneKind.Judgment);
        if (effect.NumberExpression == SkillProgramNumberExpression.AllOwnedZoneCards) count = available;
        var selected = effect.RequireExactCount == true && available < count ? 0 : Math.Min(count, available);
        _bindings[effect.ResultBind!] = UnknownCards(selected, ownedByActor) with { TargetHeld = !ownedByActor };
    }

    internal void SelectOwnedHandRankSum(SkillProgramEffect effect)
    {
        // Public composition estimates have hand counts, never the owner's private ranks.
        // Actual feasibility and the private native chooser use the complete physical hand.
        var rankSum = effect.ExactRankSum!.Value;
        var selected = Math.Min(Math.Max(0d, _estimatedHandCount),
            Math.Max(Math.Ceiling(rankSum / 13d), rankSum / 7d));
        _bindings[effect.ResultBind!] = UnknownCards(selected, ownerHeld: true);
    }

    internal void CaptureSelectedCards(SkillProgramEffect effect) =>
        _bindings[effect.ResultBind!] = UnknownCards(_publicContext.ActivationCardCount ?? 1d, ownerHeld: true)
            with
        { ActivationInput = true };

    internal void TakeRandomHandCards(SkillProgramEffect effect)
    {
        var count = _estimatedSelectedTargetCount ?? effect.Amount;
        _ownerDraw += count;
        _estimatedHandCount += count;
    }

    internal void TakeRandomCardFromEveryOtherCharacter(SkillProgramEffect effect)
    {
        // Every other living character gives up exactly one card, and the public areas
        // are known, so this is scored as one guaranteed card per other character. When
        // the public context carries no eligible count, one card is the conservative prior.
        var others = Math.Max(1, _publicContext.EligibleTargetCount ?? 1);
        _ownerDraw += others;
        _estimatedHandCount += others;
        if (effect.Zones.Any(zone => zone is CardZoneKind.Equipment or CardZoneKind.Judgment))
            _otherAdjustment += 1d;
    }

    internal void ClaimDamageCards(SkillProgramEffect effect) =>
        _otherAdjustment += 8d; // The concrete processing-card count is outside PlayerSkillContext.

    internal void InsertPhase(SkillProgramEffect effect) => _otherAdjustment += 16d;

    internal void RecoverTo(SkillProgramEffect effect)
    {
        var targetHp = effect.NumberExpression switch
        {
            SkillProgramNumberExpression.IntegerConstant => effect.MinimumValue,
            SkillProgramNumberExpression.CurrentHp => Math.Max(effect.MinimumValue, _player.Hp),
            SkillProgramNumberExpression.LivingFactionCount =>
                Math.Max(effect.MinimumValue, _publicContext.LivingFactionCount),
            SkillProgramNumberExpression.LivingPlayersMinHp =>
                Math.Max(effect.MinimumValue, _publicContext.LivingPlayersMinHp ?? _player.Hp),
            _ => effect.MinimumValue
        };
        if (TargetsOwner(effect))
        {
            var actual = Math.Max(0d, Math.Min(_player.MaxHp, targetHp) - _estimatedHp);
            _ownerRecovery += actual;
            _estimatedHp += actual;
        }
        else
        {
            // The selected target's HP is not part of the public owner context.
            // Use one missing HP as the explicit public-only recovery prior.
            _targetRecovery += targetHp > 0 ? 1 : 0;
        }
    }

    internal void AdjustNormalDraw(SkillProgramEffect effect)
    {
        var amount = effect.NumberExpression switch
        {
            SkillProgramNumberExpression.SelectedTargetCount => -(_estimatedSelectedTargetCount ?? 1),
            SkillProgramNumberExpression.LivingFactionCount => _publicContext.LivingFactionCount,
            SkillProgramNumberExpression.PlannedNormalDrawCount => Math.Max(0,
                checked(_publicContext.NormalDrawCount + _estimatedNormalDrawAdjustment)),
            _ => effect.Amount
        };
        _estimatedNormalDrawAdjustment = checked(_estimatedNormalDrawAdjustment + amount);
        _ownerDraw += amount;
    }

    internal void GrantTurnCardDamageModifier(SkillProgramEffect effect) =>
        _otherAdjustment += effect.Amount *
            (effect.DamageModifierExpiration == SkillProgramDamageModifierExpiration.NextOwnerTurnStart ? 11d : 6d);

    internal void GrantTurnCardActionProhibition(SkillProgramEffect effect)
    {
        _otherAdjustment -= 8d;
        if (effect.ActionTypes.Contains(CardActionType.Use) &&
            new[] { CardKind.Slash, CardKind.FireSlash, CardKind.ThunderSlash }.All(effect.CardKinds.Contains))
            _canUseSlashOnOther = false;
    }

    internal void GrantTurnHandColorRestriction(SkillProgramEffect effect) =>
        _targetAdjustment -= 10d;

    internal void PreventCurrentDamage(SkillProgramEffect effect) =>
        _otherAdjustment += 32d;

    internal void AdjustDamageReceived(SkillProgramEffect effect)
    {
        var delta = AdjustCurrentDamageDescriptor.Delta(effect, _publicContext.PendingDamage?.Amount ?? 0);
        if (_publicContext.PendingDamage is { } pendingDamage)
        {
            _otherAdjustment += pendingDamage.ScoreAdjustment(delta);
            return;
        }
        if (_publicContext.SelectedTarget is not { } recipient)
            return;
        if (recipient.Seat == _player.Seat)
            _otherAdjustment -= delta * 18d;
        else
            _targetAdjustment -= delta * 18d;
    }

    internal void RedirectCurrentDamage(SkillProgramEffect effect) =>
        _otherAdjustment += effect.BooleanValue == true ? 8d : 12d;

    internal void NullifyCurrentCardEffect()
    {
        if (_publicContext.CardUseEffectiveKind is
            CardKind.Slash or CardKind.FireSlash or CardKind.ThunderSlash or CardKind.ColdSlash or
            CardKind.Duel or CardKind.BarbarianAssault or CardKind.ArrowBarrage or
            CardKind.Dismantlement or CardKind.Snatch or CardKind.FireAttack or
            CardKind.BorrowedSword)
            _otherAdjustment += 32d;
    }

    internal void NullifySelectedCardEffects() =>
        _otherAdjustment += _publicContext.CardEffectInterventionScore;

    internal void NullifyCurrentCardUse() =>
        _otherAdjustment += _publicContext.WholeCardUseNullificationScore ?? 0d;

    internal void RepeatIncomingEffectAndDraw(SkillProgramEffect effect)
    {
        Draw(new(SkillProgramEffectOp.Draw, SkillProgramEffectTarget.Owner,
            Math.Min(effect.Amount, Math.Max(0, _publicContext.AttackRange)), effect.Condition));
        // The intervention score prices removing this public effect; repeating
        // it has the opposite effect. No opponent hand or unrevealed skill is read.
        _otherAdjustment -= _publicContext.WholeCardUseNullificationScore ?? 0d;
    }

    internal void ProhibitCurrentResponse() => _otherAdjustment += 20d;
    internal void IssuePlayUsePolicy()
    {
        var offensive = _publicContext.CardUseEffectiveKind is CardKind.Slash or CardKind.FireSlash or CardKind.ThunderSlash or CardKind.ColdSlash or CardKind.Duel or CardKind.BarbarianAssault or CardKind.ArrowBarrage or CardKind.FireAttack or CardKind.BorrowedSword;
        _otherAdjustment += (offensive ? 20d : 2d)-Math.Min(16d, Math.Max(0,_player.HandCount-1)*2d);
    }

    internal void RedirectCurrentAttack() => _otherAdjustment += 8d;

    internal void GrantTurnRuleModifier(SkillProgramEffect effect)
    {
        if (!_canUseSlashOnOther && effect.RuleQuery is
            SkillRuleQuery.SlashLimit or SkillRuleQuery.SlashDistanceLimit or SkillRuleQuery.AttackRange)
            return;
        _otherAdjustment += effect.RuleQuery == SkillRuleQuery.SlashLimit &&
            effect.RuleOperation == SkillRuleOperation.Add && effect.Amount < 0 ? -8d : 8d;
    }

    internal void AdjustPersistentHandLimit(SkillProgramEffect effect)
    {
        var value = effect.Amount * 8d;
        if (TargetsOwner(effect)) _otherAdjustment += value;
        else _targetAdjustment += value;
    }

    internal void GrantTurnCardTargetRestriction(SkillProgramEffect effect)
    {
        _otherAdjustment -= 5d;
        if (effect.TargetRestriction == SkillProgramCardTargetRestriction.SelfOnly &&
            effect.Target == SkillProgramEffectTarget.Owner)
            _canUseSlashOnOther = false;
    }

    internal void StartJudgment(SkillProgramEffect effect)
    {
        _bindings[effect.ResultBind!] = UnknownCards(1d, ownerHeld: false);
        // A free public judgment can enable later conditional effects. Its
        // unknown suit must not make an optional judgment look strictly inert.
        _otherAdjustment += 1d;
    }

    internal void StartPindian(SkillProgramEffect effect) =>
        _otherAdjustment += 2d; // Public-only neutral contest prior; no hand cards are inspected.

    internal void PaidHpLossEstimate(int stage)
    {
        var n = Math.Min(2, Math.Max(1, _player.Hp - 1));
        if (stage == 0) ApplyOwnerHealth(new(PublicHealthEffectKind.HpLoss, n));
        else if (stage == 1) _ownerDraw += n;
        else _otherAdjustment += n * (stage == 2 ? 6d : 12d);
    }
    internal void CurrentUsePhysicalClaimValue() => _targetDraw += 1d;
    internal void CurrentTargetCancellationByRuleValue() => _targetAdjustment -= 20d;
    internal void CurrentUseDiscardCategoryValue(bool claim, bool prevent, bool allowance)
    {
        _targetDraw -= 1d;
        if (claim) _targetDraw += 0.5d;
        if (prevent) _targetAdjustment -= 10d;
        if (allowance) _otherAdjustment += 4d;
    }
    internal void PublicControlValue(double value) => _otherAdjustment += value;
    internal void RoundGainedSourceUseValue(SkillProgramEffect effect)
    {
        if (effect.Op == SkillProgramEffectOp.DrawForRoundGainedEquipmentUse) _ownerDraw += 1d;
        else _otherAdjustment += 8d;
    }
    internal double? HpDamageShieldTargetValue => _publicContext.HpDamageShieldTargetValue;
    internal void FinalTargetSlashValue(SkillProgramEffect effect)
    {
        if (_publicContext.FinalTargetFacts is not { } facts || effect.FinalTargetComparison is not { } comparison) return;
        var matches = comparison == ProgramFinalTargetComparison.TargetHandAtMostActor
            ? facts.EventTargetHandCount <= facts.CurrentHandCount : facts.EventTargetHp >= facts.CurrentHp;
        if (matches) _targetAdjustment -= effect.Op == SkillProgramEffectOp.PreventCurrentTargetSlashCancellation ? 20d : effect.Amount * 20d;
    }
    internal void CurrentCardDamageValue(SkillProgramEffect effect)
    {
        if (effect.CardDamageTargetScope == ProgramCardDamageTargetScope.CurrentTarget) _targetAdjustment -= effect.Amount * 20d;
        else _otherAdjustment += effect.Amount * 6d;
    }
    internal void RecordedSuitSlashValue(SkillProgramEffect effect)
    {
        Reveal(effect);
        _targetAdjustment -= 40d;
    }
    internal void SetBooleanState(SkillProgramEffect effect) { }
    internal void ToggleBooleanState(SkillProgramEffect effect) { }
    internal void GrantDirectedTurnCardPolicy(SkillProgramEffect effect) => _otherAdjustment += 8d;

    internal void GrantTurnCardConversion(SkillProgramEffect effect)
    {
        _ = Binding(effect.SourceBind);
        _otherAdjustment += 10d;
    }

    internal void DiscardOwnedZoneCards(SkillProgramEffect effect)
    {
        if (effect.Zones.Contains(CardZoneKind.Hand))
            _otherAdjustment -= _player.HandCount * 8d;
        _otherAdjustment -= effect.Zones.Count(zone => zone != CardZoneKind.Hand) * 4d;
    }

    internal void SetChainedState(SkillProgramEffect effect)
    {
        var target = ProgramChoiceAi.Target(effect.Target, _player, _publicContext, effect.TargetReference);
        if (target is not null && effect.Chained == target.IsChained) return;
        var value = effect.Chained == true ? -4d : 4d;
        if (TargetsOwner(effect)) _otherAdjustment += value;
        else _targetAdjustment += value;
    }

    internal void HoldTargetCards(SkillProgramEffect effect)
    {
        var target = _publicContext.SelectedTarget;
        if (target is null) return;
        // Public prior: the target's visible hand count plus one possible equipment card.
        var available = Math.Max(0, target.HandCount) + 1d;
        var held = Math.Min(Math.Max(1, target.Hp), available);
        _otherAdjustment += held * 6d;
    }

    internal void UseBoundCardByTarget(SkillProgramEffect effect) =>
        _otherAdjustment += 8d;

    internal void PendExtraTurn(SkillProgramEffect effect)
    {
        if (_publicContext.PricePhaseHandExtraTurnTarget &&
            effect.TargetReference?.Kind == ProgramParticipantRef.SelectedTarget &&
            _publicContext.SelectedTarget is { } beneficiary)
            _targetAdjustment += ProgramPhaseHandExtraTurnAi.PublicBeneficiaryValue(beneficiary);
        else _otherAdjustment += 20d;
    }

    internal void ClaimDeathCleanupCards() => _otherAdjustment += 10d;

    internal void BindDiscardPhaseDiscards(SkillProgramEffect effect) =>
        _bindings[effect.ResultBind!] = UnknownCards(
            Math.Max(0, _publicContext.TurnOwnerDiscardPhaseHandDiscardCount ?? 0), ownerHeld: false);

    internal void ClaimMovedCards()
    {
        _ownerDraw += 1d;
        _estimatedHandCount += 1d;
    }

    internal void SelectAndMoveOwnedCard(SkillProgramEffect effect)
    {
        if (effect.CardOwnerRef?.Kind == ProgramParticipantRef.Owner &&
            effect.Destination == SkillProgramCardDestination.DiscardPile)
        {
            _ownerDraw -= 1d;
            _estimatedHandCount = Math.Max(0d, _estimatedHandCount - 1d);
        }
        else if (effect.CardOwnerRef?.Kind == ProgramParticipantRef.EventTarget &&
                 effect.Destination == SkillProgramCardDestination.DiscardPile &&
                 _publicContext.SelectedTarget is not null)
        {
            // Price the public loss of a card without inspecting a private hand slot.
            _targetDraw -= 1d;
        }
        else if (effect.CardOwnerRef?.Kind == ProgramParticipantRef.Actor &&
                 !_publicContext.CardActionActorIsOwner &&
                 effect.Destination == SkillProgramCardDestination.OwnerHand)
        {
            _ownerDraw += 1d;
            _estimatedHandCount += 1d;
        }
        else if (effect.CardOwnerRef?.Kind == ProgramParticipantRef.SelectedTarget &&
                 effect.Destination == SkillProgramCardDestination.OwnerHand)
        {
            // A participant-relative transfer has the same public one-card value as
            // taking an actor card. The exact hidden card kind is never inspected.
            _ownerDraw += 1d;
            _estimatedHandCount += 1d;
            _targetDraw -= 1d;
        }
        else if (effect.CardOwnerRef?.Kind == ProgramParticipantRef.Owner &&
                 effect.Destination == SkillProgramCardDestination.SelectedTargetEquipment)
        {
            // An equipment gift trades one owner hand card for public board value
            // on the target; the accompanying draw refunds the card count.
            _ownerDraw -= 1d;
            _estimatedHandCount = Math.Max(0d, _estimatedHandCount - 1d);
            _otherAdjustment += 2d;
        }
        else if (effect.CardOwnerRef?.Kind == ProgramParticipantRef.Owner &&
                 effect.Destination == SkillProgramCardDestination.SelectedTargetCorrespondingZone)
        {
            // Equipping a selected target with an owned board card; the follow-up
            // draw effect restores the owner's hand count separately.
            _targetDraw += 1d;
        }
    }

    internal void RestorePhaseHandDiscards(SkillProgramEffect effect)
    {
        // Returning a discarded card to the phase owner in exchange for the rest
        // is only worthwhile when the phase produced at least two discards; the
        // exact set is public discard-pile state the estimate does not model, so
        // a single-card phase conservatively scores neutral.
        _otherAdjustment += 4d;
    }

    internal void DamageTargetObtainValue()
    {
        _ownerDraw += 1d;
        // Unknown hand is priced from public counts only. Equipment can invite an adverse Duel.
        _otherAdjustment += 2d;
    }

    internal void DamageTargetMountValue()
    {
        _targetDraw -= 1d;
        if (_publicContext.HasOwnedCardCategory?.Invoke([CardZoneKind.Equipment], [],
            [CardKind.OffensiveHorse, CardKind.DefensiveHorse, CardKind.Dawan, CardKind.Zixing, CardKind.Dilu, CardKind.Zhaohuangfeidian, CardKind.Hualiu]) == true)
            _ownerDraw += 1d;
    }

    internal void ChooseOtherOwnedCardDiscard(SkillProgramEffect effect) =>
        _otherAdjustment += 8d;

    internal void ChooseOwnCardDiscard(SkillProgramEffect effect) =>
        _otherAdjustment += effect.ChooserRef is null ? -8d : 8d;

    internal void ExchangeSelectedTargetHands(SkillProgramEffect effect)
    {
        // The pair is ordered ascending by hand count, so the exchange moves the
        // smaller hand toward the larger one from the actor's scoring view.
        var gain = Math.Max(0, (_publicContext.SelectedTarget?.HandCount ?? 0) - _estimatedHandCount);
        _ownerDraw += gain;
        _otherAdjustment += 4d;
    }

    internal void RequestSlashByTarget(SkillProgramEffect effect)
    {
        // Split prior: about half the time the target declines and loses a card,
        // otherwise the owner faces a dodgeable Slash.
        _targetDraw -= 0.5d;
        _ownerHpLoss += 0.5d;
    }

    internal void RefundCardUseDebit(SkillProgramEffect effect)
    {
        if (_publicContext.CardUseDebitActive) _otherAdjustment += 8d;
    }

    internal void TurnOver(SkillProgramEffect effect)
    {
        if (!TargetsOwner(effect))
        {
            _otherAdjustment += 12d;
            return;
        }
        _otherAdjustment += _faceDown ? 12d : -12d;
        _faceDown = !_faceDown;
    }

    internal void SetFaceState(SkillProgramEffect effect)
    {
        if (!TargetsOwner(effect))
        {
            var target = ProgramChoiceAi.Target(effect.Target, _player, _publicContext, effect.TargetReference);
            if (target is null || effect.FaceDown != target.IsFaceDown)
                _targetAdjustment += effect.FaceDown == true ? -24d : 24d;
            return;
        }
        if (effect.FaceDown == _faceDown) return;
        _otherAdjustment += effect.FaceDown == true ? -12d : 12d;
        _faceDown = effect.FaceDown!.Value;
    }

    internal void GiveSelected(SkillProgramEffect effect) => _givesSelected = true;


    internal void DiscardSelected(SkillProgramEffect effect)
    {
        _discardsSelected = true;
    }

    internal void SelectedActorDuel()
    {
        // Only public hand counts determine the risk prior. This is neither fixed damage nor a guaranteed Draw.
        var otherHand = _publicContext.SelectedTarget?.HandCount ?? 3;
        var ownerHand = _player.HandCount;
        var ownerWin = Math.Clamp(0.5d + (ownerHand - otherHand) * 0.08d, 0.15d, 0.85d);
        _otherAdjustment -= (1d - ownerWin) * 12d;
        _targetAdjustment -= ownerWin * 20d;
    }
    internal void OrderedSelectedActorDuel()
    {
        // Either publicly selected participant may lose the exchange. Price a
        // half-damage prior for each; the original skill owner is not a fighter.
        _targetAdjustment -= 12d;
    }
    internal void DamageAppearanceDraw() { /* The mandatory actual receipt chooses its recipient, not a speculative AI reward. */ }
    internal void ReflectAppliedDamage()
    {
        if (_publicContext.SelectedTarget is not { } source || _publicContext.AfterDamageAmount is not > 0)
            return;
        Damage(new(SkillProgramEffectOp.Damage,
            source.Seat == _player.Seat ? SkillProgramEffectTarget.Owner : SkillProgramEffectTarget.SelectedTarget,
            _publicContext.AfterDamageAmount.Value, new(SkillProgramConditionKind.Always, 0, [])));
    }
    internal void Damage(SkillProgramEffect effect)
    {
        var amount = effect.Condition.Kind == SkillProgramConditionKind.BoundCardSuitMatchesChoice
            ? Rounded(effect.Amount * 0.75d) : effect.Amount;
        // Program Damage is not a card-use damage occurrence. Only the existing
        // unconditional HP replacement applies here, never a first-card quota.
        var source = effect.Op == SkillProgramEffectOp.ReceiveOwnerDamage ? null : effect.ActorReference?.Kind switch
        {
            null or ProgramParticipantRef.Owner => _player,
            ProgramParticipantRef.SelectedTarget => _publicContext.SelectedTarget,
            _ => null
        };
        var recipient = TargetsOwner(effect) ? _player : _publicContext.SelectedTarget;
        var bypass = source?.DamageBecomesHpLoss == true ||
            source is not null && (recipient is null || source.Seat != recipient.Seat) &&
                (source.OtherParticipantDamageBecomesHpLoss || recipient?.OtherParticipantDamageBecomesHpLoss == true);
        // Additional damage belongs to real Damage only. HP replacement keeps
        // the original program amount, just as the native payment pipeline does.
        if (!bypass && source is not null && recipient is not null && _publicContext.SourceOccurrenceDamageBonus is { } bonus)
            amount = Math.Max(0, checked(amount + bonus(source.Seat, recipient.Seat)));
        if (!bypass && recipient?.IncomingDamageCap is { } cap) amount = Math.Min(amount, cap);
        var predicted = new PublicHealthEffect(bypass ? PublicHealthEffectKind.HpLoss : PublicHealthEffectKind.Damage, amount);
        if (TargetsOwner(effect)) ApplyOwnerHealth(predicted);
        else ApplyTargetHealth(predicted);
    }

    internal void PriceUniformSelectedDamage(SkillProgramEffect effect)
    {
        if ((_publicContext.SelectedCardCountMatchesTargets ||
            _usesExpressionTargetMaximum && _estimatedSelectedTargetCount > 0) &&
            effect.Target == SkillProgramEffectTarget.SelectedTargets &&
            effect.TargetKind is null && effect.Amount == effect.MinimumValue)
            Damage(effect);
    }

    internal void PricePindianHandReturnInputs()
    { _estimatedHandCount = Math.Max(0d, _estimatedHandCount - 1d); _targetDraw -= 1d; }

    internal void Pindian(SkillProgramEffect effect) => _otherAdjustment += 4d;
    internal void CategoryAlternativeDiscard(SkillProgramEffect effect) =>
        // The chooser's concealed categories are unknown. Price the configured
        // two alternatives evenly using only the public hand count.
        _targetDraw -= Math.Min(_publicContext.SelectedTarget?.HandCount ?? effect.MinimumValue,
            (effect.Amount + effect.MinimumValue) / 2d);
    internal void EscalatingDiscardOrDamage(SkillProgramEffect effect) =>
        // Multi-participant attacks carry a conservative field-wide prior.
        _otherAdjustment += effect.Amount * 8d;
    internal void ChangeMaximumHp(SkillProgramEffect effect)
    {
        ApplyOwnerHealth(new(PublicHealthEffectKind.ChangeMaximumHp, effect.Amount));
        _otherAdjustment += effect.Amount * 18d;
    }
    internal void GrantSkills(SkillProgramEffect effect) =>
        _otherAdjustment += effect.SkillIds.Count * 12d;
    internal void GrantTurnSkills(SkillProgramEffect effect)
    {
        if (effect.TargetReference?.Kind == ProgramParticipantRef.Actor && !_publicContext.CardActionActorIsOwner)
            _targetAdjustment += effect.SkillIds.Count * 8d;
        else _otherAdjustment += effect.SkillIds.Count * 8d;
    }
    internal void UseSelectedCardsAs(SkillProgramEffect effect) =>
        _targetHpLoss += effect.OutputKind switch
        {
            CardKind.Slash => 1d,
            CardKind.ArrowBarrage => Math.Max(1d, _publicContext.EligibleTargetCount ?? 2),
            _ => 0d
        };

    internal void VirtualSlash(SkillProgramEffect effect)
    {
        if (_publicContext.SelectedTarget is not { } target ||
            _publicContext.VirtualSlashDamagePrediction is not { } predict)
        {
            Damage(new(SkillProgramEffectOp.Damage, SkillProgramEffectTarget.SelectedTarget, 1, effect.Condition));
            return;
        }
        // A real virtual use has no material card. The public native estimate
        // includes the current Wine/first-use bonuses and health replacements;
        // it neither issues an attack nor reads the target's concealed hand.
        var payment = predict(target.Seat);
        ApplyTargetHealth(payment.MaximumHpLossAmount > 0
            ? new(PublicHealthEffectKind.MaximumHpLoss, payment.MaximumHpLossAmount)
            : payment.DirectHpLossAmount > 0
                ? new(PublicHealthEffectKind.HpLoss, payment.DirectHpLossAmount)
                : new(PublicHealthEffectKind.Damage, payment.DamageAmount));
    }

    internal void UseVirtualOrdinaryTrick(SkillProgramEffect effect, double probability = 1d)
    {
        // A pending contest is unknown, rather than an already lost contest.
        // The prior uses public counts only; the rule engine executes the real card use.
        var ownerTarget = effect.TargetReference?.Kind == ProgramParticipantRef.Owner;
        if (!ownerTarget && _publicContext.SelectedTarget is null) return;
        if (effect.OutputKind == CardKind.DrawTwo)
        {
            if (ownerTarget)
            {
                _ownerDraw += 2d * probability;
                if (probability == 1d) _estimatedHandCount += 2d;
            }
            else _targetDraw += 2d * probability;
        }
        else if (effect.OutputKind == CardKind.Dismantlement)
        {
            if (ownerTarget)
            {
                // Public equipment is eligible even when the owner's hand is empty.
                if (_estimatedHandCount > 0 || _publicContext.EquipmentCardCount > 0)
                    _otherAdjustment -= 8d * probability;
            }
            else if (_publicContext.SelectedTarget!.HandCount > 0)
                _targetAdjustment -= 8d * probability;
        }
    }
    internal ProgramAiEstimate Build()
    {
        var ownerDraw = Rounded(Math.Max(0, _ownerDraw));
        var adjustment = _otherAdjustment + Math.Min(0, _ownerDraw) * 8d;
        // Some specialized operations retain a deliberately coarse public prior.
        // Keep that prior alongside the exact sequential instruction payments.
        var healthEffects = _targetHealthEffects.ToList();
        var residualLoss = Rounded(_targetHpLoss - (_targetHealthPrediction?.HpLossAmount ?? 0));
        if (healthEffects.Count > 0 && residualLoss > 0)
            healthEffects.Add(new(PublicHealthEffectKind.HpLoss, residualLoss));
        var hint = new SkillProgramAiHint(
            ownerDraw, Rounded(_ownerRecovery), Rounded(_ownerHpLoss),
            Rounded(Math.Max(0, _targetDraw)), Rounded(_targetRecovery), Rounded(_targetHpLoss),
            _givesSelected, _discardsSelected)
        {
            ValueAdjustment = adjustment,
            TargetValueAdjustment = _targetAdjustment + Math.Min(0, _targetDraw) * 7d,
            OwnerDamage = _ownerDamage, OwnerArmorLoss = _ownerArmorLoss,
            OwnerDirectHpLoss = _ownerDirectHpLoss, OwnerMaximumHpLoss = _ownerMaximumHpLoss,
            OwnerWouldEnterDying = _hasOwnerHealthPrediction ? _becameSelfLethal : null,
            TargetDamage = _targetHealthPrediction?.DamageAmount ?? 0,
            TargetArmorLoss = _targetHealthPrediction?.ArmorAbsorbed ?? 0,
            TargetDirectHpLoss = _targetHealthPrediction?.DirectHpLossAmount ?? 0,
            TargetMaximumHpLoss = _targetHealthPrediction?.MaximumHpLossAmount ?? 0,
            TargetHealthEffects = healthEffects.Count == 0 ? null : healthEffects
        };
        var score = _ownerDraw * 8d + _ownerRecovery * 18d - _ownerHpLoss * 22d - _ownerArmorLoss * 8d + _otherAdjustment;
        return new ProgramAiEstimate(hint, score, _becameSelfLethal,
            "未知牌按四花色等概率，子集按平均点数7与最大可选数估计；条件使用当前公开快照；" +
            "替代摸牌扣除当前正常摸牌数；未知目标回复按缺失1点体力估计；" +
            "伤害牌、装备区、连环和目标翻面使用不读取私密状态的固定先验。");
    }

    private void ApplyOwnerHealth(PublicHealthEffect effect)
    {
        _hasOwnerHealthPrediction = true;
        var prediction = PublicDamageSequencePrediction.Calculate(Rounded(_estimatedHp),
            Math.Max(0, _estimatedMaxHp), _estimatedArmor, [effect]);
        _estimatedHp = prediction.HpAfter; _estimatedMaxHp = prediction.MaxHpAfter;
        _estimatedArmor = prediction.ArmorAfter;
        _ownerHpLoss += prediction.HpLossAmount;
        _ownerDamage = checked(_ownerDamage + prediction.DamageAmount);
        _ownerArmorLoss = checked(_ownerArmorLoss + prediction.ArmorAbsorbed);
        _ownerDirectHpLoss = checked(_ownerDirectHpLoss + prediction.DirectHpLossAmount);
        _ownerMaximumHpLoss = checked(_ownerMaximumHpLoss + prediction.MaximumHpLossAmount);
        _becameSelfLethal |= !_player.HpUndefined && prediction.IsLethal;
    }

    private void ApplyTargetHealth(PublicHealthEffect effect)
    {
        _targetHealthEffects.Add(effect);
        var target = _publicContext.SelectedTarget;
        var prediction = PublicDamageSequencePrediction.Calculate(target?.Hp ?? int.MaxValue,
            target?.MaxHp ?? int.MaxValue, target?.Armor ?? 0, _targetHealthEffects);
        _targetHpLoss += prediction.HpLossAmount - (_targetHealthPrediction?.HpLossAmount ?? 0);
        _targetHealthPrediction = prediction;
    }

    private CardSetEstimate Binding(string? name) =>
        name is not null && _bindings.TryGetValue(name, out var binding)
            ? binding
            : UnknownCards(0d, ownerHeld: false);

    private bool TargetsOwner(SkillProgramEffect effect) =>
        effect.TargetReference is { Kind: ProgramParticipantRef.EventTarget } ? _publicContext.EventTarget?.Seat == _player.Seat :
        effect.TargetReference is not null ? effect.TargetReference.Kind == ProgramParticipantRef.Owner :
        effect.Target == SkillProgramEffectTarget.HpPairHigher ? _publicContext.SelectedTarget is { } high && _player.Hp > high.Hp :
        effect.Target == SkillProgramEffectTarget.HpPairLower ? _publicContext.SelectedTarget is { } low && _player.Hp < low.Hp :
        effect.Target == SkillProgramEffectTarget.Owner ||
        effect.Target == SkillProgramEffectTarget.Actor && _publicContext.CardActionActorIsOwner;

    private static CardSetEstimate UnknownCards(double count, bool ownerHeld) =>
        // Ordinary unknown cards retain the four-suit prior; generated suitless cards have no unknown-deck mass.
        new(count, EstimatedSuits.Select(suit => suit == Suit.None ? 0d : count / 4d).ToArray(), ownerHeld);

    private static int Rounded(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);
}
