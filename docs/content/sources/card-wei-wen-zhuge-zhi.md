# 卫温诸葛直（经典）

依据 [BWIKI 卫温诸葛直](https://wiki.biligame.com/sgs/index.php?title=卫温诸葛直&oldid=77568) 的经典栏，归入荟萃·逐鹿天下。吴，男，4 体力。两人合用一张武将牌，沿用 SP 图鉴分组和缺图显示。

[浮海](https://wiki.biligame.com/sgs/index.php?title=浮海&oldid=64689) 在出牌阶段先选一张手牌和有手牌的上家或下家。公开所选牌后，由对方选一张手牌展示。展示牌留在原手牌区，分别等待展示触发结算。只有实际选择者能看到未展示的候选牌。

- 点数相同或本人更大时，自己弃置展示的牌。沿原来选择的方向，在弃牌的后续结算完成后，从当前对手的位置继续找下一名存活角色。按实际座次取相邻角色，距离修正不改变顺序。
- 同一出牌阶段每名其他角色至多参与一次。遇到自己、已参与者或没有手牌的相邻角色时，本次流程结束。若另一侧还有未参与的合法角色，仍能从另一侧发动。本人的手牌用完时也停止。
- 对手点数更大时，由对手弃置其展示的牌。本人和该对手依次摸牌，数量为本阶段因浮海实际弃置自己牌的数量加一。随后浮海失效至出牌阶段结束。再次进入出牌阶段时，计数与参与限制重新开始。

[人物清单](../../../src/Characters/wei-wen-zhuge-zhi/card/Content/card-wei-wen-zhuge-zhi.character.json) · [技能规则](../../../src/Characters/wei-wen-zhuge-zhi/card/Skills/card-wei-wen-zhuge-zhi.rules.json) · [座次、展示与结算](../../../src/Characters/wei-wen-zhuge-zhi/card/Runtime/Fuhai.cs) · [命令回归](../../../tests/CardGame.Core.Tests/CardWeiWenZhugeZhiChecks.cs)
