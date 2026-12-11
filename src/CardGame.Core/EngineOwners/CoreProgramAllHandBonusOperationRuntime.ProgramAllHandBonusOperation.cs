#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreProgramAllHandBonusOperationRuntime
{
    internal bool BypassesSlashLimitBySuit(CharacterState owner, Card card, CardKind effectiveKind) => CoreNativeCardClassificationsRuntime.IsSlashCard(effectiveKind) && _coreBoundDiscardSlashBenefitsOperations.HasTurnSlashSuitAllowance(owner.Seat, _coreNativeCardAppearanceOperations.EffectiveSuit(owner, card)) || _coreAlternatingSuitAndCompletedTopOperations.HasPhaseSuitAllowance(owner, card) || _coreProgramCardPoliciesOperations.CardPolicies(owner, SkillProgramCardPolicyKind.BypassSlashLimitBySuit, effectiveKind).Any(item => item.Policy.InputSuit == _coreNativeCardAppearanceOperations.EffectiveSuit(owner, card));
    internal bool CanUsePeachToRescue(int responderSeat, int victimSeat)
    {
        if (!_characterLuMengMouMobileOperations.IsMouLuMengPeachRescueAllowed(responderSeat) ||
            !_characterSimaYiHappyGodOperations.Value.AllowsHappySimaPeach(responderSeat))
            return false;
        if (responderSeat == victimSeat)
            return !_coreHandComparisonOperations.HasSelfCardTargetProhibition(responderSeat);

        var players = _coreMatchParticipantsPlayersAccess._players;
        if (_coreProgramCardPoliciesOperations.HasCardPolicy(players[victimSeat], SkillProgramCardPolicyKind.DyingSelfRescueOnly, CardKind.Peach))
            return false;

        var turnOwnerSeat = _coreActualTurnProgressCurrentSeatAccess._currentSeat;
        if (responderSeat != turnOwnerSeat && players[turnOwnerSeat].IsAlive &&
            _coreProgramCardPoliciesOperations.HasCardPolicy(players[turnOwnerSeat], SkillProgramCardPolicyKind.ExclusiveDyingPeachRescue, CardKind.Peach))
            return false;

        int? distance = null;
        foreach (var (_, policy) in _coreProgramCardPoliciesOperations.CardPolicies(players[responderSeat],
                     SkillProgramCardPolicyKind.DyingPeachRescueMaximumDistance, CardKind.Peach))
        {
            distance ??= _coreNativeRuleQueriesOperations.GetCombatDistance(responderSeat, victimSeat);
            if (distance > policy.Value) return false;
        }
        return true;
    }
    [ProgramTargetRule(ProgramTargetRulePoint.SlashQuotaAfterLimit, 90)]
    internal bool SuitSlashQuotaAfterLimit(ProgramSlashQuotaQuery query) => query.PhysicalCard is not null && BypassesSlashLimitBySuit(query.Actor, query.PhysicalCard, query.Kind);
}
