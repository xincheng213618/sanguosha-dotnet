#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterPangXiMobileShiRuntime
{
    internal bool HasShiPxCapability => _contentRegistryOperations._contentRegistry.ProgramDependencies.HasTriggerOperation(SkillProgramEffectOp.ResolveShiPxXuye);

    internal static bool IsShiPxRiderTrigger(SkillProgramTrigger trigger) => trigger.Effects.Any(effect => effect.Op == SkillProgramEffectOp.ResolveShiPxRider);
    internal IEnumerable<ProgramTriggerCandidate> CollectShiPxRiderCandidates(CardMovementBatchContext batch)
    {
        foreach (var owner in _coreMatchParticipantsPlayersAccess._players.Where(player => player.IsAlive))
        {
            var collectedMobile = false;
            foreach (var candidate in _coreProgramLifecycleOperations.CollectProgramTriggerCandidates(owner, SkillProgramTriggerWindow.CardsMoved))
            {
                var trigger = _coreProgramLifecycleOperations.GetProgramTrigger2(candidate);
                if (!IsShiPxRiderTrigger(trigger))
                    continue;
                if (candidate.SkillId == ShiPangXiComposition.SpringAutumnKuangxiangSkill)
                {
                    foreach (var index in SpringAutumnHandLosses(candidate.OwnerSeat, candidate.SkillInstanceId, batch))
                        yield return candidate with { OccurrenceIndex = index };
                    continue;
                }
                if (collectedMobile || candidate.SkillId != ShiPangXiComposition.KuangxiangSkill ||
                    ShiPxActiveSwap(candidate.OwnerSeat) is not { } swap ||
                    !_coreNationalSkillsOperations.HasRuntimeSkill(owner, ShiPangXiComposition.KuangxiangSkill))
                    continue;
                if (ShiPxRiderMovement(swap, batch.Movements) is not { } lossIndex)
                    continue;
                collectedMobile = true;
                yield return candidate with { OccurrenceIndex = lossIndex };
            }
        }
    }

    [ProgramPipelineHook(ProgramPipelinePhase.CollectMovementCandidates, 100)]
    internal void CollectWindow_CollectShiPxRiderCandidates(CardMovementBatchContext batch, List<ProgramTriggerCandidate> result) => result.AddRange(CollectShiPxRiderCandidates(batch));
    [ProgramPipelineHook(ProgramPipelinePhase.ExcludeOrdinaryMovementCandidate, 1200)]
    internal bool ExcludeOrdinaryMovement_IsShiPxRiderTrigger(ProgramTriggerCandidate candidate, SkillProgramTrigger trigger) => IsShiPxRiderTrigger(trigger);
}
