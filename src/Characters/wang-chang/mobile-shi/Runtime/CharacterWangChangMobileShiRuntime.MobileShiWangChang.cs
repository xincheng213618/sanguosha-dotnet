#nullable enable

using System.Globalization;

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterWangChangMobileShiRuntime
{
    internal const string ShiKaiji = "mobile:shi-kaiji", ShiEliteKaiji = "card:elite-iii-shi-kaiji", ShiShepan = "mobile:shi-shepan",
        ShiEliteShepan = "card:elite-i-shi-shepan";
    internal const string ShiKaijiDraw = "skill-program.mobile:shi-kaiji.recipient-draw";
    internal static CardConversionSource ShiWangChangSource(ProgramSkillFrame f) => new(f.SkillId, CoreGameEngineProgramLifecycleRuntime.GetProgramBindingId(f), f.OwnerSeat, f.SkillInstanceId);
    internal static CardKind ShiWangChangName(CardKind kind) => CoreNativeCardClassificationsRuntime.IsSlashCard(kind) ? CardKind.Slash : kind;
    private static bool IsShiKaiji(string skillId) => skillId is ShiKaiji or ShiEliteKaiji;
    private SkillProgramEffect ShiKaijiSelection(string skillId) => _contentRegistryOperations._contentRegistry.GetSkill(skillId)
        .Program!.Triggers.Single(trigger => trigger.Id == "kaiji-prepare").Effects[0];
    private int ShiKaijiMaximum(SkillProgramEffect selection) => Math.Max(selection.KaijiDyingCountFloor,
        _coreMatchParticipantsPlayersAccess._players.Count(player => player is { IsAlive: true, HasEnteredDying: true }));
    private bool ShiKaijiQualifies(ProgramSkillFrame frame, NativeDrawOutcome outcome)
    {
        var suit = ShiKaijiSelection(frame.SkillId).KaijiRewardSuit;
        return outcome.ActualDrawIds.Concat(outcome.ReplacementGainedIds).Select(_coreAdvancedLifecycleOperations.GetAdvancedCard)
            .Any(card => suit is { } requiredSuit ? card.Suit == requiredSuit :
                CoreGameEngineProgramCardPaymentsRuntime.GetProgramCardCategory(card.Kind) != SkillProgramCardCategory.Basic);
    }
    private static bool IsShiShepan(string skillId) => skillId is ShiShepan or ShiEliteShepan;
    private static string ShiShepanRoundUsage(string instanceId, CardKind kind) => $"shepan-name-{ShiWangChangName(kind)}@{instanceId}";

    private CardUseFrame? ShiShepanUse(ProgramSkillWindowContext c, int owner, string skillId)
    {
        if (c is not { Window: SkillProgramTriggerWindow.CardUseBeforeTargetEffects, CardUse: { } identity } ||
            c.TargetSeat != owner || identity.ActorSeat == owner || identity.ActorSeat != c.SourceSeat ||
            _resolutionStackOperations._resolutionStack.OfType<ProgramCardTriggerWindowFrame>()
                .SingleOrDefault(w => w.Id == c.ParentFrameId) is not { } window ||
            window.ParentFrameId != identity.ParentCardUseFrameId || window.Action.ActionId != identity.CardActionId ||
            _coreCardUseLifecycleOperations.LifecycleCardUse(window.ParentFrameId) is not { Action: { Type: CardActionType.Use } action } use ||
            action.ActorSeat != identity.ActorSeat || action.ActionId != identity.CardActionId || !use.TargetSeats.Contains(owner))
            return null;

        return skillId switch
        {
            ShiShepan when CoreGameEngineMouLuMengRuntime.IsDamageCardKind(action.EffectiveKind) => use,
            ShiEliteShepan when CardUseCategoryCatalog.Get(action.EffectiveKind) is CardUseCategories.Basic or CardUseCategories.InstantTrick => use,
            _ => null
        };
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeGainQualification, 47400)]
    internal bool CanOfferShiWangChang(ProgramTriggerCandidate candidate, SkillProgramTrigger trigger, ProgramSkillWindowContext context)
    {
        if (IsShiKaiji(candidate.SkillId))
            return trigger.Effects[0].KaijiDyingCountFloor > 0 || ShiKaijiMaximum(trigger.Effects[0]) > 0;
        if (!IsShiShepan(candidate.SkillId))
            return true;
        return ShiShepanUse(context, candidate.OwnerSeat, candidate.SkillId) is { } use &&
            _skillRuntimeStateOperations._skillRuntimeState.GetUsage(candidate.OwnerSeat, candidate.SkillId,
                ShiShepanRoundUsage(candidate.SkillInstanceId, use.CardKind), SkillUsageScope.Round) == 0;
    }

    SkillProgramStepOutcome IMobileShiWangChangHost.Resolve(ProgramSkillFrame frame, SkillProgramEffectOp op) => ResolveShiWangChang(frame, op);
    internal SkillProgramStepOutcome ResolveShiWangChang(ProgramSkillFrame supplied, SkillProgramEffectOp op)
    {
        var f = _coreProgramLifecycleOperations.GetActiveProgramFrame(supplied.Id);
        if (op == SkillProgramEffectOp.BindMobileShiKaijiReward)
        {
            RequireShiWangChang(f);
            if (!IsShiKaiji(f.SkillId) || f.InstructionIndex != 2 || f.MobileShiWangChang is not { Stage: MobileShiWangChangStage.Complete } r)
                throw new InvalidOperationException("Kaiji reward lost its once-paid recipient cursor.");
            _coreRuntimeOperations.ReplaceRuntimeTop(f with { ChoiceBindings = Array.AsReadOnly(f.ChoiceBindings.Append(new ProgramChoiceResultBinding("kaiji-reward", r.NonBasicGained ? "yes" : "no", f.OwnerSeat)).ToArray()) });
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new MobileShiKaijiRewardBoundEvent(f.Id, r.NonBasicGained));
            return SkillProgramStepOutcome.Continue;
        }

        if (op == SkillProgramEffectOp.ResolveMobileShiShepan)
        {
            RequireShiWangChang(f);
            if (f.InstructionIndex != 4 || f.MobileShiWangChang is not { Stage: MobileShiWangChangStage.Resolving, Mode: not null } r ||
                f.WindowContext is not { } context || ShiShepanUse(context, f.OwnerSeat, f.SkillId) is not { } use ||
                use.Id != r.UseId || use.Action!.ActionId != r.ActionId)
                throw new InvalidOperationException("Shepan lost its original current use after its paid adjustment.");
            var own = _corePhysicalOwnedCardQueriesOperations.GetHand(_coreMatchParticipantsPlayersAccess._players[f.OwnerSeat]).Count;
            var actor = _corePhysicalOwnedCardQueriesOperations.GetHand(_coreMatchParticipantsPlayersAccess._players[r.Actor]).Count;
            var ineffective = _coreMatchParticipantsPlayersAccess._players[f.OwnerSeat].IsAlive && own == actor;
            _coreRuntimeOperations.ReplaceRuntimeTop(f with { MobileShiWangChang = r with { Stage = MobileShiWangChangStage.Complete } });
            if (ineffective)
            {
                _coreProgramCardTargetEffectsOperations.MarkCardEffectIneffective(use.Id, f.OwnerSeat);
                _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new CardEffectSkippedEvent(use.Id, r.Actor, f.OwnerSeat, use.CardKind, CardEffectSkipReason.SkillNullified));
            }

            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new MobileShiShepanResolvedEvent(f.Id, use.Id, r.ActionId, f.OwnerSeat, r.Actor, own, actor, ineffective));
            return SkillProgramStepOutcome.Continue;
        }

        if (f.MobileShiWangChang is not null || f.InstructionIndex != 1 || f.WindowContext is not { } c || f.SelectedCardIds.Count != 0 || f.SelectedTargetSeats.Count != 0)
            throw new InvalidOperationException("Shi Wang Chang requires its original unpaid trigger frame.");
        var kaiji = op == SkillProgramEffectOp.SelectMobileShiKaijiTargets;
        var parent = kaiji ? null : ShiShepanUse(c, f.OwnerSeat, f.SkillId);
        if (kaiji
            ? !IsShiKaiji(f.SkillId) || c.Window != SkillProgramTriggerWindow.TurnStartBeforeNormalFlow || c.OwnerSeat != f.OwnerSeat || c.SourceSeat != f.OwnerSeat
            : op != SkillProgramEffectOp.ChooseMobileShiShepan || parent is null)
            throw new InvalidOperationException("Shi Wang Chang lost its exact native preparation or target boundary.");
        var maximum = kaiji ? ShiKaijiMaximum(ShiKaijiSelection(f.SkillId)) : 0;
        if (kaiji && maximum == 0)
            throw new InvalidOperationException("Kaiji requires at least one eligible recipient at the original preparation boundary.");
        var receipt = new MobileShiWangChangReceipt(ShiWangChangSource(f), f.GameplayHash, c.ParentFrameId, _coreActualTurnProgressCurrentSeatTurnNumberAccess._turnNumber, _coreActualTurnProgressCurrentSeatTurnNumberAccess._currentSeat, maximum, kaiji ? MobileShiWangChangStage.Targets : MobileShiWangChangStage.Mode)
        {
            UseId = parent?.Id ?? 0,
            ActionId = parent?.Action?.ActionId ?? 0,
            Actor = parent?.SourceSeat ?? -1,
            Kind = parent?.CardKind ?? default
        };
        _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { MobileShiWangChang = receipt });
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new MobileShiWangChangStartedEvent(f.Id, receipt.Source, f.GameplayHash, receipt.WindowId, receipt.ActualTurn, receipt.TurnOwner, receipt.Maximum, receipt.UseId, receipt.ActionId, receipt.Actor, receipt.Kind));
        PublishShiWangChang(f);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    internal PromptChoice ShiWangChangChoice(ProgramSkillFrame f, string branch, string label, int? target = null) => new(new($"shi-wang-chang.{(f.Id)}.{(branch)}.{(target ?? -1)}"), label, [], target is { } t ? [t] : [], new Dictionary<string, string> { ["program-action"] = "shi-wang-chang", ["frame-id"] = f.Id.ToString(CultureInfo.InvariantCulture), ["branch"] = branch });
    internal IReadOnlyList<PromptChoice> ShiWangChangChoices(ProgramSkillFrame f)
    {
        var r = f.MobileShiWangChang!;
        var choices = new List<PromptChoice>();
        if (r.Stage == MobileShiWangChangStage.Targets)
        {
            foreach (var p in _coreMatchParticipantsPlayersAccess._players.Where(p => p.IsAlive && (r.Targets.Count < r.Maximum || r.Targets.Contains(p.Seat))))
                choices.Add(ShiWangChangChoice(f, r.Targets.Contains(p.Seat) ? "unpick" : "pick", (r.Targets.Contains(p.Seat) ? "取消选择 " : "选择 ") + p.Name, p.Seat));
            choices.Add(ShiWangChangChoice(f, "done", r.Targets.Count == 0 ? "取消开济" : $"令所选 {(r.Targets.Count)} 名角色各摸一张牌"));
        }

        if (r.Stage == MobileShiWangChangStage.Mode)
        {
            choices.Add(ShiWangChangChoice(f, "draw", "摸一张牌"));
            if (FirstShepanZone(f, r.Actor) is not null)
                choices.Add(ShiWangChangChoice(f, "top", f.SkillId == ShiShepan
                    ? "将使用者一张手牌置于牌堆顶" : "将使用者区域内的一张牌置于牌堆顶"));
        }

        return Array.AsReadOnly(choices.ToArray());
    }

    // The single-card AI selects the first offered slot in the declared zone order.
    private CardZoneKind? FirstShepanZone(ProgramSkillFrame frame, int actorSeat)
    {
        var actor = _coreMatchParticipantsPlayersAccess._players[actorSeat];
        var selection = _contentRegistryOperations._contentRegistry.GetSkill(frame.SkillId).Program!.Triggers
            .Single(trigger => trigger.Id == frame.TriggerId).Effects[2];
        foreach (var zone in selection.Zones)
        {
            var count = zone switch
            {
                CardZoneKind.Hand => _corePhysicalOwnedCardQueriesOperations.GetHand(actor).Count,
                CardZoneKind.Equipment => _corePhysicalOwnedCardQueriesOperations.GetEquipment(actor).Count,
                CardZoneKind.Judgment => _corePhysicalOwnedCardQueriesOperations.GetJudgment(actor).Count,
                _ => throw new InvalidOperationException("Unexpected Shepan selection zone.")
            };
            if (count > 0) return zone;
        }
        return null;
    }

    internal void PublishShiWangChang(ProgramSkillFrame f)
    {
        var r = f.MobileShiWangChang!;
        var choices = ShiWangChangChoices(f);
        var skill = _contentRegistryOperations._contentRegistry.GetSkill(f.SkillId);
        _coreRuntimeOperations.ReplaceRuntimeTop(f with { Step = ResolutionFrameStep.AwaitingResponse });
        _corePendingDecisionPolicyPipelineOperations._pendingDecision = new(DecisionKind.ProgramTrigger, f.OwnerSeat, r.Stage == MobileShiWangChangStage.Targets ? $"开济：已选择 {(r.Targets.Count)}/{(r.Maximum)} 名角色（可以选择自己）。" : "慑叛：选择一项，结算后若双方手牌数相同，当前牌对你无效。", [], choices.SelectMany(choice => choice.Targets).Distinct().ToArray(), f.OwnerSeat)
        {
            PromptId = _coreNativePromptBoundaryOperations.CreatePromptId(),
            Choices = choices,
            SkillPrompt = new(f.SkillId, skill.Name, skill.Name, skill.Description)
        };
        _coreMatchOutcomeStatusWinnerAccess._status = _coreMatchParticipantsPlayersAccess._players[f.OwnerSeat].IsHuman ? EngineStatus.AwaitingHumanResponse : EngineStatus.Running;
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceRulesAndPublishState();
    }

    [ProgramAnswer("shi-wang-chang")]
    internal void AnswerShiWangChang(PromptChoice choice)
    {
        if (_resolutionStackOperations._resolutionStack.LastOrDefault()is not ProgramSkillFrame { MobileShiWangChang: { } r } f || _corePendingDecisionPolicyPipelineOperations._pendingDecision?.PlayerSeat != f.OwnerSeat || !ShiWangChangChoices(f).Any(c => CoreGameEngineAssistedPhysicalCardsRuntime.AssistedChoicesEqual([c], [choice])))
            throw new InvalidOperationException("Shi Wang Chang rejects a stale target or adjustment branch.");
        RequireShiWangChang(f);
        _coreNativePromptBoundaryOperations.ClearPendingDecision();
        _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { Step = ResolutionFrameStep.ResolvingEffect });
        var branch = choice.Parameters["branch"];
        if (branch is "pick" or "unpick")
        {
            var seat = choice.Targets.Single();
            var targets = branch == "pick" ? r.Targets.Append(seat).ToArray() : r.Targets.Where(s => s != seat).ToArray();
            _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { MobileShiWangChang = r with { Targets = targets } });
            PublishShiWangChang(f);
            return;
        }

        if (branch == "done")
        {
            for (var i = 0; i < r.Targets.Count; i++)
                _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new MobileShiKaijiTargetCommittedEvent(f.Id, i, r.Targets[i]));
            _coreRuntimeOperations.ReplaceRuntimeTop(f with { MobileShiWangChang = r with { Stage = MobileShiWangChangStage.DrawChildren } });
            ContinueShiKaiji(f.Id);
            return;
        }

        if (branch is not ("draw" or "top") ||
            !_skillRuntimeStateOperations._skillRuntimeState.TryConsumeUsage(f.OwnerSeat, f.SkillId,
                ShiShepanRoundUsage(f.SkillInstanceId, r.Kind), SkillUsageScope.Round, limit: 1))
            throw new InvalidOperationException("Unknown or already used Shepan adjustment.");
        _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { MobileShiWangChang = r with { Stage = MobileShiWangChangStage.Resolving, Mode = branch }, ChoiceBindings = Array.AsReadOnly(f.ChoiceBindings.Append(new ProgramChoiceResultBinding("shepan-mode", branch, f.OwnerSeat)).ToArray()) });
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new MobileShiShepanChosenEvent(f.Id, r.Source, r.GameplayHash, _coreActualTurnProgressCurrentSeatTurnNumberAccess._turnNumber, _coreActualRoundProgressRoundNumberAccess._roundNumber, ShiWangChangName(r.Kind), branch, r.UseId, r.ActionId, r.Actor));
        _coreRuntimeOperations.AdvanceRuntimeProgram(f.Id);
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceRulesAndPublishState();
    }

    internal void ContinueShiKaiji(long id)
    {
        if (_corePendingDecisionPolicyPipelineOperations._pendingDecision is not null || _resolutionStackOperations._resolutionStack.LastOrDefault()is not ProgramSkillFrame { MobileShiWangChang: { } r } f || f.Id != id || !IsShiKaiji(f.SkillId) || f.InstructionIndex != 1 || r.Stage != MobileShiWangChangStage.DrawChildren)
            return;
        RequireShiWangChang(f);
        if (_coreRecoveryReplacementOperations.TryBeginQueuedRecoveryReplacement(id, PostEventContinuation.AwaitedProgramMovement) || _coreCharacterStateProgramsOperations.TryBeginCharacterStateProgramWindow(id, CharacterStateContinuation.Program) || _coreHpChangeProgramsOperations.TryBeginHpChangedProgramWindow(id, PostEventContinuation.AwaitedProgramMovement) || _coreCardMovementProgramsOperations.TryBeginCardsMovedProgramWindow(id) || _coreSkillOwnershipWindowsOperations.TryBeginAdvancedSkillsChanged(id))
            return;
        f = _coreProgramLifecycleOperations.GetActiveProgramFrame(id);
        r = f.MobileShiWangChang!;
        var index = r.Index + (ShiKaijiCompletedDraw(f, r) is null ? 0 : 1);
        while (index < r.Targets.Count && !_coreMatchParticipantsPlayersAccess._players[r.Targets[index]].IsAlive)
            index++;
        if (index >= r.Targets.Count || _coreMatchOutcomeStatusWinnerAccess._winner != Winner.None)
        {
            _coreRuntimeOperations.ReplaceRuntimeTop(f with { PendingMovementContinuation = null, MobileShiWangChang = r with { Index = index, Stage = MobileShiWangChangStage.Complete } });
            _coreRuntimeOperations.AdvanceRuntimeProgram(id);
            return;
        }

        _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { PendingMovementContinuation = null, MobileShiWangChang = r with { Index = index, Stage = MobileShiWangChangStage.Drawing } });
        _coreProgramNativeDrawOperations.BeginOperationProgramDraw(f, r.Targets[index], 1, new(ShiKaijiDraw));
    }

    [ProgramNativeDrawReturn(SkillProgramEffectOp.SelectMobileShiKaijiTargets)]
    internal void ReturnShiKaijiDraw(ProgramSkillFrame f, NativeDrawOutcome outcome)
    {
        f = _coreProgramLifecycleOperations.GetActiveProgramFrame(f.Id);
        if (f.MobileShiWangChang is not { Stage: MobileShiWangChangStage.Drawing } r || f.NativeDraw is not null || ShiKaijiCompletedDraw(f, r) != outcome)
            throw new InvalidOperationException("Kaiji lost its original once-issued recipient draw.");
        RequireShiWangChang(f);
        var qualified = ShiKaijiQualifies(f, outcome);
        _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { MobileShiWangChang = r with { Stage = MobileShiWangChangStage.DrawChildren, NonBasicGained = r.NonBasicGained || qualified }, PendingMovementContinuation = new(f.OwnerSeat, 0, null) });
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new MobileShiKaijiDrawReturnedEvent(f.Id, r.Index, outcome.RecipientSeat, outcome.ActualDrawIds.Count, outcome.ReplacementGainedIds.Count, qualified, outcome.SequenceBefore, outcome.SequenceAfter));
        ContinueShiKaiji(f.Id);
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, 47400)]
    internal bool ResumeShiKaiji(long id)
    {
        if (_resolutionStackOperations._resolutionStack.LastOrDefault()is not ProgramSkillFrame { InstructionIndex: 1, MobileShiWangChang: { Stage: MobileShiWangChangStage.DrawChildren } } f || f.Id != id || !IsShiKaiji(f.SkillId))
            return false;
        ContinueShiKaiji(id);
        return true;
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, 47400)]
    internal bool ReturnShiKaijiMovement(ProgramSkillFrame f) => f.PendingMovementContinuation is not null && ResumeShiKaiji(f.Id);
    [ProgramAiChoice(SkillProgramEffectOp.SelectMobileShiKaijiTargets, SkillProgramEffectOp.ChooseMobileShiShepan)]
    internal PromptChoice ChooseShiWangChangAi(PendingDecision decision, ProgramSkillFrame f)
    {
        var r = f.MobileShiWangChang!;
        if (r.Stage == MobileShiWangChangStage.Mode)
        {
            var owner = _coreMatchParticipantsPlayersAccess._players[f.OwnerSeat];
            var own = _corePhysicalOwnedCardQueriesOperations.GetHand(owner).Count;
            var actor = _corePhysicalOwnedCardQueriesOperations.GetHand(_coreMatchParticipantsPlayersAccess._players[r.Actor]).Count;
            var harmful = CoreGameEngineMouLuMengRuntime.IsDamageCardKind(r.Kind) ||
                r.Kind is CardKind.Snatch or CardKind.Dismantlement || r.Kind == CardKind.IronChain && !owner.IsChained;
            var top = harmful && FirstShepanZone(f, r.Actor) is { } zone && own == actor - (zone == CardZoneKind.Hand ? 1 : 0);
            return decision.Choices.Single(c => c.Parameters["branch"] == (top ? "top" : "draw"));
        }

        return decision.Choices.FirstOrDefault(c => c.Parameters["branch"] == "pick" && CoreGameEngineProgramOwnedCardDistributionsRuntime.AreProgramDistributionAllies(_coreMatchParticipantsPlayersAccess._players[f.OwnerSeat], _coreMatchParticipantsPlayersAccess._players[c.Targets.Single()])) ?? decision.Choices.Single(c => c.Parameters["branch"] == "done");
    }

    internal IReadOnlyList<ProgramPublicRuleStateSnapshot> MobileShiWangChangPublicStates(CharacterState owner, string skillId)
    {
        if (!IsShiKaiji(skillId) && !IsShiShepan(skillId))
            return[];
        var states = new List<ProgramPublicRuleStateSnapshot>();
        foreach (var instance in _coreNationalSkillsOperations.GetSkillBindingShard(owner).ProgramInstances.Where(i => i.SkillId == skillId))
        {
            if (IsShiKaiji(skillId))
                states.Add(new(instance.SkillInstanceId, "kaiji-maximum", ProgramPublicRuleStateKind.GameActivationProgress, ShiKaijiMaximum(ShiKaijiSelection(skillId))));
            else
            {
                states.Add(new(instance.SkillInstanceId, "shepan-adjust", ProgramPublicRuleStateKind.ActivationLimit, 1, _skillRuntimeStateOperations._skillRuntimeState.GetUsage(owner.Seat, skillId, "shepan-adjust@" + instance.SkillInstanceId, SkillUsageScope.Turn), SkillUsageScope.Turn));
                var suffix = "@" + instance.SkillInstanceId;
                foreach (var usage in _skillRuntimeStateOperations._skillRuntimeState.CreateSnapshot(owner.Seat, skillId, false).Usages)
                    if (usage.Scope == SkillUsageScope.Round && usage.UsageId.StartsWith("shepan-name-", StringComparison.Ordinal) &&
                        usage.UsageId.EndsWith(suffix, StringComparison.Ordinal))
                        states.Add(new(instance.SkillInstanceId, usage.UsageId[..^suffix.Length], ProgramPublicRuleStateKind.ActivationLimit,
                            1, usage.Count, SkillUsageScope.Round));
            }
        }

        return Array.AsReadOnly(states.ToArray());
    }
}
