namespace CardGame.Core;

internal static class BuZhiEditions
{
    private const string MiniHongde = "card:mini-hongde";
    internal const string MiniDingpan = "card:mini-dingpan";
    internal const int LivingCap = 5;

    internal static bool CanBenefit(ProgramSkillFrame frame, int seat) =>
        frame.SkillId == MiniHongde || seat != frame.OwnerSeat;

    internal static string BenefitPrompt(ProgramSkillFrame frame) => CanBenefit(frame, frame.OwnerSeat)
        ? "弘德：选择一名角色摸牌，或不发动。"
        : "弘德：选择一名其他角色摸牌，或不发动。";

    [ProgramCatalogValidation(926300)]
    internal static void Validate(string path, SkillProgram program)
    {
        const SkillProgramEffectOp gain = SkillProgramEffectOp.OfferNativeBatchHandGainOrCardLossBenefit;
        const SkillProgramEffectOp equipment = SkillProgramEffectOp.ResolveRebelCountEquipmentChoice;
        if (program.Id == MiniHongde && (program.Activations.Count != 0 ||
            program.Triggers is not [{ Id: "benefit-any-living", Condition.Kind: SkillProgramTriggerConditionKind.Always,
                Effects: [{ Op: gain }] }]))
            throw new InvalidOperationException($"{path}: mini Hongde must offer one benefit on each eligible batch.");
        if (program.Id == MiniDingpan && (program.Triggers.Count != 0 ||
            program.Activations is not [{ Id: "equipment-choice", UsesPerPhase: LivingCap, Effects: [{ Op: equipment }] }]))
            throw new InvalidOperationException($"{path}: mini Dingpan requires its living-player phase allowance.");
        if (program.Id != MiniDingpan && program.Activations.Any(a =>
                a.UsesPerPhase != 1 && a.Effects.Any(e => e.Op == equipment)))
            throw new InvalidOperationException($"{path}: ordinary Dingpan uses the living Rebel count.");
    }
}

// The public counter and the command validator resolve the same live allowance.
[ProgramSelectionModule(ProgramSelectionStage.PhaseLimit, 20, SkillProgramEffectOp.ResolveRebelCountEquipmentChoice)]
internal sealed class BuZhiSelectionPhaseLimit : IProgramSelectionPhaseLimitProvider
{
    public int? GetLimit(ProgramSelectionContext context, IProgramSelectionQueries queries)
    {
        if (context.SkillId != BuZhiEditions.MiniDingpan)
            return queries.Get<IProgramSelectionPhaseLimitState>().CountLiving(Role.Rebel);
        var participants = queries.Get<ISelectionParticipantQueries>();
        return Math.Min(BuZhiEditions.LivingCap, participants.Seats.Count(participants.IsAlive));
    }
}
