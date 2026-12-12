# SP太史慈与界SP太史慈

按 [BWIKI 的 SP太史慈](https://wiki.biligame.com/sgs/index.php?title=SP太史慈&oldid=77469)、[界SP太史慈](https://wiki.biligame.com/sgs/index.php?title=界SP太史慈&oldid=59116) 与[击虚版本对照](https://wiki.biligame.com/sgs/index.php?title=击虚&oldid=65890)登记。两版均为群势力，男，4 体力。参照[萌娘百科太史慈](https://zh.moegirl.org.cn/三国杀:太史慈#SP)（修订 8716271）的 SP 2018 和十周年界限突破 2022 两栏补足追加目标的距离规则。图鉴共用项目已有太史慈头像。

| 规则 | [SP太史慈](../../../src/Characters/taishi-ci/card-sp/Skills/card-sp-taishi-ci.rules.json) | [界SP太史慈](../../../src/Characters/taishi-ci/card-jie-sp/Skills/card-jie-sp-taishi-ci.rules.json) |
| --- | --- | --- |
| 猜测者 | 选择至少一名其他角色，所选角色当前体力相同 | 选择至少一名其他角色，人数不超过自己当前体力 |
| 全员猜对 | 结束出牌阶段 | 继续出牌 |
| 有【杀】且有人猜错 | 本阶段使用【杀】时追加所有合法的猜错者 | 本阶段可多使用等同于猜错人数的【杀】，每次可以选择是否追加全部合法的猜错者 |

- 共用[选人限制](../../../src/Characters/taishi-ci/Runtime/JixuPrograms.cs)和[猜测、弃牌结算](../../../src/Characters/taishi-ci/Runtime/Jixu.cs)。每个出牌阶段限一次。只判断手牌中的实际【杀】，含属性【杀】。每名猜测者独立作答，全部完成后才公布猜测和正误。
- 没有【杀】时由太史慈从每位猜错者手牌或装备区选一张可弃置的牌，手牌按隐藏位置选择。两种结果都按猜错人数摸牌，不能弃牌的猜错者仍计入。
- [本阶段的追加目标](../../../src/Characters/taishi-ci/Runtime/JixuTargets.cs)无距离限制，仍受禁用目标等限制，原目标不会重复加入。额外次数按猜错人数一次确定，按实际出牌阶段生效。

[命令、私密选择和重放回归](../../../tests/CardGame.Core.Tests/CardSpTaishiCiChecks.cs)
