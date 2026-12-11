#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterFuHuangHouClassicRuntime
{
    internal static bool IsClassicQiuyuanAid(string skillId) => skillId == "classic:qiuyuan";
    internal static bool RequiresNewSlashAidTarget(string skillId) => IsClassicQiuyuanAid(skillId) || skillId == "card:anniversary-jie-qiuyuan";
    internal static bool SameTypeAidIgnoresSlashDistance(string skillId) => RequiresNewSlashAidTarget(skillId) || skillId == "boundary:qiuyuan-mobile";
    internal static IReadOnlyList<CardZoneKind> SameTypeAidPaymentZones(string skillId) => IsClassicQiuyuanAid(skillId) ? [CardZoneKind.Hand] : [CardZoneKind.Hand, CardZoneKind.Equipment];
    internal static bool IsSameTypeAidPaymentKind(string skillId, CardKind paid, CardKind effective) => IsClassicQiuyuanAid(skillId) ? CoreNativeCardClassificationsRuntime.IsSlashCard(effective) && paid == CardKind.Dodge : CoreGameEngineSameTypeActualUseAidRuntime.IsSameTypeAidCard(paid, effective);
    internal static bool MatchesClassicQiuyuanAidContext(string skillId, int owner, ProgramSkillWindowContext context, SameTypeAidIdentity use) =>
        !RequiresNewSlashAidTarget(skillId) || CoreNativeCardClassificationsRuntime.IsSlashCard(use.EffectiveKind) &&
        use.ActorSeat != owner && use.OriginalOwnerTarget == owner && context.TargetSeat == owner &&
        (context.Window == SkillProgramTriggerWindow.CardUseTargetsFinalized
            ? context.CardUse?.EventTargetSeat == owner && context.Facts?.CardActionTargetIsOwner == true
            : context.Window == SkillProgramTriggerWindow.OtherActualUseTargeted &&
              context.ActualUseTarget is { ActionId: null, LegacyProducerProgramId: not null } legacy && legacy.TargetSeat == owner);
}
