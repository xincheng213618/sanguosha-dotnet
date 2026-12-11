#nullable enable

using System.Globalization;

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterChenDaoMobileShiRuntime
{
    internal const string ShiCdWanglie = "mobile:shi-wanglie", ShiCdHongyi = "mobile:shi-hongyi";
    internal const string OverseasShiCdHongyi = "card:overseas-shi-hongyi";
    internal const string TestShiCdHongyi = "card:test-shi-hongyi";
    internal static bool IsShiCdHongyi(string skillId) => skillId is ShiCdHongyi or OverseasShiCdHongyi or TestShiCdHongyi;
    internal static int ShiCdHongyiMarkLimit(string skillId) => skillId == OverseasShiCdHongyi ? 5 : 4;

    internal static CardConversionSource ShiCdSource(ProgramSkillFrame f) => new(f.SkillId, CoreGameEngineProgramLifecycleRuntime.GetProgramBindingId(f), f.OwnerSeat, f.SkillInstanceId);
    internal int ShiCdMarks(int owner, string skillId) => _coreProgramEventHistoryOperations.Value
        .ProgramEventHistory<MobileShiHongyiMarksChangedEvent>()
        .LastOrDefault(e => e.Source.OwnerSeat == owner && e.Source.SkillId == skillId)?.After ?? 0;

    internal void ChangeShiCdMarks(ProgramSkillFrame f, int amount)
    {
        var before = ShiCdMarks(f.OwnerSeat, f.SkillId);
        var after = amount < 0 ? 0 : Math.Min(ShiCdHongyiMarkLimit(f.SkillId), before + amount);
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new MobileShiHongyiMarksChangedEvent(f.Id, ShiCdSource(f), before, after));
    }

    private IEnumerable<MobileShiHongyiPreparedEvent> ShiCdPendingEndings(int owner)
    {
        var history = _coreProgramEventHistoryOperations.Value;
        var turn = _coreActualTurnProgressCurrentSeatPhaseTurnNumberAccess._turnNumber;
        return history.ProgramEventHistory<MobileShiHongyiPreparedEvent>().Where(prepared =>
            prepared.Source.OwnerSeat == owner && prepared.ActualTurn == turn &&
            IsShiCdHongyi(prepared.Source.SkillId) &&
            !history.ProgramEventHistory<MobileShiHongyiEndingEvent>().Any(ending => ending.PreparationId == prepared.FrameId));
    }

    private MobileShiHongyiPreparedEvent? ShiCdPendingEnding(int owner, string skillId, string instanceId) =>
        ShiCdPendingEndings(owner).SingleOrDefault(prepared => prepared.Source.SkillId == skillId &&
            prepared.Source.SkillInstanceId == instanceId);

    SkillProgramStepOutcome IMobileShiChenDaoHost.Resolve(ProgramSkillFrame f, SkillProgramEffectOp op) => ResolveShiCd(f, op);
    internal SkillProgramStepOutcome ResolveShiCd(ProgramSkillFrame input, SkillProgramEffectOp op)
    {
        var f = _coreProgramLifecycleOperations.GetActiveProgramFrame(input.Id);
        if (op == SkillProgramEffectOp.ResolveMobileShiWanglie && f.TriggerId == "wanglie-response-complete")
        {
            if (f.SkillId != ShiCdWanglie || f.WindowContext is not { Window: SkillProgramTriggerWindow.CardUseCompleted, CardUse: { } use } responseContext || _resolutionStackOperations._resolutionStack.SingleOrDefault(x => x.Id == responseContext.ParentFrameId)is not ProgramCardTriggerWindowFrame { Action.Type: CardActionType.Response, CompletedResponseReturn: { IsCommitted: false } } || !_coreProgramEventHistoryOperations.Value.ProgramEventHistory<MobileShiWanglieUsedEvent>().Any(e => e.ActionId == use.CardActionId && e.OwnerSeat == f.OwnerSeat))
                throw new InvalidOperationException("Wanglie lost its exact completed response use.");
            CompleteShiCdWanglie(use.CardActionId);
            return SkillProgramStepOutcome.Continue;
        }

        if (f.WindowContext is not { } context || f.InstructionIndex != 1 || f.MobileShiChenDao is not null)
            throw new InvalidOperationException("Shi Chen Dao requires its original unpaid native trigger.");
        if (op == SkillProgramEffectOp.ResolveMobileShiHongyi)
        {
            if (f.TriggerId == "hongyi-start")
            {
                ChangeShiCdMarks(f, f.SkillId == OverseasShiCdHongyi ? 4 : 2);
                return SkillProgramStepOutcome.Continue;
            }

            if (f.TriggerId is "hongyi-damage-taken" or "hongyi-damage-dealt")
            {
                ChangeShiCdMarks(f, 1);
                return SkillProgramStepOutcome.Continue;
            }

            if (f.TriggerId == "hongyi-ending")
            {
                var grant = ShiCdPendingEnding(f.OwnerSeat, f.SkillId, f.SkillInstanceId) ?? throw new InvalidOperationException("Hongyi ending lost its issued preparation.");
                _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new MobileShiHongyiEndingEvent(f.Id, grant.FrameId, f.OwnerSeat, _coreActualTurnProgressCurrentSeatPhaseTurnNumberAccess._turnNumber, grant.FrozenCount, !grant.DrawFirst));
                if (grant.DrawFirst)
                    ChangeShiCdMarks(f, -1);
                BindShiCdDraw(f, grant.DrawFirst ? 0 : grant.FrozenCount);
                return SkillProgramStepOutcome.Continue;
            }

        }
        var markerSkill = IsShiCdHongyi(f.SkillId) ? f.SkillId : ShiCdHongyi;
        _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { MobileShiChenDao = new(ShiCdSource(f), f.GameplayHash, context.ParentFrameId, _coreActualTurnProgressCurrentSeatPhaseTurnNumberAccess._turnNumber, _coreGameEngineCardUseDebitsCardUseDebitPhaseInstanceIdAccess._cardUseDebitPhaseInstanceId, ShiCdMarks(f.OwnerSeat, markerSkill)) });
        PublishShiCdChoice(f);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    internal void BindShiCdDraw(ProgramSkillFrame supplied, int count)
    {
        var f = _coreProgramLifecycleOperations.GetActiveProgramFrame(supplied.Id);
        if (!IsShiCdHongyi(f.SkillId) || count < 0 || count > ShiCdHongyiMarkLimit(f.SkillId))
            throw new InvalidOperationException("Hongyi draw count exceeds the edition's Yi range.");
        _coreRuntimeOperations.ReplaceRuntimeTop(f with { ChoiceBindings = f.ChoiceBindings.Append(new ProgramChoiceResultBinding("hongyi-draw", "draw-" + count, f.OwnerSeat)).ToArray() });
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new MobileShiHongyiDrawBoundEvent(f.Id, f.OwnerSeat, count));
    }

    internal IReadOnlyList<PromptChoice> ShiCdChoices(ProgramSkillFrame f)
    {
        PromptChoice Choice(string branch, string label, int? card = null) => new(new($"shi-chen-dao.{(f.Id)}.{(branch)}.{(card ?? 0)}"), label, card is { } id ? [id] : [], [], new Dictionary<string, string> { ["program-action"] = "shi-chen-dao", ["branch"] = branch, ["frame-id"] = f.Id.ToString(CultureInfo.InvariantCulture) });
        if (IsShiCdHongyi(f.SkillId))
            return[Choice("draw", $"现在摸{(f.MobileShiChenDao!.FrozenCount)}张牌，结束阶段清空毅"), Choice("clear", $"现在清空毅，结束阶段摸{(f.MobileShiChenDao.FrozenCount)}张牌")];
        return _corePhysicalOwnedCardQueriesOperations.GetHand(_coreMatchParticipantsPlayersAccess._players[f.OwnerSeat]).Select(c => Choice("card", "选择" + c.DisplayName, c.Id)).Append(Choice("cancel", "取消往烈")).ToArray();
    }

    internal void PublishShiCdChoice(ProgramSkillFrame f)
    {
        var skill = _contentRegistryOperations._contentRegistry.GetSkill(f.SkillId);
        var choices = ShiCdChoices(f);
        _coreRuntimeOperations.ReplaceRuntimeTop(f with { Step = ResolutionFrameStep.AwaitingResponse });
        _corePendingDecisionPolicyPipelineOperations._pendingDecision = new(DecisionKind.ProgramTrigger, f.OwnerSeat, IsShiCdHongyi(f.SkillId) ? $"弘毅：本次准备阶段的X已固定为{(f.MobileShiChenDao!.FrozenCount)}。选择先执行的一项。" : "往烈：选择一张手牌，赋予本次实际出牌阶段的效果。", choices.SelectMany(c => c.Cards).ToArray(), [], f.OwnerSeat)
        {
            PromptId = _coreNativePromptBoundaryOperations.CreatePromptId(),
            Choices = choices,
            IsPrivate = f.SkillId == ShiCdWanglie,
            SkillPrompt = new(f.SkillId, skill.Name, skill.Name, skill.Description)
        };
        _coreMatchOutcomeStatusWinnerAccess._status = _coreMatchParticipantsPlayersAccess._players[f.OwnerSeat].IsHuman ? EngineStatus.AwaitingHumanResponse : EngineStatus.Running;
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceRulesAndPublishState();
    }

    [ProgramAnswer("shi-chen-dao")]
    internal void AnswerShiCdChoice(PromptChoice choice)
    {
        if (_resolutionStackOperations._resolutionStack.LastOrDefault()is not ProgramSkillFrame { MobileShiChenDao: { Finished: false } r } f || _corePendingDecisionPolicyPipelineOperations._pendingDecision?.PlayerSeat != f.OwnerSeat || !ShiCdChoices(f).Any(c => CoreGameEngineAssistedPhysicalCardsRuntime.AssistedChoicesEqual([c], [choice])))
            throw new InvalidOperationException("Shi Chen Dao rejects a stale preparation or physical hand-card choice.");
        RequireShiCdChoice(f);
        _coreNativePromptBoundaryOperations.ClearPendingDecision();
        _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { Step = ResolutionFrameStep.ResolvingEffect, MobileShiChenDao = r with { Finished = true } });
        var branch = choice.Parameters["branch"];
        if (IsShiCdHongyi(f.SkillId))
        {
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new MobileShiHongyiPreparedEvent(f.Id, r.Source, r.GameplayHash, r.ActualTurn, r.FrozenCount, branch == "draw"));
            if (branch == "clear")
                ChangeShiCdMarks(f, -1);
            BindShiCdDraw(f, branch == "draw" ? r.FrozenCount : 0);
        }
        else if (branch == "card")
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new MobileShiWanglieSelectedEvent(f.Id, r.Source, r.GameplayHash, r.ActualTurn, r.PhaseId, choice.Cards.Single()));
        _coreRuntimeOperations.AdvanceRuntimeProgram(f.Id);
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceRulesAndPublishState();
    }

    internal void RequireShiCdChoice(ProgramSkillFrame f)
    {
    }

    internal bool IsMobileShiChenDaoChoiceResult(ProgramSkillFrame f, ProgramChoiceResultBinding b) => IsShiCdHongyi(f.SkillId) && b.Name == "hongyi-draw" && b.ChooserSeat == f.OwnerSeat && _coreProgramEventHistoryOperations.Value.ProgramEventHistory<MobileShiHongyiDrawBoundEvent>().Count(e => e.FrameId == f.Id && e.OwnerSeat == f.OwnerSeat && b.OptionId == "draw-" + e.Count) == 1;
    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeGainQualification, 47800)]
    internal bool CanOfferShiCd(ProgramTriggerLegalityContext g) => IsShiCdEndingCandidate(g.Candidate)
        ? ShiCdPendingEnding(g.OwnerSeat, g.SkillId, g.Candidate.SkillInstanceId) is not null
        : g.SkillId != ShiCdWanglie || g.Trigger.Id != "wanglie-response-complete" || g.Context.CardUse is { } c && _coreProgramEventHistoryOperations.Value.ProgramEventHistory<CardActionAcceptedEvent>().Any(e => e.Action.ActionId == c.CardActionId && e.Action.Type == CardActionType.Response) && _coreProgramEventHistoryOperations.Value.ProgramEventHistory<MobileShiWanglieUsedEvent>().Any(e => e.OwnerSeat == g.OwnerSeat && e.ActionId == c.CardActionId);

    private static bool IsShiCdEndingCandidate(ProgramTriggerCandidate candidate) =>
        IsShiCdHongyi(candidate.SkillId) && candidate.BindingId == "hongyi-ending";

    private static ProgramTriggerCandidate ShiCdEndingCandidate(MobileShiHongyiPreparedEvent grant) =>
        new(grant.Source.OwnerSeat, grant.Source.SkillId, "hongyi-ending", grant.Source.SkillInstanceId, grant.GameplayHash, 0);

    [ProgramPipelineHook(ProgramPipelinePhase.IncludeTriggerCandidate, 47800)]
    internal IReadOnlyList<ProgramTriggerCandidate> IncludeShiCdEnding(CharacterState owner, SkillProgramTriggerWindow window, IReadOnlyList<ProgramTriggerCandidate> ordinary)
    {
        if (window != SkillProgramTriggerWindow.TurnEnding)
            return ordinary;
        return ordinary.Where(candidate => !IsShiCdEndingCandidate(candidate))
            .Concat(ShiCdPendingEndings(owner.Seat).Select(ShiCdEndingCandidate)).ToArray();
    }

    [ProgramPipelineHook(ProgramPipelinePhase.AppendTurnEndingItems, 47800)]
    internal void AppendShiCdEnding(List<TurnEndingBoundaryItem> items)
    {
        // The ordinary ending collector first filters out owners with no live
        // ending binding. A paid preparation still owes its other effect after
        // Hongyi itself is lost, so append that exact issued instance here too.
        var owner = _coreActualTurnProgressCurrentSeatPhaseTurnNumberAccess._currentSeat;
        if (!_coreMatchParticipantsPlayersAccess._players[owner].IsAlive)
            return;
        foreach (var grant in ShiCdPendingEndings(owner))
        {
            var candidate = ShiCdEndingCandidate(grant);
            items.RemoveAll(item => item.Candidate is { } existing && IsShiCdEndingCandidate(existing) &&
                existing.OwnerSeat == owner && existing.SkillId == candidate.SkillId &&
                existing.SkillInstanceId == candidate.SkillInstanceId);
            items.Add(new(TurnEndingBoundaryItemKind.Program, 0,
                $"program:{candidate.SkillId}:hongyi-ending:{candidate.SkillInstanceId}", candidate));
        }
    }

    [ProgramPipelineHook(ProgramPipelinePhase.IssuedTriggerCandidate, 47800)]
    internal bool IsIssuedShiCdEnding(ProgramTriggerCandidate c, ProgramSkillWindowContext context) => IsShiCdEndingCandidate(c) && context.Window == SkillProgramTriggerWindow.TurnEnding && c.OwnerSeat == _coreActualTurnProgressCurrentSeatPhaseTurnNumberAccess._currentSeat && ShiCdPendingEnding(c.OwnerSeat, c.SkillId, c.SkillInstanceId) is { } grant && grant.GameplayHash == c.GameplayHash && context.SourceSeat == c.OwnerSeat && context.TargetSeat == c.OwnerSeat && _resolutionStackOperations._resolutionStack.SingleOrDefault(x => x.Id == context.ParentFrameId)is TurnEndingBoundaryFrame boundary && boundary.OwnerSeat == c.OwnerSeat && boundary.TurnNumber == grant.ActualTurn && boundary.ItemIndex < boundary.Items.Count && boundary.Items[boundary.ItemIndex].Candidate == c;
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, 47800)]
    internal bool KeepPaidShiCdDraw(ProgramSkillFrame f)
    {
        if (f.SkillId == ShiCdWanglie)
        {
            // Selection already issued this exact response obligation. Retain
            // only its original completed-response candidate, not a fresh use
            // or a later replacement instance of Wanglie.
            var responseIndex = _resolutionStackOperations._resolutionStack.FindIndex(x => x.Id == f.Id);
            return f.TriggerId == "wanglie-response-complete" && f.ActivationId == f.TriggerId && f.InstructionIndex is 0 or 1 && f.MobileShiChenDao is null && f.WindowContext is { } responseContext && responseIndex > 0 && _resolutionStackOperations._resolutionStack[responseIndex - 1] is ProgramCardTriggerWindowFrame window && window.Id == responseContext.ParentFrameId && window.CandidateIndex >= 0 && window.CandidateIndex < window.Candidates.Count && CoreGameEngineDamageTargetMountObserverRuntime.MountObserverCandidateMatches(f, CoreGameEngineCardActionsRuntime.ToSharedCandidate(window.Candidates[window.CandidateIndex])) && IsIssuedShiCdResponse(CoreGameEngineCardActionsRuntime.ToSharedCandidate(window.Candidates[window.CandidateIndex]), responseContext);
        }

        if (!IsShiCdHongyi(f.SkillId))
            return false;
        if (IsMobileShiChenDaoChoiceResult(f, f.ChoiceBindings.FirstOrDefault(b => b.Name == "hongyi-draw") ?? new("", "", -1)))
            return true;
        // The preparation already issued this ending effect. Its original
        // instance may be absent before the first instruction creates DrawBound.
        if (f.TriggerId != "hongyi-ending" || f.InstructionIndex != 0 || f.MobileShiChenDao is not null || f.WindowContext is not { Window: SkillProgramTriggerWindow.TurnEnding } context || _resolutionStackOperations._resolutionStack.SingleOrDefault(x => x.Id == context.ParentFrameId)is not TurnEndingBoundaryFrame boundary || boundary.ItemIndex < 0 || boundary.ItemIndex >= boundary.Items.Count || boundary.Items[boundary.ItemIndex].Candidate is not { } candidate || candidate.OwnerSeat != f.OwnerSeat || candidate.SkillId != f.SkillId || candidate.BindingId != f.TriggerId || candidate.SkillInstanceId != f.SkillInstanceId || candidate.GameplayHash != f.GameplayHash)
            return false;
        var index = _resolutionStackOperations._resolutionStack.FindIndex(x => x.Id == f.Id);
        return index > 0 && _resolutionStackOperations._resolutionStack[index - 1].Id == boundary.Id && IsIssuedShiCdEnding(candidate, context);
    }

    [ProgramAiChoice(SkillProgramEffectOp.ResolveMobileShiWanglie, SkillProgramEffectOp.ResolveMobileShiHongyi)]
    internal PromptChoice ChooseShiCdAi(PendingDecision p, ProgramSkillFrame f) => IsShiCdHongyi(f.SkillId) ? p.Choices.First(c => c.Parameters["branch"] == "draw") : p.Choices.FirstOrDefault(c => c.Cards.Any(id => CoreGameEngineMouLuMengRuntime.IsDamageCardKind(_coreAdvancedLifecycleOperations.GetAdvancedCard(id).Kind))) ?? p.Choices.Last();
}
