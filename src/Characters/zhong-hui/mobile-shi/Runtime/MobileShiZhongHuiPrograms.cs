using System.Text.Json.Serialization;

namespace CardGame.Core;

public sealed record ShiZhHuiSiziActivatedEvent(long FrameId, CardConversionSource Source, string GameplayHash,
    int ActualTurn, int Ordinal, int Consumed, int OwnerHp) : IGameEvent;
public sealed record ShiZhHuiSiziElapsedEvent(int ActivationOrdinal, int Elapsed) : IGameEvent;
public sealed record ShiZhHuiSiziExpiredEvent(int ActivationOrdinal, string Cause) : IGameEvent;
public sealed record ShiZhHuiSlashUsedEvent(int TurnNumber, int TurnOwnerSeat, int ActorSeat) : IGameEvent;
public sealed record ShiZhHuiDeathRecordedEvent(int RoundNumber, int VictimSeat) : IGameEvent;
public sealed record ShiZhHuiXiezhiOverflowEvent(long FrameId, int OwnerSeat, int Excess, int Total) : IGameEvent;
public sealed record ShiZhHuiWeightedXiezhiOverflowEvent(long FrameId, CardConversionSource Source,
    long HpChangeId, int Excess, int Amount, int Total) : IGameEvent;
public sealed record ShiZhHuiYunanAwakenedEvent(long FrameId, CardConversionSource Source, string GameplayHash,
    int ActualTurn, int VictimSeat, int Level, string FactionId) : IGameEvent, IProgramAwakeningAcceptedEvent
{
    bool IProgramAwakeningAcceptedEvent.MatchesAwakening(int ownerSeat, string skillId) =>
        ShiZhHuiComposition.IsYunanSkill(skillId) && Source.OwnerSeat == ownerSeat && Source.SkillId == skillId &&
        Source.BindingId == ShiZhHuiComposition.YunanTrigger;
}

public sealed record ShiZhHuiReceipt(string Operation, int ActualTurn, int Stage = 0, int TargetSeat = -1)
{
    public CardConversionSource? Source { get; init; }
    public string GameplayHash { get; init; } = "";
    public int Consumed { get; init; }
    public int Ordinal { get; init; }
    public long DyingFrameId { get; init; }
    public IReadOnlyList<int>? Victims { get; init; }
    public int VictimCursor { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ShiZhHuiSiziActivatedEvent? SpringAutumnActivation { get; init; }
}

public sealed partial record ProgramSkillFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ShiZhHuiReceipt? ShiZhHui { get; init; }
}

public sealed partial class CharacterState
{
    internal int SpringAutumnShiZhHuiXiezhiLimitBonus { get; set; }
    internal Dictionary<int, SpringAutumnSiziDuration> SpringAutumnSiziDurations { get; } = [];
}

internal sealed record SpringAutumnSiziDuration(ShiZhHuiSiziActivatedEvent Activation, int RemainingEndings);

internal static class ShiZhHuiComposition
{
    internal const string SiziSkill = "mobile:shi-sizi";
    internal const string SpringAutumnSiziSkill = "card:spring-autumn-shi-sizi";
    internal const string XiezhiSkill = "mobile:shi-xiezhi";
    internal const string SpringAutumnXiezhiSkill = "card:spring-autumn-shi-xiezhi";
    internal const string YunanSkill = "mobile:shi-yunan";
    internal const string KeChangSkill = "mobile:shi-kechang";
    internal const string SpringAutumnYunanSkill = "card:spring-autumn-shi-yunan";
    internal const string SpringAutumnKechangSkill = "card:spring-autumn-shi-kechang";
    internal const string SpringAutumnUpgradedKechangSkill = "card:spring-autumn-shi-kechang-upgraded";
    internal const string SpringAutumnYunanUsage = "yunan-awakening";
    internal const string SiziActivation = "burn-charge";
    internal const string SiziInitialTrigger = "initial-charge";
    internal const string SiziEndingTrigger = "sizi-turn-ending";
    internal const string XiezhiTrigger = "health-gain";
    internal const string YunanTrigger = "awaken-on-dying";
    internal const string SiziProgramAction = "mobile-shi-sizi";
    internal const string SiziEndingDrawReason = "skill-program.mobile:shi-sizi.ending-draw";
    internal const string SiziEndingLossReason = "skill-program.mobile:shi-sizi.ending-loss";
    internal const string SiziChargeReason = "skill-program.mobile:shi-sizi.consume";
    internal const string SpringAutumnSiziInitialReason = "skill-program." + SpringAutumnSiziSkill + ".initial-charge";
    internal const string SpringAutumnSiziChargeReason = "skill-program." + SpringAutumnSiziSkill + ".consume";
    internal const string SpringAutumnSiziEndingDrawReason = "skill-program." + SpringAutumnSiziSkill + ".ending-draw";
    internal const string XiezhiChargeReason = "skill-program.mobile:shi-xiezhi.gain";
    internal const string SpringAutumnXiezhiChargeReason = "skill-program." + SpringAutumnXiezhiSkill + ".gain";
    internal const int ChargeCapacity = 4;

