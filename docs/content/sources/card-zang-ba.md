# 臧霸（经典）

依据 [BWIKI 臧霸](https://wiki.biligame.com/sgs/index.php?title=臧霸&oldid=77756) 的经典栏，归入荟萃·天下归心。魏，男，4 体力。普通身份场选将与图鉴收录这个版本，沿用缺图显示。

- [横江](https://wiki.biligame.com/sgs/index.php?title=横江&oldid=66023) 在本人每受到 1 点伤害后分别询问。每次接受都使当前实际回合角色本回合的手牌上限减 1。多次发动累加，放弃不计入次数。
- 每名发动者在该回合结束时统一结算一次。只要回合角色在自己的弃牌阶段执行过实际弃牌，发动者就摸 1 张。若未弃置过牌，包括跳过弃牌阶段，摸牌数等于本回合本人发动次数。使用牌进入弃牌堆、其他角色弃牌均不计入。
- 扣减上限沿用引擎的回合修正。技能来源丢失后，已生效的扣减和已约定的摸牌保留。发动者死亡会取消其摸牌。原有[官渡活动版](../../../src/Activities/Guandu/Skills/guandu-activity.presentation.json)在回合角色于弃牌阶段弃牌后没有摸牌收益，该活动沿用原规则。

[武将资料](../../../src/Characters/zang-ba/card/Content/card-zang-ba.character.json) · [技能声明](../../../src/Characters/zang-ba/card/Skills/card-zang-ba.rules.json) · [回合结算](../../../src/Characters/zang-ba/card/Runtime/Hengjiang.cs) · [命令回归](../../../tests/CardGame.Core.Tests/CardZangBaChecks.cs)
