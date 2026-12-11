namespace CardGame.Core;

// 符济 marks travel with the physical card: one fact per given card, replayed
// from the command journal. All use-time effects derive from these facts only.
public sealed record MobileShiFujiCardMarkedEvent(
    long FrameId, CardConversionSource Source, string GameplayHash, int OwnerSeat,
    int RecipientSeat, int CardId, CardKind Kind, Suit Suit) : IGameEvent;

public sealed record MobileShiFujiCardUsedEvent(
    long ActionId, int UserSeat, int CardId, CardKind Kind, CardKind Name, bool Empowered) : IGameEvent
{
    internal CardConversionSource? Source { get; init; }
}

public sealed record MobileShiFujiSuitGainIssuedEvent(
    long ActionId, int UserSeat, int CardId, Suit Suit, int GainedCardId, long MovementSequence) : IGameEvent;

public sealed record MobileShiFujiEmpowerIssuedEvent(long FrameId, int OwnerSeat) : IGameEvent
{
    internal CardConversionSource? Source { get; init; }
}

public sealed record MobileShiFujiDodgeDrawIssuedEvent(long ActionId, int UserSeat, int CardId, bool Empowered) : IGameEvent;

public sealed record MobileShiDaozhuanUseRecordedEvent(
    int OwnerSeat, CardKind Name, long ActionId, int TurnNumber, int RoundNumber, bool OwnerIsTurnPlayer) : IGameEvent;

internal static class MobileShiYuJiComposition
{
    internal const string FujiSkill = "mobile:shi-fuji";
    internal const string OverseasFujiSkill = "card:overseas-shi-fuji";
    internal const string EliteIVFujiSkill = "card:elite-iv-shi-fuji";
    internal const string DaozhuanSkill = "mobile:shi-daozhuan";
    internal const string FujiEmpoweredState = "fuji-empowered";
    internal const string FujiGiftActivation = "gift";
    internal const string FujiUseEffectsTrigger = "fuji-use-effects";
    internal const string FujiDodgeDrawTrigger = "fuji-dodge-draw";

    internal static CardKind Name(CardKind kind) =>
        RuntimeSkills.RuntimeRules_Mobile_Shi_Yu_Ji.NormalizedName(kind);

    internal static int FujiDodgeDrawCount(string skillId) => skillId switch
    {
        FujiSkill or OverseasFujiSkill => 1,
        EliteIVFujiSkill => 2,
        _ => throw new InvalidOperationException("Unknown Fuji Dodge reward source.")
    };

    private static bool IsSingleCommittedUse(SkillProgramTrigger trigger) =>
        trigger.Window == SkillProgramTriggerWindow.CardUseCommitted && trigger.Subject is null &&
        !trigger.Optional && !trigger.IsSkillInvocation && trigger.IncludeResponseUses && trigger.SingleActionInstance &&
        trigger.UsageScope is null && trigger.UsageLimit is null && trigger.DynamicUsageLimit is null &&
        trigger.NamedUsageGroup is null && trigger.MarkerCost is null && trigger.CardKinds.Count == 0 &&
        trigger.CardCategories.Count == 0 && trigger.RequireNoCardConversion is null;

    internal static bool IsFujiUseTrigger(SkillProgramTrigger trigger) =>
        IsSingleCommittedUse(trigger) && trigger.Id == FujiUseEffectsTrigger &&
        trigger.OwnerRelation == SkillProgramCardActionOwnerRelation.Observer && !trigger.AllowNoEventTarget &&
        trigger.SourceSkillId is null && trigger.SourceViewAsId is null &&
        trigger.Condition.Kind == SkillProgramTriggerConditionKind.Always && trigger.Effects is
        [{ Op: SkillProgramEffectOp.ResolveMobileShiFujiUseEffects, Target: SkillProgramEffectTarget.Owner,
            Condition.Kind: SkillProgramConditionKind.Always }];

