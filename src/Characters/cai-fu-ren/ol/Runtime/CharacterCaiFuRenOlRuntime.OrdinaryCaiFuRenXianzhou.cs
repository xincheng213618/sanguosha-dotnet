#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterCaiFuRenOlRuntime
{
    internal bool HasOrdinaryCaiFuRenCapability => _contentRegistryOperations._contentRegistry.ProgramDependencies.HasActivationOperation(SkillProgramEffectOp.ResolveOrdinaryCaiFuRenXianzhou) || _contentRegistryOperations._contentRegistry.ProgramDependencies.HasTriggerOperation(SkillProgramEffectOp.ResolveOrdinaryCaiFuRenQieting);

    internal static CardConversionSource OrdinaryCaiFuRenSource(ProgramSkillFrame f) => RuntimeSkills.RuntimeRules_cai_fu_ren_ol_OrdinaryCaiFuRenXianzhou.OrdinaryCaiFuRenSource(f);
    [ProgramActivationLegality(ProgramActivationLegalityPhase.BeforeCardCount, 27595, SkillProgramEffectOp.ResolveOrdinaryCaiFuRenXianzhou)]
    internal bool CanActivateOrdinaryCaiFuRenXianzhou(ProgramActivationLegalityContext c) => c.Owner.IsAlive && _coreActualTurnProgressCurrentSeatPhaseTurnNumberAccess._phase == TurnPhase.Play && c.OwnerSeat == _coreActualTurnProgressCurrentSeatPhaseTurnNumberAccess._currentSeat && _coreEquipmentDonationProgramsOperations.HasPayableAllEquipmentDonation(c.OwnerSeat, c.Program.Id, "ordinary-xianzhou");
    internal bool IsIssuedOrdinaryCaiFuRenXianzhou(ProgramSkillFrame f) =>
        f is { SkillId: "ol:xianzhou", ActivationId: "all-equipment-donation", EquipmentDonation.UsageId: "ordinary-xianzhou" } &&
        _coreEquipmentDonationObserversOperations.Value.IsValidAllEquipmentDonation(f);

    [ProgramContinuation(ProgramContinuationKind.Movement, 27595)]
    internal bool ReturnPaidOrdinaryXianzhouMovement(ProgramSkillFrame f)
    {
        if (f.SkillId != "ol:xianzhou" || f.EquipmentDonation is not { Stage: EquipmentDonationStage.PaidMovement })
            return false;
        if (!IsIssuedOrdinaryCaiFuRenXianzhou(f) || f.PendingMovementContinuation is not { SubjectSeat: var subject, BeforeCount: 0, CoverageResultBind: null } || subject != f.OwnerSeat)
            throw new InvalidOperationException("Ordinary Xianzhou movement must return its exact already-paid donation.");
        // The generic movement return cancels dead holders. This paid operation
        // instead drains the remaining native payment children and lets the
        // recipient-owned benefit cursor decide whether a new effect is legal.
        if (_coreEquipmentDonationProgramsOperations.AwaitEquipmentDonationMovements(f.Id) == SkillProgramStepOutcome.Continue)
            _coreRuntimeOperations.AdvanceRuntimeProgram(f.Id);
        return true;
    }

    SkillProgramStepOutcome IOrdinaryCaiFuRenHost.Xianzhou(ProgramSkillFrame f, string stateId) => _coreEquipmentDonationProgramsOperations.RunAllEquipmentDonation(f, stateId);
    SkillProgramStepOutcome IOrdinaryCaiFuRenHost.Qieting(ProgramSkillFrame f) => BeginOrdinaryQieting(f);
    [ProgramAiChoice(SkillProgramEffectOp.ResolveOrdinaryCaiFuRenXianzhou)]
    internal PromptChoice ChooseOrdinaryXianzhouAi(PendingDecision d, ProgramSkillFrame f) => _coreEquipmentDonationProgramsOperations.SelectAiEquipmentDonation(d, f);
}
