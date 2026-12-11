namespace CardGame.Core;

internal interface IAnniversaryZhuZhiHost { SkillProgramStepOutcome Qualify(ProgramSkillFrame frame, string resultBind); }
internal sealed class ResolveAnniversaryZhuZhiAnguoDescriptor : ProgramOperationDescriptorBase
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveAnniversaryZhuZhiAnguo;
    public override ISkillProgramEffectHandler Handler { get; } = new AnniversaryZhuZhiHandler();
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Automatic;
    public override ProgramOperationAiPolicy AiPolicy => new(ProgramOperationAiSemantic.Recover, static (_, c) => c.PublicControlValue(3));
    public override SkillProgramEffect Parse(ProgramOperationNodeReader r)
    {
        r.AllowOnly("op", "target", "resultBind", "condition");
        var e = new SkillProgramEffect(Op, r.RequiredEnum<SkillProgramEffectTarget>("target"), 0, r.Condition(), resultBind: r.RequiredIdentifier("resultBind"));
        if (e.Target != SkillProgramEffectTarget.Owner) throw new InvalidOperationException(r.Path + ": Anguo requires its owner placeholder.");
        RequireAlways(e, r.Path);
        if (!AnniversaryZhuZhiComposition.Branches.Contains(e.ResultBind!) && e.ResultBind != AnniversaryZhuZhiComposition.RecastReady)
            throw new InvalidOperationException(r.Path + ": Anguo requires an ordered branch or the final recast result.");
        return e;
    }
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect e) =>
        [new ReadSelectedTarget(), new CreateChoiceResult(e.ResultBind!, ["perform", "skip"])];
}
internal sealed class AnniversaryZhuZhiHandler : ISkillProgramEffectHandler
{
    public SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveAnniversaryZhuZhiAnguo;
    public SkillProgramStepOutcome Execute(SkillProgramEffect e, ProgramSkillFrame f, int target, ISkillProgramEffectHost h) => h.GetCapability<IAnniversaryZhuZhiHost>().Qualify(f, e.ResultBind!);
}
public sealed record AnniversaryZhuZhiBranchEvent(long FrameId, CardConversionSource Source, string ResultBind, int RecipientSeat, bool Performed) : IGameEvent;

internal static class AnniversaryZhuZhiComposition
{
    internal const string Skill = "anniversary:anguo",Activation = "three-minimum-benefits";
    internal const string BoundarySkill = "card:anniversary-jie-anguo";
    internal const string RecastReady = "recast-ready";
    internal static readonly string[] Branches = ["target-hand", "target-hp", "target-equipment", "owner-hand", "owner-hp", "owner-equipment"];
    internal static bool IsAnguo(string skillId) => skillId is Skill or BoundarySkill;
    internal static string DrawnBind(string branch) => branch + "-drawn";
    internal static string RecoveredBind(string branch) => branch + "-recovered";
    internal static string EquipmentBind(string branch) => branch + "-card";

    [ProgramCatalogValidation(45800)] internal static void Validate(string path, SkillProgram p)
    {
        if (!IsAnguo(p.Id) && !p.Activations.SelectMany(a => a.Effects).Concat(p.Triggers.SelectMany(t => t.Effects)).Any(e => e.Op == SkillProgramEffectOp.ResolveAnniversaryZhuZhiAnguo)) return;
        var boundary = p.Id == BoundarySkill;
        if (!IsAnguo(p.Id) || p.Triggers.Count != 0 || p.ViewAs.Count != 0 || p.Modifiers.Count != 0 || p.CardPolicies.Count != 0 ||
            p.Activations is not [{ Id: Activation, MinCards: 0, MaxCards: 0, MinTargets: 1, MaxTargets: 1, TargetKind: SkillProgramTargetKind.OtherLiving, UsesPerPhase: 1, UsesPerTurn: null } a] ||
            a.Effects.Count != Branches.Length * 2 + (boundary ? 3 : 0))
            throw new InvalidOperationException(path + ": Anguo requires its one actual other-living Play activation and six native branches.");
        for (var i = 0; i < Branches.Length; i++)
        {
            var check = a.Effects[i * 2]; var action = a.Effects[i * 2 + 1]; var branch = Branches[i];
            var op = (i % 3) switch { 0 => SkillProgramEffectOp.Draw, 1 => SkillProgramEffectOp.Recover, _ => SkillProgramEffectOp.UseRandomDeckEquipment };
            if (check.Op != SkillProgramEffectOp.ResolveAnniversaryZhuZhiAnguo || check.Target != SkillProgramEffectTarget.Owner || check.ResultBind != branch || check.Condition.Kind != SkillProgramConditionKind.Always ||
                action.Op != op || action.Condition.Kind != SkillProgramConditionKind.ChoiceIs || action.Condition.SourceBind != branch || action.Condition.OptionId != "perform" ||
                action.Target != (i is 0 or 1 ? SkillProgramEffectTarget.SelectedTarget : SkillProgramEffectTarget.Owner) || (i % 3 != 2 && action.Amount != 1) ||
                (i == 2 && action.TargetReference is not null) || (i == 5 && action.TargetReference?.Kind != ProgramParticipantRef.Owner))
                throw new InvalidOperationException(path + ": Anguo must qualify and execute target then remaining owner Draw/Recovery/native equipment branches in order.");
            if (boundary && (action.ResultBind != ((i % 3) switch
                {
                    0 => DrawnBind(branch),
                    1 => RecoveredBind(branch),
                    _ => EquipmentBind(branch)
                }) || i % 3 == 0 && !action.AwaitMovementTriggers))
                throw new InvalidOperationException(path + ": Boundary Anguo requires each originating native benefit result before checking coverage.");
        }

        if (!boundary)
            return;

        var select = a.Effects[^2];
        var recast = a.Effects[^1];
        if (a.Effects[^3] is not { Op: SkillProgramEffectOp.ResolveAnniversaryZhuZhiAnguo, Target: SkillProgramEffectTarget.Owner,
                ResultBind: RecastReady, Condition.Kind: SkillProgramConditionKind.Always } ||
            select is not { Op: SkillProgramEffectOp.SelectOwnedCards, Target: SkillProgramEffectTarget.Owner,
                MinimumCards: 0, MaximumCards: int.MaxValue, Zones: [CardZoneKind.Hand, CardZoneKind.Equipment], ResultBind: { } bind } ||
            recast is not { Op: SkillProgramEffectOp.RecastBoundCards, Target: SkillProgramEffectTarget.Owner, MaximumCards: int.MaxValue } ||
            recast.SourceBind != bind || recast.Condition is not { Kind: SkillProgramConditionKind.ChoiceIs, SourceBind: RecastReady, OptionId: "perform" } ||
            select.Condition is not { Kind: SkillProgramConditionKind.ChoiceIs, SourceBind: RecastReady, OptionId: "perform" })
            throw new InvalidOperationException(path + ": Boundary Anguo must offer one optional own hand/equipment recast after all three branches.");
    }
}
