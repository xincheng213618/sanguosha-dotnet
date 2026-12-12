using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class ResolveFenyueDescriptor : ProgramOwnerChoiceDescriptor<ResolveFenyueDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveFenyue;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(6));
    public override ProgramFactRequirements FactRequirements => new(Triggered: ProgramTrackedFact.ActualTurnDamageAmounts);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.AfterTurnEnded)];
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Fenyue(IProgramRuntimeFrames frames, IActualTurnDamageRecipients damage,
    CoreGameEngineProgramConversionPolarityEntries polarity, IProgramOperationDraws draws,
    IMaterialUseQueries materials, IMaterialUseOffer use, CoreGameEngineProgramLifecycleEntries lifecycle)
    : IProgramFrameOperation<ResolveFenyueDescriptor>
{
    private const string Skill = "ol:fenyue", Binding = "turn-end";
    private const int Order = 924740;
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.ResolveFenyue;
    private static CardMoveReason Reward => new("skill-program.ol:fenyue.draw");

    // A single turn-end candidate samples the current side. Its second instruction
    // toggles exactly once after the draw or the accepted native use has returned.
    [ProgramCatalogValidation(Order)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op == Op)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == Op))) return;
        if (program.Id != Skill || program.Activations.Count != 0 || program.ViewAs.Count != 0 ||
            program.Modifiers.Count != 0 || program.Triggers is not
            [{ Id: Binding, Window: SkillProgramTriggerWindow.AfterTurnEnded, Subject: SkillProgramTriggerSubject.Owner,
               TurnOwnerScope: SkillProgramTurnOwnerScope.AnyLiving, Optional: true, IsSkillInvocation: true,
               UsageScope: null, UsageLimit: null, DynamicUsageLimit: null, MarkerCost: null, RequiredPolarity: null,
               Condition.Kind: SkillProgramTriggerConditionKind.Always,
               Effects: [
                   { Op: Op, Target: SkillProgramEffectTarget.Owner, Condition.Kind: SkillProgramConditionKind.Always },
                   { Op: SkillProgramEffectOp.CommitConversionPolarity, Target: SkillProgramEffectTarget.Owner,
                       Condition.Kind: SkillProgramConditionKind.Always }
               ] }])
            throw new InvalidOperationException($"{path}: Fenyue must resolve one optional turn-end branch before conversion.");
    }

    private bool Qualifies(int owner, ProgramSkillWindowContext? context) =>
        context is { Window: SkillProgramTriggerWindow.AfterTurnEnded, SourceSeat: { } actor, HistoryPoint: { } end } &&
        end.TurnOwnerSeat == actor &&
        (damage.DamageReceivedAtTurnEnd(owner, end.ActualTurn, actor) > 0 ||
         damage.HasElementalDamageAtTurnEnd(end.ActualTurn, actor));

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, Order, Op)]
    internal bool Eligible(ProgramTriggerLegalityContext gate) =>
        Qualifies(gate.OwnerSeat, gate.Context) &&
        (polarity.GetProgramConversionPolarity(gate.OwnerSeat, Skill) == SkillPolarity.Yang ||
         materials.HasHandUse(gate.OwnerSeat));

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frame is not { SkillId: Skill, TriggerId: Binding, InstructionIndex: 1, ConversionPreviousPolarity: null,
                NativeDraw: null, MaterialUseOffer: null, WindowContext: { } context } ||
            frames.ParentOf(frame.Id)?.Id != context.ParentFrameId || !Qualifies(frame.OwnerSeat, context))
            throw new InvalidOperationException("Fenyue requires the original completed turn and positive applied damage.");

        if (polarity.GetProgramConversionPolarity(frame.OwnerSeat, Skill) == SkillPolarity.Yang)
            return draws.BeginOperationProgramDraw(frame, frame.OwnerSeat, 2, Reward);

        var result = use.Offer(frame, materials.HandEntries(frame.OwnerSeat), forbidResponses: false, canDecline: false);
        if (result != SkillProgramStepOutcome.Continue) return result;
        // An intervening invocation child may have removed the last legal entry.
        lifecycle.CancelProgramBindingAndCleanup(frames.ActiveProgram(frame.Id), "没有可使用的手牌，【奋钺】保持阴。");
        return SkillProgramStepOutcome.AwaitChild;
    }

    [ProgramAiChoice(Op)]
    internal PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame) => use.ChooseAi(prompt, frame);

    [ProgramNativeDrawReturn(Op)]
    internal void DrawReturned(ProgramSkillFrame supplied, NativeDrawOutcome outcome)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frame is not { SkillId: Skill, TriggerId: Binding, InstructionIndex: 1, NativeDraw: null } ||
            outcome.RecipientSeat != frame.OwnerSeat || outcome.RequestedCount != 2 ||
            NativeDrawProducerRuntime.CompletedOperationDraw(frame, frame.InstructionIndex, Op, Reward) != outcome)
            throw new InvalidOperationException("Fenyue lost the original two-card draw.");
        frames.AdvanceProgram(frame.Id);
    }
}
