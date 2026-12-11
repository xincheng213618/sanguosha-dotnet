# 势于吉精英测试 IV 版

[移动版 BWIKI「势于吉」修改记录](https://wiki.biligame.com/msgs/武将修改相关记录页面（兵势篇）#势于吉)修订 40483 将精英测试 IV 标为已回退至精英测试 III。项目以 `card:elite-iv-shi-yu-ji` 单独收录这一历史版本，保留移动版和海外服的原有条目。该版为群势力男性武将，3 体力，沿用势于吉的本地立绘。

## 符济

每个出牌阶段可发动一次。于吉同时展示所选手牌，按一人一张分给等量名其他存活角色。分配完成后，实际交付的牌成为「符济」牌。使用者获得一张同花色牌。【杀】的基础伤害增加 1 点，【闪】结算完毕后由使用者摸两张牌。

交牌后若于吉的手牌数为全场最少（含并列），他摸一张牌。直到其下个回合开始前，他使用的首张【杀】和首张【闪】分别获得「符济」效果。

精英测试 IV 版和[海外服版](card-overseas-shi-yu-ji.md)共用分牌流程、强化状态和触发时机。两次摸牌分别按技能版本结算。

| 版本 | 分牌后手牌最少的于吉摸牌 | 「符济」【闪】结算后使用者摸牌 |
| --- | --- | --- |
| 精英测试 IV | 1 张 | 2 张 |
| 海外服 | 2 张 | 1 张 |

## 道转

复用 `mobile:shi-daozhuan`。每回合限一次，每轮每种基本牌名限一次。需要使用基本牌时，可将自己或当前回合角色的一张牌置入弃牌堆，视为使用该基本牌。若当前回合角色因此失去牌，本轮内此技能失效。

[武将资料](../../../src/Characters/yu-ji/card-elite-iv-shi/Content/card-elite-iv-shi-yu-ji.character.json) · [同包规则](../../../src/Characters/yu-ji/mobile-overseas-shi/Skills/card-overseas-shi-yu-ji.rules.json) · [实战回归](../../../tests/CardGame.Core.Tests/EliteShiYuJiChecks.cs)

复用本地势于吉立绘 `official-mobile-shi-yu-ji.jpg`，SHA-256 为 `FA04B057637DC55027FF1FE0AA03A4AF8EF9CB8E8326DB151250A05C3DB91D14`。
