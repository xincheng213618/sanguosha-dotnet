using System.Text.Json.Serialization;
using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal interface IOlJiePingkou
{
    SkillProgramStepOutcome Begin(ProgramSkillFrame frame);
}

internal sealed class ResolveOlJiePingkouDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveOlJiePingkou;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
    public override ProgramOperationAiPolicy AiPolicy =>
        new(ProgramOperationAiSemantic.SelectTarget, static (_, context) => context.PublicControlValue(3));

    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);

    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.TurnEnding)];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IOlJiePingkou>().Begin(frame);

    [ProgramCatalogValidation(922400)]
    private static void Validate(string path, SkillProgram program)
    {
        const SkillProgramEffectOp operation = SkillProgramEffectOp.ResolveOlJiePingkou;
        if (!program.Triggers.SelectMany(trigger => trigger.Effects)
            .Concat(program.Activations.SelectMany(activation => activation.Effects))
            .Any(effect => effect.Op == operation))
            return;
        if (program.Id != OlJiePingkouRuntime.Skill || program.Activations.Count != 0 ||
            program.Triggers is not [{ Window: SkillProgramTriggerWindow.TurnEnding,
                Subject: SkillProgramTriggerSubject.Owner, TurnOwnerScope: SkillProgramTurnOwnerScope.Own,
                Optional: true, Effects: [{ Op: operation }] }])
            throw new InvalidOperationException(path + ": OL Pingkou requires its single optional owner Ending trigger.");
    }
}

public enum OlJiePingkouStage { Targets, Damage, Reward, Drawing, RepeatPhase }

public sealed record OlJiePingkouReceipt(int Maximum, OlJiePingkouStage Stage, int NextTarget = 0,
    ActualDiscardRecoveryPhaseKind? RepeatPhase = null)
{
    private readonly IReadOnlyList<int> _targets = Array.AsReadOnly(Array.Empty<int>());
    public IReadOnlyList<int> Targets { get => _targets; init => _targets = Array.AsReadOnly(value.ToArray()); }
}

