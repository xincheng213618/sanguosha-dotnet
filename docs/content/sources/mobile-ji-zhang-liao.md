# 骥张辽·移动版

[移动版百科·骥张辽](https://wiki.biligame.com/msgs/index.php?title=骥张辽&oldid=38266)经典栏，袖里乾坤·千里之骥，魏势力、男性、4 体力。`mobile:ji-zhang-liao` 与张辽共用 `character:zhang-liao`，版本为 `ji`。本文取经典栏的现行技能，排除页面内的两版爆料。

## 冲垒

- 张辽执行出牌阶段时，其他角色的非基本手牌只能当【闪】使用或打出。实体本身的牌面保持不变，仍可弃置、交给或重铸。出牌阶段结束，限制随之解除。
- 一方响应另一方使用的牌后，张辽从对方手牌中背面选取一张。响应本身的牌先结算。若对方已没有手牌，不扣次数。每个出牌阶段的上限按当前存活的其他角色数计算。
- 【决斗】中打出的【杀】响应原【决斗】。张辽响应自己使用的【决斗】没有对手可取牌。【借刀杀人】使其他角色对张辽使用【杀】时，张辽出【闪】后可从这名出杀者处获得手牌。连续【无懈可击】以直接被响应的上一张为准。

## 荡势

按[荡势](https://wiki.biligame.com/msgs/index.php?title=荡势&oldid=37247)现行选项处理。伤害牌结算完毕，即使伤害被防止或所有目标都闪避，仍可选择其指定的一名存活目标。该目标自行决定弃置足额的手牌、装备牌，或受到张辽造成的 1 点伤害。可弃牌不足时只执行伤害。

弃牌数量取本轮全场在本次选择前已选择弃牌的次数，下限为 1，因此连续选择的费用依次为 1、1、2、3……。选择受伤不增加次数。新一轮重新计算。

## 合御

三名骥将共用[阵营判定](../../../src/Characters/_shared/Runtime/MobileJiAlliance.cs)。身份局主忠同阵营，反贼互为同阵营。

- 同阵营骥乐进在场时，其他角色的全部手牌受【冲垒】限制。[合御](https://wiki.biligame.com/msgs/index.php?title=合御&oldid=35345)沿用旧版“非【杀】手牌”的称呼，基础范围以骥张辽经典栏【冲垒】的非基本手牌为准，两种表述的强化结果一致。
- 同阵营骥李典在场时，【荡势】的费用固定为 3。选择弃牌仍计入全场的本轮次数。两名队友同时在场时，两项强化可以在同一张牌上生效。

[规则声明](../../../src/Characters/zhang-liao/mobile-ji/Skills/mobile-ji-zhang-liao.rules.json) · [冲垒用例](../../../tests/CardGame.Core.Tests/MobileJiZhangLiaoChecks.Chonglei.cs) · [荡势用例](../../../tests/CardGame.Core.Tests/MobileJiZhangLiaoChecks.Dangshi.cs) · [合御同场用例](../../../tests/CardGame.Core.Tests/MobileJiZhangLiaoChecks.Heyu.cs)
