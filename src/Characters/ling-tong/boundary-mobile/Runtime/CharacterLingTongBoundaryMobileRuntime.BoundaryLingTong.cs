#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterLingTongBoundaryMobileRuntime
{
    SkillProgramStepOutcome IBoundaryLingTongHost.SelectEquipmentPair(ProgramSkillFrame frame) => SelectBoundaryLingTongEquipmentPair(frame);
    IReadOnlyList<int> IBoundaryLingTongQueries.MovableSources(int ownerSeat) => Array.AsReadOnly(BoundaryLingTongEquipmentPairs(ownerSeat).Select(p => p.Source).Distinct().ToArray());
    internal IEnumerable<(int Source, int Destination)> BoundaryLingTongEquipmentPairs(int ownerSeat)
    {
        var peers = _coreMatchParticipantsPlayersAccess._players.Where(player => player.IsAlive && player.Seat != ownerSeat);
        var reason = ProgramPaidCardRuntime.SelectedOwnedCardMoveReason(BoundaryLingTongComposition.Skill);
        return from source in peers
               from recipient in peers
               where source.Seat != recipient.Seat && _corePhysicalOwnedCardQueriesOperations.GetEquipment(source).Any(card =>
                   _coreEquipmentPlacementOperations.CanTransferOwnedEquipmentToFreeSlot(
                       card, CardLocation.Equipment(source.Seat), recipient.Seat, reason))
               select (source.Seat, recipient.Seat);
    }
    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeGainQualification, 56800, SkillProgramEffectOp.SelectBoundaryLingTongEquipmentPair)]
    internal bool QualifyBoundaryLingTongXuanfeng(ProgramTriggerLegalityContext gate)
    {
        if (gate.SkillId != BoundaryLingTongComposition.Skill)
            return true;
        if (gate.Trigger.Id == "equipment-left")
            return gate.Context.MovementBatch is { } b && b.Movements.Any(m => m.From == CardLocation.Equipment(gate.OwnerSeat));
        var phase = _coreActualDiscardRecoveryPhasesOperations.CurrentActualDiscardRecoveryPhase();
        if (gate.Trigger.Id != "discard-phase" || phase is not { Kind: ActualDiscardRecoveryPhaseKind.Discard } || phase.ActorSeat != gate.OwnerSeat || phase.ActualTurnOwnerSeat != gate.OwnerSeat)
            return false;
        var invocations = _coreProgramEventHistoryOperations.Value.ProgramEventHistory<NativeLogicalDiscardInvocationRecordedEvent>().Where(e => e.Phase == phase && e.ExecutorSeat == gate.OwnerSeat).Select(e => e.InvocationId).ToHashSet();
        return _coreProgramEventHistoryOperations.Value.ProgramEventHistory<NativeLogicalDiscardMaterialCompletedEvent>().Count(e => invocations.Contains(e.InvocationId) && e.From.OwnerSeat == gate.OwnerSeat && e.From.Zone is CardZoneKind.Hand or CardZoneKind.Equipment) >= 2;
    }

    internal SkillProgramStepOutcome SelectBoundaryLingTongEquipmentPair(ProgramSkillFrame frame)
    {
        var f = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
        var choices = BoundaryLingTongEquipmentPairs(f.OwnerSeat).Select(pair => new PromptChoice(
            new ChoiceId($"boundary-ling-tong.{f.Id}.{pair.Source}.{pair.Destination}"),
            $"将 {_coreMatchParticipantsPlayersAccess._players[pair.Source].Name} 装备区的一张牌移给 {_coreMatchParticipantsPlayersAccess._players[pair.Destination].Name}",
            [], [pair.Source, pair.Destination], new Dictionary<string, string>
            {
                ["program-action"] = "boundary-ling-tong-equipment",
                ["frame-id"] = f.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)
            })).ToArray();
        if (choices.Length == 0)
        {
            _coreProgramLifecycleOperations.CancelProgramBindingAndCleanup(f, "已经没有可移动的其他角色装备。");
            return SkillProgramStepOutcome.AwaitChild;
        }

        var skill = _contentRegistryOperations._contentRegistry.GetSkill(f.SkillId);
        _corePendingDecisionPolicyPipelineOperations._pendingDecision = new PendingDecision(DecisionKind.ProgramTrigger, f.OwnerSeat, "【旋风】选择装备的原角色与接收角色。", [], [], f.OwnerSeat)
        {
            PromptId = _coreNativePromptBoundaryOperations.CreatePromptId(),
            SkillPrompt = new(f.SkillId, skill.Name, "旋风 · 移动装备", skill.Description),
            Choices = Array.AsReadOnly(choices)
        };
        _coreMatchOutcomeStatusAccess._status = _coreMatchParticipantsPlayersAccess._players[f.OwnerSeat].IsHuman ? EngineStatus.AwaitingHumanResponse : EngineStatus.Running;
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramAiChoice(SkillProgramEffectOp.SelectBoundaryLingTongEquipmentPair)]
    internal static PromptChoice ChooseAiBoundaryLingTongEquipmentPair(PendingDecision decision, ProgramSkillFrame frame) => decision.Choices[0];
    [ProgramAnswer("boundary-ling-tong-equipment")]
    internal void AnswerBoundaryLingTongEquipmentPair(PromptChoice choice)
    {
        if (_resolutionStackOperations._resolutionStack.LastOrDefault()is not ProgramSkillFrame { SkillId: BoundaryLingTongComposition.Skill } f || ProgramInstructionResolver.Default.Resolve(f, _contentRegistryOperations._contentRegistry.GetSkill(f.SkillId).Program!).GetPausedInstruction(f.InstructionIndex).Effect.Op != SkillProgramEffectOp.SelectBoundaryLingTongEquipmentPair || _corePendingDecisionPolicyPipelineOperations._pendingDecision?.PlayerSeat != f.OwnerSeat || choice.Parameters.GetValueOrDefault("frame-id") != f.Id.ToString(System.Globalization.CultureInfo.InvariantCulture) || choice.Cards.Count != 0 || choice.Targets is not [var source, var destination] || !BoundaryLingTongEquipmentPairs(f.OwnerSeat).Contains((source, destination)))
            throw new InvalidOperationException("The mobile Xuanfeng pair no longer matches its original frame and legal equipment transfer.");
        _coreNativePromptBoundaryOperations.ClearPendingDecision();
        _coreRuntimeOperations.ReplaceRuntimeTop(f with { SelectedTargetSeats = Array.AsReadOnly(new[] { source, destination }) });
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new BoundaryLingTongEquipmentPairSelectedEvent(f.Id, f.OwnerSeat, f.SkillInstanceId, f.GameplayHash, source, destination));
        _coreRuntimeOperations.AdvanceRuntimeProgram(f.Id);
    }
}
