namespace CardGame.Core;

internal sealed partial class ShiTaiShiCiRuntime
{
    private const int ChooseHanzhanValue = 19;
    private const int ChooseZhanlieValue = 20;

    private IndexedSkillProgramInstance? OverseasZhenfengTarget(int ownerSeat, int stage) =>
        facts.ProgramInstances(ownerSeat).FirstOrDefault(instance => instance.SkillId == (stage switch
        {
            ChooseHanzhanValue => ShiTaiShiCiComposition.OverseasHanzhanSkill,
            ChooseZhanlieValue => ShiTaiShiCiComposition.OverseasZhanlieSkill,
            _ => throw new InvalidOperationException("Zhenfeng must choose for Hanzhan or Zhanlie.")
        }));

    private void AddOverseasZhenfengChoices(ProgramSkillFrame frame, Action<string, string> add)
    {
        var stage = frame.ShiTaiShiCi!.Stage;
        if (stage == 0)
        {
            add("recover", "回复2点体力");
            if (OverseasZhenfengTarget(frame.OwnerSeat, ChooseHanzhanValue) is not null ||
                OverseasZhenfengTarget(frame.OwnerSeat, ChooseZhanlieValue) is not null)
                add("modify", "分别修改拥有的【酣战】和【战烈】");
            return;
        }

        var target = OverseasZhenfengTarget(frame.OwnerSeat, stage);
        if (target is null) return;
        var branch = stage == ChooseHanzhanValue ? "fix-hanzhan" : "fix-zhanlie";
        var owner = facts.Player(frame.OwnerSeat);
        var name = target.Definition.Name;
        add($"{branch}-hp", $"将【{name}】的X固定为当前体力值（{owner.Hp}）");
        add($"{branch}-lost", $"将【{name}】的X固定为已损失体力值（{owner.MaxHp - owner.Hp}）");
        add($"{branch}-alive", $"将【{name}】的X固定为存活角色数（{facts.LivingCount}）");
    }

    private void AnswerOverseasZhenfengFix(ProgramSkillFrame frame, ShiTaiShiCiReceipt receipt, string branch)
    {
        if (receipt.Stage == 0 && branch == "modify")
        {
            var stage = OverseasZhenfengTarget(frame.OwnerSeat, ChooseHanzhanValue) is not null
                ? ChooseHanzhanValue : ChooseZhanlieValue;
            frames.ReplaceTop(frame with { ShiTaiShiCi = receipt with { Stage = stage } });
            ContinueShiTz(frame.Id);
            return;
        }

        var target = OverseasZhenfengTarget(frame.OwnerSeat, receipt.Stage) ??
            throw new InvalidOperationException("Zhenfeng lost the skill it can modify.");
        var owner = facts.Player(frame.OwnerSeat);
        var kind = branch[(branch.LastIndexOf('-') + 1)..];
        var value = kind switch
        {
            "hp" => owner.Hp,
            "lost" => owner.MaxHp - owner.Hp,
            "alive" => facts.LivingCount,
            _ => throw new InvalidOperationException("Zhenfeng choice lost its fixed value.")
        };
        SetShiTzFixedX(frame.OwnerSeat, target, value);
        events.AdvanceFact(new ShiTzZhenfengFixedEvent(frame.Id, receipt.Source!, frame.GameplayHash,
            receipt.ActualTurn, kind, value)
        {
            ModifiedSkill = new(target.SkillId, receipt.Stage == ChooseHanzhanValue
                ? ShiTaiShiCiComposition.HanzhanActivation : ShiTaiShiCiComposition.ZhanlieRangeTrigger,
                frame.OwnerSeat, target.SkillInstanceId)
        });
        if (receipt.Stage == ChooseHanzhanValue && OverseasZhenfengTarget(frame.OwnerSeat, ChooseZhanlieValue) is not null)
        {
            frames.ReplaceTop(frames.ActiveProgram(frame.Id) with { ShiTaiShiCi = receipt with { Stage = ChooseZhanlieValue } });
            ContinueShiTz(frame.Id);
            return;
        }
        FinishShiTzOperation(frames.ActiveProgram(frame.Id));
    }
}
