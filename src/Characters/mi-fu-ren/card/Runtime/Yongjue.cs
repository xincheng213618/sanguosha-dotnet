using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class YongjueCommittedUse : IProgramCommittedUseContract
{
    public string SkillId => Cunsi.Yongjue;
    public bool AllowsSingleActionInstance => true;
    public bool RequiresPlayPhaseOrdinals => true;
    public void ValidateTrigger(SkillProgramTrigger trigger)
    {
        if (trigger is not { Id: "first-slash", Window: SkillProgramTriggerWindow.CardUseCommitted,
            OwnerRelation: SkillProgramCardActionOwnerRelation.Actor, Optional: true, UsageLimit: null,
            SingleActionInstance: true, IncludeResponseUses: true, IsSkillInvocation: true,
            Condition.Kind: SkillProgramTriggerConditionKind.All,
            CardKinds: [CardKind.Slash, CardKind.FireSlash, CardKind.ThunderSlash, CardKind.ColdSlash],
            Effects: [{ Op: SkillProgramEffectOp.ChooseFirstSlashBenefit }] })
            throw new InvalidOperationException("Yongjue requires a single committed Slash of its actor.");
    }
}

internal sealed class ChooseFirstSlashBenefitDescriptor : ProgramOwnerChoiceDescriptor<ChooseFirstSlashBenefitDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ChooseFirstSlashBenefit;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.RefundCardUseDebit,
        static (_, context) => context.PublicControlValue(3));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardUseCommitted), new RequireCardActionActor(),
         new RequireCardActionRelation(SkillProgramCardActionOwnerRelation.Actor,
            [CardKind.Slash, CardKind.FireSlash, CardKind.ThunderSlash, CardKind.ColdSlash])];
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Yongjue(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts, IProgramContentQueries content,
    IMatchParticipantStateAccess players, ICardZoneQueries zones, INativeMaterialClaims materials,
    CoreGameEngineCurrentUsePhysicalClaimsEntries claims, CoreGameEngineCardUseDebitsEntries debits,
    CoreGameEngineActualPlayPhaseCardUsesEntries uses)
    : IProgramFrameOperation<ChooseFirstSlashBenefitDescriptor>
{
    private const string Action = "yongjue-benefit";
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.ChooseFirstSlashBenefit;

    [ProgramCatalogValidation(927001)]
    private static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Cunsi.Yongjue && !program.Triggers.Any(t => t.Effects.Any(e => e.Op == Op)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == Op))) return;
        if (program.Id != Cunsi.Yongjue || program.Activations.Count != 0 || program.Triggers is not [var trigger])
            throw new InvalidOperationException(path + ": the first Slash choice belongs to Yongjue.");
        new YongjueCommittedUse().ValidateTrigger(trigger);
    }

    private bool CanObtain(CardUseFrame owner) =>
        owner.Action!.PhysicalCards.Any(card => zones.GetLocation(card.CardId) == CardLocation.Processing &&
            !materials.HasRelinquishedMaterial(owner.Id, card.CardId));

    private bool CanRefund(ProgramCardUseContext use) =>
        use.WasUsageDebited && use.DebitIdentity is { } debit && debit.ActorSeat == use.ActorSeat &&
        debits.GetCardUseDebit(use.CardActionId) == debit && debits.IsCardUseDebitActive(use.CardActionId);

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.AfterCondition, 927001, Op)]
    private bool HasBenefit(ProgramTriggerLegalityContext gate) =>
        gate.WindowContext is { Window: SkillProgramTriggerWindow.CardUseCommitted, CardUse: { } use } &&
        use.ActorSeat == gate.OwnerSeat && frames.Find(use.ParentCardUseFrameId) is CardUseFrame { Action: { } action } owner &&
        action.ActionId == use.CardActionId && uses.IsFirstPlayPhaseUseOfKinds(gate.OwnerSeat, action.ActionId, gate.Trigger.CardKinds) &&
        (CanRefund(use) || CanObtain(owner));

    private IEnumerable<PromptChoice> Options(ProgramSkillFrame frame)
    {
        if (frame is not { SkillId: Cunsi.Yongjue, TriggerId: "first-slash", InstructionIndex: 1,
                WindowContext: { Window: SkillProgramTriggerWindow.CardUseCommitted, CardUse: { } use } context } ||
            frames.ParentOf(frame.Id) is not ProgramCardTriggerWindowFrame window || window.Id != context.ParentFrameId ||
            window.Action.ActionId != use.CardActionId || window.ParentFrameId != use.ParentCardUseFrameId ||
            frames.Find(window.ParentFrameId) is not CardUseFrame { Action: { } action } owner ||
            action.ActionId != use.CardActionId || action.ActorSeat != frame.OwnerSeat || use.ActorSeat != frame.OwnerSeat ||
            !CoreNativeCardClassificationsRuntime.IsSlashCard(use.EffectiveKind) ||
            frame.GameplayHash != content.Skill(Cunsi.Yongjue).Program!.GameplayHash)
            throw new InvalidOperationException("Yongjue requires the original Slash and its actor.");

        PromptChoice Option(string branch, string label) => new(new($"{Action}.{frame.Id}.{branch}"), label, [], [],
            new Dictionary<string, string> { ["program-action"] = Action, ["branch"] = branch });
        if (CanObtain(owner)) yield return Option("obtain", "获得此【杀】");
        if (CanRefund(use)) yield return Option("refund", "此【杀】不计入使用次数");
    }

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        var choices = Options(frame).ToArray();
        if (choices.Length == 0) return SkillProgramStepOutcome.Continue;
        var skill = content.Skill(Cunsi.Yongjue);
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, "请选择勇决的效果。", [], [], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(Cunsi.Yongjue, skill.Name, skill.Name, skill.Description)
        }, players.At(frame.OwnerSeat).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramAiChoice(Op)]
    internal PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame)
    {
        var slash = zones.CardsAt(CardLocation.Hand(frame.OwnerSeat)).Any(card => CoreNativeCardClassificationsRuntime.IsSlashCard(card.Kind));
        return prompt.Choices.FirstOrDefault(c => c.Parameters["branch"] == (slash ? "refund" : "obtain")) ?? prompt.Choices[0];
    }

    [ProgramAnswer(Action)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame frame ||
            prompts.Current is not { SkillPrompt.SkillId: Cunsi.Yongjue, IsPrivate: true } prompt ||
            prompt.PlayerSeat != frame.OwnerSeat || Options(frame).SingleOrDefault(c => c.Id == supplied.Id) is not { } chosen ||
            supplied.Cards.Count != 0 || supplied.Targets.Count != 0 ||
            !chosen.Parameters.OrderBy(p => p.Key).SequenceEqual(supplied.Parameters.OrderBy(p => p.Key)))
            throw new InvalidOperationException("Yongjue requires the current actor and an available benefit.");
        prompts.Clear();
        if (chosen.Parameters["branch"] == "refund")
            debits.RefundProgramCardUseDebit(frame);
        else if (claims.ClaimCommittedSlashForActor(frame) == SkillProgramStepOutcome.AwaitChild)
            return;
        frames.AdvanceProgram(frame.Id);
    }
}
