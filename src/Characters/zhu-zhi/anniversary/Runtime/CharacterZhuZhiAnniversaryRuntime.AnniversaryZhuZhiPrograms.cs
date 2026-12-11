#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CharacterZhuZhiAnniversaryRuntime
{
    SkillProgramStepOutcome IAnniversaryZhuZhiHost.Qualify(ProgramSkillFrame frame, string resultBind) => QualifyAnniversaryAnguo(frame, resultBind);
    internal SkillProgramStepOutcome QualifyAnniversaryAnguo(ProgramSkillFrame supplied, string bind)
    {
        var f = _coreProgramLifecycleOperations.GetActiveProgramFrame(supplied.Id);
        if (!AnniversaryZhuZhiComposition.IsAnguo(f.SkillId) || f.ActivationId != AnniversaryZhuZhiComposition.Activation || f.TriggerId is not null || f.SelectedTargetSeats is not [var selected] || selected == f.OwnerSeat || f.ChoiceBindings.Any(b => b.Name == bind) || _corePrivateOfferReturnsOperations.GetPausedPrivateOfferEffect(f) is not { Op: SkillProgramEffectOp.ResolveAnniversaryZhuZhiAnguo } paused || paused.ResultBind != bind)
            throw new InvalidOperationException("Anguo must qualify its original accepted other participant and current unbound branch.");
        var boundary = f.SkillId == AnniversaryZhuZhiComposition.BoundarySkill;
        if (bind == AnniversaryZhuZhiComposition.RecastReady && boundary)
        {
            var allCompleted = true;
            for (var index = 0; index < 3; index++)
            {
                var targetCompleted = CompletedAnguoBranch(f, AnniversaryZhuZhiComposition.Branches[index]);
                var ownerCompleted = CompletedAnguoBranch(f, AnniversaryZhuZhiComposition.Branches[index + 3]);
                allCompleted &= targetCompleted || ownerCompleted;
            }
            BindAnguoChoice(f, bind, allCompleted);
            return SkillProgramStepOutcome.Continue;
        }
        if (!AnniversaryZhuZhiComposition.Branches.Contains(bind))
            throw new InvalidOperationException("Anguo received an invalid branch.");
        var own = bind.StartsWith("owner-", StringComparison.Ordinal);
        var recipient = own ? f.OwnerSeat : selected;
        var branch = bind[(bind.IndexOf('-') + 1)..];
        var eligible = _coreMatchParticipantsPlayersAccess._players[recipient].IsAlive;
        if (own)
        {
            var targetBranch = "target-" + branch;
            var targetResult = f.ChoiceBindings.Single(b => b.Name == targetBranch);
            eligible &= targetResult.ChooserSeat == f.OwnerSeat &&
                (boundary ? !CompletedAnguoBranch(f, targetBranch) : targetResult.OptionId == "skip");
        }

        if (eligible && branch == "hp")
        {
            eligible = _coreMatchParticipantsPlayersAccess._players[recipient].HasHpValue;
            if (eligible)
            {
                var participants = _coreMatchParticipantsPlayersAccess._players.Where(p => p.IsAlive && p.HasHpValue).ToArray();
                foreach (var p in participants)
                    if (_characterDaQiaoXiaoQiaoHappyGodOperations.TryBeginHappyQiaoQuery(_coreProgramLifecycleOperations.GetActiveProgramFrame(f.Id), p.Seat, "instruction-hp"))
                        return SkillProgramStepOutcome.AwaitChild;
                f = _coreProgramLifecycleOperations.GetActiveProgramFrame(f.Id);
                var current = _characterDaQiaoXiaoQiaoHappyGodOperations.HappyQiaoQueryValue(f, recipient, "instruction-hp");
                eligible = participants.All(p => current <= _characterDaQiaoXiaoQiaoHappyGodOperations.HappyQiaoQueryValue(f, p.Seat, "instruction-hp"));
            }
        }
        else if (eligible)
        {
            var count = branch == "hand" ? _corePhysicalOwnedCardQueriesOperations.GetHand(_coreMatchParticipantsPlayersAccess._players[recipient]).Count : _corePhysicalOwnedCardQueriesOperations.GetEquipment(_coreMatchParticipantsPlayersAccess._players[recipient]).Count;
            eligible = _coreMatchParticipantsPlayersAccess._players.Where(p => p.IsAlive).All(p => count <= (branch == "hand" ? _corePhysicalOwnedCardQueriesOperations.GetHand(p).Count : _corePhysicalOwnedCardQueriesOperations.GetEquipment(p).Count));
        }

        f = _coreProgramLifecycleOperations.GetActiveProgramFrame(f.Id);
        BindAnguoChoice(f, bind, eligible);
        if (!boundary)
            _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new AnniversaryZhuZhiBranchEvent(f.Id, new(f.SkillId, CoreGameEngineProgramLifecycleRuntime.GetProgramBindingId(f), f.OwnerSeat, f.SkillInstanceId), bind, recipient, eligible));
        return SkillProgramStepOutcome.Continue;
    }

    private void BindAnguoChoice(ProgramSkillFrame frame, string bind, bool perform) =>
        _coreRuntimeOperations.ReplaceRuntimeTop(frame with
        {
            ChoiceBindings = Array.AsReadOnly(frame.ChoiceBindings.Append(new ProgramChoiceResultBinding(bind,
                perform ? "perform" : "skip", frame.OwnerSeat)).ToArray())
        });

    private static bool CompletedAnguoBranch(ProgramSkillFrame frame, string branch)
    {
        var qualification = frame.ChoiceBindings.Single(binding => binding.Name == branch);
        if (qualification.ChooserSeat != frame.OwnerSeat)
            throw new InvalidOperationException("Anguo lost its original branch qualification.");
        if (qualification.OptionId != "perform")
            return false;
        if (branch.EndsWith("-hp", StringComparison.Ordinal))
        {
            var recovery = frame.ChoiceBindings.SingleOrDefault(binding => binding.Name == AnniversaryZhuZhiComposition.RecoveredBind(branch));
            return recovery is { OptionId: "perform" } && recovery.ChooserSeat == frame.OwnerSeat;
        }
        var bind = branch.EndsWith("-hand", StringComparison.Ordinal)
            ? AnniversaryZhuZhiComposition.DrawnBind(branch)
            : AnniversaryZhuZhiComposition.EquipmentBind(branch);
        return frame.CardSetBindings.SingleOrDefault(binding => binding.Name == bind) is { CardIds: [_] };
    }
}
