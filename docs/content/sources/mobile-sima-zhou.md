# 司马伷·移动版

[移动版百科·司马伷](https://wiki.biligame.com/msgs/index.php?title=司马伷&oldid=36887)将其列入龙血玄黄，男性、魏势力、4 体力。经典身份将池沿用 `character:sima-zhou`，以 `mobile:sima-zhou` 登记移动版。现有的[司马伷·OL](../../../src/Characters/sima-zhou/ol/Content/ol-sima-zhou.character.json)仍是晋势力，使用【才望】【纳降】。

## 避锋

按[避锋技能页](https://wiki.biligame.com/msgs/index.php?title=避锋&oldid=28533)，基本牌和普通锦囊牌有一至四名目标时，司马伷可以取消自己这个目标。等原牌结算结束，其他角色中只要有一人响应过原牌，司马伷就摸两张牌。否则他失去 1 点体力。

- 包含自己使用的牌。【借刀杀人】的目标是持有武器者，取消后连同对应的出杀指令一起撤销。
- 按最终目标窗口内的实际目标人数检查上限。以司马伷为参照判断是否为其他角色。直接对原牌使用的【无懈可击】计入响应，针对该【无懈可击】的后续反制不计入。不同响应者、同一人的多次响应均只结算一次。

## 宿望

[宿望技能页](https://wiki.biligame.com/msgs/index.php?title=宿望&oldid=29772)的两种伤害门槛由武将页按颜色区分，经典身份使用紫色的累计伤害不超过 1 点，金色的零伤害条件属于团战。

- 回合结束时，回合角色对司马伷使用过牌且满足伤害条件，自动将牌堆顶一张牌放在他的武将牌上。被取消的目标仍有用牌记录，自己对自己用牌也计入。伤害按本回合实际受到的点数累计，失去体力不计入。
- 百科没有标注扣置，采用公开的武将牌堆。摸牌阶段可选择用整堆替代正常摸牌，再决定是否让一名其他角色摸两张。放弃替代则保留这堆牌。

[技能配置](../../../src/Characters/sima-zhou/mobile/Skills/mobile-sima-zhou.rules.json) · [单目标与救援](../../../tests/CardGame.Core.Tests/MobileSimaZhouChecks.cs) · [群体响应](../../../tests/CardGame.Core.Tests/MobileSimaZhouChecks.BifengGroup.cs) · [宿望结算](../../../tests/CardGame.Core.Tests/MobileSimaZhouChecks.Suwang.cs)