    [ProgramCatalogValidation(67700)]
    internal static void ValidateProgram(string path, SkillProgram program)
    {
        if (IsSiziSkill(program.Id))
        {
            var validTriggers = program.Id == SiziSkill
                ? program.Triggers is [var ending] && IsSiziEnding(ending)
                : program.Triggers is
                    [{ Id: SiziInitialTrigger, Window: SkillProgramTriggerWindow.TurnStartBeforeNormalFlow,
                       Subject: SkillProgramTriggerSubject.Owner, TurnOwnerScope: SkillProgramTurnOwnerScope.AnyLiving,
                       Optional: false, IsSkillInvocation: false, UsageScope: SkillUsageScope.Game, UsageLimit: 1,
                       Effects: [{ Op: SkillProgramEffectOp.ResolveShiZhHuiSizi, Target: SkillProgramEffectTarget.Owner }] },
                     var springAutumnEnding] && IsSiziEnding(springAutumnEnding);
            if (program.ViewAs.Count != 0 || program.Modifiers.Count != 0 || program.DamageModifiers.Count != 0 ||
                program.CardPolicies.Count != 0 || program.CardIdentities.Count != 0 || program.SkillGrants.Count != 0 ||
                program.Contributions.Count != 0 || program.BooleanStates.Count != 0 ||
                program.Activations is not [{ Id: SiziActivation, MinCards: 0, MaxCards: 0, MinTargets: 0, MaxTargets: 0,
                    TargetKind: SkillProgramTargetKind.AnyLiving, UsesPerPhase: 1, UsesPerTurn: null, UsesPerGame: null }] ||
                program.Activations[0].Effects is not [{ Op: SkillProgramEffectOp.ResolveShiZhHuiSizi, Target: SkillProgramEffectTarget.Owner }] ||
                !validTriggers)
                throw new InvalidOperationException(path + ": Sizi requires its burn-charge activation and its edition's automatic triggers.");
            return;
        }
        if (program.Id is XiezhiSkill or SpringAutumnXiezhiSkill)
        {
            if (program.ViewAs.Count != 0 || program.Modifiers.Count != 0 || program.DamageModifiers.Count != 0 ||
                program.CardPolicies.Count != 0 || program.CardIdentities.Count != 0 || program.SkillGrants.Count != 0 ||
                program.Contributions.Count != 0 || program.BooleanStates.Count != 0 || program.Activations.Count != 0 ||
                program.Triggers is not [{ Id: XiezhiTrigger, Window: SkillProgramTriggerWindow.AfterHealthChanged,
                    Subject: SkillProgramTriggerSubject.Owner, Optional: false, IsSkillInvocation: false }] ||
                program.Triggers[0].Effects is not [{ Op: SkillProgramEffectOp.ResolveShiZhHuiXiezhi, Target: SkillProgramEffectTarget.Owner }] ||
                program.Id == SpringAutumnXiezhiSkill &&
                    program.Triggers[0].HpChangeOccurrence != SkillProgramHpChangeOccurrence.PerEvent)
                throw new InvalidOperationException(path + ": Xiezhi requires exactly its locked after-health-change trigger.");
            return;
        }
        if (IsYunanSkill(program.Id))
        {
            var springAutumn = program.Id == SpringAutumnYunanSkill;
            if (program.ViewAs.Count != 0 || program.Modifiers.Count != 0 || program.DamageModifiers.Count != 0 ||
                program.CardPolicies.Count != 0 || program.CardIdentities.Count != 0 || program.SkillGrants.Count != 0 ||
                program.Contributions.Count != 0 || program.BooleanStates.Count != 0 || program.Activations.Count != 0 ||
                program.Triggers is not [{ Id: YunanTrigger, Window: SkillProgramTriggerWindow.DyingEntering,
                    Subject: SkillProgramTriggerSubject.Any, Optional: false } trigger] ||
                trigger.IsSkillInvocation != springAutumn ||
                springAutumn && (trigger.UsageScope != SkillUsageScope.Game || trigger.UsageLimit != 1 ||
                    trigger.NamedUsageGroup != SpringAutumnYunanUsage) ||
                program.Triggers[0].Effects is not [{ Op: SkillProgramEffectOp.ResolveShiZhHuiYunan, Target: SkillProgramEffectTarget.Owner }])
                throw new InvalidOperationException(path + ": Yunan requires exactly its dying-entry awakening trigger.");
            return;
        }
        if (program.Id != KeChangSkill) return;
        if (!program.LordSkillProjection || program.ViewAs.Count != 0 || program.Modifiers.Count != 0 ||
            program.DamageModifiers.Count != 0 || program.CardPolicies.Count != 0 || program.CardIdentities.Count != 0 ||
            program.SkillGrants.Count != 0 || program.Contributions.Count != 0 || program.BooleanStates.Count != 0 ||
            program.Activations.Count != 0 || program.Triggers.Count != 0)
            throw new InvalidOperationException(path + ": Kechang is a locked lord passive evaluated by its runtime rules.");
    }