    [ProgramCatalogValidation(67200)]
    internal static void ValidateProgram(string path, SkillProgram program)
    {
        if (program.Id is FujiSkill or OverseasFujiSkill or EliteIVFujiSkill)
        {
            if (program.ViewAs.Count != 0 || program.Modifiers.Count != 0 || program.DamageModifiers.Count != 0 ||
                program.CardPolicies.Count != 0 || program.CardIdentities.Count != 0 || program.SkillGrants.Count != 0 ||
                program.Contributions.Count != 0 || program.Activations is not [{ Id: FujiGiftActivation }] ||
                program.BooleanStates is not [{ Id: FujiEmpoweredState }] ||
                program.Triggers is not [{ Id: "empowered-expire" }, { Id: FujiUseEffectsTrigger }, { Id: FujiDodgeDrawTrigger }] ||
                !IsFujiGiftActivation(program.Activations[0], program.Id) ||
                !IsFujiUseTrigger(program.Triggers[1]) ||
                program.Triggers[2] is not { Window: SkillProgramTriggerWindow.CardResponseCompleted,
                    OwnerRelation: SkillProgramCardActionOwnerRelation.Observer, Subject: null, Optional: false,
                    SingleActionInstance: false, IncludeResponseUses: false, AllowNoEventTarget: false } ||
                program.Triggers[2].Effects is not [{ Op: SkillProgramEffectOp.ResolveMobileShiFujiDodgeDraw, Target: SkillProgramEffectTarget.Owner }])
                throw new InvalidOperationException(path + ": Fuji requires its version's give-then-mark activation, empowered state and exact use-effect triggers.");
            return;
        }
        if (program.Id != DaozhuanSkill) return;
        if (program.Modifiers.Count != 0 || program.DamageModifiers.Count != 0 || program.CardPolicies.Count != 0 ||
            program.CardIdentities.Count != 0 || program.SkillGrants.Count != 0 || program.Contributions.Count != 0 ||
            program.Activations.Count != 0 || program.BooleanStates.Count != 0 || program.Triggers.Count != 0 ||
            program.ViewAs.Count != 6 ||
            program.ViewAs.Select(rule => rule.OutputKind).Distinct().Count() != 6 ||
            program.ViewAs.Any(rule => rule.OutputKind is not (CardKind.Slash or CardKind.FireSlash or CardKind.ThunderSlash or
                CardKind.Dodge or CardKind.Peach or CardKind.Alcohol)) ||
            program.ViewAs.Any(rule => rule.InputCount != 1 || rule.VariableInputCount ||
                !rule.SourceZones.SequenceEqual([CardZoneKind.Hand, CardZoneKind.Equipment]) ||
                !rule.UseOnly || !rule.AllowSameKind || rule.UsesPerPhase is not null || rule.UsageGroup is not null ||
                rule.ExtendedUse || rule.UsesPerActualTurn is not null ||
                rule.ForPlay != (rule.OutputKind != CardKind.Dodge) || rule.ForResponse != (rule.OutputKind == CardKind.Dodge) ||
                rule.Condition.Kind != SkillProgramConditionKind.Always))
            throw new InvalidOperationException(path + ": Daozhuan requires exactly its six one-card basic conversions with native ledger quotas.");
    }

    private static bool IsFujiGiftActivation(SkillProgramActivation activation, string skillId) => skillId == FujiSkill
        ? activation.Effects is
            [{ Op: SkillProgramEffectOp.GiveSelected, Target: SkillProgramEffectTarget.SelectedTarget },
             { Op: SkillProgramEffectOp.ResolveMobileShiFujiGift, Target: SkillProgramEffectTarget.Owner, SourceBind: null, Amount: 0 }]
        : activation is { SelectedCardCountMatchesTargets: true, UsesPerPhase: 1, MinCards: 1, MinTargets: 1,
              TargetKind: SkillProgramTargetKind.OtherLiving, SourceZones: [CardZoneKind.Hand] } &&
          activation.Effects is
            [{ Op: SkillProgramEffectOp.CaptureSelectedCards, ResultBind: { } shown },
             { Op: SkillProgramEffectOp.RevealBoundCards, SourceBind: { } revealed },
             { Op: SkillProgramEffectOp.DistributeOwnedCards, TargetKind: SkillProgramTargetKind.OtherLiving,
                 SourceBind: { } distributed, ResultBind: { } delivered },
             { Op: SkillProgramEffectOp.ResolveMobileShiFujiGift, Target: SkillProgramEffectTarget.Owner,
                 SourceBind: { } received, Amount: var reward }] &&
          reward == (skillId == OverseasFujiSkill ? 2 : 1) &&
          shown == revealed && shown == distributed && delivered == received;
}

