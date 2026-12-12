using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class OfferSourceHandDiscardOrReduceDamageDescriptor :
    ProgramOwnerChoiceDescriptor<OfferSourceHandDiscardOrReduceDamageDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.OfferSourceHandDiscardOrReduceDamage;
    public override ProgramContextCapability RequiredCapabilities => ProgramContextCapability.PendingDamage;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.PreventCurrentDamage,
        static (effect, context) => context.PreventCurrentDamage(effect));
    public override ProgramFactRequirements FactRequirements => new(Triggered:
        ProgramTrackedFact.NativeLogicalDiscard | ProgramTrackedFact.NativeProgramDiscardSource);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.BeforeDamageApplied)];
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Mingshi(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts, IProgramContentQueries content,
    IMatchParticipantStateAccess players, IProgramBoundCardFacts cards, IProgramTargetFacts teams,
    CoreGameEngineProgramCardPaymentsEntries payments, IKernelCreateProgramSkillHostOperations host,
    INativeLogicalDiscardOperations discards, IBoundCardMovementContinuationHost movements)
    : IProgramFrameOperation<OfferSourceHandDiscardOrReduceDamageDescriptor>
{
    private const string Skill = "card:mingshi", Action = "mingshi-payment";
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.OfferSourceHandDiscardOrReduceDamage;

    [ProgramCatalogValidation(928400)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op == Op)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == Op))) return;
        if (program.Id != Skill || program.Activations.Count != 0 || program.Triggers is not
            [{ Id: "source-choice", Window: SkillProgramTriggerWindow.BeforeDamageApplied,
               Subject: SkillProgramTriggerSubject.DamageTarget, Optional: false, UsageLimit: null,
               Condition.Kind: SkillProgramTriggerConditionKind.OtherDamageSourceAlive,
               Effects: [{ Op: Op, Target: SkillProgramEffectTarget.Owner }] }])
            throw new InvalidOperationException($"{path}: Mingshi requires an incoming hit and a choice by its source.");
    }

    private bool HasMore(int owner, int source) => source != owner && cards.IsValidSeat(source) &&
        players.At(owner).IsAlive && players.At(source).IsAlive && cards.Hand(source).Count > cards.Hand(owner).Count;

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.AfterCondition, 928400, Op)]
    internal bool Qualifies(ProgramTriggerLegalityContext gate) =>
        gate.WindowContext is { SourceSeat: { } source, Amount: > 0 } && HasMore(gate.OwnerSeat, source);

    private int Source(ProgramSkillFrame frame)
    {
        if (frames.Top?.Id != frame.Id || frame is not { SkillId: Skill, TriggerId: "source-choice",
                InstructionIndex: 1, PendingMovementContinuation: null,
                WindowContext: { Window: SkillProgramTriggerWindow.BeforeDamageApplied, Amount: > 0,
                    SourceSeat: { } source, Facts.OtherDamageSourceAlive: true } context } ||
            frame.GameplayHash != content.Skill(Skill).Program!.GameplayHash || frame.OwnerSeat != context.TargetSeat ||
            frames.ParentOf(frame.Id) is not BeforeDamageProgramWindowFrame { Prevented: false } pending ||
            pending.Id != context.ParentFrameId || pending.TargetSeat != frame.OwnerSeat ||
            pending.SourceSeat != source || pending.Amount != context.Amount || !HasMore(frame.OwnerSeat, source))
            throw new InvalidOperationException("Mingshi lost the original hit or its eligible source.");
        return source;
    }

    private PromptChoice[] Options(ProgramSkillFrame frame, int source)
    {
        var decline = new PromptChoice(new($"{Action}.{frame.Id}.decline"), "不弃置，此伤害-1", [], [],
            new Dictionary<string, string> { ["program-action"] = Action });
        return payments.BuildOwnedCardPaymentChoices(frame.Id, source, source, [CardZoneKind.Hand], OwnedCardMoveIntent.Discard)
            .Select(c => c with
            {
                Id = new($"{Action}.{c.Id.Value}"),
                Parameters = new Dictionary<string, string>(c.Parameters) { ["program-action"] = Action }
            }).Append(decline).ToArray();
    }

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        int source = Source(frame);
        var choices = Options(frame, source);
        if (choices.Length == 1)
        {
            Reduce(frame);
            return SkillProgramStepOutcome.Continue;
        }
        var skill = content.Skill(Skill);
        var text = $"你可以弃置一张手牌，否则对{cards.Name(frame.OwnerSeat)}的伤害-1。";
        prompts.Set(new(DecisionKind.ProgramTrigger, source, text, choices.SelectMany(c => c.Cards).ToArray(), [], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(Skill, skill.Name, skill.Name, text)
        }, players.At(source).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    private void Reduce(ProgramSkillFrame frame) =>
        host.CreateProgramSkillHost().GetCapability<IProgramDamageAdjustment>().AdjustCurrentDamage(frame, -1);

    [ProgramAiChoice(Op)]
    internal PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame)
    {
        var source = players.At(prompt.PlayerSeat);
        if (teams.SamePublicTeam(source, players.At(frame.OwnerSeat)))
            return prompt.Choices.Single(c => c.Cards.Count == 0);
        var hand = cards.Hand(source.Seat);
        return prompt.Choices.Where(c => c.Cards.Count == 1).MinBy(c =>
            CoreNativeAiDecisionsRuntime.GetKeepValue(hand.Single(card => card.Id == c.Cards[0]), source))!;
    }

    [ProgramAnswer(Action)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame frame ||
            prompts.Current is not { Kind: DecisionKind.ProgramTrigger, IsPrivate: true, SkillPrompt.SkillId: Skill } prompt ||
            prompt.PlayerSeat != Source(frame) ||
            Options(frame, prompt.PlayerSeat).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            !choice.Cards.SequenceEqual(supplied.Cards) || !choice.Targets.SequenceEqual(supplied.Targets) ||
            !choice.Parameters.OrderBy(p => p.Key).SequenceEqual(supplied.Parameters.OrderBy(p => p.Key)))
            throw new InvalidOperationException("Only the original source can pay with one current hand card.");
        prompts.Clear();
        if (choice.Cards is [var id])
        {
            discards.MoveProgram(frame, prompt.PlayerSeat, [id], new("skill-program.card:mingshi.discard"));
            if (movements.AwaitBoundCardMovements(frame.Id, frame.OwnerSeat) == SkillProgramStepOutcome.AwaitChild) return;
        }
        else Reduce(frame);
        frames.AdvanceProgram(frame.Id);
    }
}
