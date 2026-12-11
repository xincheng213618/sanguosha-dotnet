using System.Text.Json.Serialization;

namespace CardGame.Core;

internal enum ShiSsZhujiReward { Draw, Recover, Armor }

public sealed partial class SkillProgramEffect
{
    internal IReadOnlyList<ShiSsZhujiReward> ZhujiRewards { get; init; } = ShiSunShaoComposition.MobileZhujiRewards;
}

public sealed record ShiSsGanjueIssuedEvent(long FrameId, int OwnerSeat, int ActualTurn, long UseId,
    long ActionId, int EquipmentCardId, Suit StrikeSuit, int TargetSeat) : IGameEvent;
public sealed record ShiSsGanjueSettledEvent(long FrameId, int OwnerSeat, int ActualTurn, long UseId,
    int TargetSeat, bool Damaged) : IGameEvent;
public sealed record ShiSsZhujiDiscardedEvent(long FrameId, int OwnerSeat, int ActualTurn, int ChosenCardId,
    Suit Suit, int DiscardedCount) : IGameEvent;
public sealed record ShiSsZhujiEquippedEvent(long FrameId, int OwnerSeat, int ActualTurn, int GainedCardId,
    int? ReplacedCardId) : IGameEvent;
public sealed record ShiSsZhujiBonusEvent(long FrameId, int OwnerSeat, int ActualTurn, string Choice,
    int Amount) : IGameEvent;

public enum ShiSsStage
{
    GanjueMaterial = 0, GanjueIssued = 1, ZhujiAsk = 2, ZhujiHand = 3, ZhujiBonus = 4, ZhujiRecovery = 5, GanjueIssuing = 6,
    ZhujiDiscardChildren = 7, ZhujiGainChildren = 8, ZhujiEquipmentUse = 9, ZhujiEquipmentChildren = 10,
    ZhujiDrawing = 11, ZhujiDrawChildren = 12
}

public sealed record ShiSsReceipt(string Operation, int ActualTurn, ShiSsStage Stage)
{
    public Suit StrikeSuit { get; init; }
    public int EquipmentCardId { get; init; }
    public long UseId { get; init; }
    public bool Damaged { get; init; }
    public int ChosenCardId { get; init; }
    public int DiscardedCount { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? RecoveryAttemptId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Recovered { get; init; }
}

public sealed partial record ProgramSkillFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ShiSsReceipt? SunShao { get; init; }
}

internal static class ShiSunShaoComposition
{
    internal const string GanjueSkill = "mobile:shi-ganjue";
    internal const string ZhujiSkill = "mobile:shi-zhuji";
    internal const string EliteZhujiSkill = "card:elite-i-shi-zhuji";
    internal const string GanjueActivation = "ganjue-use";
    internal const string ZhujiTrigger = "zhuji-play-ending";
    internal const string ProgramAction = "mobile-shi-sun-shao";
    internal static CardMoveReason ZhujiDiscardReason(string skillId) => new($"skill-program.{skillId}.discard");
    internal static CardMoveReason ZhujiGainReason(string skillId) => new($"skill-program.{skillId}.gain");
    internal static CardMoveReason ZhujiDrawReason(string skillId) => new($"skill-program.{skillId}.bonus-draw");

    internal static IReadOnlyList<ShiSsZhujiReward> MobileZhujiRewards { get; } =
        Array.AsReadOnly(new[] { ShiSsZhujiReward.Draw, ShiSsZhujiReward.Recover, ShiSsZhujiReward.Armor });
    private static IReadOnlyList<ShiSsZhujiReward> EliteZhujiRewards { get; } =
        Array.AsReadOnly(new[] { ShiSsZhujiReward.Draw, ShiSsZhujiReward.Recover });
    internal static bool IsZhuji(string skillId) => skillId is ZhujiSkill or EliteZhujiSkill;

