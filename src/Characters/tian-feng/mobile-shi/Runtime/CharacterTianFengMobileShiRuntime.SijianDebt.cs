#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterTianFengMobileShiRuntime
{
    private const string ShiTfNextUseDebt = "next-use-debt";

    private IEnumerable<MobileShiTianFengDebtIssuedEvent> PendingShiTfDebts(int actor)
    {
        if (!_coreMatchParticipantsPlayersAccess._players[actor].IsAlive ||
            _contentRegistryOperations._contentRegistry.Skills.GetValueOrDefault(ShiTfSijian)?.Program is not { } program)
            yield break;

        var history = _coreProgramEventHistoryOperations.Value;
        foreach (var debt in history.ProgramEventHistory<MobileShiTianFengDebtIssuedEvent>())
            if (debt.TargetSeat == actor && debt.GameplayHash == program.GameplayHash &&
                debt.Source is { SkillId: ShiTfSijian, BindingId: "last-hand" or "enter-dying" } &&
                _coreMatchParticipantsPlayersAccess._players[debt.Source.OwnerSeat].IsAlive &&
                !history.ProgramEventHistory<MobileShiTianFengDebtClaimedEvent>().Any(claim => claim.IssuingFrameId == debt.FrameId))
                yield return debt;
    }

    private long? FirstShiTfDebtUse(MobileShiTianFengDebtIssuedEvent debt) =>
        _coreProgramEventHistoryOperations.Value.ProgramEventHistory<CardActionAcceptedEvent>().Select(fact => fact.Action)
            .Where(action => action.ActionId > debt.AfterActionId && action.ActorSeat == debt.TargetSeat &&
                (action.Type == CardActionType.Use || _actualUseHistory.FindAction(action.ActionId) is { IsSelfNativeResponseUse: true }))
            .OrderBy(action => action.ActionId).FirstOrDefault()?.ActionId;

    internal IEnumerable<MobileShiTianFengDebtIssuedEvent> ShiTfUseDebts(int owner, string instance, string hash, long action, int actor) =>
        PendingShiTfDebts(actor).Where(debt => debt.Source.OwnerSeat == owner && debt.Source.SkillInstanceId == instance &&
            debt.GameplayHash == hash && FirstShiTfDebtUse(debt) == action);

    [ProgramPipelineHook(ProgramPipelinePhase.RequiresVirtualSlashAction, 47500)]
    internal bool RequiresShiTfDebtVirtualSlashAction(int actor) => PendingShiTfDebts(actor).Any(debt => FirstShiTfDebtUse(debt) is null);

    [ProgramPipelineHook(ProgramPipelinePhase.ObservesResponseUseCompletion, 47500)]
    internal bool ObservesShiTfDebtResponse(CardActionContext action) =>
        action.Type == CardActionType.Response && PendingShiTfDebts(action.ActorSeat).Any(debt => FirstShiTfDebtUse(debt) == action.ActionId);

    [ProgramPipelineHook(ProgramPipelinePhase.CollectIssuedCardTrigger, 47500)]
    internal void CollectShiTfDebtUses(CardActionContext action, SkillProgramTriggerWindow window, List<ProgramCardTriggerCandidate> candidates)
    {
        if (window != SkillProgramTriggerWindow.CardUseCompleted)
            return;

        var opponent = action.TargetSeats.Distinct().ToArray() is [var target] ? target : -1;
        foreach (var debt in PendingShiTfDebts(action.ActorSeat))
        {
            var source = debt.Source;
            if (candidates.Any(candidate => candidate.OwnerSeat == source.OwnerSeat && candidate.SkillId == source.SkillId &&
                candidate.SkillInstanceId == source.SkillInstanceId && candidate.TriggerId == ShiTfNextUseDebt) || FirstShiTfDebtUse(debt) != action.ActionId)
                continue;

            var trigger = _contentRegistryOperations._contentRegistry.GetSkill(source.SkillId).Program!.Triggers.Single(t => t.Id == ShiTfNextUseDebt);
            var facts = _coreProgramLifecycleOperations.CaptureProgramTriggerFacts2(_coreMatchParticipantsPlayersAccess._players[source.OwnerSeat], action);
            var context = _cardActions.CreateCardActionProgramContext(action, window, 0, source.OwnerSeat, opponent, facts);
            candidates.Add(new(source.OwnerSeat, opponent, source.SkillId, trigger.Id, debt.GameplayHash, source.SkillInstanceId, trigger.Priority, context));
        }
    }

    [ProgramPipelineHook(ProgramPipelinePhase.IssuedTriggerCandidate, 47500)]
    internal bool IsIssuedShiTfDebt(ProgramTriggerCandidate candidate, ProgramSkillWindowContext context)
    {
        if (candidate.SkillId != ShiTfSijian || candidate.BindingId != ShiTfNextUseDebt || context.OwnerSeat != candidate.OwnerSeat ||
            context is not { Window: SkillProgramTriggerWindow.CardUseCompleted, CardUse: { } use } ||
            _programFrames.Find(context.ParentFrameId) is not ProgramCardTriggerWindowFrame window ||
            window.ParentFrameId != use.ParentCardUseFrameId || window.Action.ActionId != use.CardActionId ||
            window.Action.ActorSeat != use.ActorSeat || context.SourceSeat != use.ActorSeat || window.Action.EffectiveKind != use.EffectiveKind ||
            window.CandidateIndex < 0 || window.CandidateIndex >= window.Candidates.Count ||
            CoreGameEngineCardActionsRuntime.ToSharedCandidate(window.Candidates[window.CandidateIndex]) != candidate)
            return false;

        var completed = window.Action.Type == CardActionType.Use
            ? window.Continuation is ProgramCardContinuation.CompletedCard or ProgramCardContinuation.CompletedSlash &&
                _programFrames.Find(window.ParentFrameId) is CardUseFrame { Step: ResolutionFrameStep.Completed, Action: { } original } &&
                original.ActionId == use.CardActionId && original.ActorSeat == use.ActorSeat
            : window.CompletedResponseReturn is { IsCommitted: false } response &&
                _responseUseCompletion.IsCompletedResponseUse2(window.Action, response.Kind) &&
                _responseUseCompletion.IsCompletedResponseParentConsistent(window);
        return completed && ShiTfUseDebts(candidate.OwnerSeat, candidate.SkillInstanceId, candidate.GameplayHash, use.CardActionId, use.ActorSeat).Any();
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, 47501)]
    internal bool StartIssuedShiTfDebtAfterSkillLoss(ProgramSkillFrame frame)
    {
        if (frame is not { SkillId: ShiTfSijian, TriggerId: ShiTfNextUseDebt, ActivationId: ShiTfNextUseDebt, InstructionIndex: 0,
                MobileShiTianFeng: null, WindowContext: { } context } ||
            _programFrames.Find(context.ParentFrameId) is not ProgramCardTriggerWindowFrame { Activated: true } window ||
            window.CandidateIndex < 0 || window.CandidateIndex >= window.Candidates.Count)
            return false;

        var candidate = CoreGameEngineCardActionsRuntime.ToSharedCandidate(window.Candidates[window.CandidateIndex]);
        return CoreGameEngineDamageTargetMountObserverRuntime.MountObserverCandidateMatches(frame, candidate) &&
            IsIssuedShiTfDebt(candidate, context);
    }
}
