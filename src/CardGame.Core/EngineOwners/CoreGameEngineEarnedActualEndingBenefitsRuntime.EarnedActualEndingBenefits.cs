#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreGameEngineEarnedActualEndingBenefitsRuntime
{
    internal void IssueEarnedActualEnding(ProgramSkillFrame frame, string skillId, string bindingId)
    {
        frame = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
        if (frame.PaidOwnTarget is not { Applied: true } paid || frame.WindowContext?.ActualUseTarget != paid.Use || frame.ChoiceBindings.SingleOrDefault(b => b.Name == "benefit")?.OptionId != "ending")
            throw new InvalidOperationException("An earned Ending benefit requires its exact paid and applied original target.");
        var candidate = _coreProgramLifecycleOperations.CollectProgramTriggerCandidates(_coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat], SkillProgramTriggerWindow.TurnEnding).FirstOrDefault(c => c.SkillId == skillId && c.BindingId == bindingId && _coreProgramLifecycleOperations.GetProgramTrigger2(c)is { TurnOwnerScope: SkillProgramTurnOwnerScope.EarnedActualEnding } t && t.Effects is [{ Op: SkillProgramEffectOp.DrawLostHpThenOfferOwnedCardsUpTo }]);
        if (candidate is null || _coreAlternatingBenefitsOperations.CompleteProgramEventHistory().OfType<EarnedActualEndingBenefitIssuedEvent>().Any(e => e.Benefit.Id == frame.Id))
            return;
        var benefit = new EarnedActualEndingBenefit(frame.Id, frame.Id, paid.Use.CardUseFrameId, paid.Source,
            paid.GameplayHash, paid.Use.ActualTurnNumber, paid.Use.ActualTurnOwnerSeat,
            new(candidate.SkillId, candidate.BindingId, candidate.OwnerSeat, candidate.SkillInstanceId), candidate.GameplayHash);
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new EarnedActualEndingBenefitIssuedEvent(benefit));

        var ending = frames.OfType<TurnEndingBoundaryFrame>().SingleOrDefault(current =>
            current.TurnNumber == benefit.ActualTurnNumber && current.OwnerSeat == benefit.ActualTurnOwnerSeat);
        if (ending is null)
            return;

        var highestOccurrence = ending.Items.Max(item => item.Candidate?.OccurrenceIndex ?? -1);
        var item = CreateEarnedActualEndingItem(benefit, candidate, Math.Max(ending.Items.Count, highestOccurrence + 1));
        frames.Replace(ending.Id, ProgramPhaseBoundaryRuntime.InsertPendingEndingItem(ending, item, tableOrder.RelativeTableOrder));
    }

    internal bool EarnedActualEndingWasConsumed(long id) => _coreAlternatingBenefitsOperations.CompleteProgramEventHistory().OfType<EarnedActualEndingBenefitConsumedEvent>().Any(e => e.Id == id);
    internal bool EarnedActualEndingIssued(EarnedActualEndingBenefit benefit)
    {
        var history = _coreAlternatingBenefitsOperations.CompleteProgramEventHistory().ToArray();
        var cost = history.OfType<PaidOwnTargetHpEvent>().Where(e => e.ProgramFrameId == benefit.ProducerProgramFrameId).ToArray();
        if (benefit.Id != benefit.ProducerProgramFrameId || benefit.Id < 1 || !_coreTableSeatQueriesOperations.IsValidPlayerSeat(benefit.PaidSource.OwnerSeat) || benefit.PaidSource.OwnerSeat != benefit.BenefitSource.OwnerSeat || cost.Length != 1 || cost[0].Receipt.Source != benefit.PaidSource || cost[0].Receipt.GameplayHash != benefit.PaidGameplayHash || cost[0].Receipt.Use.CardUseFrameId != benefit.CardUseFrameId || cost[0].Receipt.Use.TargetSeat != benefit.PaidSource.OwnerSeat || cost[0].Receipt.Use.ActualTurnNumber != benefit.ActualTurnNumber || cost[0].Receipt.Use.ActualTurnOwnerSeat != benefit.ActualTurnOwnerSeat || cost[0].Receipt.ActualLost != 1 || cost[0].Receipt.HpAfter != cost[0].Receipt.HpBefore - 1 || history.OfType<EarnedActualEndingBenefitIssuedEvent>().Count(e => e.Benefit.Id == benefit.Id) != 1 || !history.OfType<EarnedActualEndingBenefitIssuedEvent>().Any(e => e.Benefit == benefit))
            return false;
        return history.OfType<PaidOwnTargetAppliedEvent>().Count(e => e.ProgramFrameId == benefit.ProducerProgramFrameId && e.CardUseFrameId == benefit.CardUseFrameId && e.Source == benefit.PaidSource && e.GameplayHash == benefit.PaidGameplayHash && e.ActionId == cost[0].Receipt.Use.ActionId && e.ActorSeat == cost[0].Receipt.Use.ActorSeat && e.TargetSeat == benefit.PaidSource.OwnerSeat && e.EffectiveKind == cost[0].Receipt.Use.EffectiveKind) == 1;
    }

    internal void AppendEarnedActualEndingItems(List<TurnEndingBoundaryItem> items)
    {
        if (!_contentRegistryOperations._contentRegistry.ProgramDependencies.HasTriggerOperation(SkillProgramEffectOp.ScheduleEarnedActualEndingBenefit))
            return;
        foreach (var benefit in _coreAlternatingBenefitsOperations.CompleteProgramEventHistory().OfType<EarnedActualEndingBenefitIssuedEvent>().Select(e => e.Benefit).Where(b => b.ActualTurnNumber == _coreActualTurnProgressCurrentSeatTurnNumberAccess._turnNumber && b.ActualTurnOwnerSeat == _coreActualTurnProgressCurrentSeatTurnNumberAccess._currentSeat && !EarnedActualEndingWasConsumed(b.Id)).ToArray())
        {
            var owner = benefit.BenefitSource.OwnerSeat;
            var candidate = _coreTableSeatQueriesOperations.IsValidPlayerSeat(owner) && _coreMatchParticipantsPlayersAccess._players[owner].IsAlive ? _coreProgramLifecycleOperations.CollectProgramTriggerCandidates(_coreMatchParticipantsPlayersAccess._players[owner], SkillProgramTriggerWindow.TurnEnding).SingleOrDefault(c => c.SkillId == benefit.BenefitSource.SkillId && c.BindingId == benefit.BenefitSource.BindingId && c.SkillInstanceId == benefit.BenefitSource.SkillInstanceId && c.GameplayHash == benefit.BenefitGameplayHash) : null;
            if (candidate is null || !EarnedActualEndingIssued(benefit))
            {
                ConsumeEarnedActualEnding(benefit, false);
                continue;
            }

            var trigger = _coreProgramLifecycleOperations.GetProgramTrigger2(candidate);
            if (trigger.TurnOwnerScope != SkillProgramTurnOwnerScope.EarnedActualEnding || trigger.Effects is not [{ Op: SkillProgramEffectOp.DrawLostHpThenOfferOwnedCardsUpTo }])
            {
                ConsumeEarnedActualEnding(benefit, false);
                continue;
            }

            items.Add(CreateEarnedActualEndingItem(benefit, candidate, items.Count));
        }
    }

    private TurnEndingBoundaryItem CreateEarnedActualEndingItem(EarnedActualEndingBenefit benefit,
        ProgramTriggerCandidate candidate, int occurrenceIndex) => new(TurnEndingBoundaryItemKind.Program,
        candidate.Priority, $"earned-ending:{benefit.Id}", candidate with { OccurrenceIndex = occurrenceIndex },
        _coreProgramLifecycleOperations.CaptureProgramTriggerFacts(_coreMatchParticipantsPlayersAccess._players[candidate.OwnerSeat]))
    {
        EarnedBenefit = benefit
    };

    internal void ConsumeEarnedActualEnding(EarnedActualEndingBenefit benefit, bool applied)
    {
        if (!EarnedActualEndingWasConsumed(benefit.Id))
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new EarnedActualEndingBenefitConsumedEvent(benefit.Id, benefit.ActualTurnNumber, benefit.ActualTurnOwnerSeat, applied));
    }

    internal void ConsumeEarnedActualEndingAtBegin(ProgramTriggerCandidate candidate, ProgramSkillWindowContext context)
    {
        if (context.EarnedBenefit is not { } benefit)
            return;
        if (!MatchesEarnedActualEnding(candidate, context, false))
            throw new InvalidOperationException("The Ending promise changed before activation.");
        ConsumeEarnedActualEnding(benefit, true);
    }

    internal void ConsumeSkippedEarnedActualEnding(TurnEndingBoundaryFrame frame)
    {
        if (frame.Items[frame.ItemIndex].EarnedBenefit is { } benefit)
            ConsumeEarnedActualEnding(benefit, false);
    }

    internal bool MatchesEarnedActualEnding(ProgramTriggerCandidate candidate, ProgramSkillWindowContext context, bool begun)
    {
        if (context.EarnedBenefit is not { } benefit || context.Window != SkillProgramTriggerWindow.TurnEnding || benefit.ActualTurnNumber != _coreActualTurnProgressCurrentSeatTurnNumberAccess._turnNumber || benefit.ActualTurnOwnerSeat != _coreActualTurnProgressCurrentSeatTurnNumberAccess._currentSeat || benefit.BenefitSource != new CardConversionSource(candidate.SkillId, candidate.BindingId, candidate.OwnerSeat, candidate.SkillInstanceId) || benefit.BenefitGameplayHash != candidate.GameplayHash || !EarnedActualEndingIssued(benefit) || EarnedActualEndingWasConsumed(benefit.Id) != begun || frames.Find(context.ParentFrameId) is not TurnEndingBoundaryFrame ending || ending.TurnNumber != benefit.ActualTurnNumber || ending.OwnerSeat != benefit.ActualTurnOwnerSeat || ending.ItemIndex < 0 || ending.ItemIndex >= ending.Items.Count || ending.Items[ending.ItemIndex].Candidate != candidate || ending.Items[ending.ItemIndex].EarnedBenefit != benefit)
            return false;
        return !begun || _coreAlternatingBenefitsOperations.CompleteProgramEventHistory().OfType<EarnedActualEndingBenefitConsumedEvent>().Any(e => e.Id == benefit.Id && e.Applied && e.ActualTurnNumber == benefit.ActualTurnNumber && e.ActualTurnOwnerSeat == benefit.ActualTurnOwnerSeat);
    }

    internal bool MatchesLostHpOwnedGiftEnding(ProgramSkillFrame frame)
    {
        if (frame.WindowContext is not { Window: SkillProgramTriggerWindow.TurnEnding } context || frames.ParentOf(frame.Id) is not TurnEndingBoundaryFrame ending || ending.Id != context.ParentFrameId || ending.TurnNumber != _coreActualTurnProgressCurrentSeatTurnNumberAccess._turnNumber || ending.OwnerSeat != _coreActualTurnProgressCurrentSeatTurnNumberAccess._currentSeat || ending.ItemIndex < 0 || ending.ItemIndex >= ending.Items.Count || ending.Items[ending.ItemIndex].Candidate is not { } candidate || !CoreGameEngineDamageTargetMountObserverRuntime.MountObserverCandidateMatches(frame, candidate))
            return false;
        var trigger = _coreProgramLifecycleOperations.GetProgramTrigger2(candidate);
        return trigger.Effects is [{ Op: SkillProgramEffectOp.DrawLostHpThenOfferOwnedCardsUpTo }] && (trigger.TurnOwnerScope == SkillProgramTurnOwnerScope.Own && context.EarnedBenefit is null && frame.OwnerSeat == ending.OwnerSeat || trigger.TurnOwnerScope == SkillProgramTurnOwnerScope.EarnedActualEnding && MatchesEarnedActualEnding(candidate, context, true));
    }
}
