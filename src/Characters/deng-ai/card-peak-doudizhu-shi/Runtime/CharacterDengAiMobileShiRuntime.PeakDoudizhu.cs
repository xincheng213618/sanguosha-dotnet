#nullable enable

namespace CardGame.Core.EngineOwners;

internal sealed partial class CharacterDengAiMobileShiRuntime
{
    private void ResolvePeakZaoxian(ProgramSkillFrame frame, ShiDaReceipt receipt)
    {
        var rewards = new List<(int Threshold, Card Card)>();
        for (var index = 0; index < 3; index++)
        {
            var reward = receipt with { RewardCursor = index };
            if (ShiDaRewardCards(reward).FirstOrDefault() is { } card)
                rewards.Add((ShiDaRewardThreshold(reward)!.Value, card));
        }

        var sequence = _coreCardMovementJournalCardMovementsMovementSequenceAccess._movementSequence;
        var next = receipt with { RewardCursor = 3, Before = sequence, After = sequence };
        _coreRuntimeOperations.ReplaceRuntimeTop(frame with
        {
            ShiDengAi = rewards.Count > 0 ? next with { Stage = ShiDaStage.RewardChildren } : next,
            PendingMovementContinuation = rewards.Count > 0 ? new(frame.OwnerSeat, 0, null) : null
        });

        const PlayerMarkerKind marker = PlayerMarkerKind.PeakShiDengAiZao;
        var owner = _coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat];
        var count = checked(owner.Markers.GetValueOrDefault(marker) + 1);
        owner.Markers[marker] = count;
        owner.MarkerSourceCounts[(marker, frame.OwnerSeat)] = count;
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(
            new PlayerMarkerChangedEvent(frame.Id, frame.OwnerSeat, marker, 1, count, frame.OwnerSeat, PeakShiDaZaoxian));

        if (rewards.Count > 0)
            _corePhysicalMovementFacadesOperations.MoveCards(rewards.Select(reward => reward.Card).ToArray(),
                CardLocation.DiscardPile, CardLocation.Hand(frame.OwnerSeat), new(ShiDaRewardReason), move =>
                {
                    SealShiDaMove(frame.Id, move);
                    var reward = rewards.Single(item => item.Card.Id == move.CardId);
                    _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(
                        new ShiDaThresholdObtainedEvent(frame.Id, receipt.Zaoxian!, reward.Threshold, reward.Card.Kind, reward.Card.Id));
                });
        ContinueShiDa(frame.Id);
    }

    private static int? ShiDaDrawRecipient(ProgramSkillFrame frame)
    {
        if (frame.ShiDengAi is not { Stage: ShiDaStage.Drawing, Draw: null, Paid: true } receipt)
            return null;
        if (receipt.Op == SkillProgramEffectOp.ResolveMobileShiDengAiFull)
            return frame.OwnerSeat;
        return frame.SkillId == ShiDengAiComposition.PeakTuntian &&
            receipt.Op == SkillProgramEffectOp.ResolveMobileShiDengAiTuntian &&
            (uint)receipt.Cursor < (uint)receipt.Targets.Count ? receipt.Targets[receipt.Cursor] : null;
    }

    private void FinishPeakTuntianSelection(ProgramSkillFrame frame, ShiDaReceipt receipt)
    {
        if (receipt is not { Stage: ShiDaStage.Recipients, Paid: true, RewardCursor: 3 } || receipt.Targets.Count > receipt.Amount)
            throw new InvalidOperationException("Peak Tuntian requires its exact paid recipient selection.");

        var targets = receipt.Targets.OrderBy(seat => seat < frame.OwnerSeat).ThenBy(seat => seat).ToArray();
        _coreRuntimeOperations.ReplaceRuntimeTop(frame with { ShiDengAi = receipt with { Stage = ShiDaStage.RecipientDraws, Targets = targets } });
        RecordShiDaRecipients(frame.Id, targets);
        ContinueShiDa(frame.Id);
    }

    private void ContinuePeakTuntianRecipients(ProgramSkillFrame frame, ShiDaReceipt receipt)
    {
        if (frame.SkillId != ShiDengAiComposition.PeakTuntian || receipt is not { Paid: true, Stage: ShiDaStage.RecipientDraws })
            throw new InvalidOperationException("Peak Tuntian requires its committed draw recipients.");

        while (receipt.Cursor < receipt.Targets.Count && !_coreMatchParticipantsPlayersAccess._players[receipt.Targets[receipt.Cursor]].IsAlive)
            receipt = receipt with { Cursor = receipt.Cursor + 1 };
        if (receipt.Cursor == receipt.Targets.Count || _coreMatchOutcomeStatusWinnerAccess._winner != Winner.None)
        {
            FinishShiDa(frame);
            return;
        }

        var sequence = _coreCardMovementJournalCardMovementsMovementSequenceAccess._movementSequence;
        frame = frame with
        {
            ShiDengAi = receipt with { Stage = ShiDaStage.Drawing, Before = sequence, After = sequence }
        };
        _coreRuntimeOperations.ReplaceRuntimeTop(frame);
        BeginShiDaDraw(frame);
    }

    private bool TryContinuePeakShiDaDraw(ProgramSkillFrame frame)
    {
        if (frame.SkillId != ShiDengAiComposition.PeakTuntian ||
            frame.ShiDengAi is not { Op: SkillProgramEffectOp.ResolveMobileShiDengAiTuntian } receipt)
            return false;
        if (receipt is not { Stage: ShiDaStage.DrawChildren, Paid: true, Draw: { RequestedCount: 1 } outcome } ||
            (uint)receipt.Cursor >= (uint)receipt.Targets.Count || receipt.Targets[receipt.Cursor] != outcome.RecipientSeat ||
            frame.PendingMovementContinuation is not null)
            throw new InvalidOperationException("Tuntian requires the settled draw of its current paid recipient.");

        _coreRuntimeOperations.ReplaceRuntimeTop(frame with
        {
            ShiDengAi = receipt with { Stage = ShiDaStage.RecipientDraws, Cursor = receipt.Cursor + 1, Draw = null }
        });
        ContinueShiDa(frame.Id);
        return true;
    }
}
