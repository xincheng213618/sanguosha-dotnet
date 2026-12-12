using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal interface ISoleTargetAlternatives : IProgramSelectionQuery
{
    IReadOnlyList<int> LegalTargets(CardUseFrame use);
}

// Resolve alternatives for an issued use. Its materials may already be in
// Processing and its normal use allowance may already have been spent.
[ProgramRuntimeModule, ProgramCapability]
internal sealed class SoleTargetAlternatives(IMatchParticipantStateAccess participants,
    CoreGameEngineCardUseModulesEntries restrictions, CoreGameEngineDesignatedExtraTargetsEntries designated,
    CoreGameEngineUniqueLeaderTrickTargetsEntries tricks, CoreNativeBorrowedSwordEntries borrowed,
    CorePhysicalOwnedCardQueriesEntries cards, CoreForeignEquipmentDiscardPoliciesEntries discards,
    CoreDirectedTurnCardPoliciesEntries directed, CoreNativeDamagePoliciesEntries damage,
    CoreGameEngineDeckEquipmentProgramsEntries shields, CoreActualTurnsEntries turns,
    CoreGameEngineProgramCardPoliciesEntries policies, CoreGameEngineDirectedCardPolicyQueriesEntries exemptions,
    CoreGameEngineRuleQueriesEntries rules, CoreNativeRuleQueriesEntries distance,
    CoreGameEngineProvenanceCardPoliciesEntries provenance, CoreGameEngineGrantedEntityPhasesEntries granted,
    CoreGameEngineGuanduCardsEntries guandu) : ISoleTargetAlternatives
{
    public IReadOnlyList<int> LegalTargets(CardUseFrame use)
    {
        if (use.Action is not { Type: CardActionType.Use } action || use.SourceSeat != action.ActorSeat ||
            use.CardKind != action.EffectiveKind || (uint)use.SourceSeat >= (uint)participants.Players.Count ||
            !action.TargetSeats.SequenceEqual(use.TargetSeats) ||
            use.CardKind is CardKind.Dodge or CardKind.Nullification or CardKind.Poison ||
            CardCatalog.Get(use.CardKind).CategoryName is not ("基本牌" or "锦囊牌"))
            return [];

        // Borrowed Sword designates its weapon holder. The second seat remains
        // the required Slash victim, not an independent alternative.
        if (use.TargetSeats.Count != (use.CardKind == CardKind.BorrowedSword ? 2 : 1) ||
            use.TargetSeats.Any(seat => (uint)seat >= (uint)participants.Players.Count))
            return [];
        var original = use.TargetSeats[0];
        if (!participants.At(original).IsAlive) return [];

        // A self-use or an already expanded group with only one recipient has
        // no freely selectable new seat. Keep its original permission intact.
        if (use.CardKind is CardKind.Peach or CardKind.Alcohol or CardKind.RealgarWine or CardKind.DrawTwo or
            CardKind.Lightning or CardKind.SowBeans or CardKind.BeamSwap or CardKind.WenheChaos or
            CardKind.BarbarianAssault or CardKind.ArrowBarrage or CardKind.PeachGarden or CardKind.FiveGrains or
            CardKind.AllianceFeast or CardKind.ReturnSoul or CardKind.StriveUpstream)
            return [original];

        var actor = participants.At(use.SourceSeat);
        if (!actor.IsAlive || restrictions.IsCardUseForbidden(actor.Seat, use.CardKind, CardActionType.Use,
                ignoreIssuedPlayBan: true, existingUseFrameId: use.Id))
            return [original];
        var selfOnly = restrictions.HasTurnCardTargetRestriction(actor.Seat, SkillProgramCardTargetRestriction.SelfOnly);
        return participants.Players.Where(target => target.Seat == original ||
                target.IsAlive && (!selfOnly || target.Seat == actor.Seat) && CanReplace(use, actor, target))
            .Select(target => target.Seat).Order().ToArray();
    }

    private bool CanReplace(CardUseFrame use, CharacterState actor, CharacterState target)
    {
        switch (use.CardKind)
        {
            case CardKind.BorrowedSword:
                return designated.CanBeDistanceFreeDesignatedTarget(use, target) &&
                    borrowed.IsLegalBorrowedSwordSlashTarget(target, participants.At(use.TargetSeats[1]));
            case CardKind.Snatch:
                return tricks.CanBeUniqueLeaderTrickTarget(use, target);
            case CardKind.Dismantlement:
                return designated.CanBeDistanceFreeDesignatedTarget(use, target) &&
                    (cards.GetHand(target).Count != 0 || cards.GetJudgment(target).Count != 0 ||
                     cards.GetEquipment(target).Any(card => !discards.IsForeignEquipmentDiscardPrevented(
                         actor.Seat, card, CardLocation.Equipment(target.Seat), OwnedCardMoveIntent.Discard)));
            case CardKind.Indulgence:
            case CardKind.SupplyShortage:
                return AllowsOther(use, target) && !target.JudgmentAreaAbolished &&
                    !turns.HasJudgmentEffectiveCard(target, use.CardKind) &&
                    !policies.HasCardPolicy(target, SkillProgramCardPolicyKind.ProhibitDelayedTrickTarget) &&
                    (use.CardKind == CardKind.Indulgence || InSupplyShortageRange(use, actor, target));
            case CardKind.MantianGuohai:
                return AllowsOther(use, target) && cards.HasTargetCard(target);
            case CardKind.TransplantWood:
                return AllowsOther(use, target) &&
                    (cards.GetHand(target).Count != 0 || cards.GetEquipment(target).Count != 0);
            case CardKind.UnitedEffort:
                return guandu.GuanduTargetChoices(actor, use.CardKind, use.Action!.EffectiveSuit,
                    CoreGameEngineDyingWindowSkillPoliciesRuntime.ActualTargetPolicyColor(use.Action))
                    .Any(team => team is [var only] && only == target.Seat);
            default:
                // This shared path retains normal Slash distance and the issued
                // use ID, conversion, effective rank and physical material IDs.
                return designated.CanBeAdditionalDamageCardTarget(use, target);
        }
    }

    private bool AllowsOther(CardUseFrame use, CharacterState target) =>
        target.Seat != use.SourceSeat &&
        !directed.IsDirectedCardTargetProhibited(use.SourceSeat, target.Seat, use.CardKind, use.Id) &&
        !damage.IsCardTargetProhibited(target, use.CardKind, use.Action!.EffectiveSuit ?? Suit.None,
            CoreGameEngineDyingWindowSkillPoliciesRuntime.ActualTargetPolicyColor(use.Action)) &&
        !shields.HasBeneficiarySuitShield(use.SourceSeat, target.Seat, use.Action.EffectiveSuit);

    private bool InSupplyShortageRange(CardUseFrame use, CharacterState actor, CharacterState target) =>
        distance.GetCombatDistance(actor.Seat, target.Seat) <= rules.GetCardUseDistanceLimit(actor, use.CardKind) ||
        exemptions.HasCardDistanceExemption(actor, target, use.CardKind, use.Id, physicalCardIds: use.PhysicalCardIds) ||
        policies.HasCardPolicy(actor, SkillProgramCardPolicyKind.IgnoreUseDistance, use.CardKind) ||
        provenance.HasIssuedProvenanceUseDistance(use.Id, actor.Seat) ||
        granted.HasIssuedGrantedPhaseEntityDistance(use.Id, actor.Seat);
}
