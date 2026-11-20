#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreGameEngineProgramJudgmentOutcomesRuntime
{
    internal SkillProgramEffect? JudgmentOutcomeInstruction(ProgramSkillFrame frame, int instructionIndex)
    {
        if (!_contentRegistryOperations._contentRegistry.Skills.TryGetValue(frame.SkillId, out var definition) || definition.Program is not { } program || program.GameplayHash != frame.GameplayHash)
            return null;
        var instructions = ProgramInstructionResolver.Default.Resolve(frame, program).Instructions;
        return instructionIndex >= 1 && instructionIndex <= instructions.Count && instructions[instructionIndex - 1] is { Op: SkillProgramEffectOp.StartJudgment, OutcomeBind: not null } effect ? effect : null;
    }

    internal bool TryReturnProgramJudgmentOutcome(GameEngine.JudgmentCompletionReceipt receipt)
    {
        var judgment = receipt.Frame;
        var frame = _coreProgramLifecycleOperations.GetActiveProgramFrame(judgment.ParentFrameId);
        if (JudgmentOutcomeInstruction(frame, frame.InstructionIndex) is not { } effect)
            return false;
        if (judgment.Reason != effect.JudgmentReason || judgment.ProgramResultBind != effect.ResultBind)
            throw new InvalidOperationException("A judgment outcome lost its unique paused producer.");
        RecordProgramJudgmentOutcome(frame, receipt, effect.OutcomeBind!);
        _coreRuntimeOperations.AdvanceRuntimeProgram(frame.Id);
        return true;
    }

    internal ProgramJudgmentOutcomeBinding RecordProgramJudgmentOutcome(ProgramSkillFrame frame, GameEngine.JudgmentCompletionReceipt receipt, string name)
    {
        var judgment = receipt.Frame;
        if (frame != _coreProgramLifecycleOperations.GetActiveProgramFrame(judgment.ParentFrameId) ||
            judgment.Step != ResolutionFrameStep.Completed || judgment.ProgramResultBind is not { } bind ||
            judgment.ProgramResultVisibility is not { } visibility || string.IsNullOrWhiteSpace(name) ||
            !_coreProgramLifecycleOperations.IsValidProgramJudgmentContinuation(judgment, frame) ||
            frame.JudgmentOutcomeBindings?.Any(outcome => outcome.Name == name) == true)
            throw new InvalidOperationException("A judgment outcome lost its unique paused producer.");
        var finalized = judgment.CardId is not null ? judgment.FinalizedContext() : null;
        if (finalized is null && (receipt.Succeeded || judgment.FinalRank is not null || judgment.Suit is not null) ||
            receipt.ProcessingCardId is { } id && (id != finalized?.CardId || _cardZonesOperations._cardZones.GetLocation(id) != CardLocation.Processing))
            throw new InvalidOperationException("A judgment outcome requires its exact finalized native result and entity disposition.");
        var outcome = new ProgramJudgmentOutcomeBinding(name, judgment.Id, frame.InstructionIndex, judgment.TargetSeat,
            judgment.Reason, bind, finalized?.CardId, finalized?.Suit, finalized?.Rank);
        _coreRuntimeOperations.ReplaceRuntimeFrame(frame.Id, frame with { JudgmentOutcomeBindings = (frame.JudgmentOutcomeBindings ?? []).Append(outcome).ToArray() });
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new ProgramJudgmentOutcomeRecordedEvent(frame.Id, outcome));
        if (receipt.ProcessingCardId is { } retained)
            _coreProgramLifecycleOperations.SetProgramCardSet(frame.Id, bind, [retained], visibility, [CardLocation.Processing], outcome.Suit);
        else
            _coreProgramLifecycleOperations.SetProgramCardSet(frame.Id, bind, [], visibility, [], null);
        return outcome;
    }

    internal bool IsUnclaimedJudgmentOutcomeCard(JudgmentFrame judgment, int cardId)
    {
        if (_cardZonesOperations._cardZones.GetLocation(cardId) != CardLocation.Processing || _coreProgramEventHistoryOperations.Value.ProgramEventHistory<ProgramJudgmentCardClaimedEvent>().Any(claim => claim.JudgmentFrameId == judgment.Id && claim.OwnerSeat == judgment.TargetSeat && claim.CardId == cardId))
            return false;
        var last = _coreAlternatingBenefitsOperations.CompleteProgramEventHistory().SkipWhile(fact => fact is not JudgmentResolvedEvent result || result.ResolutionId != judgment.Id).OfType<CardMovedEvent>().LastOrDefault(move => move.CardId == cardId);
        return last is not null && last.From == CardLocation.Judgment(judgment.TargetSeat) && last.To == CardLocation.Processing && last.Reason.Value == "skill-program.judgment.result";
    }

    internal bool IsValidProgramJudgmentOutcome(ProgramSkillFrame frame, ProgramJudgmentOutcomeBinding outcome)
    {
        if (outcome.JudgmentFrameId <= 0 || outcome.InstructionIndex > frame.InstructionIndex || JudgmentOutcomeInstruction(frame, outcome.InstructionIndex)is not { } effect || effect.OutcomeBind != outcome.Name || effect.ResultBind != outcome.ResultBind || effect.JudgmentReason != outcome.Reason || !_coreTableSeatQueriesOperations.IsValidPlayerSeat(outcome.TargetSeat) || outcome.CardId.HasValue != outcome.Suit.HasValue || outcome.CardId.HasValue != outcome.Rank.HasValue || outcome.Suit is { } suit && !Enum.IsDefined(suit) || outcome.Rank is < 0 or > 13)
            return false;
        var results = _coreProgramEventHistoryOperations.Value.ProgramEventHistory<JudgmentResolvedEvent>().Where(result => result.ResolutionId == outcome.JudgmentFrameId).ToArray();
        return results is [var result] && result.ParentResolutionId == frame.Id && result.TargetSeat == outcome.TargetSeat && result.Reason == outcome.Reason && result.CardId == outcome.CardId && result.Suit == outcome.Suit && result.Rank == outcome.Rank && _coreProgramEventHistoryOperations.Value.ProgramEventHistory<ProgramJudgmentOutcomeRecordedEvent>().Count(recorded => recorded.ProgramFrameId == frame.Id && recorded.Outcome == outcome) == 1;
    }

    internal bool IsJudgmentOutcomePrevention(SkillProgramTrigger trigger) => trigger.Effects.Any(effect => effect is { Op: SkillProgramEffectOp.StartJudgment, OutcomeBind: not null }) && trigger.Effects.Any(effect => effect is { Op: SkillProgramEffectOp.PreventCurrentDamage, Condition.Kind: SkillProgramConditionKind.JudgmentOutcomeMatchesSuits });
    internal bool HasRecipientJudgmentOutcomePrevention(int targetSeat) => _coreTableSeatQueriesOperations.IsValidPlayerSeat(targetSeat) && _coreMatchParticipantsPlayersAccess._players[targetSeat].IsAlive && _coreProgramLifecycleOperations.CollectProgramTriggerCandidates(_coreMatchParticipantsPlayersAccess._players[targetSeat], SkillProgramTriggerWindow.BeforeDamageApplied).Any(candidate => _coreProgramLifecycleOperations.GetProgramTrigger2(candidate)is { Subject: SkillProgramTriggerSubject.DamageTarget } trigger && IsJudgmentOutcomePrevention(trigger));
}