    [ProgramCatalogValidation(68400)]
    internal static void ValidateProgram(string path, SkillProgram program)
    {
        if (program.Id == GanjueSkill)
        {
            if (program.ViewAs.Count != 0 || program.Modifiers.Count != 0 || program.DamageModifiers.Count != 0 ||
                program.CardPolicies.Count != 0 || program.CardIdentities.Count != 0 || program.SkillGrants.Count != 0 ||
                program.Contributions.Count != 0 || program.BooleanStates.Count != 0 || program.Triggers.Count != 0 ||
                program.Activations is not [{ Id: GanjueActivation, MinCards: 0, MaxCards: 0, MinTargets: 1, MaxTargets: 1,
                    TargetKind: SkillProgramTargetKind.OtherLiving, UsesPerTurn: null, UsesPerPhase: 1, UsesPerGame: null,
                    Effects: [{ Op: SkillProgramEffectOp.ResolveShiSsGanjue, Target: SkillProgramEffectTarget.Owner }] }])
                throw new InvalidOperationException(path +
                    ": GanJue requires exactly its once-per-play-phase activation selecting one other living target at start.");
            return;
        }
        if (!IsZhuji(program.Id)) return;
        var expectedRewards = program.Id == EliteZhujiSkill ? EliteZhujiRewards : MobileZhujiRewards;
        if (program.ViewAs.Count != 0 || program.Modifiers.Count != 0 || program.DamageModifiers.Count != 0 ||
            program.CardPolicies.Count != 0 || program.CardIdentities.Count != 0 || program.SkillGrants.Count != 0 ||
            program.Contributions.Count != 0 || program.BooleanStates.Count != 0 || program.Activations.Count != 0 ||
            program.Triggers is not
            [
                { Id: ZhujiTrigger, Window: SkillProgramTriggerWindow.PlayEnding, Subject: SkillProgramTriggerSubject.Owner,
                    TurnOwnerScope: SkillProgramTurnOwnerScope.Own, Optional: false, IsSkillInvocation: false,
                    Effects: [{ Op: SkillProgramEffectOp.ResolveShiSsZhuji, Target: SkillProgramEffectTarget.Owner } effect] }
            ] || !effect.ZhujiRewards.SequenceEqual(expectedRewards))
            throw new InvalidOperationException(path +
                ": ZhuJi requires its own play-ending trigger and the edition's ordered reward choices.");
    }
}

internal interface IShiSunShaoHost
{
    SkillProgramStepOutcome ResolveGanjue(ProgramSkillFrame frame);
    SkillProgramStepOutcome ResolveZhuji(ProgramSkillFrame frame);
}

internal sealed class ResolveShiSsGanjueDescriptor : ProgramOperationDescriptorBase
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveShiSsGanjue;
    public override ISkillProgramEffectHandler Handler { get; } = new ShiSsHandler(SkillProgramEffectOp.ResolveShiSsGanjue);
    public override SkillProgramEffect Parse(ProgramOperationNodeReader r) => ParseOwnerAlways(r);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.UseSelectedCardsAs,
        static (_, context) => context.PublicControlValue(2));
    public override ProgramFactRequirements FactRequirements => new();
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) => [];
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
}

internal sealed class ResolveShiSsZhujiDescriptor : ProgramOperationDescriptorBase
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveShiSsZhuji;
    public override ISkillProgramEffectHandler Handler { get; } = new ShiSsHandler(SkillProgramEffectOp.ResolveShiSsZhuji);
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target", "condition", "rewards");
        var effect = new SkillProgramEffect(Op, FilterBoundCardsProgramOperationDescriptor.Owner(reader), 0, reader.Condition())
        {
            ZhujiRewards = reader.OptionalEnumArray<ShiSsZhujiReward>("rewards") ?? ShiSunShaoComposition.MobileZhujiRewards
        };
        RequireAlways(effect, reader.Path);
        return effect;
    }
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.DiscardSelected,
        static (_, context) => context.PublicControlValue(1));
    public override ProgramFactRequirements FactRequirements => new();
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) => [];
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
}

internal sealed class ShiSsHandler(SkillProgramEffectOp op) : ISkillProgramEffectHandler
{
    public SkillProgramEffectOp Op => op;
    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat, ISkillProgramEffectHost host) => op switch
    {
        SkillProgramEffectOp.ResolveShiSsGanjue => host.GetCapability<IShiSunShaoHost>().ResolveGanjue(frame),
        _ => host.GetCapability<IShiSunShaoHost>().ResolveZhuji(frame),
    };
}
