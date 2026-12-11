using System.Globalization;

namespace CardGame.Core;

[ProgramRuntimeModule,ProgramCapability]
internal sealed partial class ShiTaiShiCiRuntime(IProgramRuntimeFrames frames, IProgramRuntimeEvents events,
    IProgramRuntimePrompts prompts, IProgramOperationDraws draws, IShiTaiShiCiFacts facts,
    IShiTaiShiCiOperations operations, ICardZoneQueries zones, IAppliedResponseRules responseRules,
    INativeProgramDuelUses duels) : IShiTzProgramHost
{
    private const int AwaitingHanzhanDuel = 21;

    private CardUseFrame? LifecycleCardUse(long id) => frames.OfType<CardUseFrame>().SingleOrDefault(frame => frame.Id == id);

    private static CardConversionSource ShiTzSource(ProgramSkillFrame f) =>
        new(f.SkillId, RuntimeSkills.RuntimeRules_Core_ProgramLifecycle.GetProgramBindingId(f), f.OwnerSeat, f.SkillInstanceId);
    private int ShiTzHanzhanHandCap(ProgramSkillFrame f, ShiTaiShiCiPlayer player) => ShiTzFixedX(f) ?? player.MaxHp;
    private ShiTaiShiCiReceipt? ShiTzIssuedSlash(long resolutionId)
    {
        return LifecycleCardUse(resolutionId) is { CardId: 0, PhysicalCardIds.Count: 0, Action: { } action } use &&
            frames.ParentOf(resolutionId) is ProgramSkillFrame { ShiTaiShiCi: { Operation: "zhanlie", Stage: 16, PaidLieCount: > 0, Source: { } source } receipt } owner &&
            ShiTaiShiCiComposition.IsZhanlie(owner.SkillId) && source == ShiTzSource(owner) &&
            receipt.ActualTurn == facts.TurnNumber && use.SourceSeat == owner.OwnerSeat &&
            action.ConversionChain.Contains(source) && ShiTaiShiCiComposition.IsSlashKind(use.CardKind) ? receipt : null;
    }

    public SkillProgramStepOutcome ResolveHanzhan(ProgramSkillFrame frame) => BeginShiTz(frame);
    public SkillProgramStepOutcome ResolveRangeRecord(ProgramSkillFrame frame) => BeginShiTz(frame);
    public SkillProgramStepOutcome ResolveZhanlie(ProgramSkillFrame frame) => BeginShiTz(frame);
    public SkillProgramStepOutcome ResolveRespondGate(ProgramSkillFrame frame) => BeginShiTz(frame);
    public SkillProgramStepOutcome ResolveZhenfeng(ProgramSkillFrame frame) => BeginShiTz(frame);

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeGainQualification, 67600)]
    private bool CanOfferShiTz(ProgramTriggerCandidate candidate, SkillProgramTrigger trigger, ProgramSkillWindowContext context)
    {
        if (!ShiTaiShiCiComposition.IsZhanlie(candidate.SkillId)) return true;
        if (trigger.Id == ShiTaiShiCiComposition.ZhanlieGateTrigger)
            return ShiTzGateAttack(context) is { } attack &&
                ShiTzIssuedSlash(attack.ResolutionId) is { Options: var options, Source: { } issued } &&
                (options & ShiTaiShiCiComposition.OptionRespondCost) != 0 && issued.OwnerSeat == candidate.OwnerSeat &&
                issued.SkillId == candidate.SkillId && issued.SkillInstanceId == candidate.SkillInstanceId;
        if (trigger.Id == ShiTaiShiCiComposition.ZhanlieEndingTrigger)
            return ShiTzLieCount(candidate.OwnerSeat, candidate.SkillId, candidate.SkillInstanceId) > 0 &&
                (candidate.SkillId != ShiTaiShiCiComposition.OverseasZhanlieSkill ||
                    facts.VirtualSlashTargets(new(candidate.SkillId, candidate.BindingId, candidate.OwnerSeat, candidate.SkillInstanceId)).Count > 0);
        return true;
    }

    private ShiTaiShiCiAttack? ShiTzGateAttack(ProgramSkillWindowContext context)
    {
        if (facts.Winner != Winner.None || frames.OfType<ProgramCardTriggerWindowFrame>()
            .SingleOrDefault(item => item.Id == context.ParentFrameId) is not { AttackOwnerFrameId: { } ownerId })
            return null;
        var attack = facts.Attack(ownerId);
        return context is { Window: SkillProgramTriggerWindow.SlashBeforeResponse, CardUse: { } action } &&
            context.TargetSeat == attack.TargetSeat && LifecycleCardUse(attack.ResolutionId)?.Action?.ActionId == action.CardActionId &&
            RuntimeSkills.RuntimeRules_Core_CommonRules.IsSlashCard(attack.EffectiveCardKind ?? CardKind.Slash) && facts.ActiveAttackId == attack.ResolutionId ? attack : null;
    }

    private SkillProgramStepOutcome BeginShiTz(ProgramSkillFrame input)
    {
        var f = frames.ActiveProgram(input.Id);
        if (f.ShiTaiShiCi is not null) throw new InvalidOperationException("Shi Tai Shi Ci restarted a running operation.");
        var r = f.ActivationId == ShiTaiShiCiComposition.HanzhanActivation && f.TriggerId is null && ShiTaiShiCiComposition.IsHanzhan(f.SkillId)
            ? StartShiTzHanzhan(f)
            : f.ActivationId == ShiTaiShiCiComposition.ZhenfengActivation && f.TriggerId is null && ShiTaiShiCiComposition.IsZhenfeng(f.SkillId)
                ? StartShiTzZhenfeng(f)
                : ShiTaiShiCiComposition.IsZhanlie(f.SkillId) && f.TriggerId == ShiTaiShiCiComposition.ZhanlieRangeTrigger ? StartShiTzRange(f)
                : ShiTaiShiCiComposition.IsZhanlie(f.SkillId) && f.TriggerId == ShiTaiShiCiComposition.ZhanlieEndingTrigger ? StartShiTzZhanlie(f)
                : ShiTaiShiCiComposition.IsZhanlie(f.SkillId) && f.TriggerId == ShiTaiShiCiComposition.ZhanlieGateTrigger ? StartShiTzGate(f)
                : throw new InvalidOperationException("Shi Tai Shi Ci instruction has an incompatible owning skill.");
        frames.ReplaceTop(f = f with { ShiTaiShiCi = r });
        if (r.Stage == 30)
        {
            ContinueShiTz(f.Id);
            return SkillProgramStepOutcome.AwaitChild;
        }
        ContinueShiTz(f.Id);
        return r.Operation == "hanzhan" ? SkillProgramStepOutcome.AwaitChild : SkillProgramStepOutcome.AwaitChoice;
    }

    private ShiTaiShiCiReceipt StartShiTzHanzhan(ProgramSkillFrame f)
    {
        if (f.SelectedTargetSeats is not [var counterpart] || !facts.ValidSeat(counterpart) || counterpart == f.OwnerSeat)
            throw new InvalidOperationException("Hanzhan must have one legal counterpart.");
        var r = new ShiTaiShiCiReceipt("hanzhan", facts.TurnNumber, CounterpartSeat: counterpart)
        { Source = ShiTzSource(f), GameplayHash = f.GameplayHash };
        events.AdvanceFact(new ShiTzHanzhanStartedEvent(f.Id, r.Source!, f.GameplayHash, facts.TurnNumber, counterpart));
        return r;
    }

    private ShiTaiShiCiReceipt StartShiTzZhenfeng(ProgramSkillFrame f) =>
        new("zhenfeng", facts.TurnNumber) { Source = ShiTzSource(f), GameplayHash = f.GameplayHash };

    private ShiTaiShiCiReceipt StartShiTzRange(ProgramSkillFrame f) =>
        new("range", facts.TurnNumber) { Source = ShiTzSource(f), GameplayHash = f.GameplayHash };

    private ShiTaiShiCiReceipt StartShiTzZhanlie(ProgramSkillFrame f)
    {
        if (ShiTzLieCount(f) <= 0) throw new InvalidOperationException("Zhanlie ending requires at least one accumulated lie marker.");
        return new("zhanlie", facts.TurnNumber) { Source = ShiTzSource(f), GameplayHash = f.GameplayHash };
    }

    private ShiTaiShiCiReceipt StartShiTzGate(ProgramSkillFrame f)
    {
        var attack = ShiTzGateAttack(f.WindowContext ??
            throw new InvalidOperationException("Zhanlie gate lost its native slash window.")) ??
            throw new InvalidOperationException("Zhanlie gate lost its current battle slash.");
        var target = attack.TargetSeat;
        if (f.SkillId == ShiTaiShiCiComposition.OverseasZhanlieSkill && GatePayments(f, target).Count == 0)
        {
            ProhibitGateResponse(f, attack.ResolutionId, target);
            return new("gate", facts.TurnNumber, Stage: 30, TargetSeat: target)
            { Source = ShiTzSource(f), GameplayHash = f.GameplayHash, AttackResolutionId = attack.ResolutionId };
        }
        if (f.SkillId == ShiTaiShiCiComposition.ZhanlieSkill && facts.Hand(target).Count == 0)
        {
            // No hand card can buy response qualification; the Slash loses its effect on this target.
            events.AdvanceFact(new ShiTzRespondGatePaidEvent(f.Id, attack.ResolutionId, target, false));
            operations.MarkEffectIneffective(attack.ResolutionId, target);
            events.AdvanceFact(new CardEffectSkippedEvent(attack.ResolutionId, attack.CardUserSeat, target,
                attack.EffectiveCardKind ?? CardKind.Slash, CardEffectSkipReason.SkillNullified));
            return new("gate", facts.TurnNumber, Stage: 30, TargetSeat: target)
            { Source = ShiTzSource(f), GameplayHash = f.GameplayHash, AttackResolutionId = attack.ResolutionId };
        }
        return new("gate", facts.TurnNumber, TargetSeat: target)
        { Source = ShiTzSource(f), GameplayHash = f.GameplayHash, AttackResolutionId = attack.ResolutionId };
    }

    private IReadOnlyList<int> ZhanlieTargets(ProgramSkillFrame frame) => frame.SkillId == ShiTaiShiCiComposition.OverseasZhanlieSkill
        ? facts.VirtualSlashTargets(ShiTzSource(frame))
        : facts.Targets(frame.OwnerSeat, SkillProgramTargetKind.OtherLivingSlashable);

    private IReadOnlyList<PromptChoice> GatePayments(ProgramSkillFrame frame, int target) => facts.DiscardChoices(frame.Id,
        target, target, frame.SkillId == ShiTaiShiCiComposition.OverseasZhanlieSkill ? [CardZoneKind.Hand, CardZoneKind.Equipment] : [CardZoneKind.Hand]);

    private void ProhibitGateResponse(ProgramSkillFrame frame, long resolutionId, int target)
    {
        responseRules.IssueResponseRule(resolutionId, new(forbid: true, targetSeat: target, actorSeat: frame.OwnerSeat,
            requiredKinds: [CardKind.Dodge], matchUseKind: true, source: ShiTzSource(frame)));
        events.AdvanceFact(new ShiTzRespondGatePaidEvent(frame.Id, resolutionId, target, false));
    }

    // ---- choice publication -------------------------------------------------

    private IReadOnlyList<PromptChoice> ShiTzChoices(ProgramSkillFrame f)
    {
        var r = f.ShiTaiShiCi!; var choices = new List<PromptChoice>();
        void Add(string branch, string label, int? target = null, IReadOnlyList<int>? cards = null) => choices.Add(new(
            new($"shi-tai-shi-ci.{f.Id}.{r.Stage}.{branch}.{target ?? -1}"), label, cards ?? [],
            target is { } seat ? [seat] : [], new Dictionary<string, string>
            {
                ["program-action"] = ShiTaiShiCiComposition.ZhanlieProgramAction,
                ["frame-id"] = f.Id.ToString(CultureInfo.InvariantCulture), ["branch"] = branch,
            }));
        if (r.Operation == "zhenfeng" && f.SkillId == ShiTaiShiCiComposition.OverseasZhenfengSkill)
            AddOverseasZhenfengChoices(f, (branch, label) => Add(branch, label));
        else if (r.Operation == "zhenfeng" && r.Stage == 0)
        {
            var owner = facts.Player(f.OwnerSeat);
            Add("recover", "回复2点体力");
            Add("fix-hp", $"将“酣战”和“战烈”的X固定为当前体力值（{owner.Hp}）");
            Add("fix-lost", $"将“酣战”和“战烈”的X固定为已损失体力值（{owner.MaxHp - owner.Hp}）");
            Add("fix-alive", $"将“酣战”和“战烈”的X固定为存活角色数（{facts.LivingCount}）");
        }
        else if (r.Operation == "zhanlie" && r.Stage == 3)
        {
            var selected = r.TargetSeats!;
            var maximum = (r.Options & ShiTaiShiCiComposition.OptionExtraTarget) != 0 ? 2 : 1;
            var legal = ZhanlieTargets(f);
            foreach (var seat in legal)
            {
                var picked = selected.Contains(seat);
                if (picked || selected.Count < maximum)
                    Add(picked ? "unpick" : "pick", (picked ? "取消选择 " : "选择 ") + facts.Player(seat).Name, seat);
            }
            if (selected.Count > 0 && selected.Count <= maximum && selected.All(legal.Contains))
                Add("slash", $"视为使用无次数限制的【杀】（已选 {selected.Count}/{maximum} 名目标）");
        }
        else if (r.Operation == "gate" && r.Stage == 0)
        {
            foreach (var choice in GatePayments(f, r.TargetSeat))
                choices.Add(choice with { Parameters = new Dictionary<string, string>(choice.Parameters)
                    { ["program-action"] = ShiTaiShiCiComposition.ZhanlieProgramAction, ["branch"] = "gate-pay" } });
            if (f.SkillId == ShiTaiShiCiComposition.OverseasZhanlieSkill)
                Add("gate-pass", "不弃牌，不能响应此【杀】");
        }
        return Array.AsReadOnly(choices.ToArray());
    }

    private IReadOnlyList<PromptChoice> ShiTzOptionChoices(ProgramSkillFrame f)
    {
        var r = f.ShiTaiShiCi!;
        var y = ShiTaiShiCiComposition.ZhanlieOptionLimit(f.SkillId, ShiTzLieCount(f));
        var chosen = ShiTzCountBits(r.Options);
        var choices = new List<PromptChoice>();
        void Add(string option, string label) => choices.Add(new(
            new($"shi-tai-shi-ci.{f.Id}.0.{option}"), label, [], [], new Dictionary<string, string>
            {
                ["program-action"] = ShiTaiShiCiComposition.ZhanlieProgramAction,
                ["frame-id"] = f.Id.ToString(CultureInfo.InvariantCulture),
                ["branch"] = "option", ["option"] = option,
            }));
        Add("extra-target", "此杀目标数+1");
        Add("extra-damage", "此杀基础伤害+1");
        Add("respond-cost", f.SkillId == ShiTaiShiCiComposition.OverseasZhanlieSkill
            ? "此杀需目标角色额外弃置一张牌才能响应" : "此杀需目标角色额外弃置一张手牌才能响应");
        Add("reward-draw", ShiTaiShiCiComposition.ZhanlieRewardCards(f.SkillId) == 3 ? "此杀结算后你摸三张牌" : "此杀结算后你摸两张牌");
        var result = choices.Where(choice => (r.Options & ShiTzOptionFlag(choice.Parameters["option"])) == 0 && chosen < y).ToList();
        if (chosen > 0 || y == 0 || f.SkillId == ShiTaiShiCiComposition.OverseasZhanlieSkill)
            result.Add(new(new($"shi-tai-shi-ci.{f.Id}.0.done"),
                y == 0 ? "移去全部“烈”，视为使用一张无次数限制的【杀】" : $"确认（已选 {chosen}/{y} 项）", [], [],
                new Dictionary<string, string>
                { ["program-action"] = ShiTaiShiCiComposition.ZhanlieProgramAction, ["frame-id"] = f.Id.ToString(CultureInfo.InvariantCulture), ["branch"] = "done" }));
        return Array.AsReadOnly(result.ToArray());
    }

    private static int ShiTzOptionFlag(string option) => option switch
    {
        "extra-target" => ShiTaiShiCiComposition.OptionExtraTarget,
        "extra-damage" => ShiTaiShiCiComposition.OptionExtraDamage,
        "respond-cost" => ShiTaiShiCiComposition.OptionRespondCost,
        _ => ShiTaiShiCiComposition.OptionRewardDraw,
    };

    private static int ShiTzCountBits(int value)
    {
        var count = 0;
        while (value != 0) { count += value & 1; value >>= 1; }
        return count;
    }

    private void PublishShiTz(ProgramSkillFrame f)
    {
        var r = f.ShiTaiShiCi!;
        var choices = r.Operation == "zhanlie" && r.Stage == 0 ? ShiTzOptionChoices(f) : ShiTzChoices(f);
        if (choices.Count == 0 || facts.Winner != Winner.None ||
            r.Operation != "gate" && !facts.Player(f.OwnerSeat).IsAlive ||
            r.Operation == "gate" && !facts.Player(r.TargetSeat).IsAlive)
        { FinishShiTzOperation(f); return; }
        var skill = facts.Skill(f.SkillId);
        frames.ReplaceTop(f with { Step = ResolutionFrameStep.AwaitingResponse });
        var chooser = r.Operation == "gate" ? r.TargetSeat : f.OwnerSeat;
        prompts.Set(new(DecisionKind.ProgramTrigger, chooser,
            r.Operation switch
            {
                "zhenfeng" => "振锋：选择一项。",
                "zhanlie" => r.Stage == 0 ? $"战烈：至多选择 {ShiTaiShiCiComposition.ZhanlieOptionLimit(f.SkillId, ShiTzLieCount(f))} 项（当前 {ShiTzLieCount(f)} 枚“烈”）。" : "战烈：选择此杀的目标。",
                _ => f.SkillId == ShiTaiShiCiComposition.OverseasZhanlieSkill ? "战烈：弃置一张牌以获得响应此杀的资格。" : "战烈：弃置一张手牌以获得响应此杀的资格。",
            },
            choices.SelectMany(choice => choice.Cards).Distinct().ToArray(),
            choices.SelectMany(choice => choice.Targets).Distinct().ToArray(), f.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, TargetSeat = chooser, Choices = choices,
            SkillPrompt = new(f.SkillId, skill.Name, skill.Name, skill.Description)
        }, facts.Player(chooser).IsHuman);
        operations.PublishState();
    }

    [ProgramAnswer(ShiTaiShiCiComposition.ZhanlieProgramAction)]
    private void AnswerShiTz(PromptChoice selected)
    {
        if (frames.Top is not ProgramSkillFrame { ShiTaiShiCi: { } r } f ||
            prompts.Current?.PlayerSeat != (r.Operation == "gate" ? r.TargetSeat : f.OwnerSeat) ||
            !(r.Operation == "zhanlie" && r.Stage == 0 ? ShiTzOptionChoices(f) : ShiTzChoices(f))
                .Any(choice => RuntimeSkills.RuntimeRules_Core_AssistedPhysicalCards.AssistedChoicesEqual([choice], [selected])))
            throw new InvalidOperationException("Shi Tai Shi Ci choice lost its current frame, chooser or legal branch.");
        prompts.Clear();
        frames.ReplaceTop(f = f with { Step = ResolutionFrameStep.ResolvingEffect });
        var branch = selected.Parameters["branch"];
        if (r.Operation == "zhenfeng" && f.SkillId == ShiTaiShiCiComposition.OverseasZhenfengSkill && branch != "recover")
        {
            AnswerOverseasZhenfengFix(f, r, branch);
            return;
        }
        switch (r.Operation, branch)
        {
            case ("zhenfeng", "recover"):
                frames.ReplaceTop(f = f with { ShiTaiShiCi = r with { Stage = 9 } });
                ContinueShiTz(f.Id);
                return;
            case ("zhenfeng", _):
            {
                var kind = branch switch { "fix-hp" => "hp", "fix-lost" => "lost", _ => "alive" };
                var value = kind switch
                {
                    "hp" => facts.Player(f.OwnerSeat).Hp,
                    "lost" => facts.Player(f.OwnerSeat).MaxHp - facts.Player(f.OwnerSeat).Hp,
                    _ => facts.LivingCount,
                };
                foreach (var instance in facts.ProgramInstances(f.OwnerSeat).Where(instance =>
                    ShiTaiShiCiComposition.IsHanzhan(instance.SkillId) || ShiTaiShiCiComposition.IsZhanlie(instance.SkillId)))
                    SetShiTzFixedX(f.OwnerSeat, instance, value);
                events.AdvanceFact(new ShiTzZhenfengFixedEvent(f.Id, r.Source!, f.GameplayHash, facts.TurnNumber, kind, value));
                FinishShiTzOperation(frames.ActiveProgram(f.Id));
                return;
            }
            case ("zhanlie", "option"):
                frames.ReplaceTop(f = f with { ShiTaiShiCi = r with { Options = r.Options | ShiTzOptionFlag(selected.Parameters["option"]) } });
                PublishShiTz(frames.ActiveProgram(f.Id));
                return;
            case ("zhanlie", "done") when r.Stage == 0:
                frames.ReplaceTop(f = f with { ShiTaiShiCi = r with { Stage = 3, TargetSeats = Array.Empty<int>() } });
                PublishShiTz(frames.ActiveProgram(f.Id));
                return;
            case ("zhanlie", "pick") when r.Stage == 3:
                frames.ReplaceTop(f = f with { ShiTaiShiCi = r with { TargetSeats = r.TargetSeats!.Append(selected.Targets.Single()).ToArray() } });
                PublishShiTz(frames.ActiveProgram(f.Id));
                return;
            case ("zhanlie", "unpick") when r.Stage == 3:
                frames.ReplaceTop(f = f with { ShiTaiShiCi = r with { TargetSeats = r.TargetSeats!.Where(s => s != selected.Targets.Single()).ToArray() } });
                PublishShiTz(frames.ActiveProgram(f.Id));
                return;
            case ("zhanlie", "slash") when r.Stage == 3:
            {
                var targets = r.TargetSeats ?? throw new InvalidOperationException("Zhanlie slash lost its chosen targets.");
                var marks = ShiTzLieCount(f);
                if (marks <= 0 || ShiTzCountBits(r.Options) > ShiTaiShiCiComposition.ZhanlieOptionLimit(f.SkillId, marks))
                    throw new InvalidOperationException("Zhanlie no longer has enough markers to pay for its chosen Slash.");
                _lieMarks.Remove(ShiTzKey(f));
                frames.ReplaceTop(f = f with { ShiTaiShiCi = r with { Stage = 6, SlashCursor = 0, PaidLieCount = marks } });
                events.AdvanceFact(new ShiTzSlashIssuedEvent(f.Id, r.Source!, f.GameplayHash, facts.TurnNumber,
                    targets.ToArray(), r.Options));
                ContinueShiTz(f.Id);
                return;
            }
            case ("gate", "gate-pass"):
                ProhibitGateResponse(f, r.AttackResolutionId, r.TargetSeat);
                FinishShiTzOperation(frames.ActiveProgram(f.Id));
                return;
            case ("gate", "gate-pay"):
                events.AdvanceFact(new ShiTzRespondGatePaidEvent(f.Id, r.AttackResolutionId, r.TargetSeat, true));
                frames.ReplaceTop(f = f with { ShiTaiShiCi = r with { Stage = 18, Before = facts.MovementSequence },
                    PendingMovementContinuation = new(r.TargetSeat, 0, null) });
                operations.LogicalDiscard(f, r.TargetSeat, [selected.Cards.Single()], new(ShiTaiShiCiComposition.HanzhanGateMoveReason));
                return;
            default:
                throw new InvalidOperationException("Unknown Shi Tai Shi Ci choice branch.");
        }
    }

    // ---- continuations ------------------------------------------------------

    private void ContinueShiTz(long id)
    {
        if (prompts.Current is not null || frames.Top is not ProgramSkillFrame { ShiTaiShiCi: { } r } f || f.Id != id) return;
        if (r.Stage is 6 or 8 or 12 or 14 or 18)
        {
            if (DrainShiTz(f)) return;
            f = frames.ActiveProgram(id);
            frames.ReplaceTop(f = f with { PendingMovementContinuation = null, ShiTaiShiCi = f.ShiTaiShiCi! with { Draw = null } });
            r = f.ShiTaiShiCi!;
        }
        switch (r.Operation, r.Stage)
        {
            case ("hanzhan", 0) or ("hanzhan", 6) or ("hanzhan", 8):
                ContinueShiTzHanzhanRally(frames.ActiveProgram(id));
                return;
            case ("hanzhan", AwaitingHanzhanDuel):
                if (duels.TakeResult(f) is null)
                    throw new InvalidOperationException("Hanzhan needs the completed native Duel result.");
                FinishShiTzOperation(frames.ActiveProgram(id));
                return;
            case ("range", 0):
            {
                RecordZhanlieTurnRange(f);
                FinishShiTzOperation(frames.ActiveProgram(id));
                return;
            }
            case ("zhenfeng", 0 or ChooseHanzhanValue or ChooseZhanlieValue) or ("zhanlie", 0) or ("zhanlie", 3) or ("gate", 0):
                PublishShiTz(frames.ActiveProgram(id));
                return;
            case ("zhanlie", 6):
                ContinueShiTzZhanlieSlashes(frames.ActiveProgram(id));
                return;
            case ("zhanlie", 16):
                if (f.SkillId == ShiTaiShiCiComposition.OverseasZhanlieSkill)
                {
                    FinishShiTzCompletedSlash(f);
                    return;
                }
                ContinueShiTzZhanlieSlashes(frames.ActiveProgram(id) with
                { ShiTaiShiCi = f.ShiTaiShiCi! with { SlashCursor = f.ShiTaiShiCi.SlashCursor + 1, Stage = 6 } });
                return;
            case ("zhanlie", 12) or ("zhanlie", 14):
                ContinueShiTzZhanlieReward(frames.ActiveProgram(id));
                return;
            case ("gate", 18) or ("gate", 30):
                FinishShiTzOperation(frames.ActiveProgram(id));
                return;
            case ("zhenfeng", 9):
                ContinueShiTzZhenfengRecovery(frames.ActiveProgram(id));
                return;
            case ("zhenfeng", 12):
                FinishShiTzOperation(frames.ActiveProgram(id));
                return;
            default:
                throw new InvalidOperationException("Shi Tai Shi Ci has an unknown continuation stage.");
        }
    }

    private void ContinueShiTzHanzhanRally(ProgramSkillFrame f)
    {
        var r = f.ShiTaiShiCi!;
        var participants = new[] { f.OwnerSeat, r.CounterpartSeat };
        for (var cursor = r.DrawCursor; cursor < participants.Length; cursor++)
        {
            var seat = participants[cursor];
            if (!facts.Player(seat).IsAlive) continue;
            var missing = ShiTzHanzhanHandCap(f, facts.Player(seat)) - facts.Hand(seat).Count;
            if (missing <= 0) continue;
            frames.ReplaceTop(f = f with { ShiTaiShiCi = r with { DrawCursor = cursor, Stage = 6 } });
            draws.BeginOperationProgramDraw(f, seat, Math.Min(3, missing), new(ShiTaiShiCiComposition.HanzhanRallyDrawReason));
            return;
        }
        if (facts.Winner == Winner.None && facts.Player(f.OwnerSeat).IsAlive &&
            facts.Player(r.CounterpartSeat).IsAlive && duels.CanIssue(f.OwnerSeat, f.SelectedTargetSeats))
        {
            frames.ReplaceTop(f = f with { ShiTaiShiCi = r with { Stage = AwaitingHanzhanDuel, DrawCursor = participants.Length } });
            duels.Begin(f, ShiTzSource(f), f.SelectedTargetSeats);
            return;
        }
        FinishShiTzOperation(frames.ActiveProgram(f.Id));
    }

    private void ContinueShiTzZhanlieSlashes(ProgramSkillFrame f)
    {
        var r = f.ShiTaiShiCi!;
        var targets = r.TargetSeats!;
        if (f.SkillId == ShiTaiShiCiComposition.OverseasZhanlieSkill)
        {
            frames.ReplaceTop(f = f with { SelectedTargetSeats = targets, ShiTaiShiCi = r with { Stage = 16 } });
            if (operations.BeginVirtualSlash(f, targets) == SkillProgramStepOutcome.Continue)
                FinishShiTzOperation(frames.ActiveProgram(f.Id));
            return;
        }
        while (r.SlashCursor < targets.Count && !facts.Player(targets[r.SlashCursor]).IsAlive) r = r with { SlashCursor = r.SlashCursor + 1 };
        if (r.SlashCursor >= targets.Count)
        {
            FinishShiTzCompletedSlash(f);
            return;
        }
        var targetSeat = targets[r.SlashCursor];
        frames.ReplaceTop(f = f with { SelectedTargetSeats = Array.AsReadOnly(new[] { targetSeat }),
            ShiTaiShiCi = r with { Stage = 16 } });
        if (operations.BeginVirtualCardUse(frames.ActiveProgram(f.Id), targetSeat, CardKind.Slash, false) == SkillProgramStepOutcome.AwaitChild) return;
        ContinueShiTz(f.Id);
    }

    private void FinishShiTzCompletedSlash(ProgramSkillFrame f)
    {
        var receipt = f.ShiTaiShiCi!;
        if ((receipt.Options & ShiTaiShiCiComposition.OptionRewardDraw) != 0 && facts.Player(f.OwnerSeat).IsAlive)
        {
            frames.ReplaceTop(f with { ShiTaiShiCi = receipt with { Stage = 12 } });
            ContinueShiTz(f.Id);
            return;
        }
        FinishShiTzOperation(frames.ActiveProgram(f.Id));
    }

    private void ContinueShiTzZhanlieReward(ProgramSkillFrame f)
    {
        // The settlement draw is an ordinary completed draw; it needs no producer return.
        operations.DrawCards(f.Id, f.OwnerSeat, ShiTaiShiCiComposition.ZhanlieRewardCards(f.SkillId),
            new(ShiTaiShiCiComposition.ZhanlieRewardDrawReason));
        FinishShiTzOperation(frames.ActiveProgram(f.Id));
    }

    private void ContinueShiTzZhenfengRecovery(ProgramSkillFrame f)
    {
        var r = f.ShiTaiShiCi!;
        if (!facts.Player(f.OwnerSeat).IsAlive || facts.Player(f.OwnerSeat).Hp >= facts.Player(f.OwnerSeat).MaxHp)
        { FinishShiTzOperation(frames.ActiveProgram(f.Id)); return; }
        // Recovery is issued once before its replacement/HP-change children.
        // BeginRecovery alone only creates a primitive frame; the shared host
        // applies the real clamped recovery and retains any queued invoice.
        frames.ReplaceTop(f = f with { ShiTaiShiCi = r with { Stage = 12 },
            PendingMovementContinuation = new(f.OwnerSeat, 0, null) });
        operations.Recover(f.Id, f.OwnerSeat, f.OwnerSeat, 2);
        ContinueShiTz(f.Id);
    }

    private bool DrainShiTz(ProgramSkillFrame f) => operations.DrainChildWindows(f.Id);

    private void FinishShiTzOperation(ProgramSkillFrame f)
    {
        if (f.ShiTaiShiCi!.Operation is "zhanlie" or "zhenfeng")
        { operations.Finish(f, true); return; }
        frames.ReplaceTop(frames.ActiveProgram(f.Id) with { ShiTaiShiCi = null });
        frames.AdvanceProgram(f.Id);
    }

    [ProgramNativeDrawReturn(SkillProgramEffectOp.ResolveShiTzHanzhan)]
    private void ReturnShiTzHanzhanDraw(ProgramSkillFrame f, NativeDrawOutcome outcome)
    {
        if (f.ShiTaiShiCi is not { Operation: "hanzhan", Stage: 6, Draw: null } r ||
            r.DrawCursor is not (0 or 1) || outcome.RecipientSeat != (r.DrawCursor == 0 ? f.OwnerSeat : r.CounterpartSeat) ||
            outcome.RequestedCount is not (> 0 and <= 3))
            throw new InvalidOperationException("Hanzhan lost its original once-issued rally draw.");
        events.AdvanceFact(new ShiTzHanzhanRallyDrawnEvent(f.Id, outcome.RecipientSeat, outcome.RequestedCount,
            outcome.ActualDrawIds.Count + outcome.ReplacementGainedIds.Count));
        frames.ReplaceTop(f = f with { ShiTaiShiCi = r with { DrawCursor = r.DrawCursor + 1, Draw = outcome,
            Before = outcome.SequenceBefore, Stage = 8 }, PendingMovementContinuation = new(outcome.RecipientSeat, 0, null) });
        ContinueShiTz(f.Id);
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, 67600)]
    private bool ResumeShiTz(long id)
    {
        if (frames.Top is not ProgramSkillFrame { ShiTaiShiCi: not null } f || f.Id != id) return false;
        ContinueShiTz(id);
        return true;
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, 67600)]
    private bool ReturnShiTzMovement(ProgramSkillFrame f) => f.ShiTaiShiCi is not null && ResumeShiTz(f.Id);

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, 67600)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, 67600)]
    private bool ContinuePaidShiTz(ProgramSkillFrame f) => f.ShiTaiShiCi is { Stage: > 0 };

    internal int ZhanlieDamageBonus(long? programFrameId)
    {
        if (programFrameId is not { } frameId || frames.Find(frameId) is not ProgramSkillFrame { ShiTaiShiCi: { Operation: "zhanlie" } r })
            return 0;
        return (r.Options & ShiTaiShiCiComposition.OptionExtraDamage) != 0 ? 1 : 0;
    }

    [ProgramAiChoice(SkillProgramEffectOp.ResolveShiTzZhanlie, SkillProgramEffectOp.ResolveShiTzZhenfeng,
        SkillProgramEffectOp.ResolveShiTzRespondGate)]
    private PromptChoice ChooseShiTzAi(PendingDecision decision, ProgramSkillFrame f)
    {
        var r = f.ShiTaiShiCi!;
        if (r.Operation == "zhenfeng")
        {
            var owner = facts.Player(f.OwnerSeat);
            return decision.Choices.FirstOrDefault(choice => choice.Parameters["branch"] == "recover" && owner.Hp < owner.MaxHp) ??
                decision.Choices.FirstOrDefault(choice => choice.Parameters["branch"] == "modify") ??
                decision.Choices.FirstOrDefault(choice => choice.Parameters["branch"].StartsWith("fix")) ?? decision.Choices[0];
        }
        if (r.Operation == "zhanlie")
        {
            if (r.Stage == 0)
            {
                return decision.Choices.FirstOrDefault(choice => choice.Parameters["branch"] == "option" &&
                    (ShiTzOptionFlag(choice.Parameters["option"]) & (ShiTaiShiCiComposition.OptionExtraDamage |
                        ShiTaiShiCiComposition.OptionRewardDraw)) != 0) ??
                    decision.Choices.Single(choice => choice.Parameters["branch"] == "done");
            }
            var maximum = (r.Options & ShiTaiShiCiComposition.OptionExtraTarget) != 0 ? 2 : 1;
            var pick = decision.Choices.FirstOrDefault(choice => choice.Parameters["branch"] == "pick" &&
                !facts.Allies(f.OwnerSeat, choice.Targets.Single()));
            if ((r.TargetSeats?.Count ?? 0) < maximum && pick is not null)
                return pick;
            return decision.Choices.FirstOrDefault(choice => choice.Parameters["branch"] == "slash") ??
                decision.Choices.First(choice => choice.Parameters["branch"] == "pick");
        }
        return decision.Choices.Where(choice => choice.Cards.Count == 1)
            .OrderBy(choice =>
            {
                var id = choice.Cards[0];
                return facts.KeepValue(r.TargetSeat, zones.CardsAt(zones.GetLocation(id)).Single(card => card.Id == id));
            })
            .ThenBy(choice => choice.Cards[0]).FirstOrDefault() ?? decision.Choices.Single(choice => choice.Parameters["branch"] == "gate-pass");
    }
}
