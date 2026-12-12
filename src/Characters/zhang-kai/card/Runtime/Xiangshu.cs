using System.Collections.Immutable;
using System.Globalization;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class DeclarePhaseEndHandCountDescriptor : ProgramOwnerChoiceDescriptor<DeclarePhaseEndHandCountDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.DeclarePhaseEndHandCount;
    public override ProgramFactRequirements FactRequirements => new(Triggered: ProgramTrackedFact.ActualPlayPhase |
        ProgramTrackedFact.NativeLogicalDiscard | ProgramTrackedFact.NativeProgramDiscardSource);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.ChooseOption,
        static (_, context) => context.PublicControlValue(1));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.PlayPhaseStarting)];
}

internal sealed class ComparePhaseEndHandCountDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ComparePhaseEndHandCount;
    public override ISkillProgramEffectHandler Handler => this;
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.ChooseOption,
        static (_, context) => context.PublicControlValue(1));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.PlayEnding), new SelectSingleTarget(), new CreateNumberBinding("gap")];
    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int seat,
        ISkillProgramEffectHost host) => host.GetCapability<IProgramFrameOperation<ComparePhaseEndHandCountDescriptor>>().Begin(frame);
}

internal sealed record XiangshuDeclaration(ActualDiscardRecoveryPhaseKey Phase, int OwnerSeat, string Instance, string Hash,
    int Number);

public sealed partial record ActualTurnProgression
{
    // A nested Play can suspend its caller's unfinished Play-ending candidates.
    internal ImmutableList<XiangshuDeclaration> XiangshuDeclarations { get; init; } = [];
}

