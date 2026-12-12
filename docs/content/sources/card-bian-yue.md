# 卞玥（经典）

依据 [BWIKI 卞玥](https://wiki.biligame.com/sgs/index.php?title=卞玥&oldid=77565) 的经典栏，归入荟萃·皇家贵胄。魏，女，3 体力。图鉴沿用 SP 分组和缺图显示。已有卞夫人·OL 的技能是挽危、约俭，两个版本各自保留。

- [庇族](https://wiki.biligame.com/sgs/index.php?title=庇族&oldid=71659) 在发动时一次确定所有与自己手牌数相同的存活角色，包含自己。按座次依次摸牌，期间人数和手牌数变化不重选。每回合记录每个完整目标集合。与此前任一次集合相同，即使中间换过一组或手牌数已变化，也在本次摸牌后令庇族失效至回合清理，并回复 1 点体力。
- [无胁](https://wiki.biligame.com/sgs/index.php?title=无胁&oldid=71660) 在自己的回合实际结束时选择一名其他角色，允许空手。双方交换全部手牌，等待移动引发的结算完成后，按当前手牌检查卞玥自己的伤害牌。沿用引擎对各类杀和伤害类普通锦囊的判定。多张时由本人私下决定从牌堆底向上的顺序，其他角色看不到排序候选。

[人物清单](../../../src/Characters/bian-yue/card/Content/card-bian-yue.character.json) · [技能规则](../../../src/Characters/bian-yue/card/Skills/card-bian-yue.rules.json) · [目标判重](../../../src/Characters/bian-yue/card/Runtime/Bizu.cs) · [换牌和置底](../../../src/Characters/bian-yue/card/Runtime/Wuxie.cs) · [命令回归](../../../tests/CardGame.Core.Tests/CardBianYueChecks.cs)
