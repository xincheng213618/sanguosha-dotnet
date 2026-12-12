using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class RepeatByCurrentHandSuitOrdinalDescriptor : ProgramOperationDescriptorBase,
    ISkillProgramEffectHandler, IActualPlayPhaseUseLedgerOperation
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.RepeatByCurrentHandSuitOrdinal;
    public override ISkillProgramEffectHandler Handler => this;
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override ProgramContextCapability RequiredCapabilities => ProgramContextCapability.CardAction;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.ChooseOption,
        static (_, context) => context.PublicControlValue(6));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardUseTargetsFinalized)];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IProgramFrameOperation<RepeatByCurrentHandSuitOrdinalDescriptor>>().Begin(frame);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Tongli(IProgramRuntimeFrames frames, IProgramContentQueries content,
    IProgramBoundCardFacts cards, CoreGameEngineActualPlayPhaseCardUsesEntries uses, INativeCardEffectEpisodes episodes)
    : IProgramFrameOperation<RepeatByCurrentHandSuitOrdinalDescriptor>
{
    private const string Skill = "card:tongli";
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.RepeatByCurrentHandSuitOrdinal;

    [ProgramCatalogValidation(928000)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op == Op)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == Op))) return;
        if (program.Id != Skill || program.Activations.Count != 0 || program.Triggers is not
            [{ Id: "repeat", Window: SkillProgramTriggerWindow.CardUseTargetsFinalized,
               OwnerRelation: SkillProgramCardActionOwnerRelation.Actor, Optional: true, UsageLimit: null,
               IsSkillInvocation: true, CardKinds.Count: 0, Condition.Kind: SkillProgramTriggerConditionKind.Always,
               CardCategories: [SkillProgramCardCategory.Basic, SkillProgramCardCategory.InstantTrick],
               Effects: [{ Op: Op, Target: SkillProgramEffectTarget.Owner }] }])
            throw new InvalidOperationException($"{path}: Tongli requires the actor's finalized use and one repeat decision.");
    }

    [ProgramTargetWindow(ProgramTargetWindowStage.FinalizedInstantTrickRequirement, 928000)]
    [ProgramTargetWindow(ProgramTargetWindowStage.ImplicitSelfDrawTwo, 928000)]
    [ProgramTargetWindow(ProgramTargetWindowStage.NormalizeImplicitDrawTwo, 928000)]
    internal bool NeedsTrickTargets(ProgramTargetCardWindowQuery query) => content.HasTriggerOperation(Op);

    private int Copies(int owner, ProgramSkillWindowContext? context)
    {
        if (context is not { Window: SkillProgramTriggerWindow.CardUseTargetsFinalized, CardUse: { } use } ||
            use.ActorSeat != owner || frames.Find(context.ParentFrameId) is not ProgramCardTriggerWindowFrame window ||
            window.ParentFrameId != use.ParentCardUseFrameId || window.Action.ActionId != use.CardActionId ||
            frames.Find(window.ParentFrameId) is not CardUseFrame
                { Action: { Type: CardActionType.Use } action, TargetSeats.Count: > 0 } card ||
            action.ActionId != use.CardActionId || action.ActorSeat != owner || card.SourceSeat != owner ||
            action.EffectiveKind != use.EffectiveKind || window.CompletedResponseReturn is not null ||
            card.EffectEpisodes?.Episodes.Any(e => e.Issue.Source.SkillId == Skill) == true)
            return 0;

        // The played materials have left the hand. Nested actions cannot change this action's ordinal.
        var suits = cards.Hand(owner).Select(card => cards.EffectiveSuit(owner, card))
            .Where(suit => suit != Suit.None).Distinct().Count();
        return suits > 0 && uses.IsCurrentPlayPhaseUse(owner, use.CardActionId, suits) ? suits : 0;
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.AfterCondition, 928000, Op)]
    internal bool CanRepeat(ProgramTriggerLegalityContext gate) => Copies(gate.OwnerSeat, gate.WindowContext) > 0;

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        var count = Copies(frame.OwnerSeat, frame.WindowContext);
        if (frame is not { SkillId: Skill, TriggerId: "repeat", InstructionIndex: 1, WindowContext: { } context } ||
            frames.ParentOf(frame.Id)?.Id != context.ParentFrameId || count == 0 ||
            frame.GameplayHash != content.Skill(Skill).Program!.GameplayHash)
            throw new InvalidOperationException("Tongli lost the actor's original ordinal or remaining hand suits.");

        episodes.IssueCurrent(frame, new(new(60, Count: count,
            TargetAdmission: NativeCardEffectEpisodeTargetAdmission.RequireOriginalTargetsIgnoringDistance,
            ContinueAfterActorDeath: false)));
        return SkillProgramStepOutcome.Continue;
    }
}
