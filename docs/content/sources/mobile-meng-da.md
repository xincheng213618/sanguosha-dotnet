# 孟达·移动版

[移动版百科·孟达](https://wiki.biligame.com/msgs/index.php?title=孟达&oldid=37823)将其列入 SP 武将第 15 组，男性、群势力、4 体力。`mobile:meng-da` 与[蜀势力 OL 孟达](../../../src/Characters/meng-da/ol/)共用 `character:meng-da`。OL 版保留【苟得】。

## 积戾

采用[积戾技能页](https://wiki.biligame.com/msgs/index.php?title=积戾&oldid=33155)现行的 0 到 2，排除早期测试版的 3。仅在其他角色实际回合开始时检查其是否在孟达攻击范围内。放弃不消耗数字。每个确认的数字在本轮内不能再选，选择记录仅供结算使用。

进入该回合的结束阶段时，按使用牌时曾指定孟达为目标的次数计数。同一次使用只计一次，之后取消目标不抹去指定事实。若跳过结束阶段，不顺延至其他回合。

- 比预测少时摸 4 减预测值张牌。
- 次数相等时，将预测值张手牌或装备牌一次交给回合角色。项目按可交出的数量结算，不足时交出全部可交牌。预测为 0 时没有交牌事件。
- 比预测多时，孟达可以对该角色使用无距离限制的普通虚拟【杀】，仍须满足其他目标限制。

## 恃术

按[恃术技能页](https://wiki.biligame.com/msgs/index.php?title=恃术&oldid=33154)，其他角色在自己的回合内获得孟达的牌时，按同一批实际到手的牌结算一次，包括主动给牌与经处理区获得的牌。获得者可以弃置本批全部原牌，或从手牌、装备中交给孟达一张与本批所有牌类别均不同的牌。类别按基本牌、锦囊牌、装备牌划分。只有一项合法支付时自动执行，无合法支付时继续结算。

[技能配置](../../../src/Characters/meng-da/mobile/Skills/mobile-meng-da.rules.json) · [结束阶段与连动](../../../tests/CardGame.Core.Tests/MobileMengDaChecks.cs) · [轮次和私密选择](../../../tests/CardGame.Core.Tests/MobileMengDaChecks.JiliRound.cs) · [分批与类别](../../../tests/CardGame.Core.Tests/MobileMengDaChecks.Shishu.cs)
