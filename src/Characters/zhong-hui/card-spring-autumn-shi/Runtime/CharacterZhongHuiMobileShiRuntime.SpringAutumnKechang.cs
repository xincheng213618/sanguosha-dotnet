#nullable enable

namespace CardGame.Core.EngineOwners;

internal sealed partial class CharacterZhongHuiMobileShiRuntime
{
    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, 67700)]
    internal void IssueSpringAutumnKechangResponseRule(IGameEvent payload)
    {
        const string skillId = ShiZhHuiComposition.SpringAutumnUpgradedKechangSkill;
        if (payload is not CardUseDeclaredEvent declared ||
            !CoreNativeCardClassificationsRuntime.IsSlashCard(declared.CardKind) ||
            !_coreTableSeatQueriesOperations.IsValidPlayerSeat(declared.SourceSeat) ||
            _coreMatchParticipantsPlayersAccess._players[declared.SourceSeat] is not { IsAlive: true } owner ||
            !HasSpringAutumnKechang(owner.Seat, skillId) ||
            _resolutionStackOperations._resolutionStack.OfType<CardUseFrame>()
                .SingleOrDefault(frame => frame.Id == declared.ResolutionId) is not { } use)
            return;

        var instance = _coreNationalSkillsOperations.GetRuntimeSkillInstanceId(owner, skillId);
        var source = new CardConversionSource(skillId, "declared-slash", owner.Seat, instance);
        if (use.ResponseRules?.Any(rule => rule.Source == source) != true)
            _issuedResponses.IssueResponseRule(use.Id, new(forbid: true, actorSeat: owner.Seat,
                skillName: "克昌", audience: ResponseRuleAudience.All, source: source));
    }
}
