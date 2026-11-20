#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterSunRuOlRuntime
{

    [ProgramRecoveryParent(ProgramRecoveryParentPhase.RecoveryCursor, 50)]
    [ProgramRecoveryParent(ProgramRecoveryParentPhase.DamageCursor, 40)]
    internal bool IsSunRuOlRecoveryParent(ProgramSkillFrame producer, RecoveryReplacementFrame recovery)
    {
        if (producer.SunRuOlWeimian is not { Paid: true } r || r.Source != SunRuOlSource(producer) || recovery.ParentFrameId != producer.Id || recovery.Return != new RecoveryReplacementReturn(PostEventContinuation.Program, producer.Id))
            return false;
        if (r.Stage == SunRuOlWeimianStage.RecoveryChildren)
            return recovery.Attempt.SourceSeat == producer.OwnerSeat && recovery.Attempt.TargetSeat == r.RecipientSeat &&
                recovery.Attempt.Amount == 1 && _healthChildren.ProgramRecoveryChild(producer, recovery) &&
                _coreProgramEventHistoryOperations.Value.ProgramEventHistory<SunRuOlWeimianBenefitIssuedEvent>()
                    .Any(e => e.FrameId == producer.Id && e.Benefit == 2 && e.RecipientSeat == r.RecipientSeat);
        return r.Stage == SunRuOlWeimianStage.CostChildren && recovery.Attempt.Completion.Producer == RecoveryAttemptProducer.SilverLion && recovery.Attempt.Completion.MoveReason == new CardMoveReason("equipment.slot-abolished") && recovery.Attempt.Amount == 1 && recovery.Attempt.SourceSeat == producer.OwnerSeat && recovery.Attempt.TargetSeat == producer.OwnerSeat && _coreCardMovementJournalCardMovementsMovementSequenceAccess._cardMovements.Any(m => m.Sequence > r.SequenceBefore && m.Sequence <= r.SequenceAfter && m.From == CardLocation.Equipment(producer.OwnerSeat) && m.Reason.Value == "equipment.slot-abolished" && _coreAdvancedLifecycleOperations.GetAdvancedCard(m.CardId).Kind == CardKind.SilverLion);
    }

    internal bool SunRuOlFirstChild(ProgramSkillFrame root, ResolutionFrame child)
    {
        if (root.SunRuOlChishi is null && root.SunRuOlWeimian is null)
            return false;
        if (child is NativeDrawAttemptFrame attempt)
            return root.SunRuOlChishi is { } chishi && attempt.Context.RecipientSeat == chishi.Turn.OwnerSeat &&
                attempt.Context.RequestedCount == SunRuOlChishiDrawCount &&
                NativeDrawProducerRuntime.MatchesOperationAttempt(root, attempt, SunRuOlChishiDrawOperation, new(SunRuOlChishiDrawReason));
        if (child is CardsMovedTriggerWindowFrame moved)
        {
            var draw = root.SunRuOlChishi is not null ? CompletedSunRuOlChishiDraw(root) : null;
            var before = draw?.SequenceBefore ?? root.SunRuOlChishi?.SequenceBefore ?? root.SunRuOlWeimian!.SequenceBefore;
            var after = draw?.SequenceAfter ?? root.SunRuOlChishi?.SequenceAfter ?? root.SunRuOlWeimian!.SequenceAfter;
            var reason = root.SunRuOlChishi is not null ? SunRuOlChishiDrawReason : root.SunRuOlWeimian!.Stage switch
            {
                SunRuOlWeimianStage.CostChildren => "equipment.slot-abolished",
                SunRuOlWeimianStage.DiscardChildren => SunRuOlRefreshDiscardReason,
                SunRuOlWeimianStage.DrawChildren => SunRuOlRefreshDrawReason,
                _ => ""
            };
            var returnsToRoot = draw is not null
                ? CoreDamageObserverCursorQueriesRuntime.ProgramMovementReturnMatches(root, moved)
                : moved.ResumeProgramFrameId == root.Id && moved.Batch.ParentFrameId == root.Id;
            return returnsToRoot && moved.Batch.OriginOwnerSeat == root.OwnerSeat && moved.Batch.OriginSkillId == root.SkillId &&
                moved.Batch.OriginSkillInstanceId == root.SkillInstanceId && moved.Batch.Movements.Count > 0 &&
                moved.Batch.Movements.All(m => _coreCardMovementJournalCardMovementsMovementSequenceAccess._cardMovements.Contains(m) &&
                    m.Sequence > before && m.Sequence <= after &&
                    (draw is null ? m.Reason.Value == reason : IsSunRuOlChishiDrawMovement(draw, m)));
        }

        if (child is RecoveryReplacementFrame recovery)
            return IsSunRuOlRecoveryParent(root, recovery);
        if (child is HpChangedTriggerWindowFrame hp && root.SunRuOlWeimian is { Paid: true } w)
            return ProgramChildWindowRuntime.MatchesHpChangedChild(root.Id, hp, PostEventContinuation.Program) &&
                hp.Change.Kind == HpChangeKind.Recovery && hp.Change.Amount == 1 &&
                (w.Stage == SunRuOlWeimianStage.CostChildren && hp.Change.TargetSeat == root.OwnerSeat ||
                 w.Stage == SunRuOlWeimianStage.RecoveryChildren && hp.Change.TargetSeat == w.RecipientSeat &&
                 hp.Change.SourceSeat == root.OwnerSeat && _healthChildren.ProgramRecoveryChild(root, hp));
        return child is ProgramLifecycleTriggerWindowFrame { Window: SkillProgramTriggerWindow.SkillsChanged } skills && skills.ResumeProgramFrameId == root.Id && skills.Continuation == ProgramLifecycleContinuation.ResumeParentProgram && CanContinuePaidSunRuOl(root);
    }

    private static bool IsSunRuOlChishiDrawMovement(NativeDrawOutcome draw, CardMovementRecord movement) =>
        movement.From == CardLocation.DrawPile && movement.To == CardLocation.Hand(draw.RecipientSeat) &&
        movement.Reason.Value == SunRuOlChishiDrawReason && draw.ActualDrawIds.Contains(movement.CardId) ||
        movement.From == CardLocation.DiscardPile && movement.To == CardLocation.DrawPile && movement.Reason == CardMoveReasons.Reshuffle;

    internal ProgramSkillFrame? SunRuOlObserverRoot() => _coreObserverSubtreesOperations.FindProgramObserverRoot((root, child) => this.SunRuOlFirstChild(root, child), (index) => _coreObserverSubtreesOperations.HasMovementObserverSuffix(index));
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterResponseHealth, 26110)]
    internal bool TryAdvanceSunRuOlSubtree() => _corePendingDecisionPolicyPipelineOperations._pendingDecision is null && SunRuOlObserverRoot()is not null && _coreObserverSubtreesOperations.TryAdvanceObserverSubtree(advanceRecoveryReplacement: true);
}
