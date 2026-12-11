#nullable enable

namespace CardGame.Core.EngineOwners;

internal sealed partial class CharacterHuangZuMobileShiRuntime
{
    private SkillProgramStepOutcome BeginShiHzStore(ProgramSkillFrame frame, ShiHzReceipt receipt)
    {
        var candidates = ShiHzNonUseHandSlashes(frame.WindowContext, frame.OwnerSeat);
        if (candidates.Length == 0)
            return SkillProgramStepOutcome.Continue;

        var phase = _coreActualDiscardRecoveryPhasesOperations.CurrentActualDiscardRecoveryPhase()
            ?? throw new InvalidOperationException("Duanyang lost its actual phase identity.");
        var batchId = frame.WindowContext!.MovementBatch!.Id;
        if (frame.SkillId == ShiHuangZuComposition.SpringAutumnDuanyang)
        {
            var offer = new ShiHzStoreOffer(phase, batchId)
            {
                Entries = candidates.Select(move => new ShiHzDiscardEntry(move.CardId, move.Sequence)).ToArray()
            };
            _coreRuntimeOperations.ReplaceRuntimeTop(frame = frame with
            {
                ShiHuangZu = receipt with { Stage = ShiHzStage.StoreChoice, StoreOffer = offer }
            });
            PublishShiHz(frame);
            return SkillProgramStepOutcome.AwaitChoice;
        }

        var seed = _randomOperations._random.State;
        var index = _randomOperations._random.Next(candidates.Length);
        StoreShiHzSlash(frame, receipt, phase, batchId, candidates[index], candidates.Length, index, seed);
        return SkillProgramStepOutcome.AwaitChild;
    }

    private CardMovementRecord[] ShiHzLiveStoreChoices(ProgramSkillFrame frame)
    {
        if (frame.SkillId != ShiHuangZuComposition.SpringAutumnDuanyang || frame.TriggerId != "store-non-use-slash" ||
            frame.InstructionIndex != 1 || frame.ShiHuangZu is not { Stage: ShiHzStage.StoreChoice, StoreOffer: { } offer } receipt ||
            receipt.Source != ShiHzSource(frame) || receipt.GameplayHash != frame.GameplayHash ||
            receipt.ActualTurn != _coreActualTurnProgressTurnNumberAccess._turnNumber ||
            frame.WindowContext is not { Window: SkillProgramTriggerWindow.DiscardPileReceived, MovementBatch: { } batch } window ||
            window.ParentFrameId != receipt.WindowId || batch.Id != offer.BatchId ||
            _resolutionStackOperations._resolutionStack.SingleOrDefault(item => item.Id == window.ParentFrameId) is not CardsMovedTriggerWindowFrame parent ||
            parent.Batch.Id != offer.BatchId || !parent.Batch.Movements.SequenceEqual(batch.Movements) ||
            _coreActualDiscardRecoveryPhasesOperations.CurrentActualDiscardRecoveryPhase() != offer.Phase ||
            !_coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat].IsAlive || !_coreProgramLifecycleOperations.CanInvokeProgramSkill(frame))
            return [];

        return ShiHzNonUseHandSlashes(batch, frame.OwnerSeat)
            .Where(move => offer.Entries.Contains(new ShiHzDiscardEntry(move.CardId, move.Sequence))).ToArray();
    }

    private void AnswerShiHzStoreChoice(ProgramSkillFrame frame, PromptChoice choice)
    {
        var receipt = frame.ShiHuangZu!;
        var offer = receipt.StoreOffer!;
        var chosen = ShiHzLiveStoreChoices(frame).Single(move => move.CardId == choice.Cards.Single());
        var index = offer.Entries.ToList().IndexOf(new(chosen.CardId, chosen.Sequence));
        StoreShiHzSlash(frame, receipt, offer.Phase, offer.BatchId, chosen, offer.Entries.Count, index,
            _randomOperations._random.State);
    }

    private void StoreShiHzSlash(ProgramSkillFrame frame, ShiHzReceipt receipt, ActualDiscardRecoveryPhaseKey phase,
        long batchId, CardMovementRecord chosen, int candidateCount, int index, uint randomBefore)
    {
        if (_zoneEntries.CurrentEntry(CardLocation.DiscardPile, chosen.CardId) != chosen.Sequence)
            throw new InvalidOperationException("Duanyang cannot store a replacement discard entry.");

        var pile = _corePublicPileSourcesOperations.EnsurePublicPileSource(frame, 0);
        _coreRuntimeOperations.ReplaceRuntimeTop(frame = frame with
        {
            Step = ResolutionFrameStep.ResolvingEffect,
            ShiHuangZu = receipt with
            {
                Stage = ShiHzStage.StoreChildren,
                StoreOffer = null,
                GrantId = frame.Id,
                CardId = chosen.CardId,
                Before = _coreCardMovementJournalCardMovementsMovementSequenceAccess._movementSequence
            },
            PendingMovementContinuation = new(frame.OwnerSeat, 0, null)
        });
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new ShiHzStoredEvent(frame.Id,
            receipt.Source, receipt.GameplayHash, phase, batchId, chosen.CardId, chosen.Sequence, pile,
            randomBefore, _randomOperations._random.State, candidateCount, index));
        _corePhysicalMovementFacadesOperations.MoveCard(_coreAdvancedLifecycleOperations.GetAdvancedCard(chosen.CardId),
            CardLocation.DiscardPile, pile.Location, new("skill-program.mobile-shi-huang-zu.store"));
        SealShiHz(frame.Id);
        ContinueShiHz(frame.Id);
    }
}
