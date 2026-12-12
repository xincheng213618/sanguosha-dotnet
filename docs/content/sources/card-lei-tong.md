# 雷铜（经典）

[三国杀 BWIKI 雷铜](https://wiki.biligame.com/sgs/index.php?title=雷铜&oldid=77984) 收录于荟萃·百战虎贲，蜀，男，4 体力。采用[溃击经典栏](https://wiki.biligame.com/sgs/index.php?title=溃击&oldid=66036)，未引入外部立绘。

- 出牌阶段限一次。选择手牌中有效花色为黑桃或梅花的基本牌，将实体置入自己的判定区，登记为【兵粮寸断】后摸一张牌。判定区已废除或已有【兵粮寸断】时不能发动。直接置入不会触发使用锦囊的结算。
- 摸牌后可以放弃造成伤害。身份场在全场存活角色中比较体力值，再排除雷铜本人。如果仅雷铜体力值最高，则没有合法目标。非身份场只在敌方角色中比较。并列最高时任选一名造成 2 点普通伤害。
- 仅在这次伤害令原目标进入濒死状态时，才可以选择一人回复 1 点体力。身份场比较除濒死者以外的受伤角色，非身份场比较己方角色，均允许选择雷铜。并列最低时任选一人。伤害来源、目标、发动实例与本次濒死窗口一一对应。

[人物清单](../../../src/Characters/lei-tong/card/Content/card-lei-tong.character.json) · [规则](../../../src/Characters/lei-tong/card/Skills/card-lei-tong.rules.json) · [置入与目标判定](../../../src/Characters/lei-tong/card/Runtime/Kuiji.cs) · [命令场景](../../../tests/CardGame.Core.Tests/CardLeiTongChecks.cs)