public sealed partial record ProgramSkillFrame
{
    internal XiangshuDeclaration? Xiangshu { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Xiangshu(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts, IProgramContentQueries content,
    IMatchParticipantStateAccess players, IProgramBoundCardFacts cards, IActualDiscardRecoveryPhaseQueries phases,
    ICoreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess turns, CoreGameEngineProgramCardPaymentsEntries payments,
    CoreMatchLogEntries log, INativeLogicalDiscardOperations discards, IBoundCardMovementContinuationHost movements)
    : IProgramFrameOperation<DeclarePhaseEndHandCountDescriptor>, IProgramFrameOperation<ComparePhaseEndHandCountDescriptor>
{
    private const string Skill = "card:xiangshu", Action = "xiangshu-declare";
    private const int Order = 927800;
    private const SkillProgramEffectOp Declare = SkillProgramEffectOp.DeclarePhaseEndHandCount;
    private const SkillProgramEffectOp Compare = SkillProgramEffectOp.ComparePhaseEndHandCount;
    private ActualTurnProgression Turn => turns._turnProgression;

    [ProgramCatalogValidation(Order)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op is Declare or Compare)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op is Declare or Compare))) return;
        if (program.Id != Skill || program.Activations.Count != 0 || program.Triggers is not [
            { Id: "predict", Window: SkillProgramTriggerWindow.PlayPhaseStarting, Optional: true, IsSkillInvocation: true,
              Effects: [{ Op: Declare }] },
            { Id: "compare", Window: SkillProgramTriggerWindow.PlayEnding, Optional: false, IsSkillInvocation: false,
              Effects: [{ Op: Compare },
                { Op: SkillProgramEffectOp.SelectAndMoveOwnedCard, Amount: 1, ChooserRef.Kind: ProgramParticipantRef.Owner,
                  CardOwnerRef.Kind: ProgramParticipantRef.SelectedTarget, Zones: [CardZoneKind.Hand, CardZoneKind.Equipment],
                  Destination: SkillProgramCardDestination.OwnerHand, SkipIfNoCards: true, AwaitMovementTriggers: true,
                  Condition.Expression: { Op: "<=", Args: [{ Op: "number", Name: "gap" }, { Op: "int", Literal: 1 }] } },
                { Op: SkillProgramEffectOp.Damage, Target: SkillProgramEffectTarget.SelectedTarget, Amount: 1,
                  TargetReference: null, ActorReference: null,
                  Condition.Expression: { Op: "==", Args: [{ Op: "number", Name: "gap" }, { Op: "int", Literal: 0 }] } }] }] ||
            program.Triggers.Any(t => t is not { Subject: SkillProgramTriggerSubject.Owner, UsageLimit: null,
                TurnOwnerScope: SkillProgramTurnOwnerScope.OtherLiving, Condition.Kind: SkillProgramTriggerConditionKind.Always }))
            throw new InvalidOperationException($"{path}: Xiangshu requires one declaration and a single comparison at the same Play's end.");
    }

    private ActualDiscardRecoveryPhaseKey? Phase(int holder)
    {
        if (phases.Current() is not { Kind: ActualDiscardRecoveryPhaseKind.Play } phase ||
            phase.TurnNumber != Turn.TurnNumber || phase.ActualTurnOwnerSeat != Turn.OwnerSeat ||
            phase.ActorSeat != turns._currentSeat || phase.ActorSeat == holder ||
            !players.At(phase.ActorSeat).IsAlive || !players.At(holder).IsAlive) return null;
        return phase;
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.AfterCondition, Order, Declare)]
    internal bool MayDeclare(ProgramTriggerLegalityContext gate) =>
        Phase(gate.OwnerSeat) is { } phase && gate.WindowContext?.TargetSeat == phase.ActorSeat &&
        cards.HasHpValue(phase.ActorSeat) && cards.Hand(phase.ActorSeat).Count >= cards.Hp(phase.ActorSeat);

    private ActualDiscardRecoveryPhaseKey Starting(ProgramSkillFrame frame)
    {
        if (frame is not { SkillId: Skill, TriggerId: "predict", InstructionIndex: 1,
                WindowContext: { Window: SkillProgramTriggerWindow.PlayPhaseStarting } context } ||
            Phase(frame.OwnerSeat) is not { } phase || context.TargetSeat != phase.ActorSeat ||
            frames.ParentOf(frame.Id) is not PlayPhaseStartingBoundaryFrame parent || parent.Id != context.ParentFrameId ||
            parent.OwnerSeat != phase.ActorSeat || parent.Items.ElementAtOrDefault(parent.ItemIndex)?.Candidate is not { } candidate ||
            candidate.OwnerSeat != frame.OwnerSeat || candidate.SkillId != Skill || candidate.BindingId != frame.TriggerId ||
            candidate.SkillInstanceId != frame.SkillInstanceId || candidate.GameplayHash != frame.GameplayHash ||
            frame.GameplayHash != content.Skill(Skill).Program!.GameplayHash ||
            Turn.XiangshuDeclarations.Any(d => d.Phase == phase && d.OwnerSeat == frame.OwnerSeat))
            throw new InvalidOperationException("Xiangshu requires its current opening and one prediction per phase.");
        return phase;
    }

    private PromptChoice[] Costs(ProgramSkillFrame frame) =>
        payments.BuildOwnedCardPaymentChoices(frame.Id, frame.OwnerSeat, frame.OwnerSeat, [CardZoneKind.Hand],
            OwnedCardMoveIntent.Discard).Select(c => c with
        {
            Id = new($"{Action}.{frame.Id}.pay.{c.Id.Value}"),
            Parameters = new Dictionary<string, string>(c.Parameters) { ["program-action"] = Action }
        }).ToArray();

    private static PromptChoice Choice(ProgramSkillFrame frame, string option, string label) =>
        new(new($"{Action}.{frame.Id}.{option}"), label, [], [],
            new Dictionary<string, string> { ["program-action"] = Action, ["option"] = option });

    private PromptChoice[] Options(ProgramSkillFrame frame) =>
        frame.Xiangshu is null
            ? Enumerable.Range(0, 6).Select(n => Choice(frame, n.ToString(CultureInfo.InvariantCulture), n.ToString(CultureInfo.InvariantCulture))).ToArray()
            : [Choice(frame, "public", "公开声明"), .. Costs(frame)];

    private void Offer(ProgramSkillFrame frame)
    {
        var options = Options(frame);
        var message = frame.Xiangshu is { } declaration
            ? $"你选择了{declaration.Number}。可弃置一张手牌保密，或公开声明。"
            : $"预测{cards.Name(Starting(frame).ActorSeat)}出牌阶段结束时的手牌数。";
        var skill = content.Skill(Skill);
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, message,
            options.SelectMany(c => c.Cards).ToArray(), [], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = options,
            SkillPrompt = new(Skill, skill.Name, skill.Name, message)
        }, cards.IsHuman(frame.OwnerSeat));
    }

    SkillProgramStepOutcome IProgramFrameOperation<DeclarePhaseEndHandCountDescriptor>.Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        Offer(frame);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramAiChoice(Declare)]
    internal PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame) =>
        frame.Xiangshu is null ? prompt.Choices[Math.Clamp(cards.Hand(Starting(frame).ActorSeat).Count - 2, 0, 5)] :
            prompt.Choices.First(c => c.Cards.Count == 0);

    [ProgramAnswer(Action)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame frame ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Skill } prompt || prompt.PlayerSeat != frame.OwnerSeat ||
            Options(frame).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            !choice.Cards.SequenceEqual(supplied.Cards) || !choice.Targets.SequenceEqual(supplied.Targets) ||
            !choice.Parameters.OrderBy(p => p.Key).SequenceEqual(supplied.Parameters.OrderBy(p => p.Key)))
            throw new InvalidOperationException("Xiangshu requires a current private declaration or one hand payment.");
        var phase = Starting(frame);
        prompts.Clear();
        if (frame.Xiangshu is null)
        {
            int value = int.Parse(choice.Parameters["option"], CultureInfo.InvariantCulture);
            var prediction = new XiangshuDeclaration(phase, frame.OwnerSeat, frame.SkillInstanceId, frame.GameplayHash, value);
            frames.ReplaceTop(frame = frame with { Xiangshu = prediction });
            if (Costs(frame).Length > 0)
            {
                Offer(frame);
                return;
            }
        }

        var receipt = frame.Xiangshu!;
        if (!Matches(frame, receipt, phase)) throw new InvalidOperationException("Xiangshu lost its declaration.");
        turns._turnProgression = Turn with { XiangshuDeclarations = Turn.XiangshuDeclarations.Add(receipt) };
        if (choice.Cards is [var cardId])
        {
            discards.MoveProgram(frame, frame.OwnerSeat, [cardId], new("skill-program.card:xiangshu.hide"));
            if (movements.AwaitBoundCardMovements(frame.Id, frame.OwnerSeat) == SkillProgramStepOutcome.AwaitChild) return;
        }
        else
        {
            log.AddLog("XiangshuDeclared", $"{cards.Name(frame.OwnerSeat)}发动【相鼠】，声明手牌数为{receipt.Number}。",
                frame.OwnerSeat, phase.ActorSeat);
        }
        frames.AdvanceProgram(frame.Id);
    }

    private static bool Matches(ProgramSkillFrame frame, XiangshuDeclaration receipt, ActualDiscardRecoveryPhaseKey phase) =>
        receipt.Phase == phase && receipt.Number is >= 0 and <= 5 && receipt.OwnerSeat == frame.OwnerSeat &&
        receipt.Instance == frame.SkillInstanceId && receipt.Hash == frame.GameplayHash;

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, Order)]
    internal void Retire(PlayerDiedEvent death)
    {
        var active = Turn.XiangshuDeclarations;
        if (active.Count > 0)
            turns._turnProgression = Turn with { XiangshuDeclarations = active.RemoveAll(d =>
                death.VictimSeat == d.OwnerSeat || death.VictimSeat == d.Phase.ActorSeat) };
    }

    private XiangshuDeclaration? Issued(int owner) => Turn.XiangshuDeclarations.Count > 0 && Phase(owner) is { } phase
        ? Turn.XiangshuDeclarations.SingleOrDefault(d => d.OwnerSeat == owner && d.Phase == phase) : null;

    [ProgramPipelineHook(ProgramPipelinePhase.IncludeTriggerCandidate, Order)]
    internal IReadOnlyList<ProgramTriggerCandidate> Include(CharacterState owner, SkillProgramTriggerWindow window,
        IReadOnlyList<ProgramTriggerCandidate> ordinary)
    {
        if (window != SkillProgramTriggerWindow.PlayEnding ||
            ordinary.Count == 0 && Turn.XiangshuDeclarations.Count == 0) return ordinary;
        var issued = Issued(owner.Seat);
        if (issued is null && !ordinary.Any(c => c.SkillId == Skill)) return ordinary;
        var candidates = ordinary.Where(c => c.SkillId != Skill).ToList();
        if (issued is not null)
        {
            var trigger = content.Skill(Skill).Program!.Triggers.Single(t => t.Id == "compare");
            candidates.Add(new(owner.Seat, Skill, trigger.Id, issued.Instance, issued.Hash, trigger.Priority));
        }
        return candidates.AsReadOnly();
    }

    [ProgramIssuedTrigger(Order, ProgramIssuedTriggerMatch.Decision)]
    internal bool? Due(ProgramTriggerCandidate candidate, ProgramSkillWindowContext context)
    {
        if (candidate is not { SkillId: Skill, BindingId: "compare" }) return null;
        return context.Window == SkillProgramTriggerWindow.PlayEnding && context.OwnerSeat == candidate.OwnerSeat &&
            Issued(candidate.OwnerSeat) is { } receipt &&
            context.SourceSeat == receipt.Phase.ActorSeat && context.TargetSeat == receipt.Phase.ActorSeat &&
            frames.Find(context.ParentFrameId) is ProgramLifecycleTriggerWindowFrame
                { Window: SkillProgramTriggerWindow.PlayEnding, Continuation: ProgramLifecycleContinuation.CompletePlayPhase } parent &&
            parent.OwnerSeat == receipt.Phase.ActorSeat && parent.Candidates.ElementAtOrDefault(parent.CandidateIndex) == candidate &&
            receipt.Instance == candidate.SkillInstanceId && receipt.Hash == candidate.GameplayHash &&
            candidate.GameplayHash == content.Skill(Skill).Program!.GameplayHash;
    }

    SkillProgramStepOutcome IProgramFrameOperation<ComparePhaseEndHandCountDescriptor>.Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frame is not { SkillId: Skill, TriggerId: "compare", InstructionIndex: 1, WindowContext: { } context,
                SelectedTargetSeats.Count: 0, Xiangshu: null } ||
            frames.ParentOf(frame.Id) is not ProgramLifecycleTriggerWindowFrame parent || parent.Id != context.ParentFrameId ||
            parent.Candidates.ElementAtOrDefault(parent.CandidateIndex) is not { } candidate || Due(candidate, context) != true ||
            Issued(frame.OwnerSeat) is not { } receipt || !Matches(frame, receipt, receipt.Phase))
            throw new InvalidOperationException("Xiangshu lost the declaration made at this phase's opening.");
        // Capture once before taking a card. That movement can change the same hand count and open nested windows.
        int gap = Math.Abs(cards.Hand(receipt.Phase.ActorSeat).Count - receipt.Number);
        turns._turnProgression = Turn with { XiangshuDeclarations = Turn.XiangshuDeclarations.Remove(receipt) };
        frames.ReplaceTop(ProgramExpressionCapturedNumbers.Bind(frame with
        {
            Xiangshu = receipt, SelectedTargetSeats = Array.AsReadOnly(new[] { receipt.Phase.ActorSeat })
        }, "gap", gap));
        return SkillProgramStepOutcome.Continue;
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    internal bool KeepIssued(ProgramSkillFrame frame)
    {
        if (frame is not { SkillId: Skill, WindowContext: { } context } || Phase(frame.OwnerSeat) is not { } phase ||
            context.OwnerSeat != frame.OwnerSeat || context.TargetSeat != phase.ActorSeat ||
            frame.GameplayHash != content.Skill(Skill).Program!.GameplayHash ||
            frames.ParentOf(frame.Id) is not { } parent || parent.Id != context.ParentFrameId) return false;
        if (frame.TriggerId == "predict")
            return parent is PlayPhaseStartingBoundaryFrame && frame.InstructionIndex == 1 &&
                frame.Xiangshu is { } paid && Matches(frame, paid, phase) && paid == Issued(frame.OwnerSeat);
        if (frame.TriggerId != "compare" || parent is not ProgramLifecycleTriggerWindowFrame
                { Window: SkillProgramTriggerWindow.PlayEnding } ending ||
            ending.Candidates.ElementAtOrDefault(ending.CandidateIndex) is not { } candidate ||
            candidate.OwnerSeat != frame.OwnerSeat || candidate.SkillId != Skill || candidate.BindingId != frame.TriggerId ||
            candidate.SkillInstanceId != frame.SkillInstanceId || candidate.GameplayHash != frame.GameplayHash)
            return false;
        if (frame.InstructionIndex <= 1 && frame.Xiangshu is null) return Due(candidate, context) == true;
        return frame.InstructionIndex is >= 1 and <= 3 && frame.Xiangshu is { } receipt && Matches(frame, receipt, phase) &&
            frame.SelectedTargetSeats is [var seat] && seat == phase.ActorSeat &&
            ProgramExpressionCapturedNumbers.Read(frame, "gap") is >= 0;
    }
}
