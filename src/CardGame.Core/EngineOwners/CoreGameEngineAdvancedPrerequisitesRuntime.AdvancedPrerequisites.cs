#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreGameEngineAdvancedPrerequisitesRuntime
{
    internal bool AdvancedTriggerPrerequisites(CharacterState owner, string skillId, SkillProgramTrigger trigger)
    {
        foreach (var effect in trigger.Effects)
        {
            if (effect.Op == SkillProgramEffectOp.ReplaceSkillsOnAwakening &&
                ((!_awakeningOverrides.Granted(owner.Seat, skillId, trigger.Id) &&
                  _coreLordSkillProjectionsOperations.AdvancedOwnedSkillIds(owner).Count <= owner.MaxHp) ||
                 _replacementAwakeningUsage.WasConsumed(owner.Seat, skillId)))
                return false;
            if (effect.Op == SkillProgramEffectOp.ObtainDeckRankSum && (effect.Marker is not { } marker || owner.Markers.GetValueOrDefault(marker) <= _cardZonesOperations._cardZones.Count(CardLocation.DrawPile) || !RankSubsetSearch.CanComplete(_cardZonesOperations._cardZones.CardsAt(CardLocation.DrawPile).Select(card => card.Rank), effect.MaximumRankSum)))
                return false;
            if (effect.Op == SkillProgramEffectOp.DamageAfterDeckShuffle && !_corePlayCardHistoryOperations.EventsSinceLastBoundary(item => item is TurnStartedEvent).OfType<CardMovedEvent>().Any(item => item.Reason == CardMoveReasons.Reshuffle))
                return false;
            if (effect.Op == SkillProgramEffectOp.InheritWeapon && !_coreAdvancedWeaponsOperations.WeaponInheritanceCandidates(owner).Any())
                return false;
            if (effect.Op == SkillProgramEffectOp.ReclaimNamedWeapon &&
                _coreAdvancedWeaponsOperations.FindReclaimableNamedWeapon(owner.Seat, effect.OutputKind) is null)
                return false;
        }

        return true;
    }
}
