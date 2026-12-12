# 宗预（经典）

[BWIKI 宗预](https://wiki.biligame.com/sgs/index.php?title=宗预&oldid=77656) 收录于荟萃·纵横捭阖。采用经典栏，蜀，男，3 体力。归入图鉴 SP，未引入外部立绘。

- [气傲](https://wiki.biligame.com/sgs/index.php?title=气傲&oldid=38569) 使用其他角色确定宗预为用牌目标的时机。每回合至多两次。先由宗预弃置使用者的一张手牌或装备牌，手牌按暗位选择。该次弃牌及其触发结算后，再从宗预自己的手牌或装备中弃置一张。使用者没有可弃牌时不提供发动。宗预自己无牌时跳过第二步。
- [承赏](https://wiki.biligame.com/sgs/index.php?title=承赏&oldid=52812) 在宗预自己的出牌阶段按整次用牌结算。只要实际指定了其他角色且这张牌没有造成伤害，就可以按用牌时确定的花色与点数，取得牌堆中所有同时匹配的实体牌。仅指定自己、无花色或无点数的牌不提供发动。询问前不检查牌堆有无匹配牌。未实际获得牌时释放本次出牌阶段的次数，有多张匹配牌时合为一次获得。

[资料](../../../src/Characters/zong-yu/card/Content/card-zong-yu.character.json) · [规则](../../../src/Characters/zong-yu/card/Skills/card-zong-yu.rules.json) · [气傲的弃牌检查](../../../src/Characters/zong-yu/card/Runtime/Qiao.cs) · [承赏的检索与计次](../../../src/Characters/zong-yu/card/Runtime/Chengshang.cs) · [命令回归](../../../tests/CardGame.Core.Tests/CardZongYuChecks.cs)