    internal static bool IsSiziSkill(string skillId) => skillId is SiziSkill or SpringAutumnSiziSkill;

    private static bool IsSiziEnding(SkillProgramTrigger trigger) => trigger is
        { Id: SiziEndingTrigger, Window: SkillProgramTriggerWindow.TurnEnding,
          Subject: SkillProgramTriggerSubject.Owner, TurnOwnerScope: SkillProgramTurnOwnerScope.AnyLiving,
          Optional: false, IsSkillInvocation: false,
          Effects: [{ Op: SkillProgramEffectOp.ResolveShiZhHuiSiziEnding, Target: SkillProgramEffectTarget.Owner }] };

    internal static bool IsYunanSkill(string skillId) => skillId is YunanSkill or SpringAutumnYunanSkill;
}

internal interface IShiZhHuiHost
{
    SkillProgramStepOutcome ResolveSizi(ProgramSkillFrame frame);
    SkillProgramStepOutcome ResolveSiziEnding(ProgramSkillFrame frame);
    SkillProgramStepOutcome ResolveXiezhi(ProgramSkillFrame frame);
    SkillProgramStepOutcome ResolveYunan(ProgramSkillFrame frame);
}

internal sealed class ResolveShiZhHuiSiziDescriptor : ProgramOperationDescriptorBase
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveShiZhHuiSizi;
    public override ISkillProgramEffectHandler Handler { get; } = new ShiZhHuiHandler(SkillProgramEffectOp.ResolveShiZhHuiSizi);
    public override SkillProgramEffect Parse(ProgramOperationNodeReader r) => ParseOwnerAlways(r);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(1));
    public override ProgramFactRequirements FactRequirements => new(Activated: ProgramTrackedFact.NativeLogicalDiscard,
        Triggered: ProgramTrackedFact.NativeLogicalDiscard);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) => [];
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
}

internal sealed class ResolveShiZhHuiSiziEndingDescriptor : ProgramOperationDescriptorBase
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveShiZhHuiSiziEnding;
    public override ISkillProgramEffectHandler Handler { get; } = new ShiZhHuiHandler(SkillProgramEffectOp.ResolveShiZhHuiSiziEnding);
    public override SkillProgramEffect Parse(ProgramOperationNodeReader r) => ParseOwnerAlways(r);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(1));
    public override ProgramFactRequirements FactRequirements => new(Activated: ProgramTrackedFact.NativeLogicalDiscard,
        Triggered: ProgramTrackedFact.NativeLogicalDiscard);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.TurnEnding)];
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Automatic;
}

internal sealed class ResolveShiZhHuiXiezhiDescriptor : ProgramOperationDescriptorBase
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveShiZhHuiXiezhi;
    public override ISkillProgramEffectHandler Handler { get; } = new ShiZhHuiHandler(SkillProgramEffectOp.ResolveShiZhHuiXiezhi);
    public override SkillProgramEffect Parse(ProgramOperationNodeReader r) => ParseOwnerAlways(r);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(1));
    public override ProgramFactRequirements FactRequirements => new(Activated: ProgramTrackedFact.NativeLogicalDiscard,
        Triggered: ProgramTrackedFact.NativeLogicalDiscard);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.AfterHealthChanged)];
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Automatic;
}

internal sealed class ResolveShiZhHuiYunanDescriptor : ProgramOperationDescriptorBase, IAwakeningBindingOperation
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveShiZhHuiYunan;
    public override ISkillProgramEffectHandler Handler { get; } = new ShiZhHuiHandler(SkillProgramEffectOp.ResolveShiZhHuiYunan);
    public override SkillProgramEffect Parse(ProgramOperationNodeReader r) => ParseOwnerAlways(r);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Recover,
        static (_, context) => context.PublicControlValue(1));
    public override ProgramFactRequirements FactRequirements => new(Activated: ProgramTrackedFact.NativeLogicalDiscard,
        Triggered: ProgramTrackedFact.NativeLogicalDiscard);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.DyingEntering)];
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Automatic;
}

internal sealed class ShiZhHuiHandler(SkillProgramEffectOp op) : ISkillProgramEffectHandler
{
    public SkillProgramEffectOp Op => op;
    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat, ISkillProgramEffectHost host) => op switch
    {
        SkillProgramEffectOp.ResolveShiZhHuiSizi => host.GetCapability<IShiZhHuiHost>().ResolveSizi(frame),
        SkillProgramEffectOp.ResolveShiZhHuiSiziEnding => host.GetCapability<IShiZhHuiHost>().ResolveSiziEnding(frame),
        SkillProgramEffectOp.ResolveShiZhHuiXiezhi => host.GetCapability<IShiZhHuiHost>().ResolveXiezhi(frame),
        _ => host.GetCapability<IShiZhHuiHost>().ResolveYunan(frame),
    };
}
