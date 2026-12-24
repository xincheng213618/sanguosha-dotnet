#nullable enable

namespace CardGame.Core.EngineOwners;

internal sealed partial class CharacterPangXiMobileShiRuntime
{
    private sealed record HandExchangeWatch(int PartnerSeat, long ExchangeFrameId);

    private readonly Dictionary<(int OwnerSeat, string SkillInstanceId), HandExchangeWatch> _handExchangeWatches = [];

    private void ApplySpringAutumnKuangxiangSwap(ProgramSkillFrame frame, int targetSeat,
        IReadOnlyList<int> ownerHandIds, IReadOnlyList<int> targetHandIds)
    {
        var targetHand = CardLocation.Hand(targetSeat);
        var ownerHand = CardLocation.Hand(frame.OwnerSeat);
        _atomicMoves.MoveProgramCardsFromMultipleSources(ownerHandIds.Concat(targetHandIds).ToArray(), ownerHand,
            new("skill-program.kuangxiang.exchange-hand"), destinationForCard: (_, from) => from == ownerHand ? targetHand : ownerHand,
            disclosure: CardMovementDisclosure.FaceDown, producerFrameId: frame.Id);
        _handExchangeWatches[(frame.OwnerSeat, frame.SkillInstanceId)] = new(targetSeat, frame.Id);
    }

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, 24)]
    internal void ExpireHandExchangeWatches(IGameEvent gameEvent)
    {
        if (_handExchangeWatches.Count == 0)
            return;
        var owner = gameEvent switch
        {
            PhaseChangedEvent { Phase: TurnPhase.Play } play => play.ActorSeat,
            PlayerDiedEvent death => death.VictimSeat,
            _ => (int?)null
        };
        if (owner is { } ownerSeat)
            foreach (var key in _handExchangeWatches.Keys.Where(key => key.OwnerSeat == ownerSeat).ToArray())
                _handExchangeWatches.Remove(key);
    }

    private IEnumerable<int> SpringAutumnHandLosses(int ownerSeat, string skillInstanceId, CardMovementBatchContext batch)
    {
        if (!_handExchangeWatches.TryGetValue((ownerSeat, skillInstanceId), out var watch) ||
            batch.ParentFrameId == watch.ExchangeFrameId)
            yield break;

        foreach (var count in batch.SourceCounts)
        {
            if (count.Location.Zone != CardZoneKind.Hand ||
                count.Location.OwnerSeat != ownerSeat && count.Location.OwnerSeat != watch.PartnerSeat ||
                count.CountBefore <= 0 || count.CountAfter != 0)
                continue;
            for (var index = 0; index < batch.Movements.Count; index++)
            {
                var movement = batch.Movements[index];
                if (movement.From != count.Location || movement.To == count.Location)
                    continue;
                yield return index;
                break;
            }
        }
    }

    private int? ShiPxRiderHolder(ProgramSkillFrame frame)
    {
        if (frame.WindowContext is not { MovementBatch: { } batch } context)
            return null;
        if (frame.SkillId == ShiPangXiComposition.SpringAutumnKuangxiangSkill)
            return context.SourceSeat;
        if (ShiPxActiveSwap(frame.OwnerSeat) is not { } swap)
            return null;
        return ShiPxRiderMovement(swap, batch.Movements) is { } index && context.MovementIndex == index
            ? context.SourceSeat : null;
    }

    [ProgramPipelineHook(ProgramPipelinePhase.CreateMovementContext, 68500)]
    internal ProgramSkillWindowContext? CreateKuangxiangHandLossContext(CardsMovedTriggerWindowFrame frame,
        ProgramTriggerCandidate candidate)
    {
        if (!ShiPangXiComposition.IsKuangxiang(candidate.SkillId) ||
            candidate.BindingId != ShiPangXiComposition.KuangxiangRiderTrigger)
            return null;
        return new(SkillProgramTriggerWindow.CardsMoved, frame.Id, candidate.OwnerSeat,
            SourceSeat: frame.Batch.Movements[candidate.OccurrenceIndex].From.OwnerSeat, TargetSeat: candidate.OwnerSeat,
            OccurrenceIndex: candidate.OccurrenceIndex, MovementBatch: frame.Batch, MovementIndex: candidate.OccurrenceIndex,
            Facts: _coreProgramLifecycleOperations.CaptureProgramTriggerFacts(_coreMatchParticipantsPlayersAccess._players[candidate.OwnerSeat]));
    }

    [ProgramTriggerProof(ProgramTriggerProofPhase.MovementOwner, 68500, ProgramTriggerProofMatch.Decision)]
    internal bool? ProveKuangxiangHandLoss(SkillProgramTrigger trigger, ProgramTriggerCandidate candidate,
        ProgramSkillWindowContext context)
    {
        if (!ShiPangXiComposition.IsKuangxiang(candidate.SkillId) || !IsShiPxRiderTrigger(trigger))
            return null;
        return context.MovementBatch is { } batch &&
            _resolutionStackOperations._resolutionStack.LastOrDefault() is CardsMovedTriggerWindowFrame window &&
            window.Id == context.ParentFrameId && window.Batch == batch &&
            window.Candidates.ElementAtOrDefault(window.CandidateIndex) == candidate &&
            (uint)candidate.OccurrenceIndex < (uint)batch.Movements.Count &&
            context.MovementIndex == candidate.OccurrenceIndex &&
            context.OccurrenceIndex == candidate.OccurrenceIndex && context.TargetSeat == candidate.OwnerSeat &&
            batch.Movements[candidate.OccurrenceIndex] is { From: { Zone: CardZoneKind.Hand } from } movement &&
            movement.To != from && context.SourceSeat == from.OwnerSeat &&
            batch.SourceCounts.Any(count => count.Location == from && count.CountBefore > 0 &&
                (candidate.SkillId == ShiPangXiComposition.KuangxiangSkill || count.CountAfter == 0));
    }
}
