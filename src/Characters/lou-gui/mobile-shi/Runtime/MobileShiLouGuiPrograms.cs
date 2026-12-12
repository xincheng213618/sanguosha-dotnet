using System.Text.Json.Serialization;

namespace CardGame.Core;

public sealed record ShiLgGuanshaAppliedEvent(long FrameId, int OwnerSeat, int ActualTurn,
    int ReplacedCount, int GainedCount, int DistinctNames) : IGameEvent;
public sealed record ShiLgJiYuCostPaidEvent(long FrameId, int OwnerSeat, int ActualTurn, long PhaseId, int CardId) : IGameEvent;
public sealed record ShiLgJiYuGainedEvent(long FrameId, int OwnerSeat, int ActualTurn, long PhaseId, int CardId,
    int GainOrdinal) : IGameEvent;

public enum ShiLgStage { JiYuCost = 1, JiYuPaid, JiYuGranted }

public sealed record ShiLgReceipt(string Operation, int ActualTurn, ShiLgStage Stage)
{
    public long PhaseId { get; init; }
    internal CardKind? CostKind { get; init; }
    public IReadOnlyList<int> GainedIds { get; init; } = [];
}

internal sealed record ShiLgPhaseUse(string Skill, int Turn, long Phase, int Paid,
    IReadOnlyList<int> Waiting, bool HasGains);

public sealed partial class CharacterState
{
    internal List<ShiLgPhaseUse>? JiYuUses { get; set; }
    internal (int Turn, int Extra)? GuanShaLimit { get; set; }
}

public sealed partial record ProgramSkillFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ShiLgReceipt? ShiLouGui { get; init; }
}

internal static class ShiLouGuiComposition
{
    internal const string GuanShaSkill = "mobile:shi-guansha";
    // Each phase starts with one use. The variants differ only in how
    // many complete sets may restore another activation in that phase.
    internal static int Refreshes(string skill) => skill switch
    {
        "card:test-shi-jiyu" => int.MaxValue,
        "card:elite-i-shi-jiyu" => 1,
        "mobile:shi-jiyu" => 2,
        _ => -1
    };
    internal const string GuanShaTrigger = "guansha-play-ending";
    internal const string JiYuActivation = "jiyu-use";
    internal const string ProgramAction = "mobile-shi-lou-gui";
    internal const string GuanShaReplaceReason = "skill-program.mobile:shi-guansha.replace";
    internal const string GuanShaGainReason = "skill-program.mobile:shi-guansha.gain";


    [ProgramCatalogValidation(68300)]
    internal static void ValidateProgram(string path, SkillProgram program)
    {
        if (program.Id == GuanShaSkill)
        {
            if (program.ViewAs.Count != 0 || program.Modifiers.Count != 0 || program.DamageModifiers.Count != 0 ||
                program.CardPolicies.Count != 0 || program.CardIdentities.Count != 0 || program.SkillGrants.Count != 0 ||
                program.Contributions.Count != 0 || program.BooleanStates.Count != 0 || program.Activations.Count != 0 ||
                program.Triggers is not
                [
                    { Id: GuanShaTrigger, Window: SkillProgramTriggerWindow.PlayEnding, Subject: SkillProgramTriggerSubject.Owner,
                        TurnOwnerScope: SkillProgramTurnOwnerScope.Own, Optional: true, IsSkillInvocation: true,
                        UsageScope: SkillUsageScope.Game, UsageLimit: 1,
                        Effects: [{ Op: SkillProgramEffectOp.ResolveShiLgGuanSha, Target: SkillProgramEffectTarget.Owner }] }
                ])
                throw new InvalidOperationException(path +
                    ": GuanSha requires exactly its once-per-game own play-ending trigger resolving the owner operation.");
            return;
        }
        if (Refreshes(program.Id) < 0)
        {
            if (program.Activations.SelectMany(a => a.Effects).Concat(program.Triggers.SelectMany(t => t.Effects))
                .Any(effect => effect.Op is SkillProgramEffectOp.ResolveShiLgJiYu or SkillProgramEffectOp.ResolveShiLgGuanSha))
                throw new InvalidOperationException($"{path}: unknown Shi Lou Gui program.");
            return;
        }
        if (program.ViewAs.Count != 0 || program.Modifiers.Count != 0 || program.DamageModifiers.Count != 0 ||
            program.CardPolicies.Count != 0 || program.CardIdentities.Count != 0 || program.SkillGrants.Count != 0 ||
            program.Contributions.Count != 0 || program.BooleanStates.Count != 0 || program.Triggers.Count != 0 ||
            program.Activations is not [{ Id: JiYuActivation, MinCards: 0, MaxCards: 0, MinTargets: 0, MaxTargets: 0,
                TargetKind: SkillProgramTargetKind.AnyLiving, UsesPerTurn: null, UsesPerPhase: null, UsesPerGame: null,
                Effects: [{ Op: SkillProgramEffectOp.ResolveShiLgJiYu, Target: SkillProgramEffectTarget.Owner }] }])
            throw new InvalidOperationException(path +
                ": JiYu requires exactly its unlimited targetless play activation with its own phase refresh allowance.");
    }
}

internal interface IShiLouGuiHost
{
    SkillProgramStepOutcome ResolveGuanSha(ProgramSkillFrame frame);
    SkillProgramStepOutcome ResolveJiYu(ProgramSkillFrame frame);
}

internal sealed class ResolveShiLgGuanShaDescriptor : ProgramOperationDescriptorBase
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveShiLgGuanSha;
    public override ISkillProgramEffectHandler Handler { get; } = new ShiLgHandler(SkillProgramEffectOp.ResolveShiLgGuanSha);
    public override SkillProgramEffect Parse(ProgramOperationNodeReader r) => ParseOwnerAlways(r);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(1));
    public override ProgramFactRequirements FactRequirements => new();
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) => [];
}

internal sealed class ResolveShiLgJiYuDescriptor : ProgramOperationDescriptorBase
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveShiLgJiYu;
    public override ISkillProgramEffectHandler Handler { get; } = new ShiLgHandler(SkillProgramEffectOp.ResolveShiLgJiYu);
    public override SkillProgramEffect Parse(ProgramOperationNodeReader r) => ParseOwnerAlways(r);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.DiscardSelected,
        static (_, context) => context.PublicControlValue(1));
    public override ProgramFactRequirements FactRequirements => new(Activated:
        ProgramTrackedFact.ActualCardUseHistory | ProgramTrackedFact.ActualDiscardRecoveryPhase |
        ProgramTrackedFact.NativeActionAppearance | ProgramTrackedFact.NativeLogicalDiscard);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) => [];
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
}

internal sealed class ShiLgHandler(SkillProgramEffectOp op) : ISkillProgramEffectHandler
{
    public SkillProgramEffectOp Op => op;
    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat, ISkillProgramEffectHost host) => op switch
    {
        SkillProgramEffectOp.ResolveShiLgGuanSha => host.GetCapability<IShiLouGuiHost>().ResolveGuanSha(frame),
        _ => host.GetCapability<IShiLouGuiHost>().ResolveJiYu(frame),
    };
}
