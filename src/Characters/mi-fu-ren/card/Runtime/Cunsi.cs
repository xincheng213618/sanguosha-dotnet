using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class GrantChosenPlayerSkillDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.GrantChosenPlayerSkill;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GrantSkills,
        static (_, context) => context.PublicControlValue(5));
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target", "skillIds");
        var ids = reader.RequiredIdentifierArray("skillIds");
        if (ids is not [Cunsi.Yongjue])
            throw new InvalidOperationException(reader.Path + ": Cunsi grants Yongjue.");
        return new(Op, FilterBoundCardsProgramOperationDescriptor.Owner(reader), 0, reader.Condition(), skillIds: ids);
    }
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new ReadSelectedTarget(), new RequireSelectedTargetKind(SkillProgramTargetKind.AnyLiving)];
    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int seat,
        ISkillProgramEffectHost host)
    {
        if (frame is not { SkillId: Cunsi.Skill, ActivationId: "appoint", TriggerId: null,
            SelectedTargetSeats: [var recipient], InstructionIndex: 1 } || effect.SkillIds is not [Cunsi.Yongjue])
            throw new InvalidOperationException("Cunsi requires its original activation and one recipient.");
        host.GetCapability<IProgramSkillAcquisitions>().Grant(frame, recipient, effect.SkillIds);
        return SkillProgramStepOutcome.Continue;
    }
}

internal sealed class RecoverAfterChosenSkillGrantDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.RecoverAfterChosenSkillGrant;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Recover,
        static (_, context) => context.PublicControlValue(1));
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) => [];
    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int seat,
        ISkillProgramEffectHost host)
    {
        if (host.GetCapability<IGuixiuRecovery>().CanRecover(frame))
            host.Recover(frame.Id, frame.OwnerSeat, frame.OwnerSeat, 1, null, null);
        return SkillProgramStepOutcome.Continue;
    }
}

internal interface IGuixiuRecovery : IProgramRuntimeOperations
{
    bool CanRecover(ProgramSkillFrame frame);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Cunsi(IProgramRuntimeFrames frames, IProgramContentQueries content, IProgramEventHistoryQueries turns,
    IMatchParticipantStateAccess players, CoreGameEngineNationalSkillsEntries skills) : IGuixiuRecovery
{
    internal const string Skill = "card:cunsi", Guixiu = "card:guixiu", Yongjue = "card:yongjue";

    [ProgramCatalogValidation(927000)]
    private static void Validate(IReadOnlyDictionary<string, SkillProgram> programs)
    {
        const SkillProgramEffectOp grant = SkillProgramEffectOp.GrantChosenPlayerSkill,
            recover = SkillProgramEffectOp.RecoverAfterChosenSkillGrant;
        foreach (var program in programs.Values)
        {
            if (program.Id != Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op is grant or recover)) &&
                !program.Activations.Any(a => a.Effects.Any(e => e.Op is grant or recover))) continue;
            if (program.Id != Skill || !programs.ContainsKey(Yongjue) || program.Triggers.Count != 0 ||
                program.Activations is not [{ Id: "appoint", MinCards: 0, MaxCards: 0, MinTargets: 1, MaxTargets: 1,
                    TargetKind: SkillProgramTargetKind.AnyLiving, UsesPerTurn: null, UsesPerPhase: null, UsesPerGame: 1,
                    Effects: [
                        { Op: grant, SkillIds: [Yongjue] },
                        { Op: SkillProgramEffectOp.Draw, Target: SkillProgramEffectTarget.Owner, Amount: 2,
                          AwaitMovementTriggers: true, Condition.Kind: SkillProgramConditionKind.Expression },
                        { Op: recover }
                    ] }])
                throw new InvalidOperationException("Cunsi requires a single lifetime grant, conditional draw and Guixiu check.");
        }
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, 927000, SkillProgramEffectOp.Draw)]
    private bool FirstTurn(ProgramTriggerLegalityContext gate) =>
        gate.SkillId != Guixiu || turns.CountActualTurnStarts(gate.OwnerSeat) == 1;

    public bool CanRecover(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frame is not { SkillId: Skill, ActivationId: "appoint", TriggerId: null, SelectedTargetSeats.Count: 1,
                InstructionIndex: 3 } || frame.GameplayHash != content.Skill(Skill).Program!.GameplayHash)
            throw new InvalidOperationException("Guixiu lost its original Cunsi activation.");
        var owner = players.At(frame.OwnerSeat);
        return owner.IsAlive && skills.HasRuntimeSkill(owner, Guixiu);
    }
}
