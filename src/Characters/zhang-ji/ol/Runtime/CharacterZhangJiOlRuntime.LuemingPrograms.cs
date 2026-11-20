#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterZhangJiOlRuntime
{
    private const string LuemingJudgmentReason = "lueming", LuemingJudgmentBind = "zhang-ji-rank";

    internal int ZhangJiLueMingCount(int owner) => _coreAlternatingBenefitsOperations.CompleteProgramEventHistory().OfType<ZhangJiStartedEvent>().Count(e => e.Source.OwnerSeat == owner && !e.Equipment);
    internal bool CanBeginZhangJiJudgment(ProgramSkillFrame f, int targetSeat, string reason, string bind, SkillProgramCardSetVisibility visibility) => f.ZhangJi is { Stage: "judgment", Equipment: false, ChosenRank: >= 1 and <= 13, JudgmentId: not null } && ValidZhangJi(f) && targetSeat == f.OwnerSeat && reason == LuemingJudgmentReason && bind == LuemingJudgmentBind && visibility == SkillProgramCardSetVisibility.Public;
    internal bool IsZhangJiJudgment(JudgmentFrame j, ProgramSkillFrame f) => f.ZhangJi is { Equipment: false, Stage: "judgment", JudgmentId: { } id } && ValidZhangJi(f) && j.Id == id && j.ParentFrameId == f.Id && j.TargetSeat == f.OwnerSeat && j.SourceSeat == f.OwnerSeat && j.Continuation == JudgmentContinuationKind.ProgramSkill && j.Reason == LuemingJudgmentReason && j.ProgramResultBind == LuemingJudgmentBind && j.ProgramResultVisibility == SkillProgramCardSetVisibility.Public;

    private static ProgramJudgmentOutcomeBinding? ZhangJiJudgmentOutcome(ProgramSkillFrame f) =>
        f.ZhangJi?.JudgmentId is { } id && f.JudgmentOutcomeBindings is
            [{ Name: LuemingJudgmentBind, ResultBind: LuemingJudgmentBind, Reason: LuemingJudgmentReason } outcome] &&
        outcome.JudgmentFrameId == id && outcome.InstructionIndex == f.InstructionIndex && outcome.TargetSeat == f.OwnerSeat ? outcome : null;

    internal bool TryReturnZhangJiJudgment(GameEngine.JudgmentCompletionReceipt receipt)
    {
        var j = receipt.Frame;
        if (_resolutionStackOperations._resolutionStack.OfType<ProgramSkillFrame>().SingleOrDefault(f => f.Id == j.ParentFrameId)is not { ZhangJi: not null } f)
            return false;
        if (!IsZhangJiJudgment(j, f))
            throw new InvalidOperationException("Lueming received a foreign judgment return.");
        _coreProgramJudgmentOutcomesOperations.RecordProgramJudgmentOutcome(f, receipt, LuemingJudgmentBind);
        f = _coreProgramLifecycleOperations.GetActiveProgramFrame(f.Id);
        _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { ZhangJi = f.ZhangJi! with { Stage = "outcome" } });
        ResumeZhangJi(f.Id);
        return true;
    }

    internal void IssueZhangJiOutcome(ProgramSkillFrame f)
    {
        var r = f.ZhangJi!;
        if (!_coreMatchParticipantsPlayersAccess._players[r.Target].IsAlive || _coreMatchOutcomeStatusWinnerAccess._winner != Winner.None)
        {
            FinishZhangJi(f);
            return;
        }

        var outcome = ZhangJiJudgmentOutcome(f) ?? throw new InvalidOperationException("Lueming lost its original finalized judgment outcome.");
        if (outcome.Rank == r.ChosenRank)
        {
            _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { ZhangJi = r with { Stage = "damage" } });
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new ZhangJiDamageIssuedEvent(f.Id, f.OwnerSeat, r.Target, 2));
            _coreSkillProgramsOperations.BeginProgramSkillDamage(f, r.Target, 2);
            return;
        }

        if (!_coreMatchParticipantsPlayersAccess._players[f.OwnerSeat].IsAlive)
        {
            FinishZhangJi(f);
            return;
        }

        var cards = new[]
        {
            CardLocation.Hand(r.Target),
            CardLocation.Equipment(r.Target),
            CardLocation.Judgment(r.Target)
        }.SelectMany(loc => _cardZonesOperations._cardZones.CardsAt(loc)).Where(c => !_coreForeignEquipmentDiscardPoliciesOperations.IsForeignEquipmentDiscardPrevented(f.OwnerSeat, c, _cardZonesOperations._cardZones.GetLocation(c.Id), OwnedCardMoveIntent.Obtain)).OrderBy(c => c.Id).ToArray();
        if (cards.Length == 0)
        {
            FinishZhangJi(f);
            return;
        }

        var card = cards[_randomOperations._random.Next(cards.Length)];
        var from = _cardZonesOperations._cardZones.GetLocation(card.Id);
        var before = _coreCardMovementJournalCardMovementsMovementSequenceAccess._movementSequence;
        _coreRuntimeOperations.ReplaceRuntimeTop(f = f with { ZhangJi = r with { Stage = "movement", Before = before, After = before, GainCard = card.Id, GainFrom = from }, PendingMovementContinuation = new(f.OwnerSeat, 0, null) });
        _coreProgramAtomicCardMovesOperations.MoveProgramCardsFromMultipleSources([card.Id], CardLocation.Hand(f.OwnerSeat), new(ZhangJiGainReason), (_, records) =>
        {
            var current = _coreProgramLifecycleOperations.GetActiveProgramFrame(f.Id);
            _coreRuntimeOperations.ReplaceRuntimeTop(current with { ZhangJi = current.ZhangJi!with { After = _coreCardMovementJournalCardMovementsMovementSequenceAccess._movementSequence } });
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new ZhangJiCardGainedEvent(f.Id, r.Target, f.OwnerSeat, before, _coreCardMovementJournalCardMovementsMovementSequenceAccess._movementSequence));
        });
        if (!_coreCardMovementProgramsOperations.TryBeginCardsMovedProgramWindow(f.Id))
            _coreRuntimeOperations.ReturnRuntimeProgramMovement(f.Id);
    }
}
