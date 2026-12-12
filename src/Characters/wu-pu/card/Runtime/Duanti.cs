using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class CountCompletedCardsDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.CountCompletedCards;
    public override ISkillProgramEffectHandler Handler => this;
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.ChangeMaximumHp,
        static (_, context) => context.PublicControlValue(1));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindows([SkillProgramTriggerWindow.CardUseCompleted, SkillProgramTriggerWindow.CardResponseCompleted])];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host)
    {
        if (host.GetCapability<IDuantiCounter>().PayGrowth(frame))
            host.ChangeMaximumHp(frame, 1);
        return SkillProgramStepOutcome.Continue;
    }
}

internal interface IDuantiCounter : IProgramRuntimeOperations
{
    bool PayGrowth(ProgramSkillFrame frame);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Duanti(IProgramRuntimeFrames frames, IKernelSkillRuntimeStateAccess state,
    IProgramContentQueries content, IMatchParticipantStateAccess players, CoreGameEngineNationalSkillsEntries skills)
    : IDuantiCounter
{
    private const string Skill = "card:duanti", Progress = "completed-cards", Growth = "max-hp";
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.CountCompletedCards;

    [ProgramCatalogValidation(927400)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op == Op)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == Op))) return;
        if (program.Id != Skill || program.Activations.Count != 0 || program.Triggers is not
            [{ Id: "finished-use", Window: SkillProgramTriggerWindow.CardUseCompleted, SingleActionInstance: true },
             { Id: "finished-response", Window: SkillProgramTriggerWindow.CardResponseCompleted }] ||
            program.Triggers.Any(t => t is not { OwnerRelation: SkillProgramCardActionOwnerRelation.Actor,
                Optional: false, IncludeResponseUses: false, UsageLimit: null, CardKinds.Count: 0, CardCategories.Count: 0,
                Condition.Kind: SkillProgramTriggerConditionKind.Always,
                Effects: [{ Op: SkillProgramEffectOp.Recover, Target: SkillProgramEffectTarget.Owner, Amount: 1,
                            Condition.Kind: SkillProgramConditionKind.Always }, { Op: Op }] }))
            throw new InvalidOperationException($"{path}: Duanti requires a single completion per use or response, then recovery before growth.");
    }

    // Response-use completions (e.g. Dodge) also have a response window. Count only that
    // window for responses. One native action can have several targets or materials.
    [ProgramPipelineHook(ProgramPipelinePhase.CollectIssuedCardTrigger, 927400)]
    internal void Count(CardActionContext action, SkillProgramTriggerWindow window, List<ProgramCardTriggerCandidate> candidates)
    {
        if (window is not (SkillProgramTriggerWindow.CardUseCompleted or SkillProgramTriggerWindow.CardResponseCompleted) ||
            !candidates.Any(c => c.SkillId == Skill && c.OwnerSeat == action.ActorSeat)) return;
        var actor = players.At(action.ActorSeat);
        var ledger = state._skillRuntimeState;
        if (!skills.HasRuntimeSkill(actor, Skill) ||
            ledger.TryConsumeUsage(actor.Seat, Skill, Progress, SkillUsageScope.Game, 4))
        {
            candidates.RemoveAll(c => c.SkillId == Skill && c.OwnerSeat == actor.Seat);
            return;
        }
        // Consume the cycle here, before another completion can nest in the recovery.
        ledger.ClearUsage(actor.Seat, Skill, Progress, SkillUsageScope.Game);
    }

    public bool PayGrowth(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frame is not { SkillId: Skill, InstructionIndex: 2, WindowContext: { CardUse: { } use } context } ||
            frames.ParentOf(frame.Id) is not ProgramCardTriggerWindowFrame window || window.Id != context.ParentFrameId ||
            window.Action.ActionId != use.CardActionId || use.ActorSeat != frame.OwnerSeat ||
            (context.Window, frame.TriggerId) is not ((SkillProgramTriggerWindow.CardUseCompleted, "finished-use") or
                (SkillProgramTriggerWindow.CardResponseCompleted, "finished-response")) ||
            frame.GameplayHash != content.Skill(Skill).Program!.GameplayHash)
            throw new InvalidOperationException("Duanti requires the original fifth card's completion window.");
        return state._skillRuntimeState.TryConsumeUsage(frame.OwnerSeat, Skill, Growth, SkillUsageScope.Game, 5);
    }
}
