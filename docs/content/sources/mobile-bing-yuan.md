# 邴原·移动版

移动版经典，群势力、男性、3 体力。采用移动版 BWIKI 的[邴原修订 40673](https://wiki.biligame.com/msgs/index.php?title=邴原&oldid=40673)、[秉德修订 40674](https://wiki.biligame.com/msgs/index.php?title=秉德&oldid=40674)和[清滔修订 40672](https://wiki.biligame.com/msgs/index.php?title=清滔&oldid=40672)。[人物清单](../../../src/Characters/bing-yuan/mobile/Content/mobile-bing-yuan.character.json)将 `mobile:bing-yuan` 登记到八人经典身份将池。立绘键为 `mobile-bing-yuan`，本地暂无对应画像，图鉴使用通用占位图。

## 对局口径

- 【秉德】（`mobile:bingde`）每个出牌阶段起初可发动一次。先弃置一张手牌或装备区的牌，待弃牌引发的效果结算完毕后再选择花色。按邴原在本次出牌阶段使用的牌计数，取每张牌使用时的生效花色。弃置的牌不计入用牌数。可以选择使用过零张的花色，此时不摸牌。
- 所选花色与弃牌的生效花色相同时，即使摸零张也可以再次发动。该花色在本阶段不能再选。选到不同花色后不再获得次数。四种花色至多各选一次，进入新的出牌阶段后重新计数。
- 【清滔】（`mobile:qingtao`）在每个实际摸牌阶段结束时都可发动。若本回合在这些时点均未发动，包括跳过摸牌阶段或每次都放弃，结束阶段仍可发动。正常执行摸牌阶段但摸零张时也有阶段结束时点。
- 两个时点都从手牌或装备区选择一张牌重铸。装备离开时引发的效果先结算，再摸重铸所得的一张牌。若重铸的是【酒】、锦囊牌或装备牌，另摸一张牌。这次额外摸牌与重铸摸牌分开结算。

[技能规则](../../../src/Characters/bing-yuan/mobile/Skills/mobile-bing-yuan.rules.json) · [秉德次数与用牌测试](../../../tests/CardGame.Core.Tests/MobileBingYuanBingdeChecks.cs) · [清滔重铸与冷恢复测试](../../../tests/CardGame.Core.Tests/MobileBingYuanQingtaoChecks.cs)
