#nullable enable

namespace CardGame.Core.EngineOwners;

internal sealed partial class CharacterLouGuiMobileShiRuntime
{
    [ProgramPipelineHook(ProgramPipelinePhase.AppendNumericRuleContributions, 925800)]
    internal void GuanShaBonus(int seat, SkillRuleQuery query, List<RuleQueryContribution> contributions)
    {
        if (query != SkillRuleQuery.HandLimit ||
            _coreMatchParticipantsPlayersAccess._players[seat].GuanShaLimit is not { } issued ||
            issued.Turn != _coreActualTurnProgressTurnNumberAccess._turnNumber) return;
        CoreGameEngineRuleQueriesRuntime.AddFiniteContribution(contributions, $"issued:{seat}:{ShiLgGuanSha}", issued.Extra);
    }

    // Current progress belongs to the actual Play instance, including a suspended one.
    // A real use consumes its physical identities once. Merely leaving the hand,
    // paying a discard, or playing a Slash in Duel does not satisfy the condition.
    [ProgramRuleObserver(ProgramRulePhase.AfterEvent, 925800)]
    internal void Declare(CardUseDeclaredEvent declared)
    {
        if (_coreMatchParticipantsPlayersAccess._players[declared.SourceSeat].JiYuUses is not { Count: > 0 } uses ||
            frames.Find(declared.ResolutionId) is not CardUseFrame use || !admission.IsDeclaredUse(use, declared)) return;
        RecordUse(uses, declared.SourceSeat, use.PhysicalCardIds ?? [use.CardId]);
    }

    [ProgramRuleObserver(ProgramRulePhase.AfterEvent, 925801)]
    internal void Response(ActualCardActionRecordedEvent accepted)
    {
        if (!accepted.IsSelfNativeResponseUse ||
            _coreMatchParticipantsPlayersAccess._players[accepted.Action.ActorSeat].JiYuUses is not { Count: > 0 } uses)
            return;
        RecordUse(uses, accepted.Action.ActorSeat, accepted.Action.PhysicalCards.Select(cost => cost.CardId).ToArray());
    }

    private void RecordUse(List<ShiLgPhaseUse> uses, int actor, IReadOnlyList<int> ids)
    {
        if (ids.Count == 0 || phases.Current() is not { Kind: ActualDiscardRecoveryPhaseKind.Play } phase ||
            phase.ActorSeat != actor) return;
        for (int index = 0; index < uses.Count; index++)
        {
            var entry = uses[index];
            if (entry.Phase != phase.Token || entry.Turn != phase.TurnNumber ||
                !entry.Waiting.Any(ids.Contains)) continue;
            uses[index] = entry with { Waiting = Array.AsReadOnly(entry.Waiting.Except(ids).ToArray()) };
        }
    }
}