internal abstract class ShiFujiCommittedUseContract(string skillId) : IProgramCommittedUseContract
{
    public string SkillId => skillId;
    public bool AllowsSingleActionInstance => true;
    public void ValidateTrigger(SkillProgramTrigger trigger)
    {
        if (!MobileShiYuJiComposition.IsFujiUseTrigger(trigger))
            throw new InvalidOperationException("Fuji requires its exact compulsory single committed-use observer and native use-effect operation.");
    }
}

internal sealed class MobileShiFujiCommittedUseContract() : ShiFujiCommittedUseContract(MobileShiYuJiComposition.FujiSkill);
internal sealed class OverseasShiFujiCommittedUseContract() : ShiFujiCommittedUseContract(MobileShiYuJiComposition.OverseasFujiSkill);
internal sealed class EliteIVShiFujiCommittedUseContract() : ShiFujiCommittedUseContract(MobileShiYuJiComposition.EliteIVFujiSkill);

public interface IMobileShiYuJiProgramHost
{
    SkillProgramStepOutcome ResolveFujiGift(ProgramSkillFrame frame);
    SkillProgramStepOutcome ResolveFujiUseEffects(ProgramSkillFrame frame);
    SkillProgramStepOutcome ResolveFujiDodgeDraw(ProgramSkillFrame frame);
}

internal sealed class ResolveMobileShiFujiGiftDescriptor : ProgramOperationDescriptorBase
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveMobileShiFujiGift;
    public override ISkillProgramEffectHandler Handler { get; } = new MobileShiYuJiHandler(SkillProgramEffectOp.ResolveMobileShiFujiGift);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Gift,
        static (_, context) => context.PublicControlValue(2));
    public override SkillProgramEffect Parse(ProgramOperationNodeReader r)
    {
        if (!r.Has("amount") && !r.Has("sourceBind")) return ParseOwnerAlways(r);
        r.AllowOnly("op", "target", "amount", "sourceBind", "condition");
        var effect = new SkillProgramEffect(Op, FilterBoundCardsProgramOperationDescriptor.Owner(r),
            DrawProgramOperationDescriptor.Amount(r, 20), r.Condition(), sourceBind: r.RequiredIdentifier("sourceBind"));
        RequireAlways(effect, r.Path);
        return effect;
    }
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        effect.SourceBind is { } source ? [new ReadCardSet(source)] : [];
}

internal sealed class ResolveMobileShiFujiUseEffectsDescriptor : ProgramOperationDescriptorBase
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveMobileShiFujiUseEffects;
    public override ISkillProgramEffectHandler Handler { get; } = new MobileShiYuJiHandler(SkillProgramEffectOp.ResolveMobileShiFujiUseEffects);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (effect, context) => context.Draw(new(SkillProgramEffectOp.Draw, SkillProgramEffectTarget.Owner, 1, effect.Condition)));
    public override SkillProgramEffect Parse(ProgramOperationNodeReader r) => ParseOwnerAlways(r);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardUseCommitted)];
}

internal sealed class ResolveMobileShiFujiDodgeDrawDescriptor : ProgramOperationDescriptorBase
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveMobileShiFujiDodgeDraw;
    public override ISkillProgramEffectHandler Handler { get; } = new MobileShiYuJiHandler(SkillProgramEffectOp.ResolveMobileShiFujiDodgeDraw);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (effect, context) => context.Draw(new(SkillProgramEffectOp.Draw, SkillProgramEffectTarget.Owner, 1, effect.Condition)));
    public override SkillProgramEffect Parse(ProgramOperationNodeReader r) => ParseOwnerAlways(r);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardResponseCompleted)];
}

internal sealed class MobileShiYuJiHandler(SkillProgramEffectOp op) : ISkillProgramEffectHandler
{
    public SkillProgramEffectOp Op => op;
    public SkillProgramStepOutcome Execute(SkillProgramEffect e, ProgramSkillFrame f, int seat, ISkillProgramEffectHost host) => op switch
    {
        SkillProgramEffectOp.ResolveMobileShiFujiUseEffects => host.GetCapability<IMobileShiYuJiProgramHost>().ResolveFujiUseEffects(f),
        SkillProgramEffectOp.ResolveMobileShiFujiDodgeDraw => host.GetCapability<IMobileShiYuJiProgramHost>().ResolveFujiDodgeDraw(f),
        _ => host.GetCapability<IMobileShiYuJiProgramHost>().ResolveFujiGift(f)
    };
}