public sealed partial record ProgramSkillFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public OlJiePingkouReceipt? OlJiePingkou { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class OlJiePingkouRuntime(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IProgramTurnQueries turn, IActualPhaseHistoryQueries phaseHistory,
    IMatchParticipantStateAccess participants, CoreGameEngineTableOrderEntries order,
    CoreGameEngineSkillProgramsEntries damage, IKernelCreateProgramSkillHostOperations programHost,
    IProgramOperationDraws draws, IProgramEndingPhaseReplay repeat,
    EngineStates.Contracts.ICoreMatchOutcomeWinnerAccess outcome) : IOlJiePingkou
{
    internal const string Skill = "card:ol-jie-pingkou";
    private const string Action = "ol-jie-pingkou";
    private const SkillProgramEffectOp Operation = SkillProgramEffectOp.ResolveOlJiePingkou;
    private const string RewardDrawReason = "skill-program.card:ol-jie-pingkou.draw";
    private static IReadOnlyList<ActualDiscardRecoveryPhaseKind> RepeatedPhases =>
        [ActualDiscardRecoveryPhaseKind.Judgment, ActualDiscardRecoveryPhaseKind.Draw,
         ActualDiscardRecoveryPhaseKind.Play, ActualDiscardRecoveryPhaseKind.Discard];

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeGainQualification, 922400, Operation)]
    private bool HasTarget(ProgramTriggerLegalityContext context) =>
        participants.Players.Any(player => player.IsAlive && player.Seat != context.OwnerSeat);

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (!OwnsEndingBoundary(frame) || frame.OlJiePingkou is not null || frame.InstructionIndex != 1)
            throw new InvalidOperationException("Pingkou requires the active instruction on its original Ending boundary.");
        var maximum = CountSkipped(frame, null);
        if (maximum == 0 || !participants.Players.Any(player => player.IsAlive && player.Seat != frame.OwnerSeat))
            return SkillProgramStepOutcome.Continue;
        frames.ReplaceTop(frame = frame with { OlJiePingkou = new(maximum, OlJiePingkouStage.Targets) });
        Publish(frame);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    private int CountSkipped(ProgramSkillFrame frame, ActualDiscardRecoveryPhaseKind? phase) =>
        phaseHistory.CountPhases(turn.TurnNumber, turn.TurnOwnerSeat, frame.OwnerSeat,
            phase, ActualPhaseHistoryOutcome.Skipped, long.MaxValue);

    private bool OwnsEndingBoundary(ProgramSkillFrame frame) =>
        frame.SkillId == Skill && frame.OwnerSeat == turn.CurrentSeat && frame.OwnerSeat == turn.TurnOwnerSeat &&
        frame.WindowContext is { Window: SkillProgramTriggerWindow.TurnEnding } context &&
        frames.ParentOf(frame.Id) is TurnEndingBoundaryFrame parent &&
        parent.Id == context.ParentFrameId && parent.OwnerSeat == frame.OwnerSeat && parent.TurnNumber == turn.TurnNumber &&
        (uint)parent.ItemIndex < (uint)parent.Items.Count &&
        parent.Items[parent.ItemIndex].Candidate is { } candidate &&
        candidate.SkillId == frame.SkillId && candidate.BindingId == frame.TriggerId &&
        candidate.SkillInstanceId == frame.SkillInstanceId && candidate.GameplayHash == frame.GameplayHash;

    private IReadOnlyList<PromptChoice> Choices(ProgramSkillFrame frame)
    {
        var receipt = frame.OlJiePingkou!;
        var choices = new List<PromptChoice>();
        void Add(string branch, string label, int? target = null, ActualDiscardRecoveryPhaseKind? phase = null)
        {
            var parameters = new Dictionary<string, string> { ["program-action"] = Action, ["branch"] = branch };
            if (phase is { } selected) parameters.Add("phase", selected.ToString());
            choices.Add(new(new($"{Action}.{frame.Id}.{branch}.{target?.ToString() ?? phase?.ToString()}"),
                label, [], target is { } seat ? [seat] : [], parameters));
        }

        if (receipt.Stage == OlJiePingkouStage.Targets)
        {
            if (receipt.Targets.Count < receipt.Maximum)
                foreach (var other in participants.Players.Where(player => player.IsAlive &&
                             player.Seat != frame.OwnerSeat && !receipt.Targets.Contains(player.Seat)))
                    Add("target", $"选择 {other.Name}", target: other.Seat);
            if (receipt.Targets.Count > 0) Add("finish", "确认并依次造成伤害");
            else Add("decline", "取消发动");
        }
        else if (receipt.Stage == OlJiePingkouStage.Reward)
        {
            foreach (var phase in RepeatedPhases.Where(kind => CountSkipped(frame, kind) > 0))
                Add("repeat", $"摸两张牌并补做{PhaseName(phase)}阶段", phase: phase);
            Add("decline", "结束平寇");
        }
        return choices.AsReadOnly();
    }

    private static string PhaseName(ActualDiscardRecoveryPhaseKind phase) => phase switch
    {
        ActualDiscardRecoveryPhaseKind.Judgment => "判定",
        ActualDiscardRecoveryPhaseKind.Draw => "摸牌",
        ActualDiscardRecoveryPhaseKind.Play => "出牌",
        ActualDiscardRecoveryPhaseKind.Discard => "弃牌",
        _ => throw new ArgumentOutOfRangeException(nameof(phase))
    };

    private void Publish(ProgramSkillFrame frame)
    {
        var receipt = frame.OlJiePingkou!;
        var choices = Choices(frame);
        var skill = content.Skill(frame.SkillId);
        var label = receipt.Stage == OlJiePingkouStage.Targets
            ? $"选择至多{receipt.Maximum}名其他角色（已选{receipt.Targets.Count}名）"
            : "可以摸两张牌并补做一个跳过的阶段";
        frames.ReplaceTop(frame with { Step = ResolutionFrameStep.AwaitingResponse });
        prompts.Set(new PendingDecision(DecisionKind.ProgramTrigger, frame.OwnerSeat, label, [],
            choices.SelectMany(choice => choice.Targets).ToArray(), frame.OwnerSeat)
        {
            IsPrivate = true,
            PromptId = prompts.NextId(),
            Choices = choices,
            SkillPrompt = new(frame.SkillId, skill.Name, skill.Name, skill.Description)
        }, participants.At(frame.OwnerSeat).IsHuman);
    }

    [ProgramAnswer(Action)]
    private void Answer(PromptChoice choice)
    {
        if (frames.Top is not ProgramSkillFrame { OlJiePingkou: { } receipt } frame ||
            prompts.Current is not { Kind: DecisionKind.ProgramTrigger } prompt || prompt.PlayerSeat != frame.OwnerSeat ||
            !OwnsEndingBoundary(frame) || !participants.At(frame.OwnerSeat).IsAlive ||
            !CoreGameEngineAssistedPhysicalCardsRuntime.AssistedChoicesEqual([choice],
                Choices(frame).Where(current => current.Id == choice.Id).ToArray()))
            throw new InvalidOperationException("Pingkou requires its current owned selection on the original Ending boundary.");

        prompts.Clear();
        frames.ReplaceTop(frame = frame with { Step = ResolutionFrameStep.ResolvingEffect });
        switch (choice.Parameters["branch"])
        {
            case "target":
                frames.ReplaceTop(frame = frame with { OlJiePingkou = receipt with { Targets = [..receipt.Targets, choice.Targets.Single()] } });
                Publish(frame);
                break;
            case "finish":
                frames.ReplaceTop(frame with
                {
                    OlJiePingkou = receipt with { Stage = OlJiePingkouStage.Damage,
                        Targets = receipt.Targets.OrderBy(seat => order.RelativeTableOrder(frame.OwnerSeat, seat)).ToArray() }
                });
                Resume(frame.Id);
                break;
            case "repeat":
                var phase = Enum.Parse<ActualDiscardRecoveryPhaseKind>(choice.Parameters["phase"]);
                frames.ReplaceTop(frame = frame with
                {
                    OlJiePingkou = receipt with { Stage = OlJiePingkouStage.Drawing, RepeatPhase = phase }
                });
                draws.BeginOperationProgramDraw(frame, frame.OwnerSeat, 2, new(RewardDrawReason));
                break;
            case "decline":
                Finish(frame);
                break;
        }
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, 922400)]
    private bool Resume(long id)
    {
        if (frames.Top is not ProgramSkillFrame { OlJiePingkou: { } receipt } frame || frame.Id != id)
            return false;
        if (!OwnsEndingBoundary(frame))
            throw new InvalidOperationException("Pingkou lost its original Ending boundary.");
        if (frame.AttackAttempt is not null || frame.NativeDraw is not null ||
            programHost.CreateProgramSkillHost().TryStartPostInstructionWindow(id))
            return true;
        if (outcome._winner != Winner.None)
        {
            Finish(frame);
            return true;
        }

        switch (receipt.Stage)
        {
            case OlJiePingkouStage.Targets:
            case OlJiePingkouStage.Reward:
                if (!participants.At(frame.OwnerSeat).IsAlive) Finish(frame);
                else if (prompts.Current is null) Publish(frame);
                break;
            case OlJiePingkouStage.Damage:
                IssueNextDamage(frame, receipt);
                break;
            case OlJiePingkouStage.RepeatPhase:
                if (!participants.At(frame.OwnerSeat).IsAlive)
                {
                    Finish(frame);
                    break;
                }
                frames.ReplaceTop(frame = frame with { OlJiePingkou = null });
                if (!repeat.Start(frame, receipt.RepeatPhase!.Value))
                    throw new InvalidOperationException("Pingkou could not enter its accepted previously skipped phase.");
                break;
            default:
                throw new InvalidOperationException("Pingkou resumed a draw without its native return.");
        }
        return true;
    }

    private void IssueNextDamage(ProgramSkillFrame frame, OlJiePingkouReceipt receipt)
    {
        for (var index = receipt.NextTarget; index < receipt.Targets.Count; index++)
        {
            var target = receipt.Targets[index];
            if (!participants.At(target).IsAlive) continue;
            frames.ReplaceTop(frame = frame with { OlJiePingkou = receipt with { NextTarget = index + 1 } });
            damage.BeginProgramSkillDamage(frame, target, 1);
            return;
        }

        if (!participants.At(frame.OwnerSeat).IsAlive || !RepeatedPhases.Any(phase => CountSkipped(frame, phase) > 0))
            Finish(frame);
        else
        {
            frames.ReplaceTop(frame = frame with { OlJiePingkou = receipt with { Stage = OlJiePingkouStage.Reward } });
            Publish(frame);
        }
    }

    [ProgramNativeDrawReturn(Operation)]
    private void DrawReturned(ProgramSkillFrame frame, NativeDrawOutcome result)
    {
        if (!OwnsEndingBoundary(frame) ||
            frame.OlJiePingkou is not { Stage: OlJiePingkouStage.Drawing, RepeatPhase: not null } receipt ||
            result.RecipientSeat != frame.OwnerSeat || result.RequestedCount != 2)
            throw new InvalidOperationException("Pingkou's draw lost its original accepted phase choice.");
        frames.ReplaceTop(frame with { OlJiePingkou = receipt with { Stage = OlJiePingkouStage.RepeatPhase } });
        frames.AdvanceProgram(frame.Id);
    }

    private void Finish(ProgramSkillFrame frame)
    {
        frames.ReplaceTop(frame with { OlJiePingkou = null });
        frames.AdvanceProgram(frame.Id);
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, 922400)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, 922400)]
    private bool KeepPendingPayment(ProgramSkillFrame frame) =>
        frame.OlJiePingkou is { Stage: not OlJiePingkouStage.Targets } && OwnsEndingBoundary(frame);

    [ProgramAiChoice(Operation)]
    private PromptChoice SelectAi(PendingDecision decision, ProgramSkillFrame frame) =>
        decision.Choices.FirstOrDefault(choice => choice.Parameters["branch"] == "repeat") ??
        decision.Choices.FirstOrDefault(choice => choice.Targets is [var target] &&
            !CoreGameEngineProgramOwnedCardDistributionsRuntime.AreProgramDistributionAllies(
                participants.At(frame.OwnerSeat), participants.At(target))) ??
        decision.Choices.First(choice => choice.Parameters["branch"] is "finish" or "decline");
}
