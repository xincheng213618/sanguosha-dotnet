#nullable enable

using System.Globalization;

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterZhongHuiMobileShiRuntime
{
    internal const string ShiZhHuiSizi = ShiZhHuiComposition.SiziSkill, ShiZhHuiXiezhi = ShiZhHuiComposition.XiezhiSkill, ShiZhHuiYunan = ShiZhHuiComposition.YunanSkill;
    internal static CardConversionSource ShiZhHuiSource(ProgramSkillFrame f) => new(f.SkillId, CoreGameEngineProgramLifecycleRuntime.GetProgramBindingId(f), f.OwnerSeat, f.SkillInstanceId);
    internal bool HasShiZhHuiCapability => _contentRegistryOperations._contentRegistry.ProgramDependencies.HasActivationOperation(SkillProgramEffectOp.ResolveShiZhHuiSizi);

    internal bool HasShiZhHuiKechang(int seat) => _coreMatchParticipantsPlayersAccess._players[seat].SkillGrants.Grants.Any(grant => grant.IsEnabled && grant.SkillId == ShiZhHuiComposition.KeChangSkill) || _coreNationalSkillsOperations.EnabledContentSkillIds(_coreMatchParticipantsPlayersAccess._players[seat]).Contains(ShiZhHuiComposition.KeChangSkill, StringComparer.Ordinal);
    internal int ShiZhHuiKechangLevel(int seat) => _coreProgramEventHistoryOperations.Value
        .ProgramEventHistory<ShiZhHuiYunanAwakenedEvent>()
        .Where(entry => entry.Source.OwnerSeat == seat && entry.Source.SkillId == ShiZhHuiYunan)
        .Select(entry => entry.Level).LastOrDefault();
    private bool HasSpringAutumnKechang(int seat, string skillId) =>
        _coreNationalSkillsOperations.HasRuntimeSkill(_coreMatchParticipantsPlayersAccess._players[seat], skillId);
    internal bool ShiZhHuiRoundHasDeath => _coreProgramEventHistoryOperations.Value.ProgramEventHistory<ShiZhHuiDeathRecordedEvent>().Any(death => death.RoundNumber == _coreActualRoundProgressRoundNumberAccess._roundNumber);
    internal ShiZhHuiSiziActivatedEvent? ShiZhHuiActiveSizi =>
        ActiveSizi(null).Concat(ActiveSpringAutumnSizi().Select(duration => duration.Activation))
            .MaxBy(activation => activation.Ordinal);
    internal bool ShiZhHuiSiziActive => ShiZhHuiActiveSizi is not null;

    private ShiZhHuiSiziActivatedEvent? FindActiveSizi(int? ownerSeat = null) => ActiveSizi(ownerSeat).LastOrDefault();

    private IEnumerable<ShiZhHuiSiziActivatedEvent> ActiveSizi(int? ownerSeat)
    {
        var history = _coreProgramEventHistoryOperations.Value;
        var activations = history.ProgramEventHistory<ShiZhHuiSiziActivatedEvent>();
        if (activations.Count == 0) return [];

        var expired = history.ProgramEventHistory<ShiZhHuiSiziExpiredEvent>().Select(entry => entry.ActivationOrdinal).ToHashSet();
        return activations.Where(activation =>
            activation.Source.SkillId == ShiZhHuiSizi &&
            (ownerSeat is null || activation.Source.OwnerSeat == ownerSeat) &&
            !expired.Contains(activation.Ordinal));
    }

    internal IReadOnlyList<int> ShiZhHuiEndingVictims(int turnNumber, int ownerHp, int consumed) =>
        SelectSiziEndingVictims(turnNumber, ownerHp, consumed, countDeceasedSlashUsers: false);

    private IReadOnlyList<int> SelectSiziEndingVictims(int turnNumber, int ownerHp, int consumed,
        bool countDeceasedSlashUsers)
    {
        var turnUses = _coreProgramEventHistoryOperations.Value.ProgramEventHistory<ShiZhHuiSlashUsedEvent>()
            .Where(use => use.TurnNumber == turnNumber);
        var users = turnUses.Select(use => use.ActorSeat).Distinct()
            .Where(seat => _coreTableSeatQueriesOperations.IsValidPlayerSeat(seat) &&
                _coreMatchParticipantsPlayersAccess._players[seat].IsAlive).ToArray();
        if (users.Length > 0 || countDeceasedSlashUsers && turnUses.Any() || consumed <= ownerHp ||
            !_coreTableSeatQueriesOperations.IsValidPlayerSeat(_coreActualTurnProgressCurrentSeatTurnNumberTurnProgressionAccess._currentSeat) ||
            !_coreMatchParticipantsPlayersAccess._players[_coreActualTurnProgressCurrentSeatTurnNumberTurnProgressionAccess._currentSeat].IsAlive)
            return Array.AsReadOnly(users);
        // Effect 3: with no slash used and a consumed X above the activation HP, the turn player loses 1 HP.
        return Array.AsReadOnly(new[] { _coreActualTurnProgressCurrentSeatTurnNumberTurnProgressionAccess._currentSeat });
    }

    SkillProgramStepOutcome IShiZhHuiHost.ResolveSizi(ProgramSkillFrame frame) => BeginShiZhHui(frame);
    SkillProgramStepOutcome IShiZhHuiHost.ResolveSiziEnding(ProgramSkillFrame frame) => BeginShiZhHui(frame);
    SkillProgramStepOutcome IShiZhHuiHost.ResolveXiezhi(ProgramSkillFrame frame) => BeginShiZhHui(frame);
    SkillProgramStepOutcome IShiZhHuiHost.ResolveYunan(ProgramSkillFrame frame) => BeginShiZhHui(frame);
    [ProgramActivationLegality(ProgramActivationLegalityPhase.BeforeCondition, 67700, SkillProgramEffectOp.ResolveShiZhHuiSizi)]
    internal bool CanStartShiZhHuiSizi(CharacterState owner, string skill) =>
        !ShiZhHuiComposition.IsSiziSkill(skill) || ShiZhHuiCharge(owner.Seat) > 0;
    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeGainQualification, 67700)]
    internal bool CanOfferShiZhHui(ProgramTriggerCandidate candidate, SkillProgramTrigger trigger, ProgramSkillWindowContext context)
    {
        if (candidate.SkillId == ShiZhHuiSizi && trigger.Id == ShiZhHuiComposition.SiziEndingTrigger)
            return FindActiveSizi(candidate.OwnerSeat) is not null;
        if (candidate.SkillId == ShiZhHuiComposition.SpringAutumnSiziSkill && trigger.Id == ShiZhHuiComposition.SiziEndingTrigger)
            return ReadSpringAutumnSiziEnding(candidate, context) is not null;
        if (candidate.SkillId == ShiZhHuiComposition.SpringAutumnSiziSkill && trigger.Id == ShiZhHuiComposition.SiziInitialTrigger)
            return IsSpringAutumnSiziInitialTurn(candidate.OwnerSeat, context);
        if (candidate.SkillId == ShiZhHuiComposition.SpringAutumnXiezhiSkill && trigger.Id == ShiZhHuiComposition.XiezhiTrigger)
            return context.HpChange is { Kind: HpChangeKind.Damage or HpChangeKind.Loss or HpChangeKind.Recovery };
        if (candidate.SkillId == ShiZhHuiYunan && trigger.Id == ShiZhHuiComposition.YunanTrigger)
            return _coreDyingCursorRuntimeOperations.Value.ActiveDying is { } dying && dying.KillerSeat == candidate.OwnerSeat &&
                (ShiZhHuiRoundHasDeath || ShiZhHuiKechangLevel(candidate.OwnerSeat) == 0 &&
                    _awakeningOverrides.Granted(candidate.OwnerSeat, candidate.SkillId, candidate.BindingId, candidate.SkillInstanceId));
        if (candidate.SkillId == ShiZhHuiComposition.SpringAutumnYunanSkill && trigger.Id == ShiZhHuiComposition.YunanTrigger)
            return _coreDyingCursorRuntimeOperations.Value.ActiveDying is { Continuation: DyingContinuationKind.Damage } springDying &&
                springDying.KillerSeat == candidate.OwnerSeat &&
                (ShiZhHuiRoundHasDeath ||
                    _awakeningOverrides.Granted(candidate.OwnerSeat, candidate.SkillId, candidate.BindingId, candidate.SkillInstanceId));
        return true;
    }

    internal SkillProgramStepOutcome BeginShiZhHui(ProgramSkillFrame input)
    {
        var f = _coreProgramLifecycleOperations.GetActiveProgramFrame(input.Id);
        if (f.ShiZhHui is not null)
            throw new InvalidOperationException("Shi Zhong Hui restarted a running operation.");
        if (f.SkillId == ShiZhHuiComposition.SpringAutumnSiziSkill && f.TriggerId == ShiZhHuiComposition.SiziInitialTrigger)
            return InitializeSpringAutumnSizi(f);

        var r = (f.SkillId, f.TriggerId) switch
        {
            (var skill, null) when ShiZhHuiComposition.IsSiziSkill(skill) && f.ActivationId == ShiZhHuiComposition.SiziActivation =>
                StartShiZhHuiSizi(f),
            (var skill, ShiZhHuiComposition.SiziEndingTrigger) when ShiZhHuiComposition.IsSiziSkill(skill) =>
                StartShiZhHuiSiziEnding(f),
            (ShiZhHuiXiezhi or ShiZhHuiComposition.SpringAutumnXiezhiSkill, ShiZhHuiComposition.XiezhiTrigger) =>
                StartShiZhHuiXiezhi(f),
            (var skill, ShiZhHuiComposition.YunanTrigger) when ShiZhHuiComposition.IsYunanSkill(skill) =>
                StartShiZhHuiYunan(f),
            _ => throw new InvalidOperationException("Shi Zhong Hui instruction has an incompatible owning skill.")
        };
        _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { ShiZhHui = r });
        ContinueShiZhHui(f.Id);
        return r.Operation == "sizi" ? SkillProgramStepOutcome.AwaitChoice : SkillProgramStepOutcome.AwaitChild;
    }

    private bool IsSpringAutumnSiziInitialTurn(int ownerSeat, ProgramSkillWindowContext context)
    {
        var turn = _coreActualTurnProgressCurrentSeatTurnNumberTurnProgressionAccess;
        return turn._turnNumber == 1 && turn._turnProgression.TurnNumber == 1 &&
            turn._turnProgression.OwnerSeat == turn._currentSeat &&
            context is { Window: SkillProgramTriggerWindow.TurnStartBeforeNormalFlow, OccurrenceIndex: 0 } &&
            context.SourceSeat == turn._currentSeat && context.OwnerSeat == ownerSeat &&
            _coreMatchParticipantsPlayersAccess._players[ownerSeat].IsAlive;
    }

    private SkillProgramStepOutcome InitializeSpringAutumnSizi(ProgramSkillFrame frame)
    {
        var stack = _resolutionStackOperations._resolutionStack;
        if (frame.WindowContext is not { } context || !IsSpringAutumnSiziInitialTurn(frame.OwnerSeat, context) ||
            stack.Count < 2 || stack[^2] is not ProgramLifecycleTriggerWindowFrame
                { Window: SkillProgramTriggerWindow.TurnStartBeforeNormalFlow,
                  Continuation: ProgramLifecycleContinuation.NormalTurnStart } parent ||
            parent.Id != context.ParentFrameId || parent.OwnerSeat != context.SourceSeat ||
            parent.CandidateIndex < 0 || parent.CandidateIndex >= parent.Candidates.Count ||
            !CoreGameEngineDamageTargetMountObserverRuntime.MountObserverCandidateMatches(frame, parent.Candidates[parent.CandidateIndex]))
            throw new InvalidOperationException("Spring Autumn Sizi requires its original first actual turn candidate.");

        ChangeShiZhHuiCharge(frame.Id, frame.OwnerSeat, ShiZhHuiComposition.ChargeCapacity,
            ShiZhHuiComposition.SpringAutumnSiziInitialReason, out _);
        return SkillProgramStepOutcome.Continue;
    }

    internal ShiZhHuiReceipt StartShiZhHuiSizi(ProgramSkillFrame f)
    {
        if (!_coreMatchParticipantsPlayersAccess._players[f.OwnerSeat].IsAlive || ShiZhHuiCharge(f.OwnerSeat) <= 0)
            throw new InvalidOperationException("Sizi requires its living owner to hold at least one charge point.");
        return new("sizi", _coreActualTurnProgressCurrentSeatTurnNumberTurnProgressionAccess._turnNumber)
        {
            Source = ShiZhHuiSource(f),
            GameplayHash = f.GameplayHash
        };
    }

    internal ShiZhHuiReceipt StartShiZhHuiSiziEnding(ProgramSkillFrame f)
    {
        var springAutumn = f.SkillId == ShiZhHuiComposition.SpringAutumnSiziSkill;
        var activation = springAutumn ? AcceptedSpringAutumnSiziEnding(f) : FindActiveSizi(f.OwnerSeat);
        if (activation is null)
            throw new InvalidOperationException("Sizi ending requires an active effect.");
        return new("sizi-ending", _coreActualTurnProgressCurrentSeatTurnNumberTurnProgressionAccess._turnNumber)
        {
            Source = ShiZhHuiSource(f),
            GameplayHash = f.GameplayHash,
            Ordinal = activation.Ordinal,
            SpringAutumnActivation = springAutumn ? activation : null
        };
    }

    internal ShiZhHuiReceipt StartShiZhHuiXiezhi(ProgramSkillFrame f)
    {
        _ = f.WindowContext?.HpChange ?? throw new InvalidOperationException("Xiezhi lost its health-change window.");
        return new("xiezhi", _coreActualTurnProgressCurrentSeatTurnNumberTurnProgressionAccess._turnNumber)
        {
            Source = ShiZhHuiSource(f),
            GameplayHash = f.GameplayHash
        };
    }

    internal ShiZhHuiReceipt StartShiZhHuiYunan(ProgramSkillFrame f)
    {
        var dying = _coreDyingCursorRuntimeOperations.Value.ActiveDying ?? throw new InvalidOperationException("Yunan lost its dying entry.");
        if (dying.KillerSeat != f.OwnerSeat ||
            f.SkillId == ShiZhHuiComposition.SpringAutumnYunanSkill && dying.Continuation != DyingContinuationKind.Damage)
            throw new InvalidOperationException("Yunan requires a dying state caused by its owner.");
        return new("yunan", _coreActualTurnProgressCurrentSeatTurnNumberTurnProgressionAccess._turnNumber, TargetSeat: dying.VictimSeat)
        {
            Source = ShiZhHuiSource(f),
            GameplayHash = f.GameplayHash,
            DyingFrameId = dying.FrameId
        };
    }

    internal IReadOnlyList<PromptChoice> ShiZhHuiSiziChoices(ProgramSkillFrame f)
    {
        var r = f.ShiZhHui!;
        var charge = ShiZhHuiCharge(f.OwnerSeat);
        var choices = new List<PromptChoice>();
        for (var count = 1; count <= Math.Min(charge, ShiZhHuiComposition.ChargeCapacity); count++)
            choices.Add(new(new($"shi-zhong-hui.{(f.Id)}.{(r.Stage)}.consume.{(count)}"), $"消耗{(count)}点蓄力点（效果持续至{(count)}个回合结束后或你的回合开始时）", [], [], new Dictionary<string, string> { ["program-action"] = ShiZhHuiComposition.SiziProgramAction, ["frame-id"] = f.Id.ToString(CultureInfo.InvariantCulture), ["branch"] = "consume", ["count"] = count.ToString(CultureInfo.InvariantCulture), }));
        return Array.AsReadOnly(choices.ToArray());
    }

    internal void PublishShiZhHui(ProgramSkillFrame f)
    {
        var r = f.ShiZhHui!;
        var choices = r.Operation == "sizi" ? ShiZhHuiSiziChoices(f) : [];
        if (choices.Count == 0 || _coreMatchOutcomeStatusWinnerAccess._winner != Winner.None || !_coreMatchParticipantsPlayersAccess._players[f.OwnerSeat].IsAlive)
        {
            FinishShiZhHuiOperation(_coreProgramLifecycleOperations.GetActiveProgramFrame(f.Id));
            return;
        }

        var skill = _contentRegistryOperations._contentRegistry.GetSkill(f.SkillId);
        _coreRuntimeOperations.ReplaceRuntimeTop(f with { Step = ResolutionFrameStep.AwaitingResponse });
        _corePendingDecisionPolicyPipelineOperations._pendingDecision = new(DecisionKind.ProgramTrigger, f.OwnerSeat, "肆恣：选择要消耗的蓄力点数。", choices.SelectMany(choice => choice.Cards).Distinct().ToArray(), choices.SelectMany(choice => choice.Targets).Distinct().ToArray(), f.OwnerSeat)
        {
            PromptId = _coreNativePromptBoundaryOperations.CreatePromptId(),
            IsPrivate = true,
            TargetSeat = f.OwnerSeat,
            Choices = choices,
            SkillPrompt = new(f.SkillId, skill.Name, skill.Name, skill.Description)
        };
        _coreMatchOutcomeStatusWinnerAccess._status = _coreMatchParticipantsPlayersAccess._players[f.OwnerSeat].IsHuman ? EngineStatus.AwaitingHumanResponse : EngineStatus.Running;
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceRulesAndPublishState();
    }

    [ProgramAnswer(ShiZhHuiComposition.SiziProgramAction)]
    internal void AnswerShiZhHui(PromptChoice selected)
    {
        if (_resolutionStackOperations._resolutionStack.LastOrDefault()is not ProgramSkillFrame { ShiZhHui: { Operation: "sizi" } r } f || _corePendingDecisionPolicyPipelineOperations._pendingDecision?.PlayerSeat != f.OwnerSeat || !ShiZhHuiSiziChoices(f).Any(choice => CoreGameEngineAssistedPhysicalCardsRuntime.AssistedChoicesEqual([choice], [selected])))
            throw new InvalidOperationException("Shi Zhong Hui choice lost its current frame, chooser or legal branch.");
        _coreNativePromptBoundaryOperations.ClearPendingDecision();
        _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { Step = ResolutionFrameStep.ResolvingEffect });
        var consumed = int.Parse(selected.Parameters["count"], CultureInfo.InvariantCulture);
        if (consumed is < 1 or > ShiZhHuiComposition.ChargeCapacity || consumed > ShiZhHuiCharge(f.OwnerSeat))
            throw new InvalidOperationException("Sizi consumed an unavailable charge amount.");
        var reason = f.SkillId == ShiZhHuiComposition.SpringAutumnSiziSkill
            ? ShiZhHuiComposition.SpringAutumnSiziChargeReason : ShiZhHuiComposition.SiziChargeReason;
        ChangeShiZhHuiCharge(f.Id, f.OwnerSeat, -consumed, reason, out _);
        var ordinal = _coreProgramEventHistoryOperations.Value.ProgramEventHistory<ShiZhHuiSiziActivatedEvent>().Count + 1;
        var owner = _coreMatchParticipantsPlayersAccess._players[f.OwnerSeat];
        var activation = new ShiZhHuiSiziActivatedEvent(f.Id, r.Source!, f.GameplayHash,
            _coreActualTurnProgressCurrentSeatTurnNumberTurnProgressionAccess._turnNumber, ordinal, consumed, owner.Hp);
        if (f.SkillId == ShiZhHuiComposition.SpringAutumnSiziSkill)
            owner.SpringAutumnSiziDurations.Add(ordinal, new(activation, consumed));
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(activation);
        _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { ShiZhHui = r with { Consumed = consumed, Ordinal = ordinal } });
        FinishShiZhHuiOperation(_coreProgramLifecycleOperations.GetActiveProgramFrame(f.Id));
    }

    internal void ContinueShiZhHui(long id)
    {
        if (_corePendingDecisionPolicyPipelineOperations._pendingDecision is not null || _resolutionStackOperations._resolutionStack.LastOrDefault()is not ProgramSkillFrame { ShiZhHui: { } r } f || f.Id != id)
            return;
        if (r.Operation == "sizi-ending" && r.Stage is 6 or 12)
        {
            if (DrainShiZhHui(f))
                return;
            r = _coreProgramLifecycleOperations.GetActiveProgramFrame(id).ShiZhHui!;
        }

        switch (r.Operation, r.Stage)
        {
            case ("sizi", 0):
                PublishShiZhHui(_coreProgramLifecycleOperations.GetActiveProgramFrame(id));
                return;
            case ("sizi-ending", 0) or ("sizi-ending", 6) or ("sizi-ending", 12):
                ContinueShiZhHuiEnding(_coreProgramLifecycleOperations.GetActiveProgramFrame(id));
                return;
            case ("xiezhi", 0):
                ContinueShiZhHuiXiezhi(_coreProgramLifecycleOperations.GetActiveProgramFrame(id));
                return;
            case ("yunan", 0):
                ContinueShiZhHuiYunan(_coreProgramLifecycleOperations.GetActiveProgramFrame(id));
                return;
            default:
                throw new InvalidOperationException("Shi Zhong Hui has an unknown continuation stage.");
        }
    }

    internal void ContinueShiZhHuiEnding(ProgramSkillFrame f)
    {
        var r = f.ShiZhHui!;
        var activation = r.SpringAutumnActivation ?? _coreProgramEventHistoryOperations.Value.ProgramEventHistory<ShiZhHuiSiziActivatedEvent>()
            .SingleOrDefault(entry => entry.Ordinal == r.Ordinal && entry.Source.OwnerSeat == f.OwnerSeat)
            ?? throw new InvalidOperationException("Sizi ending lost its original paid activation.");
        if (r.Stage == 0)
        {
            if (!_coreMatchParticipantsPlayersAccess._players[f.OwnerSeat].IsAlive)
            {
                FinishShiZhHuiOperation(_coreProgramLifecycleOperations.GetActiveProgramFrame(f.Id));
                return;
            }

            var springAutumn = f.SkillId == ShiZhHuiComposition.SpringAutumnSiziSkill;
            var reason = springAutumn ? ShiZhHuiComposition.SpringAutumnSiziEndingDrawReason : ShiZhHuiComposition.SiziEndingDrawReason;
            _coreProgramLifecycleOperations.DrawProgramCards(f.Id, f.OwnerSeat, 2, null, null, SkillProgramCardSetVisibility.Private, new(reason));
            f = _coreProgramLifecycleOperations.GetActiveProgramFrame(f.Id);
            _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { ShiZhHui = r with { Stage = 6 } });
            if (springAutumn && DrainShiZhHui(f))
                return;
        }

        r = _coreProgramLifecycleOperations.GetActiveProgramFrame(f.Id).ShiZhHui!;
        if (r.Stage == 6)
        {
            var victims = SelectSiziEndingVictims(_coreActualTurnProgressCurrentSeatTurnNumberTurnProgressionAccess._turnNumber,
                activation.OwnerHp, activation.Consumed, countDeceasedSlashUsers: f.SkillId == ShiZhHuiComposition.SpringAutumnSiziSkill);
            _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { ShiZhHui = r with { Victims = victims, VictimCursor = 0, Stage = 12 } });
        }

        ContinueShiZhHuiEndingLosses(_coreProgramLifecycleOperations.GetActiveProgramFrame(f.Id), activation);
    }

    internal void ContinueShiZhHuiEndingLosses(ProgramSkillFrame f, ShiZhHuiSiziActivatedEvent activation)
    {
        var r = f.ShiZhHui!;
        var victims = r.Victims ?? throw new InvalidOperationException("Sizi ending lost its victim ledger.");
        while (r.VictimCursor < victims.Count)
        {
            var victim = victims[r.VictimCursor];
            if (!_coreTableSeatQueriesOperations.IsValidPlayerSeat(victim) || !_coreMatchParticipantsPlayersAccess._players[victim].IsAlive)
            {
                _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { ShiZhHui = r with { VictimCursor = r.VictimCursor + 1 } });
                r = f.ShiZhHui!;
                continue;
            }

            _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { ShiZhHui = r with { VictimCursor = r.VictimCursor + 1 } });
            if (_corePrepPoisonOutcomesOperations.ApplyProgramHpLoss(f.Id, f.SkillId, victim, 1) == SkillProgramStepOutcome.AwaitChild)
                return;
            r = _coreProgramLifecycleOperations.GetActiveProgramFrame(f.Id).ShiZhHui!;
        }

        if (f.SkillId == ShiZhHuiComposition.SpringAutumnSiziSkill)
            CompleteSpringAutumnSiziEnding(_coreMatchParticipantsPlayersAccess._players[f.OwnerSeat], activation);
        else
        {
            var elapsed = _coreProgramEventHistoryOperations.Value.ProgramEventHistory<ShiZhHuiSiziElapsedEvent>()
                .Count(entry => entry.ActivationOrdinal == activation.Ordinal) + 1;
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new ShiZhHuiSiziElapsedEvent(activation.Ordinal, elapsed));
            if (elapsed >= activation.Consumed)
                _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new ShiZhHuiSiziExpiredEvent(activation.Ordinal, "turn-count"));
        }
        FinishShiZhHuiOperation(_coreProgramLifecycleOperations.GetActiveProgramFrame(f.Id));
    }

    internal void ContinueShiZhHuiXiezhi(ProgramSkillFrame f)
    {
        var context = f.WindowContext;
        var change = context?.HpChange ?? throw new InvalidOperationException("Xiezhi lost its health-change window.");
        var weighted = f.SkillId == ShiZhHuiComposition.SpringAutumnXiezhiSkill;
        if (weighted && (context is not { Window: SkillProgramTriggerWindow.AfterHealthChanged, OccurrenceIndex: 0 } ||
            change.Kind is not (HpChangeKind.Damage or HpChangeKind.Loss or HpChangeKind.Recovery) ||
            context.ParentFrameId != change.Id || change.TargetSeat != f.OwnerSeat ||
            _resolutionStackOperations._resolutionStack.Count < 2 ||
            _resolutionStackOperations._resolutionStack[^2] is not HpChangedTriggerWindowFrame parent ||
            parent.Id != context.ParentFrameId || parent.Change != change ||
            parent.CandidateIndex < 0 || parent.CandidateIndex >= parent.Candidates.Count ||
            !CoreGameEngineDamageTargetMountObserverRuntime.MountObserverCandidateMatches(f, parent.Candidates[parent.CandidateIndex])))
            throw new InvalidOperationException("Spring Autumn Xiezhi requires its original health change and owning trigger.");

        var delta = Math.Abs(change.HpAfter - change.HpBefore);
        var owner = _coreMatchParticipantsPlayersAccess._players[f.OwnerSeat];
        if (delta > 0 && owner.IsAlive)
        {
            var excess = IncreaseShiZhHuiChargeForHealth(f, owner, delta, weighted);
            if (excess > 0)
            {
                if (weighted)
                {
                    var total = checked(owner.SpringAutumnShiZhHuiXiezhiLimitBonus + delta);
                    owner.SpringAutumnShiZhHuiXiezhiLimitBonus = total;
                    _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(
                        new ShiZhHuiWeightedXiezhiOverflowEvent(f.Id, ShiZhHuiSource(f), change.Id, excess, delta, total));
                }
                else
                {
                    _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(
                        new ShiZhHuiXiezhiOverflowEvent(f.Id, f.OwnerSeat, excess, ShiZhHuiOverflowCount(f.OwnerSeat) + 1));
                }
            }
        }

        FinishShiZhHuiOperation(_coreProgramLifecycleOperations.GetActiveProgramFrame(f.Id));
    }

    internal void ContinueShiZhHuiYunan(ProgramSkillFrame f)
    {
        var r = f.ShiZhHui!;
        var dying = _coreDyingCursorRuntimeOperations.Value.ActiveDying ?? throw new InvalidOperationException("Yunan lost its dying entry.");
        ApplyShiZhHuiFactionChange(f, "qun");
        var level = f.SkillId == ShiZhHuiComposition.SpringAutumnYunanSkill
            ? ApplySpringAutumnKechang(f)
            : ApplyMobileKechang(f);
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new ShiZhHuiYunanAwakenedEvent(f.Id, r.Source!, f.GameplayHash, _coreActualTurnProgressCurrentSeatTurnNumberTurnProgressionAccess._turnNumber, dying.VictimSeat, level, "qun"));
        FinishShiZhHuiOperation(_coreProgramLifecycleOperations.GetActiveProgramFrame(f.Id));
    }

    private int ApplySpringAutumnKechang(ProgramSkillFrame frame)
    {
        var owner = frame.OwnerSeat;
        if (HasSpringAutumnKechang(owner, ShiZhHuiComposition.SpringAutumnUpgradedKechangSkill))
        {
            _coreProgramSkillChangesOperations.GrantProgramSkills(frame, []);
            return 2;
        }
        if (HasSpringAutumnKechang(owner, ShiZhHuiComposition.SpringAutumnKechangSkill))
        {
            _coreProgramSkillChangesOperations.ReplaceProgramSkills(frame, [ShiZhHuiComposition.SpringAutumnKechangSkill],
                [ShiZhHuiComposition.SpringAutumnUpgradedKechangSkill], ProgramSkillSourceRemoval.Enabled,
                acquireFirst: true, announceAwakening: true);
            return 2;
        }
        _coreProgramSkillChangesOperations.GrantProgramSkills(frame, [ShiZhHuiComposition.SpringAutumnKechangSkill]);
        return 1;
    }

    private int ApplyMobileKechang(ProgramSkillFrame frame)
    {
        var level = Math.Min(2, ShiZhHuiKechangLevel(frame.OwnerSeat) + 1);
        if (!HasShiZhHuiKechang(frame.OwnerSeat))
            _coreProgramSkillChangesOperations.GrantProgramSkills(frame, [ShiZhHuiComposition.KeChangSkill]);
        return level;
    }

    internal void FinishShiZhHuiOperation(ProgramSkillFrame f)
    {
        _coreSkillProgramsOperations.FinishProgramSkill(_coreProgramLifecycleOperations.GetActiveProgramFrame(f.Id), true);
    }

    internal bool DrainShiZhHui(ProgramSkillFrame f) => _coreProgramContinuationsOperations.TryBeginProgramChildWindows(f.Id, PostEventContinuation.AwaitedProgramMovement);
    [ProgramContinuation(ProgramContinuationKind.Resume, 67700)]
    internal bool ResumeShiZhHui(long id)
    {
        if (_resolutionStackOperations._resolutionStack.LastOrDefault()is not ProgramSkillFrame { ShiZhHui: not null } f || f.Id != id)
            return false;
        ContinueShiZhHui(id);
        return true;
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, 67700)]
    internal bool ReturnShiZhHuiMovement(ProgramSkillFrame f) => f.ShiZhHui is not null && ResumeShiZhHui(f.Id);
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, 67700)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, 67700)]
    internal bool ContinuePaidShiZhHui(ProgramSkillFrame f) => f.ShiZhHui is { Stage: > 0 };
    [ProgramDamageHook(ProgramDamagePhase.AdditiveAmount, 67700)]
    internal int ShiZhHuiSiziDamageBonus(GameEngine.IDamageAttempt attack) =>
        attack is NativeOwners.CardAttackHandle card &&
        CoreNativeCardClassificationsRuntime.IsSlashCard(card.EffectiveCardKind ?? CardKind.Slash)
            ? (FindActiveSizi() is null ? 0 : 1) + ActiveSpringAutumnSizi().Count()
            : 0;
    [ProgramDistanceRule(ProgramDistanceStage.CardUseExemption, 67700)]
    internal bool DistanceCardUseExemption67700ShiZhHuiKechang(ProgramCardDistanceQuery query) =>
        CoreNativeCardClassificationsRuntime.IsSlashCard(query.Kind) &&
        string.Equals(_coreMatchSetupDefinitionsOperations.GetEffectiveFactionId(query.Actor), "qun", StringComparison.Ordinal) &&
        _coreMatchParticipantsPlayersAccess._players.Any(player => player.IsAlive && (HasShiZhHuiKechang(player.Seat) ||
            HasSpringAutumnKechang(player.Seat, ShiZhHuiComposition.SpringAutumnKechangSkill) ||
            HasSpringAutumnKechang(player.Seat, ShiZhHuiComposition.SpringAutumnUpgradedKechangSkill)));

    [ProgramAiChoice(SkillProgramEffectOp.ResolveShiZhHuiSizi)]
    internal PromptChoice ChooseShiZhHuiAi(PendingDecision decision, ProgramSkillFrame f)
    {
        // Prefer the largest consumption that stays at or below the owner's HP so
        // the effect-3 qualification keeps targeting foreign turn players.
        var hp = _coreMatchParticipantsPlayersAccess._players[f.OwnerSeat].Hp;
        return decision.Choices.Where(choice => choice.Parameters["branch"] == "consume").OrderByDescending(choice => int.Parse(choice.Parameters["count"], CultureInfo.InvariantCulture)).FirstOrDefault(choice => int.Parse(choice.Parameters["count"], CultureInfo.InvariantCulture) <= hp) ?? decision.Choices.First();
    }
}
