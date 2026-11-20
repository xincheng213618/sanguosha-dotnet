#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterGaoLanOlRuntime
{
    private const string Xizhen = "ol:xizhen";

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, 71630)]
    internal void CaptureXizhenPhase(PlayerMarkerChangedEvent marker)
    {
        if (marker is not { Marker: PlayerMarkerKind.XiZhen, Delta: 1, Reason: "program.participant-marker", SkillOwnerSeat: { } issuer } ||
            _turn._phase != TurnPhase.Play || _turn._currentSeat != issuer ||
            _frames.Top is not ProgramSkillFrame { SkillId: Xizhen, TriggerId: "xizhen-launch", SelectedTargetSeats: [var recipient],
                WindowContext: { Window: SkillProgramTriggerWindow.PlayPhaseStarting } context } launch ||
            launch.Id != marker.ResolutionId || launch.OwnerSeat != issuer || recipient != marker.PlayerSeat ||
            _frames.ParentOf(launch.Id) is not PlayPhaseStartingBoundaryFrame boundary || boundary.Id != context.ParentFrameId || boundary.OwnerSeat != issuer)
            return;

        var owner = _coreMatchParticipantsPlayersAccess._players[issuer];
        if (owner.XizhenPhase is not { } phase || phase.Turn != _turn._turnNumber || phase.PlayPhaseInstanceId != _playPhase._cardUseDebitPhaseInstanceId)
            owner.XizhenPhase = phase = new(_turn._turnNumber, _playPhase._cardUseDebitPhaseInstanceId);
        phase.Recipients[launch.SkillInstanceId] = recipient;
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, 71630, SkillProgramEffectOp.XiZhenResponseBenefit)]
    internal bool CanOfferXizhenResponse(ProgramTriggerLegalityContext candidate) =>
        candidate.SkillId == Xizhen && XizhenRecipient(candidate.Context, candidate.Owner, candidate.Candidate.SkillInstanceId) is not null;

    private int? XizhenRecipient(ProgramSkillWindowContext? context, CharacterState owner, string skillInstanceId)
    {
        if (context?.Window != SkillProgramTriggerWindow.CardResponseAccepted || _turn._phase != TurnPhase.Play ||
            _turn._currentSeat != owner.Seat || owner.XizhenPhase is not { } phase || phase.Turn != _turn._turnNumber ||
            phase.PlayPhaseInstanceId != _playPhase._cardUseDebitPhaseInstanceId ||
            !phase.Recipients.TryGetValue(skillInstanceId, out var recipient) ||
            _frames.Find(context.ParentFrameId) is not ProgramCardTriggerWindowFrame
                { Action: { Type: CardActionType.Response } reply } response ||
            reply.ActionId != context.CardUse?.CardActionId ||
            FindXizhenAnsweredUse(response, owner.Seat) is not { Action: var use, Phase: TurnPhase.Play } answered ||
            use.ActorSeat != owner.Seat || answered.TurnOwner != owner.Seat ||
            answered.ActualTurn != phase.Turn || answered.PlayPhaseInstanceId != phase.PlayPhaseInstanceId)
            return null;

        var holder = _coreMatchParticipantsPlayersAccess._players[recipient];
        return holder is { IsAlive: true, HasHpValue: true } && holder.MarkerSourceCounts.GetValueOrDefault((PlayerMarkerKind.XiZhen, owner.Seat)) > 0
            ? recipient : null;
    }

    private ActualCardUseHistoryEntry? FindXizhenAnsweredUse(ProgramCardTriggerWindowFrame response, int owner)
    {
        var reply = response.Action;
        if (reply.EffectiveKind == CardKind.Nullification &&
            _frames.Find(response.ParentFrameId) is NullificationWindowFrame { ChainDepth: > 1 } chain)
            return chain.DirectlyAnsweredCounterspell(reply.ActionId) is { } prior && prior.ActorSeat == owner &&
                _actualUses.FindAction(prior.ActionId) is
                    { IsSelfNativeResponseUse: true, Action: { Type: CardActionType.Response, EffectiveKind: CardKind.Nullification } } counterspell
                ? counterspell : null;

        return reply.OpponentSeat == owner && reply.ParentActionId is { } answeredId &&
            _actualUses.FindAction(answeredId) is { Action.Type: CardActionType.Use } ordinary
            ? ordinary : null;
    }

    SkillProgramStepOutcome IGaoLanProgramHost.XizhenResponseBenefit(ProgramSkillFrame frame)
    {
        if (XizhenRecipient(frame.WindowContext, _coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat], frame.SkillInstanceId) is not { } recipient)
            return SkillProgramStepOutcome.Continue;

        var active = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
        _coreRuntimeOperations.ReplaceRuntimeTop(active with
        {
            OperationRecovery = new(new(frame.Id, frame.InstructionIndex, frame.GameplayHash), frame.OwnerSeat, recipient, 1)
        });
        _kernelCoreGameEngineAdvancedLifecycleHostOperations.CreateProgramSkillHost().Recover(frame.Id, frame.OwnerSeat, recipient, 1, null, null);
        _coreProgramRecoveryReceiptsOperations.FinishSynchronousOperationRecovery(frame.Id);
        _coreRuntimeOperations.AdvanceRuntimeProgram(frame.Id);
        return SkillProgramStepOutcome.AwaitChild;
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, 71630)]
    internal bool ResumeXizhenProgramResponseBenefit(ProgramSkillFrame frame)
    {
        if (frame.OperationRecovery is not { } recovery ||
            ProgramInstructionResolver.Default.Resolve(frame, _contentRegistryOperations._contentRegistry.GetSkill(frame.SkillId).Program!)
                .GetPausedInstruction(frame.InstructionIndex).Effect.Op != SkillProgramEffectOp.XiZhenResponseBenefit)
            return false;
        if (!recovery.BelongsTo(frame) || recovery.SourceSeat != frame.OwnerSeat || recovery.RequestedAmount != 1)
            throw new InvalidOperationException("Xizhen lost its original recovery request.");
        if (_kernelCoreGameEngineAdvancedLifecycleHostOperations.CreateProgramSkillHost().TryStartPostInstructionWindow(frame.Id))
            return true;

        frame = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
        if (frame.OperationRecovery?.Result is null)
            throw new InvalidOperationException("Xizhen resumed before its recovery returned.");
        _coreRuntimeOperations.ReplaceRuntimeTop(frame with { OperationRecovery = null });
        if (_coreMatchOutcomeWinnerAccess._winner == Winner.None && _coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat].IsAlive)
        {
            var holder = _coreMatchParticipantsPlayersAccess._players[recovery.TargetSeat];
            var draw = _coreTreatedWoundedOperations.IsRuleWounded(holder) ? 1 : 2;
            _coreProgramLifecycleOperations.DrawProgramCards(frame.Id, frame.OwnerSeat, draw, null, null,
                SkillProgramCardSetVisibility.Private, new($"skill-program.{frame.SkillId}.xizhen"));
        }

        _coreRuntimeOperations.AdvanceRuntimeProgram(frame.Id);
        return true;
    }
}
